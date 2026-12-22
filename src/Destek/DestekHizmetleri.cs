using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

#pragma warning disable CA1416 // Yalnız Windows'ta çalışan kod; net10 test projesi de derlediği için uyarı çıkar.

namespace KartOnar
{
    /// <summary>
    /// Destek süresini izleyen geçici hizmetin (hizmet/DestekHizmeti.cs) kaydı. Bitiş zamanı hizmet kaydının altındaki
    /// geçici (volatile) anahtardadır: hizmetle birlikte silinir, yeniden başlatmada kaybolur. Yanında, saat geri
    /// alınınca desteğin uzamaması için açılıştan beri geçen süreyle (GetTickCount64, uyku dahil) ikinci sınır durur.
    /// </summary>
    internal sealed class SureHizmeti
    {
        private static readonly TimeSpan Sinir = TimeSpan.FromMinutes(1);
        private readonly string ad, kayit;
        private readonly WindowsHizmeti hizmet;

        public SureHizmeti(string ad)
        {
            this.ad = ad;
            kayit = @"SYSTEM\CurrentControlSet\Services\" + ad;
            hizmet = new WindowsHizmeti(ad, Sinir);
        }

        /// <summary>
        /// Hizmeti kurup başlatır. Aynı program çalışıyor ve süresi dolmadıysa hizmete dokunmaz, yalnız bitişi yeniler.
        /// Süresi dolan hizmet kapatmaya başlamış olabilir. Betiğin yeni kaydı silmemesi için önce o sürecin bitmesi beklenir.
        /// </summary>
        public void Baslat(string exe, string betik, DateTimeOffset bitis)
        {
            var komut = "\"" + exe + "\" " + ad + " \"" + betik + "\"";
            if (BitisOku() > DateTime.Now.AddSeconds(10) && hizmet.Yol() == komut)
            {
                BitisYaz(bitis);
                return;
            }
            hizmet.Kaldir(sureciBekle: true);
            try
            {
                // Otomatik başlar: yeniden başlatmada bitiş kaydı kalmadığından destek hemen kapatılır.
                hizmet.Kur(komut, otomatik: true, cokunceBaslat: true);
                BitisYaz(bitis);
                hizmet.Baslat();
            }
            catch (Exception)
            {
                // Yarım kalan kayıt sonraki açılışta kendiliğinden başlamasın. Asıl hata bildirilir.
                try { hizmet.Kaldir(); }
                catch (Exception) { }
                throw;
            }
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        /// <summary>İki sınırdan önce dolanı yerel saatle verir. Beş saniyeye kadar fark, ölçüm payı sayılır.</summary>
        internal static DateTime Bitis(long bitis, long bitisTik, DateTime utcSimdi, long tik)
        {
            var saat = new DateTime(bitis, DateTimeKind.Utc);
            var sayac = utcSimdi.AddMilliseconds(bitisTik - tik);
            return (sayac < saat.AddSeconds(-5) ? sayac : saat).ToLocalTime();
        }

        /// <summary>Hizmet çalışıyorsa yerel saatle bitişi, yoksa null verir.</summary>
        public DateTime? BitisOku()
        {
            if (!hizmet.CalisiyorMu()) return null;
            using (var anahtar = Registry.LocalMachine.OpenSubKey(kayit + @"\Sure"))
                return anahtar?.GetValue("Bitis") is long bitis && anahtar.GetValue("BitisTik") is long tik
                    ? Bitis(bitis, tik, DateTime.UtcNow, (long)GetTickCount64()) : (DateTime?)null;
        }

        private void BitisYaz(DateTimeOffset bitis)
        {
            using (var ana = Registry.LocalMachine.OpenSubKey(kayit, true))
            {
                if (ana == null) throw new InvalidOperationException(ad + " hizmetinin kaydı bulunamadı.");
                using (var anahtar = ana.CreateSubKey("Sure", RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                {
                    var tik = (long)GetTickCount64() + (long)(bitis - DateTimeOffset.UtcNow).TotalMilliseconds;
                    anahtar.SetValue("BitisTik", tik, RegistryValueKind.QWord);
                    anahtar.SetValue("Bitis", bitis.UtcTicks, RegistryValueKind.QWord);
                }
            }
        }
    }

    /// <summary>
    /// kapat.ps1 çalıştığı sürece bu dosyayı paylaşımsız açık tutar. Betiği hizmet, yedek görev veya uygulama başlatabilir.
    /// </summary>
    internal static class KapatmaKilidi
    {
        public const string Dosya = "kapat.kilit";

        /// <summary>Süren kapatmanın bitmesini bekler. Sınır dolarsa hata verir.</summary>
        public static void Bekle(string yol, TimeSpan sinir)
        {
            var saat = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    using (new FileStream(yol, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) return;
                }
                catch (IOException hata) when (!(hata is DirectoryNotFoundException))
                {
                    if (saat.Elapsed >= sinir)
                        throw new TimeoutException("Süren kapatma " + KomutPolitikasi.SureMetni(sinir) + " içinde bitmedi.", hata);
                }
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    /// <summary>cloudflared'i kendi Windows hizmeti desteğiyle çalıştırır ve adresini günlük dosyasından okur.</summary>
    internal sealed class TunelHizmeti
    {
        private readonly WindowsHizmeti hizmet;

        public TunelHizmeti(string ad)
        {
            hizmet = new WindowsHizmeti(ad, TimeSpan.FromMinutes(1));
        }

        public bool CalisiyorMu() => hizmet.CalisiyorMu();

        /// <param name="sureyiDenetle">Destek süresi dolmuşsa hata verir. Başlatmadan önce ve adres alınınca çağrılır.</param>
        public string Baslat(string komut, string gunluk, TimeSpan sinir, Action sureyiDenetle, Action<string> log)
        {
            var saat = Stopwatch.StartNew();
            hizmet.Kaldir();
            File.Delete(gunluk);
            // Elle başlar: yeniden başlatmada veya çökmede tünel kendiliğinden açılmaz.
            hizmet.Kur(komut, otomatik: false, cokunceBaslat: false);
            var kayit = saat.Elapsed;
            sureyiDenetle();
            saat.Restart();
            hizmet.Baslat();
            var baslatma = saat.Elapsed;
            saat.Restart();
            TimeSpan? ilk = null;
            while (true)
            {
                var calisiyor = hizmet.CalisiyorMu();
                var metin = Oku(gunluk);
                if (metin != null && ilk == null) ilk = saat.Elapsed;
                var adres = Tunel.TunelUrlAyristir(metin);
                if (calisiyor && adres != null)
                {
                    sureyiDenetle();
                    log(GunlukSatiri.TunelSureleri(kayit, baslatma, ilk, saat.Elapsed));
                    return adres;
                }
                if (!calisiyor || saat.Elapsed >= sinir)
                    throw new InvalidOperationException((calisiyor
                        ? KomutPolitikasi.SureMetni(sinir) + " içinde tünel adresi alınamadı. "
                        : "Tünel hizmeti adres almadan durdu. ") +
                        GunlukSatiri.TunelSureleri(kayit, baslatma, ilk, null));
                System.Threading.Thread.Sleep(250);
            }
        }

        private static string Oku(string yol)
        {
            try
            {
                using (var akim = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var okuyucu = new StreamReader(akim))
                    return okuyucu.ReadToEnd();
            }
            catch (IOException) { return null; }
        }
    }
}
