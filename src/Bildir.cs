using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeneyapOnar
{
    internal static class Bildir
    {
        internal static string LogDizini => Path.Combine(KorumaliDizin.Kok, "logs");

        internal static BildirimBilgisi Topla(IEnumerable<(string Ad, Sonuc Sonuc, IKontrol Kontrol)> satirlar,
            Profil profil, string guncelLog, string haricLog, bool logDizini)
        {
            var bilgi = new BildirimBilgisi
            {
                Bilgisayar = Environment.MachineName,
                Surum = FileVersionInfo.GetVersionInfo(typeof(Bildir).Assembly.Location).ProductVersion,
                Windows = WindowsSurumu(),
                // Log dizini KorumaliDizin.Hazirla ile doğrulanmadıysa yalnız oturum belleği kullanılır.
                Log = (logDizini ? OncekiLog(haricLog) : "") + guncelLog,
            };
            foreach (var s in satirlar ?? Enumerable.Empty<(string, Sonuc, IKontrol)>())
                bilgi.Satirlar.Add((s.Ad, s.Sonuc.Durum.ToString(), s.Sonuc.Mesaj));
            bilgi.Hesaplar.Add(profil?.Ad);
            bilgi.Hesaplar.Add(Environment.UserDomainName + "\\" + Environment.UserName);
            try { using (var kimlik = WindowsIdentity.GetCurrent()) bilgi.Hesaplar.Add(kimlik.Name); }
            catch (Exception) { }
            bilgi.Yollar.Add(profil?.Kok);
            bilgi.Yollar.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return bilgi;
        }

        private static string WindowsSurumu()
        {
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    var ad = k?.GetValue("ProductName") as string ?? "Windows";
                    var yapi = k?.GetValue("CurrentBuild") as string ?? "?";
                    // Windows 11 kayıt defterinde hâlâ "Windows 10" adını taşır.
                    if (int.TryParse(yapi, out var no) && no >= 22000) ad = ad.Replace("Windows 10", "Windows 11");
                    var ubr = k?.GetValue("UBR");
                    return $"{ad} {k?.GetValue("DisplayVersion")} build {yapi}{(ubr == null ? "" : "." + ubr)}".Replace("  ", " ");
                }
            }
            catch (Exception hata) { return Environment.OSVersion.VersionString + " (" + hata.GetType().Name + ")"; }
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
        private readonly string url;

        internal BildirPenceresi(BildirimBilgisi bilgi)
        {
            url = SorunBildirimi.Url(bilgi);
            var kisaUrl = SorunBildirimi.Url(bilgi, SorunBildirimi.TarayiciSiniri);
            var qrUrl = SorunBildirimi.Url(bilgi, SorunBildirimi.QrSiniri);
            Text = "Sorun bildir";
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
                MaximumSize = new Size(480, 0),
                UseMnemonic = false,
                Text = "Eğitmen bu kodu kendi telefonuyla okutup GitHub'da gönderir. " +
                       "QR kod ve tarayıcı kısa bir log kesiti içerir. Tam log için linki kopyalayıp tarayıcıya yapıştırın. " +
                       "Kullanıcı adı ve profil yolu gizlenmiştir."
            };
            var resim = new PictureBox { SizeMode = PictureBoxSizeMode.AutoSize, Image = Ciz(QrKod.Kodla(Encoding.UTF8.GetBytes(qrUrl), SorunBildirimi.QrSurumu)) };
            resim.AccessibleName = "Sorun bildirimi QR kodu";
            var durum = new Label { AutoSize = true, MaximumSize = new Size(480, 0), UseMnemonic = false };
            var dugmeler = new FlowLayoutPanel { AutoSize = true };
            var tarayici = new Button { Text = "Tarayıcıda aç", AutoSize = true };
            var kopyala = new Button { Text = "Linki kopyala", AutoSize = true };
            var kapat = new Button { Text = "Kapat", AutoSize = true, DialogResult = DialogResult.Cancel };
            dugmeler.Controls.AddRange(new Control[] { tarayici, kopyala, kapat });
            duzen.Controls.AddRange(new Control[] { aciklama, resim, durum, dugmeler });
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
            Shown += (s, e) => Ac();
            FormClosed += (s, e) => resim.Image?.Dispose();
        }

        private static Bitmap Ciz(QrKod qr)
        {
            const int bosluk = 4;
            int olcek = Math.Max(2, 440 / (qr.Boyut + 2 * bosluk));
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
