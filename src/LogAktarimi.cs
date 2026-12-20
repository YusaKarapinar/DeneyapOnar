using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
    internal sealed class HttpLogAktarici : ILogAktarici
    {
        private readonly string adres;
        public HttpLogAktarici(string url)
        {
            if (!LogGonderimi.Adres(url)) throw new InvalidOperationException("Log gönderimi yapılandırılmamış.");
            adres = url.TrimEnd('/') + "/log";
        }

        public string Gonder(byte[] json)
        {
            var istek = WebRequest.CreateHttp(adres);
            istek.Method = "POST";
            istek.AllowAutoRedirect = false;
            istek.Timeout = istek.ReadWriteTimeout = 15000;
            istek.ContentType = "application/json";
            istek.ContentLength = json.Length;
            using (var akim = istek.GetRequestStream()) akim.Write(json, 0, json.Length);
            using (var yanit = (HttpWebResponse)istek.GetResponse())
            using (var oku = new StreamReader(yanit.GetResponseStream()))
            {
                if (yanit.StatusCode != HttpStatusCode.Created) throw new InvalidDataException("Log gönderimi reddedildi.");
                var metin = oku.ReadToEnd();
                var sonuc = LogGonderimi.SonucOku(metin);
                if (sonuc.url != adres + "/" + sonuc.kod) throw new InvalidDataException("Beklenmeyen log adresi.");
                return metin;
            }
        }
    }

    internal static class LogAktarimi
    {
        internal const string Bekliyor = "Log kuyruğa alındı. İnternet gelince yeniden deneyin veya Logu kopyala kullanın.";
        internal static LogSonucu Gonder(Oturum oturum, string metin) =>
            Gonder(oturum, new HttpLogAktarici(oturum.SonTeshis?.Manifest?.logUrl), Hazirla(oturum, metin), null);

        internal static byte[] Hazirla(Oturum oturum, string metin)
        {
            var t = oturum.SonTeshis;

            if (oturum.LogYolu == null) throw new IOException("Güvenli log dizini hazır değil.");
            var paket = new LogPaketi
            {
                bilgisayar = Environment.MachineName,
                surum = typeof(Bildir).Assembly.GetName().Version.ToString(),
                commit = new WindowsOturumOrtami().UygulamaSurumu,
                windows = (t?.Sistem ?? WindowsSistem.WindowsOku()).Surum,
                log = metin,
                teshis = t.Satirlar.Select(s => new LogPaketi.Satir
                { ad = s.Ad, durum = s.Sonuc.Durum.ToString(), mesaj = s.Sonuc.Mesaj ?? "" }).ToArray()
            };
            return LogGonderimi.HazirlaJson(paket);
        }

        internal static LogSonucu Gonder(Oturum oturum, HttpLogAktarici aktarici, byte[] json, System.Collections.Generic.Dictionary<string, byte[]> onay)
        {

            var sonuc = new LogKuyrugu(KorumaliDizin.Kok).Gonder(oturum.LogYolu, json, aktarici, onay);
            oturum.Kaydet(sonuc == null ? "Log gönderilemedi, kuyruğa alındı." : "Log gönderildi: " + sonuc.kod);
            return sonuc;
        }
    }

    internal sealed partial class AnaPencere
    {
        private readonly Button gonder = new Button { Text = "Günlüğü paylaş", AutoSize = true, Visible = false };
        private readonly Button paylasim = new Button { Text = "Önceki paylaşım bilgileri", AutoSize = true, Visible = false };
        private LogSonucu sonLog;
        private string paylasilanYol;
        private bool gonderiliyor;

        private BildirimBilgisi BildirimHazirla()
        {
            var b = Bildir.Topla(oturum.SonTeshis, log.ToString(), oturum.LogYolu);
            if (paylasilanYol != oturum.LogYolu) return b;
            b.LogKodu = sonLog?.kod;
            b.LogUrl = sonLog?.url;
            return b;
        }

        private void KuyrukGoster()
        {
            gonder.Visible = oturum.LogYolu != null && LogGonderimi.Adres(oturum.SonTeshis?.Manifest?.logUrl);
            if (!gonder.Visible)
            {
                geriBildirim.Text = oturum.LogYolu == null ? "Paylaşım için güvenli günlük dizini yok." : "Paylaşım sunucusu tanımlı değil.";
                return;
            }
            try
            {
                int adet = new LogKuyrugu(KorumaliDizin.Kok).Adet;
                geriBildirim.Text = adet > 0 ? adet + " bekleyen log var." : "";
            }
            catch (Exception hata) { geriBildirim.Text = hata.Message; }
        }

        private async Task LogGonder()
        {
            if (dur != null || destekIslem || gonderiliyor) return;
            if (sonLog != null && paylasilanYol == oturum.LogYolu) { KodGoster(); return; }
            gonderiliyor = true;
            guncelle.Enabled = GuncellemeEtkin();
            gonder.Enabled = false;
            geriBildirim.Text = "Önizleme hazırlanıyor…";
            try
            {
                var aktarici = new HttpLogAktarici(oturum.SonTeshis?.Manifest?.logUrl);
                var metin = log.ToString();
                var json = await Task.Run(() => LogAktarimi.Hazirla(oturum, metin));
                var ekler = new LogKuyrugu(KorumaliDizin.Kok).Onizle(oturum.LogYolu);
                var icerik = new StringBuilder(Encoding.UTF8.GetString(json));
                foreach (var ek in ekler.Values) icerik.AppendLine().AppendLine().Append(Encoding.UTF8.GetString(ek));
                bool kirpildi = LogGonderimi.Oku<LogPaketi>(json).log != metin;
                if (!Onay("Bu oturumun teknik günlüğü maskelenmeden gönderilecek. Bilgisayar adı, kullanıcı adı ve dosya yolları kayıtta yer alabilir. " +
                    "Kodu veya bağlantıyı bilen herkes günlüğü 7 gün okuyabilir. Yalnızca eğitmeninle paylaş.\n\n" +
                    oturum.SonTeshis.Manifest.logUrl.TrimEnd('/') + "/log\n" +
                    (kirpildi ? "Günlüğün başı 1 MB sınırı için kırpıldı.\n" : "") +
                    $"Kuyruktan {ekler.Count} ek kayıt gönderilecek.", "Gönder", icerik.ToString())) return;
                geriBildirim.Text = "Gönderiliyor…";
                var sonuc = await Task.Run(() => LogAktarimi.Gonder(oturum, aktarici, json, ekler));
                if (sonuc == null) MessageBox.Show(this, "Kuyruğa alındı. İnternet gelince Günlüğü paylaş ile yeniden dene.", Text);
                else
                {
                    sonLog = sonuc;
                    paylasilanYol = oturum.LogYolu;
                    paylasim.Visible = false;
                    gonder.Text = "Paylaşım bilgileri";
                    KodGoster();
                }
            }
            catch (Exception hata) { MessageBox.Show(this, "Gönderilemedi. " + hata.Message, Text); }
            finally { gonderiliyor = false; guncelle.Enabled = GuncellemeEtkin(); gonder.Enabled = true; KuyrukGoster(); }
        }

        private void KodGoster()
        {
            using (var pencere = new Form { AutoScaleMode = AutoScaleMode.Dpi, Text = "Paylaşım bilgileri", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent })
            using (var font = new Font(FontFamily.GenericMonospace, 36, FontStyle.Bold))
            {
                var panel = Sutun();
                var kopya = Kopyalama("Kodu kopyala", () => sonLog.kod);
                var link = Etiket(sonLog.url);
                link.MaximumSize = new Size(Font.Height * 22, 0);
                var github = new Button { Text = "GitHub sorunu aç", AutoSize = true, Visible = paylasilanYol == oturum.LogYolu };
                github.Click += (s, e) =>
                {
                    try { using (var b = new BildirPenceresi(BildirimHazirla())) b.ShowDialog(pencere); }
                    catch (Exception hata) { MessageBox.Show(pencere, hata.Message); }
                };
                var kapat = new Button { Text = "Kapat", DialogResult = DialogResult.Cancel };
                panel.Controls.AddRange(new Control[] {
                    new Label { Text = sonLog.kod, AutoSize = true, Font = font },
                    kopya, link, Kopyalama("Bağlantıyı kopyala", () => sonLog.url),
                    Etiket("7 günlük erişim · " + DateTimeOffset.Parse(sonLog.silinme).LocalDateTime.ToString("g") + " tarihine kadar"),
                    github, kapat });
                var satir = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
                var resim = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, AccessibleName = "Günlük QR kodu" };
                var kod = QrKod.Kodla(Encoding.UTF8.GetBytes(sonLog.url));
                void Olcekle()
                {
                    resim.Image?.Dispose();
                    resim.Image = BildirPenceresi.Ciz(kod, 300 * pencere.DeviceDpi / 96);
                }
                pencere.Load += (s, e) => Olcekle();
                pencere.DpiChanged += (s, e) => Olcekle();
                resim.Disposed += (s, e) => resim.Image?.Dispose();
                satir.Controls.Add(resim);
                satir.Controls.Add(panel);
                pencere.Controls.Add(satir);
                pencere.CancelButton = kapat;
                pencere.ShowDialog(this);
            }
        }
    }
}
