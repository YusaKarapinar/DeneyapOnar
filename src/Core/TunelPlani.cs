using System;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public static class TunelPlani
    {
        private const string Alan = @"(?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com";

        public static string TunelUrlAyristir(string logMetni)
        {
            var adres = Regex.Match(logMetni ?? "", @"(?<!\S)https://" + Alan + @"(?!\S)");
            return adres.Success ? adres.Value : null;
        }

        public static bool Gecerli(string adres) =>
            Regex.IsMatch(adres ?? "", @"\Ahttps://" + Alan + @"\z");

        public static string SshKomutu(string hostname, string kullanici)
        {
            if (!Gecerli("https://" + hostname) || !Regex.IsMatch(kullanici ?? "", @"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z"))
                throw new ArgumentException("Tünel adresi veya kullanıcı adı geçersiz.");
            return $"ssh -o ProxyCommand=\"cloudflared access ssh --hostname {hostname}\" {kullanici}@{hostname}";
        }

        public static string TunelDurumMetni(string url, string kisaKod, bool denendi) =>
            Gecerli(url) ? url + (string.IsNullOrEmpty(kisaKod) ? "" : " • " + kisaKod) :
            denendi ? "Yerel ağ SSH açık · Tünel açılamadı" : "";
    }
}
