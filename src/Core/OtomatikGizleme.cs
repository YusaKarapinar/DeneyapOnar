using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace KartOnar
{
    /// <summary>Otomatik gönderilen günlükten çıkarılacak Windows adları.</summary>
    internal sealed class GizlenecekAdlar
    {
        public readonly HashSet<string> Bilgisayarlar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>ALAN\ad veya ad.</summary>
        public readonly HashSet<string> Hesaplar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Profiller = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Otomatik gönderim onay penceresi göstermez. Bu nedenle GitHub bildiriminden daha çok şey gizler:
    /// adlar yol dışında da aranır; Windows bilgisayar adı, Wi-Fi adı, yerel IP, e-posta ve SID de çıkarılır.
    /// </summary>
    internal static class OtomatikGizleme
    {
        private const string GizliPc = "<bilgisayar>";
        private const RegexOptions Secenek = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // Bu sözcükler ürün ve paket adlarında geçer. Yalın hâlleri gizlenirse "<kullanici>:esp32" hesabın adını açığa çıkarır.
        private static readonly HashSet<string> UrunSozcukleri = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "deneyap", "arduino", "kartonar", "windows", "esp32", "kullanici", "bilgisayar", "profil" };

        private static readonly Regex HedefSatiri = new Regex(
            @"Hedef kullanıcı: (?<hesap>[^\r\n]*?) \| Profil: (?<profil>[^\r\n]*)", RegexOptions.CultureInvariant);
        private static readonly Regex BaslikSatiri = new Regex(
            @"^(?:\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d )?(?<pc>\S+) KartOnar \d", RegexOptions.CultureInvariant | RegexOptions.Multiline);
        private static readonly Regex KullaniciDizini = new Regex(
            @"(?<=[\\/](?:Users|Kullanıcılar|Documents and Settings)[\\/]+)[^\\/\r\n|•""'<>:*?]+", Secenek);
        private static readonly Regex Wifi = new Regex(@"(?<=Wi-Fi )[^\r\n]+", RegexOptions.CultureInvariant);
        private static readonly Regex Eposta = new Regex(@"[\p{L}\p{Nd}._%+-]+@[\p{L}\p{Nd}-]+(?:\.[\p{L}\p{Nd}-]+)+", RegexOptions.CultureInvariant);
        private static readonly Regex Sid = new Regex(@"S-1-5-21(?:-\d+)+|S-1-12-1(?:-\d+)+", Secenek);
        private static readonly Regex YerelIp = new Regex(
            @"(?<![\d.])(?:10|192\.168|172\.(?:1[6-9]|2\d|3[01])|169\.254)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){2,3}(?![\d.]*\d)",
            RegexOptions.CultureInvariant);

        public static string Gizle(string metin, GizlenecekAdlar bilinen)
        {
            if (string.IsNullOrEmpty(metin)) return "";
            var pcler = new HashSet<string>(bilinen.Bilgisayarlar, StringComparer.OrdinalIgnoreCase);
            var hesaplar = new HashSet<string>(bilinen.Hesaplar, StringComparer.OrdinalIgnoreCase);
            var profiller = new HashSet<string>(bilinen.Profiller, StringComparer.OrdinalIgnoreCase);
            // Bekleyen günlük başka bir hesapla veya eski bilgisayar adıyla yazılmış olabilir.
            foreach (Match m in HedefSatiri.Matches(metin))
            {
                hesaplar.Add(m.Groups["hesap"].Value);
                profiller.Add(m.Groups["profil"].Value);
            }
            foreach (Match m in BaslikSatiri.Matches(metin)) pcler.Add(m.Groups["pc"].Value);
            hesaplar.RemoveWhere(string.IsNullOrWhiteSpace);
            profiller.RemoveWhere(string.IsNullOrWhiteSpace);
            foreach (var h in hesaplar.Where(h => h.IndexOf('\\') > 0)) pcler.Add(h.Substring(0, h.IndexOf('\\')));
            pcler.RemoveWhere(p => string.IsNullOrWhiteSpace(p) || p.Length < 2);

            metin = HedefSatiri.Replace(metin, "Hedef kullanıcı: " + SorunBildirimi.GizliAd + " | Profil: <profil>");
            foreach (var hesap in Uzundan(hesaplar.Where(h => h.IndexOf('\\') >= 0)))
                metin = Degistir(metin, Regex.Escape(hesap) + @"(?![\p{L}\p{Nd}])", SorunBildirimi.GizliAd);
            foreach (var pc in Uzundan(pcler.Where(p => !UrunSozcukleri.Contains(p))))
                metin = Degistir(metin, Yalin(pc) + @"[\\/]+[^\\/\s|•""'<>:;,]+", GizliPc + "\\" + SorunBildirimi.GizliAd);

            var adlar = hesaplar.Select(SonParca).Concat(profiller.Select(SonParca))
                .Where(a => a.Length >= 2 && !UrunSozcukleri.Contains(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            metin = SorunBildirimi.Gizle(metin, adlar, profiller);
            metin = KullaniciDizini.Replace(metin, SorunBildirimi.GizliAd);
            metin = Eposta.Replace(metin, "<e-posta>");
            metin = Sid.Replace(metin, "<sid>");
            metin = Wifi.Replace(metin, "<ağ>");
            metin = YerelIp.Replace(metin, "<yerel ip>");
            // Bilgisayar adı çoğu zaman hesap adını içerir (ALI-PC); önce o çıkarılır.
            foreach (var pc in Uzundan(pcler.Where(p => !UrunSozcukleri.Contains(p)))) metin = Degistir(metin, Yalin(pc), GizliPc);
            foreach (var ad in Uzundan(adlar)) metin = Degistir(metin, Yalin(ad), SorunBildirimi.GizliAd);
            return metin;
        }

        private static IEnumerable<string> Uzundan(IEnumerable<string> adlar) => adlar.OrderByDescending(a => a.Length).ToArray();
        private static string SonParca(string yol)
        {
            yol = yol.Trim().TrimEnd('\\', '/');
            return yol.Substring(Math.Max(yol.LastIndexOf('\\'), yol.LastIndexOf('/')) + 1);
        }

        private static string Yalin(string ad) => @"(?<![\p{L}\p{Nd}])" + Regex.Escape(ad) + @"(?![\p{L}\p{Nd}])";
        private static string Degistir(string metin, string desen, string yeni) => Regex.Replace(metin, desen, yeni, Secenek);
    }
}
