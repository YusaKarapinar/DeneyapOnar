using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public sealed class BildirimBilgisi
    {
        public string Bilgisayar, Surum, Windows, Log, LogKodu, LogUrl;
        public IList<(string Ad, string Durum, string Mesaj)> Satirlar = new List<(string, string, string)>();
        /// <summary>Gizlenecek hesaplar (ALAN\ad veya ad) ve profil kökleri.</summary>
        public IList<string> Hesaplar = new List<string>(), Yollar = new List<string>();
    }

    /// <summary>Token kullanmadan doldurulmuş GitHub issue linki üretir.</summary>
    public static class SorunBildirimi
    {
        public const string Adres = "https://github.com/YusaKarapinar/KartOnar/issues/new";
        /// <summary>"Linki kopyala" ile verilen tam link.</summary>
        public const int UrlSiniri = 7000;
        /// <summary>ShellExecute URL yolu ~2048 karakterde kırılabilir; tarayıcıya verilen link.</summary>
        public const int TarayiciSiniri = 2000;
        public const int QrSurumu = 30;
        public const string GizliAd = "<kullanici>";
        private const int MesajSiniri = 300, LogSatirSiniri = 400, BaslikSiniri = 120;

        /// <summary>QR koda sığan en uzun link (bayt kipi, L düzeyi).</summary>
        public static int QrSiniri => QrKod.Kapasite(QrSurumu, QrEcc.L);

        private static readonly Regex KullaniciYolu = new Regex(
            @"(?<kok>\b[A-Za-z]:[\\/]+(?:Users|Kullanıcılar|Documents and Settings)[\\/]+)(?<ad>[^\\/\r\n|•""'<>:*?]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex KullaniciEtiketi = new Regex(
            @"(?<on>(?:kullanıcı|kullanici|user(?:name)?)\s*(?:adı)?\s*[:=]\s*)(?<ad>[^\s|•,;]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex GizliKod = new Regex(
            "(?:" + Regex.Escape(GunlukSatiri.LogGonderildi("")) + "|" + Regex.Escape(GunlukSatiri.DestekKodu("")) + @")\S+");
        private static readonly Regex TunelAdresi = new Regex(
            @"(?<![a-z0-9-])(?:https?://)?" + Tunel.Alan, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string OncekiLogYolu(IEnumerable<string> yollar, string haric) =>
            yollar.Where(y => !string.Equals(y, haric, StringComparison.OrdinalIgnoreCase) && Oturum.OturumLogu(Path.GetFileName(y)))
                .OrderByDescending(y => Path.GetFileName(y), StringComparer.Ordinal).FirstOrDefault();

        internal static string LogSonu(Stream akim)
        {
            const int sinir = 64 * 1024;
            bool kirpildi = akim.Length > sinir;
            if (kirpildi) akim.Seek(-sinir, SeekOrigin.End);
            using (var okuyucu = new StreamReader(akim, Encoding.UTF8, true, 1024, leaveOpen: true))
            {
                if (kirpildi) okuyucu.ReadLine();
                return okuyucu.ReadToEnd();
            }
        }

        public static string Gizle(string metin, IEnumerable<string> hesaplar, IEnumerable<string> yollar)
        {
            if (string.IsNullOrEmpty(metin)) return metin ?? "";
            metin = GizliKod.Replace(metin, "<kod>");
            metin = TunelAdresi.Replace(metin, "<tünel>");
            var adlar = (hesaplar ?? Enumerable.Empty<string>()).Where(h => !string.IsNullOrWhiteSpace(h)).ToArray();
            // Önce ALAN\ad biçiminin tamamı; PC adı bu biçim dışında görünür kalır.
            foreach (var hesap in adlar.Where(h => h.Contains('\\')).OrderByDescending(h => h.Length))
                metin = Regex.Replace(metin, Regex.Escape(hesap), GizliAd, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var bilinen = adlar.Select(h => h.Substring(h.LastIndexOf('\\') + 1))
                .Concat((yollar ?? Enumerable.Empty<string>()).Where(y => !string.IsNullOrWhiteSpace(y))
                    .Select(y => y.Trim().TrimEnd('\\', '/')).Select(y => y.Substring(Math.Max(y.LastIndexOf('\\'), y.LastIndexOf('/')) + 1)))
                .Where(a => a.Length >= 2).OrderByDescending(a => a.Length).ToArray();
            metin = KullaniciYolu.Replace(metin, m =>
            {
                var ad = m.Groups["ad"].Value;
                // Bilinen ad baştaysa yalnız o gizlenir. Bilinmeyen boşluklu adın nerede bittiği
                // anlaşılamaz; ayraca veya satır sonuna kadar fazla gizlenir (sızıntı yerine kayıp).
                var eslesen = bilinen.FirstOrDefault(a => ad.StartsWith(a, StringComparison.OrdinalIgnoreCase) &&
                    (ad.Length == a.Length || !char.IsLetterOrDigit(ad[a.Length])));
                var kalan = eslesen != null ? ad.Substring(eslesen.Length) : ad.Substring(ad.TrimEnd().Length);
                return m.Groups["kok"].Value + GizliAd + kalan;
            });
            foreach (var yol in (yollar ?? Enumerable.Empty<string>()).Where(y => !string.IsNullOrWhiteSpace(y) && y.Trim().Length >= 4)
                .Select(y => y.Trim().TrimEnd('\\', '/')).OrderByDescending(y => y.Length))
            {
                var desen = Regex.Escape(yol).Replace(@"\\", @"[\\/]+");
                metin = Regex.Replace(metin, desen, "<profil>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            // Çıplak ad yalnız yol ayracından sonra gizlenir; "deneyap:esp32" gibi metinler korunur.
            foreach (var ad in adlar.Select(h => h.Substring(h.LastIndexOf('\\') + 1)).Where(a => a.Length >= 2)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(a => a.Length))
                metin = Regex.Replace(metin, @"(?<=[\\/])" + Regex.Escape(ad) + @"(?=$|[\\/\s|•:;,.'""()\[\]])",
                    GizliAd, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);
            return KullaniciEtiketi.Replace(metin, m => m.Groups["on"].Value + GizliAd);
        }

        /// <summary>RFC 3986 yüzde kodlaması; UTF-8 baytları üzerinden çalışır.</summary>
        public static string Kodla(string metin)
        {
            var sb = new StringBuilder(metin.Length * 3);
            foreach (var b in Encoding.UTF8.GetBytes(metin))
            {
                if (b >= 'A' && b <= 'Z' || b >= 'a' && b <= 'z' || b >= '0' && b <= '9' ||
                    b == '-' || b == '.' || b == '_' || b == '~')
                    sb.Append((char)b);
                else sb.Append('%').Append("0123456789ABCDEF"[b >> 4]).Append("0123456789ABCDEF"[b & 15]);
            }
            return sb.ToString();
        }

        private static int Uzunluk(string metin) => Kodla(metin).Length;

        private static string Kisalt(string metin, int sinir)
        {
            if (metin.Length <= sinir) return metin;
            // Vekil çiftin ortasında kesilmez.
            if (sinir > 0 && char.IsHighSurrogate(metin[sinir - 1])) sinir--;
            return metin.Substring(0, sinir) + "…";
        }

        private static string Duz(string metin) => (metin ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

        public static string Baslik(BildirimBilgisi b)
        {
            var hatali = b.Satirlar.Where(s => s.Durum != Durum.Tamam.ToString()).Select(s => s.Ad).ToArray();
            var baslik = "Sorun: " + b.Bilgisayar + (hatali.Length == 0 ? "" : " • " + string.Join(", ", hatali));
            return Kisalt(Gizle(baslik.Replace('\n', ' '), b.Hesaplar, b.Yollar), BaslikSiniri);
        }

        /// <summary>Kodlanmış toplam uzunluğu en çok <paramref name="sinir"/> olan link.</summary>
        public static string Url(BildirimBilgisi b, int sinir = UrlSiniri)
        {
            string Gizli(string s) => Gizle(Duz(s), b.Hesaplar, b.Yollar);
            // Metin satır içi koda alınır; "<kullanici>" GitHub'da HTML etiketi sayılıp gizlenmez.
            string Kod(string s) => "`" + s.Replace('`', '\'') + "`";
            var on = Adres + "?title=" + Kodla(Baslik(b)) + "&body=";
            int butce = sinir - on.Length;

            var govde = new StringBuilder();
            if (b.LogKodu != null) govde.Append("Log: ").Append(b.LogKodu).Append(" ").AppendLine(b.LogUrl);
            govde.Append("**Bilgisayar:** ").Append(Kod(Gizli(b.Bilgisayar))).Append('\n')
                .Append("**KartOnar:** ").Append(Kod(Gizli(b.Surum))).Append('\n')
                .Append("**Windows:** ").Append(Kod(Gizli(b.Windows))).Append("\n\n### Teşhis\n");
            var ust = govde.ToString();
            if (Uzunluk(ust) > butce) throw new ArgumentException("URL sınırı başlık bilgisine yetmiyor.");
            butce -= Uzunluk(ust);

            // Teşhis satırları baştan eklenir; sığmayanlar sayıyla belirtilir.
            var teshis = b.Satirlar.Select(s => "- **" + Gizli(s.Ad).Replace("*", "") + "** • " + Gizli(s.Durum) + " • " +
                Kod(Kisalt(Gizli(s.Mesaj).Replace('\n', ' '), MesajSiniri)) + "\n").ToList();
            const string logBasi = "\n### Log\n";
            int notPayi = Uzunluk("_Teşhis kırpıldı: 99999 satır sığmadı._\n");
            int eklenen = 0;
            var teshisMetni = new StringBuilder();
            foreach (var satir in teshis)
            {
                int kalan = teshis.Count - eklenen - 1;
                if (Uzunluk(satir) + (kalan > 0 ? notPayi : 0) > butce - Uzunluk(logBasi)) break;
                teshisMetni.Append(satir);
                butce -= Uzunluk(satir);
                eklenen++;
            }
            if (eklenen < teshis.Count)
            {
                var not = "_Teşhis kırpıldı: " + (teshis.Count - eklenen) + " satır sığmadı._\n";
                teshisMetni.Append(not);
                butce -= Uzunluk(not);
            }
            if (teshis.Count == 0) { teshisMetni.Append("_Teşhis yok._\n"); butce -= Uzunluk("_Teşhis yok._\n"); }

            // Log sondan eklenir; eski satırlar atılır.
            var log = Gizli(b.Log).TrimEnd('\n').Split('\n').Where(s => s.Trim().Length > 0)
                .Select(s => Kisalt(s.Replace("```", "'''"), LogSatirSiniri)).ToArray();
            var son = new List<string>();
            string Kirpma(int alinan) => "_Log kırpıldı: son " + alinan + " / " + log.Length + " satır._\n";
            const string ac = "```\n", kapa = "```\n";
            int sabit = Uzunluk(logBasi) + Uzunluk(ac) + Uzunluk(kapa) + Uzunluk(Kirpma(log.Length));
            int logButce = butce - sabit;
            for (int i = log.Length - 1; i >= 0 && logButce >= 0; i--)
            {
                int u = Uzunluk(log[i] + "\n");
                if (u > logButce) break;
                son.Insert(0, log[i]);
                logButce -= u;
            }
            var sonuc = new StringBuilder(ust).Append(teshisMetni);
            if (butce >= sabit)
            {
                sonuc.Append(logBasi);
                if (son.Count < log.Length) sonuc.Append(Kirpma(son.Count));
                if (son.Count > 0) sonuc.Append(ac).Append(string.Join("\n", son)).Append('\n').Append(kapa);
                else if (log.Length == 0) sonuc.Append("_Log yok._\n");
            }
            var url = on + Kodla(sonuc.ToString());
            if (url.Length > sinir) throw new InvalidOperationException("URL sınırı aşıldı: " + url.Length);
            return url;
        }
    }
}
