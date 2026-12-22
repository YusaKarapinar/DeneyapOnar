using System;
using System.Diagnostics;
using System.IO;

namespace KartOnar
{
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
