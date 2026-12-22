using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace KartOnar
{
    internal static class Tunel
    {
        internal const string Alan = @"(?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com";

        /// <summary>cloudflared dosyasını doğrulanmış olarak hazırlar ve yolunu döndürür.</summary>
        internal static string ProgramiHazirla(IOnarimOrtami ortam, Manifest manifest, Action<string> log,
            Action<IndirmeDurumu> indirme, CancellationToken iptal)
        {
            // Satırlar SSH adımları bitince yazılır; gerçek saatler süre satırının metnindedir.
            PaketDeposu depo = null;
            depo = new PaketKaynagi(manifest, ortam, log, durum =>
            {
                // Flaştan kopyalama indirme gibi gösterilmez.
                if (depo.Cevrimdisi) return;
                if (indirme == null || durum.Son) log(durum.Metin);
                indirme?.Invoke(durum);
            }, sureSatiri: GunlukSatiri.IndirmeSaatleri).Depo(iptal);
            var exe = depo.Al(manifest.Bul("cloudflared"));
            if (indirme != null) log(GunlukSatiri.Dogrulandi(exe));
            return exe;
        }

        public static string TunelUrlAyristir(string logMetni)
        {
            var adres = Regex.Match(logMetni ?? "", @"(?<!\S)https://" + Alan + @"(?!\S)");
            return adres.Success ? adres.Value : null;
        }

        public static bool Gecerli(string adres) =>
            Regex.IsMatch(adres ?? "", @"\Ahttps://" + Alan + @"\z");

        /// <summary>
        /// Kayıtlı adresi yalnız dosya makul boydaysa ve tünel çalışıyorsa verir, yoksa null.
        /// v0.11.0 ve öncesinde tünel hizmet değil, zamanlanmış görevdi; hizmet çalışmıyorsa göreve bakılır.
        /// </summary>
        public static string KayitliAdres(long boyut, Func<bool> hizmetCalisiyor, Func<bool> eskiGorevCalisiyor, Func<string> oku) =>
            boyut > 0 && boyut <= 100 && (hizmetCalisiyor() || eskiGorevCalisiyor()) ? oku() : null;

        public static string SshKomutu(string hostname, string kullanici)
        {
            if (!Gecerli("https://" + hostname) || !Regex.IsMatch(kullanici ?? "", @"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z"))
                throw new ArgumentException("Tünel adresi veya kullanıcı adı geçersiz.");
            return KomutMetni(hostname, kullanici, tirnakli: false);
        }

        private static string KomutMetni(string hostname, string kullanici, bool tirnakli)
        {
            var tirnak = tirnakli ? "\"" : "";
            return $"ssh -o ProxyCommand=\"cloudflared access ssh --hostname {hostname}\" {tirnak}{kullanici}@{hostname}{tirnak}";
        }

        public static string TunelDurumMetni(string url, string kisaKod, bool denendi) =>
            Gecerli(url) ? url + (string.IsNullOrEmpty(kisaKod) ? "" : " • " + kisaKod) :
            denendi ? "Yerel ağ SSH açık · Tünel açılamadı" : "";

        public const string Surum = "tunel-kod";

        public static LogPaketi Olustur(string bilgisayar, string url, string kimlik,
            AtolyeBilgisi atolye = null, DateTime? bitis = null)
        {
            if (!Gecerli(url)) throw new ArgumentException("Tünel adresi geçersiz.");
            if (string.IsNullOrWhiteSpace(bilgisayar) || string.IsNullOrWhiteSpace(kimlik) ||
                (bilgisayar + kimlik).Any(char.IsControl))
                throw new ArgumentException("Bilgisayar veya hesap adı geçersiz.");
            var sunucu = url.Substring("https://".Length);
            var kullanici = kimlik.Split('\\').Last();
            // baglan.py TUNEL ve KULLANICI satırlarını okur. Kayıtta hedef daima tırnaklıdır.
            var ssh = KomutMetni(sunucu, kullanici, tirnakli: true);
            return new LogPaketi
            {
                bilgisayar = bilgisayar,
                surum = Surum,
                log = $"TUNEL {url}\nSSH {ssh}\nKULLANICI {kimlik}",
                teshis = new LogPaketi.Satir[0],
                numara = atolye?.Numara,
                kimlik = atolye?.Kimlik,
                bitis = bitis == null ? (long?)null :
                    new DateTimeOffset(DateTime.SpecifyKind(bitis.Value, DateTimeKind.Local)).ToUnixTimeSeconds()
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
