using System;
using System.IO;
using System.Linq;
using System.Net;

namespace KartOnar
{
    /// <summary>
    /// scripts/tunel-kod.ps1 ile aynı biçimde tünel kaydı. scripts/baglan.py tam bir TUNEL ve
    /// tam bir KULLANICI satırı bekler; satırlar bu sözleşmeye göre yazılır.
    /// </summary>
    public static class TunelKaydi
    {
        public const string Surum = "tunel-kod";

        public static LogPaketi Olustur(string bilgisayar, string url, string kimlik)
        {
            if (!TunelPlani.Gecerli(url)) throw new ArgumentException("Tünel adresi geçersiz.");
            if (string.IsNullOrWhiteSpace(bilgisayar) || string.IsNullOrWhiteSpace(kimlik) ||
                (bilgisayar + kimlik).Any(char.IsControl))
                throw new ArgumentException("Bilgisayar veya hesap adı geçersiz.");
            var sunucu = url.Substring("https://".Length);
            var kullanici = kimlik.Split('\\').Last();
            var ssh = $"ssh -o ProxyCommand=\"cloudflared access ssh --hostname {sunucu}\" \"{kullanici}@{sunucu}\"";
            return new LogPaketi
            {
                bilgisayar = bilgisayar,
                surum = Surum,
                log = $"TUNEL {url}\nSSH {ssh}\nKULLANICI {kimlik}",
                teshis = new LogPaketi.Satir[0]
            };
        }

        public static string SonKod(string yol, string url)
        {
            try
            {
                Yollar.BaglantiEngelle(yol);
                var satirlar = File.ReadAllLines(yol);
                if (satirlar.Length == 2 && satirlar[0] == url && LogGonderimi.KodGecerli(satirlar[1]))
                    return satirlar[1];
            }
            catch (Exception hata) when (DosyaHatasi(hata)) { }
            return null;
        }

        public static void KoduSakla(string yol, string url, string kod)
        {
            try
            {
                Yollar.BaglantiEngelle(yol);
                File.WriteAllLines(yol, new[] { url, kod });
            }
            catch (Exception hata) when (DosyaHatasi(hata)) { } // Alınan kod yine de gösterilir.
        }

        private static bool DosyaHatasi(Exception hata) =>
            hata is IOException || hata is UnauthorizedAccessException || hata is InvalidDataException;

        public static string KodAl(ILogAktarici aktarici, LogPaketi paket) =>
            LogGonderimi.SonucOku(aktarici.Gonder(LogGonderimi.HazirlaJson(paket)), aktarici.KokAdres).kod;

        /// <summary>Günlük için dilden bağımsız kısa neden; özet ayrıştırıcısını hata satırına çevirmez.</summary>
        public static string Neden(Exception hata)
        {
            if (hata is WebException web)
                return web.Response is HttpWebResponse yanit ? "HTTP " + (int)yanit.StatusCode : web.Status.ToString();
            if (hata is InvalidOperationException) return "sunucu tanımlı değil";
            if (hata is InvalidDataException) return "geçersiz yanıt";
            return hata.GetType().Name;
        }
    }
}
