using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace KartOnar
{
    internal static class Bildir
    {
        internal static string LogDizini => KorumaliDizin.LogDizini;

        internal static BildirimBilgisi Topla(TeshisSonucu teshis, string guncelLog, string logYolu)
        {
            var profil = teshis?.Profil;
            var bilgi = new BildirimBilgisi
            {
                Bilgisayar = Environment.MachineName,
                Surum = FileVersionInfo.GetVersionInfo(typeof(Bildir).Assembly.Location).ProductVersion,
                Windows = (teshis?.Sistem ?? WindowsSistem.WindowsOku()).Surum,
                // Log dizini KorumaliDizin.Hazirla ile doğrulanmadıysa yalnız oturum belleği kullanılır.
                Log = (logYolu != null ? OncekiLog(logYolu) : "") + guncelLog,
            };
            foreach (var s in teshis?.Satirlar ?? Enumerable.Empty<TeshisSatiri>())
                bilgi.Satirlar.Add((s.Ad, s.Sonuc.Durum.ToString(), s.Sonuc.Mesaj));
            bilgi.Hesaplar.Add(profil?.Ad);
            bilgi.Hesaplar.Add(Environment.UserDomainName + "\\" + Environment.UserName);
            try { using (var kimlik = WindowsIdentity.GetCurrent()) bilgi.Hesaplar.Add(kimlik.Name); }
            catch (Exception) { }
            bilgi.Yollar.Add(profil?.Kok);
            bilgi.Yollar.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return bilgi;
        }

        /// <summary>En yeni önceki log dosyasının son 64 KB'si.</summary>
        private static string OncekiLog(string haric)
        {
            try
            {
                var dosya = new DirectoryInfo(LogDizini).EnumerateFiles("*.log")
                    .Where(f => haric == null || !string.Equals(f.FullName, Path.GetFullPath(haric), StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.Name, StringComparer.Ordinal).FirstOrDefault();
                if (dosya == null) return "";
                Yollar.BaglantiEngelle(dosya.FullName);
                using (var akim = new FileStream(dosya.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    const int sinir = 64 * 1024;
                    if (akim.Length > sinir) akim.Seek(-sinir, SeekOrigin.End);
                    using (var okuyucu = new StreamReader(akim, Encoding.UTF8))
                        return "--- Önceki log: " + dosya.Name + " ---\n" + okuyucu.ReadToEnd() + "\n--- Bu oturum ---\n";
                }
            }
            catch (Exception hata) { return "Önceki log okunamadı: " + hata.GetType().Name + "\n"; }
        }
    }

    internal sealed class BildirPenceresi : Form
    {


        internal BildirPenceresi(BildirimBilgisi bilgi)
        {
            var kod = bilgi.LogKodu;
            var baglanti = bilgi.LogUrl;
            string url = null, kisaUrl = null;
            Text = "Sorun bildir";
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var duzen = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                AutoSize = true,
                WrapContents = false,
                Padding = new Padding(12)
            };
            var aciklama = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(480 * DeviceDpi / 96, 0),
                UseMnemonic = false,
                Text = "GitHub taslağını tarayıcıda açıp kontrol ettikten sonra yayımlayabilirsin. QR ve taslak kısa bir günlük kesiti içerir. " +
                    (kod == null ? "" : "Herkese açık bir bildirimde bağlantıyı gören herkes günlüğü okuyabilir.")
            };
            var ekle = new CheckBox { Text = "Günlük bağlantısını ekle", Visible = kod != null, AutoSize = true };
            var resim = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize };
            void Taslak()
            {
                bilgi.LogKodu = ekle.Checked ? kod : null;
                bilgi.LogUrl = ekle.Checked ? baglanti : null;
                url = SorunBildirimi.Url(bilgi);
                kisaUrl = SorunBildirimi.Url(bilgi, SorunBildirimi.TarayiciSiniri);
                var qrUrl = SorunBildirimi.Url(bilgi, SorunBildirimi.QrSiniri);
                resim.Image?.Dispose();
                resim.Image = Ciz(QrKod.Kodla(Encoding.UTF8.GetBytes(qrUrl), SorunBildirimi.QrSurumu), 330 * DeviceDpi / 96);
            }
            Taslak();
            ekle.CheckedChanged += (s, e) => Taslak();
            resim.AccessibleName = "Sorun bildirimi QR kodu";
            var durum = new Label { AutoSize = true, MaximumSize = new Size(480 * DeviceDpi / 96, 0), UseMnemonic = false };
            DpiChanged += (s, e) =>
            {
                aciklama.MaximumSize = durum.MaximumSize = new Size(480 * DeviceDpi / 96, 0);
                Taslak();
            };
            var dugmeler = new FlowLayoutPanel { AutoSize = true };
            var tarayici = new Button { Text = "Tarayıcıda aç", AutoSize = true };
            var kopyala = new Button { Text = "Linki kopyala", AutoSize = true };
            var kapat = new Button { Text = "Kapat", AutoSize = true, DialogResult = DialogResult.Cancel };
            dugmeler.Controls.AddRange(new Control[] { tarayici, kopyala, kapat });
            duzen.Controls.AddRange(new Control[] { aciklama, ekle, resim, durum, dugmeler });
            Controls.Add(duzen);
            CancelButton = kapat;

            void Ac()
            {
                try
                {
                    // Uzun URL ShellExecute'ta kırılabilir; tam link yalnız panoya kopyalanır.
                    Process.Start(new ProcessStartInfo(kisaUrl) { UseShellExecute = true });
                    durum.Text = "Link tarayıcıda açıldı.";
                }
                catch (Exception hata) { durum.Text = "Tarayıcı açılamadı: " + hata.Message + " Linki kopyalayın veya QR kodu okutun."; }
            }
            tarayici.Click += (s, e) => Ac();
            kopyala.Click += (s, e) =>
            {
                try { Clipboard.SetText(url); durum.Text = "Tam link kopyalandı. Tarayıcının adres çubuğuna yapıştırın."; }
                catch (System.Runtime.InteropServices.ExternalException) { durum.Text = "Pano meşgul. Tekrar deneyin."; }
            };

            FormClosed += (s, e) => resim.Image?.Dispose();
        }

        internal static Bitmap Ciz(QrKod qr, int boyut = 440)
        {
            const int bosluk = 4;
            int olcek = Math.Max(2, boyut / (qr.Boyut + 2 * bosluk));
            int kenar = (qr.Boyut + 2 * bosluk) * olcek;
            var bmp = new Bitmap(kenar, kenar);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                for (int y = 0; y < qr.Boyut; y++)
                    for (int x = 0; x < qr.Boyut; x++)
                        if (qr[x, y]) g.FillRectangle(Brushes.Black, (x + bosluk) * olcek, (y + bosluk) * olcek, olcek, olcek);
            }
            return bmp;
        }
    }
}
