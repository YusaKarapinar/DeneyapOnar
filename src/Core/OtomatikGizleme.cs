using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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
    /// adlar yol dışında da aranır; Windows bilgisayar adı, Wi-Fi adı, IP adresi, kurum adı, e-posta ve SID de çıkarılır.
    /// </summary>
    internal static class OtomatikGizleme
    {
        private const string GizliPc = "<bilgisayar>";
        private const RegexOptions Secenek = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // Bu sözcükler ürün ve paket adlarında geçer. Yalın hâlleri gizlenirse "<kullanici>:esp32" hesabın adını açığa çıkarır.
        private static readonly HashSet<string> UrunSozcukleri = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "deneyap", "arduino", "kartonar", "windows", "esp32", "kullanici", "bilgisayar", "profil" };

        private static readonly Regex HedefSatiri = new Regex(
            Regex.Escape(GunlukSatiri.HedefBasi) + @"(?<hesap>[^\r\n]*?)" + Regex.Escape(GunlukSatiri.ProfilIci) + @"(?<profil>[^\r\n]*)",
            RegexOptions.CultureInvariant);
        private static readonly Regex BaslikSatiri = new Regex(
            "^(?:" + GunlukKaydi.ZamanDeseni + @" )?(?<pc>\S+)" + Regex.Escape(GunlukSatiri.UygulamaIci) + @"\d",
            RegexOptions.CultureInvariant | RegexOptions.Multiline);
        private static readonly Regex KullaniciDizini = new Regex(
            @"(?<=[\\/](?:Users|Kullan[iıİ]c[iıİ]lar|Documents and Settings)[\\/]+)[^\\/\r\n|•""'<>:*?]+", Secenek);
        private static readonly Regex Wifi = new Regex(@"(?<=Wi-Fi )[^\r\n]+", RegexOptions.CultureInvariant);
        private static readonly Regex Eposta = new Regex(@"[\p{L}\p{Nd}._%+-]+@[\p{L}\p{Nd}-]+(?:\.[\p{L}\p{Nd}-]+)+", RegexOptions.CultureInvariant);
        private static readonly Regex Sid = new Regex(@"S-1-5-21(?:-\d+)+|S-1-12-1(?:-\d+)+", Secenek);
        private static readonly Regex Kurum = new Regex(@"(?<=OneDrive - )[^\\/\r\n|•""'<>:*?]+", Secenek);
        // Dört parçalı sürücü sürümü IP ile aynı biçimdedir; yalnız sürüm olduğu bilinen yerde korunur.
        private static readonly Regex GenelIp = new Regex(
            @"(?<!(?:Kurulu: |Hedef: |sürücüsü |sürümü:? |version:? |\d\d[./]\d\d[./]\d{4} +|[\d.]))(?!127\.)(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?!\.?\d)",
            Secenek);
        // "]::Add" PowerShell çağrısıdır. Adayın gerçekten IPv6 olduğunu ayrıştırıcı belirler; saat ve MAC elenir.
        private static readonly Regex Ipv6Adayi = new Regex(
            @"(?<![\p{L}\p{Nd}:.\]])(?=[0-9a-f:]*[0-9a-f])[0-9a-f]{0,4}(?::[0-9a-f]{0,4}){2,7}(?:(?:\.\d{1,3}){3})?(?:%[\p{L}\p{Nd}]+)?(?![\p{L}\p{Nd}:])", Secenek);
        private static readonly Regex YerelIp = new Regex(
            @"(?<![\d.])(?:10|192\.168|172\.(?:1[6-9]|2\d|3[01])|169\.254)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){2,3}(?![\d.]*\d)",
            RegexOptions.CultureInvariant);

        /// <summary>Günlük başlığındaki adları ekler.</summary>
        public static void Ogren(string metin, GizlenecekAdlar adlar) =>
            Topla(metin ?? "", adlar.Bilgisayarlar, adlar.Hesaplar, adlar.Profiller);

        private static void Topla(string metin, HashSet<string> pcler, HashSet<string> hesaplar, HashSet<string> profiller)
        {
            foreach (Match m in HedefSatiri.Matches(metin))
            {
                hesaplar.Add(m.Groups["hesap"].Value);
                profiller.Add(m.Groups["profil"].Value);
            }
            foreach (Match m in BaslikSatiri.Matches(metin)) pcler.Add(m.Groups["pc"].Value);
        }

        public static string Gizle(string metin, GizlenecekAdlar bilinen)
        {
            if (string.IsNullOrEmpty(metin)) return "";
            var pcler = new HashSet<string>(bilinen.Bilgisayarlar, StringComparer.OrdinalIgnoreCase);
            var hesaplar = new HashSet<string>(bilinen.Hesaplar, StringComparer.OrdinalIgnoreCase);
            var profiller = new HashSet<string>(bilinen.Profiller, StringComparer.OrdinalIgnoreCase);
            // Bekleyen günlük başka bir hesapla veya eski bilgisayar adıyla yazılmış olabilir.
            Topla(metin, pcler, hesaplar, profiller);
            hesaplar.RemoveWhere(string.IsNullOrWhiteSpace);
            profiller.RemoveWhere(string.IsNullOrWhiteSpace);
            foreach (var h in hesaplar.Where(h => h.IndexOf('\\') > 0)) pcler.Add(h.Substring(0, h.IndexOf('\\')));
            pcler.RemoveWhere(p => string.IsNullOrWhiteSpace(p) || p.Length < 2);

            metin = HedefSatiri.Replace(metin, GunlukSatiri.HedefKullanici(SorunBildirimi.GizliAd, "<profil>"));
            // Bilgisayar adı aşağıda sonraki parçayla birlikte silinir; \\PC\Users\ad yolunda önce ad çıkarılır.
            metin = KullaniciDizini.Replace(metin, SorunBildirimi.GizliAd);
            metin = Kurum.Replace(metin, "<kurum>");
            foreach (var hesap in Uzundan(hesaplar.Where(h => h.IndexOf('\\') >= 0)))
                metin = Degistir(metin, Harfler(hesap) + @"(?![\p{L}\p{Nd}])", SorunBildirimi.GizliAd);
            foreach (var pc in Uzundan(pcler.Where(p => !UrunSozcukleri.Contains(p))))
                metin = Degistir(metin, Yalin(pc) + @"[\\/]+[^\\/\s|•""'<>:;,]+", GizliPc + "\\" + SorunBildirimi.GizliAd);

            var adlar = hesaplar.Select(SonParca).Concat(profiller.Select(SonParca))
                .Where(a => a.Length >= 2 && !UrunSozcukleri.Contains(a)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            metin = SorunBildirimi.Gizle(metin, adlar, profiller);
            metin = Eposta.Replace(metin, "<e-posta>");
            metin = Sid.Replace(metin, "<sid>");
            metin = Wifi.Replace(metin, "<ağ>");
            metin = Ipv6Adayi.Replace(metin, m => IPAddress.TryParse(m.Value, out _) ? "<ip>" : m.Value);
            metin = YerelIp.Replace(metin, "<ip>");
            metin = GenelIp.Replace(metin, "<ip>");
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

        private static string Yalin(string ad) => @"(?<![\p{L}\p{Nd}])" + Harfler(ad) + @"(?![\p{L}\p{Nd}])";
        // Türkçe büyütme i→İ, ı→I yapar; kültürden bağımsız karşılaştırma bunları eşlemez.
        private static string Harfler(string ad) => Regex.Replace(Regex.Escape(ad), "[iıİI]", "[iıİI]");
        private static string Degistir(string metin, string desen, string yeni) => Regex.Replace(metin, desen, yeni, Secenek);
    }
}
