using System;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KartOnar
{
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
                int adet = LogAktarimi.BekleyenSayisi(KorumaliDizin.Kok);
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
                var aktarim = WindowsOturumOrtami.LogAktarimiOlustur(oturum);
                var metin = log.ToString();
                var onizleme = await Task.Run(() => aktarim.Onizle(metin));
                if (!Onay("Bu oturumun teknik günlüğü maskelenmeden gönderilecek. Bilgisayar adı, kullanıcı adı ve dosya yolları kayıtta yer alabilir. " +
                    "Kodu veya bağlantıyı bilen herkes günlüğü 7 gün okuyabilir. Yalnızca eğitmeninle paylaş.\n\n" +
                    oturum.SonTeshis.Manifest.logUrl.TrimEnd('/') + "/log\n" +
                    (onizleme.Kirpildi ? "Günlüğün başı 1 MB sınırı için kırpıldı.\n" : "") +
                    $"Kuyruktan {onizleme.EkSayisi} ek kayıt gönderilecek.", "Gönder", onizleme.Icerik)) return;
                geriBildirim.Text = "Gönderiliyor…";
                var sonuc = await Task.Run(onizleme.Gonder);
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
