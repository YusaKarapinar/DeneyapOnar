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
            if (!ekran.Bosta) return;
            if (sonLog != null && paylasilanYol == oturum.LogYolu) { KodGoster(); return; }
            if (!ekran.Baslat(EkranIslemi.Gonder)) return;
            DurumuUygula();
            geriBildirim.Text = "Önizleme hazırlanıyor…";
            try
            {
                var aktarim = WindowsOturumOrtami.LogAktarimiOlustur(oturum);
                var metin = log.ToString();
                var onizleme = await Task.Run(() => aktarim.Onizle(metin));
                if (!ekran.Onayla(() => Onay(onizleme.Ozet(oturum.SonTeshis.Manifest.logUrl),
                    "Gönder", onizleme.Icerik, "Gönderilecek metin", paylasim: true))) return;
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
            finally { ekran.Bitir(); DurumuUygula(); KuyrukGoster(); }
        }

        private void KodGoster()
        {
            using (var pencere = new IslemPenceresi("Paylaşım bilgileri", Font))
            using (var font = new Font(FontFamily.GenericMonospace, 36, FontStyle.Bold))
            {
                var panel = IslemPenceresi.Sutun();
                var kopya = Kopyalama("Kodu kopyala", () => sonLog.kod);
                var link = Etiket(sonLog.url);
                link.MaximumSize = new Size(Font.Height * 22, 0);
                var github = IslemPenceresi.Dugme("GitHub sorunu aç");
                github.Visible = paylasilanYol == oturum.LogYolu;
                github.Click += (s, e) =>
                {
                    try { using (var b = new BildirPenceresi(BildirimHazirla(), Font)) b.ShowDialog(pencere); }
                    catch (Exception hata) { MessageBox.Show(pencere, hata.Message); }
                };
                var kapat = IslemPenceresi.Dugme("Kapat", sonuc: DialogResult.Cancel);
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
                pencere.Icerik.Controls.Add(satir);
                pencere.CancelButton = kapat;
                pencere.ShowDialog(this);
            }
        }
    }
}
