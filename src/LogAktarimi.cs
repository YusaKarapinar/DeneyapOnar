using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeneyapOnar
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
        internal static LogSonucu Gonder(Oturum oturum, string metin)
        {
            var t = oturum.SonTeshis;
            var aktarici = new HttpLogAktarici(t?.Manifest?.logUrl);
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
            var sonuc = new LogKuyrugu(KorumaliDizin.Kok).Gonder(oturum.LogYolu, LogGonderimi.HazirlaJson(paket), aktarici);
            oturum.Kaydet(sonuc == null ? "Log gönderilemedi, kuyruğa alındı." : "Log gönderildi: " + sonuc.kod);
            return sonuc;
        }
    }

    internal sealed partial class AnaPencere
    {
        private readonly Button gonder = new Button { Text = "Logu gönder", AutoSize = true, Visible = false };
        private LogSonucu sonLog;
        private bool gonderiliyor;

        private BildirimBilgisi BildirimHazirla()
        {
            var b = Bildir.Topla(oturum.SonTeshis, log.ToString(), oturum.LogYolu);
            b.LogKodu = sonLog?.kod;
            b.LogUrl = sonLog?.url;
            return b;
        }

        private void KuyrukGoster()
        {
            gonder.Visible = oturum.LogYolu != null && LogGonderimi.Adres(oturum.SonTeshis?.Manifest?.logUrl);
            if (!gonder.Visible) return;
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
            gonderiliyor = true;
            gonder.Enabled = false;
            geriBildirim.Text = "Gönderiliyor…";
            try
            {
                var metin = log.ToString();
                sonLog = await Task.Run(() => LogAktarimi.Gonder(oturum, metin));
                if (sonLog == null) MessageBox.Show(this, LogAktarimi.Bekliyor, Text);
                else KodGoster();
            }
            catch (Exception hata) { MessageBox.Show(this, hata.Message, Text); }
            finally { gonderiliyor = false; gonder.Enabled = true; KuyrukGoster(); }
        }

        private void KodGoster()
        {
            using (var pencere = new Form { Text = "Log gönderildi", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent })
            using (var resim = BildirPenceresi.Ciz(QrKod.Kodla(Encoding.UTF8.GetBytes(sonLog.url))))
            using (var font = new Font(FontFamily.GenericMonospace, 36, FontStyle.Bold))
            {
                var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(12) };
                var kopya = new Button { Text = "Kodu kopyala", AutoSize = true };
                kopya.Click += (s, e) =>
                {
                    try { Clipboard.SetText(sonLog.kod); kopya.Text = "Kopyalandı"; }
                    catch (System.Runtime.InteropServices.ExternalException) { kopya.Text = "Pano meşgul"; }
                };
                var github = new Button { Text = "GitHub sorunu aç", AutoSize = true };
                github.Click += (s, e) =>
                {
                    try { using (var b = new BildirPenceresi(BildirimHazirla())) b.ShowDialog(pencere); }
                    catch (Exception hata) { MessageBox.Show(pencere, hata.Message); }
                };
                var kapat = new Button { Text = "Kapat", DialogResult = DialogResult.Cancel };
                panel.Controls.AddRange(new Control[] {
                    new Label { Text = sonLog.kod, AutoSize = true, Font = font },
                    new PictureBox { Image = resim, SizeMode = PictureBoxSizeMode.AutoSize, AccessibleName = "Log QR kodu" },
                    new Label { AutoSize = true, Text = "Kodu bilenler 7 gün boyunca maskesiz logu okuyabilir." },
                    kopya, github, kapat });
                pencere.Controls.Add(panel);
                pencere.CancelButton = kapat;
                pencere.ShowDialog(this);
            }
        }
    }
}
