using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public enum KomutAraci
    {
        Varsayilan,
        MsiKur,
        MsiKaldir,
        Nsis,
        ArduinoCli,
        Expand,
        Pnputil,
        PowerShell,
        Netsh,
        Takeown
    }

    public sealed class KomutIstegi
    {
        public KomutAraci Arac { get; }
        public string Exe { get; }
        public string Arguman { get; }
        public string Ad { get; set; }
        public string LogMetni { get; set; }
        public Action<TimeSpan> KalpAtisi { get; set; }
        public bool KullaniciOturumu { get; set; }
        public TimeSpan SureSiniri { get; set; } = TimeSpan.FromMinutes(30);
        public bool CiktiyiLogla { get; set; } = true;

        public KomutIstegi(KomutAraci arac, string exe, string arguman)
        {
            Arac = arac;
            Exe = exe ?? throw new ArgumentNullException(nameof(exe));
            Arguman = arguman ?? "";
        }
    }

    public readonly struct KomutSonucu
    {
        public int Kod { get; }
        public string Cikti { get; }
        public string Hata { get; }
        public bool YenidenBaslat { get; }

        public KomutSonucu(int kod, string cikti, string hata, bool yenidenBaslat = false)
        {
            Kod = kod;
            Cikti = cikti ?? "";
            Hata = hata ?? "";
            YenidenBaslat = yenidenBaslat;
        }
    }

    public readonly struct CikisKarari
    {
        public bool YenidenBaslat { get; }
        public string Bilgi { get; }

        public CikisKarari(bool yenidenBaslat, string bilgi = null)
        {
            YenidenBaslat = yenidenBaslat;
            Bilgi = bilgi;
        }
    }

    public interface IKomut
    {
        /// <summary>Çıkış kodunu yorumlamadan ham sonuç döndürür.</summary>
        KomutSonucu HamCalistir(KomutIstegi istek);

        /// <summary>HamCalistir + KomutPolitikasi.Uygula; bilgi varsa loglar, hata varsa fırlatır.</summary>
        KomutSonucu Calistir(KomutIstegi istek);
    }

    public static class KomutPolitikasi
    {
        public const string MsiMesgul =
            "Windows başka bir kurulum yapıyor; bilgisayarı yeniden başlatıp tekrar deneyin";

        public static bool OemKodlama(KomutAraci arac) =>
            arac == KomutAraci.Expand || arac == KomutAraci.Pnputil ||
            arac == KomutAraci.Netsh || arac == KomutAraci.Takeown;

        public static bool Utf8Kodlama(KomutAraci arac) =>
            arac == KomutAraci.PowerShell || arac == KomutAraci.Varsayilan;

        public static string AracAdi(KomutAraci arac)
        {
            switch (arac)
            {
                case KomutAraci.MsiKur:
                case KomutAraci.MsiKaldir: return "msiexec";
                case KomutAraci.Nsis: return "NSIS";
                case KomutAraci.ArduinoCli: return "arduino-cli";
                case KomutAraci.Expand: return "expand";
                case KomutAraci.Pnputil: return "pnputil";
                case KomutAraci.PowerShell: return "powershell";
                case KomutAraci.Netsh: return "netsh";
                case KomutAraci.Takeown: return "takeown";
                default: return "komut";
            }
        }

        public static string GorunenAd(KomutIstegi istek) =>
            !string.IsNullOrEmpty(istek.Ad) ? istek.Ad
            : istek.CiktiyiLogla ? AracAdi(istek.Arac) : DosyaAdi(istek.Exe);

        private static string DosyaAdi(string yol) =>
            yol.Substring(Math.Max(yol.LastIndexOf('/'), yol.LastIndexOf('\\')) + 1);

        public static string SureMetni(TimeSpan sure) =>
            sure.TotalMinutes >= 1 && sure.Seconds == 0
                ? (int)sure.TotalMinutes + " dakika"
                : Math.Max(1, (int)Math.Ceiling(sure.TotalSeconds)) + " saniye";

        public static string BaslangicLogu(KomutIstegi istek) =>
            istek.LogMetni ?? (istek.Exe + " " + istek.Arguman).TrimEnd();

        public static string BitisLogu(KomutIstegi istek, int? kod, long ms)
        {
            var ad = GorunenAd(istek);
            var ayirici = istek.CiktiyiLogla ? " " : " • ";
            return ad + ayirici + "çıkış " + (kod?.ToString() ?? "alınamadı") + " • " + ms + " ms";
        }

        public static string ZamanAsimiMesaji(KomutIstegi istek) =>
            GorunenAd(istek) + " " + SureMetni(istek.SureSiniri) + " içinde tamamlanmadı.";

        public static bool MsiYenidenBaslat(int kod) => kod == 3010 || kod == 1641;

        /// <summary>Yalnız 1618 (başka MSI kilidi) durumunda durdurur; SshdKur ara adımları için.</summary>
        public static void MsiMesgulKontrol(int kod)
        {
            if (kod == 1618) throw new InvalidOperationException(MsiMesgul);
        }

        public static CikisKarari Degerlendir(KomutAraci arac, int kod, string hata = null)
        {
            if (kod == 0) return new CikisKarari(false);
            switch (arac)
            {
                case KomutAraci.MsiKur:
                    MsiMesgulKontrol(kod);
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true);
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.MsiKaldir:
                    MsiMesgulKontrol(kod);
                    if (kod == 1605) return new CikisKarari(false, "MSI zaten kaldırılmış.");
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true);
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.Nsis:
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true);
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.Pnputil:
                    if (kod == 259)
                        return new CikisKarari(false,
                            "Bilgi: Sürücü depoya eklendi. Takılı uygun aygıt yok veya daha yeni sürücü kurulu (pnputil 259).");
                    if (kod == 3010)
                        return new CikisKarari(true, "Sürücü kuruldu. Yeniden başlatma gerekli (pnputil 3010).");
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.PowerShell:
                    if (kod == 1072) throw new InvalidOperationException(UzakDestek.BekleyenKurulum);
                    throw KisaHataOlustur(kod, hata);
                case KomutAraci.Varsayilan:
                case KomutAraci.Takeown:
                case KomutAraci.Netsh:
                    throw KisaHataOlustur(kod, hata);
                default:
                    throw HataOlustur(arac, kod, hata);
            }
        }

        /// <summary>Ham komut sonucuna çıkış politikasını uygular; CiktiyiLogla=true iken stderr iletiye eklenmez.</summary>
        public static KomutSonucu Uygula(KomutIstegi istek, KomutSonucu ham, Action<string> log)
        {
            var karar = Degerlendir(istek.Arac, ham.Kod, istek.CiktiyiLogla ? null : ham.Hata);
            if (karar.Bilgi != null) log?.Invoke(karar.Bilgi);
            return new KomutSonucu(ham.Kod, ham.Cikti, ham.Hata, karar.YenidenBaslat);
        }

        internal static KomutIstegi SahiplenmeIstegi(Func<string, string> sistemAraci, string yol, TimeSpan sure)
        {
            // /R yok: özyineleme bağlantıları izleyip dizin dışındaki dosyaların sahipliğini alabilir.
            var arg = "/A /F \"" + yol + "\"";
            return new KomutIstegi(KomutAraci.Takeown, sistemAraci("takeown.exe"), arg)
            {
                LogMetni = "takeown " + arg,
                SureSiniri = sure,
                CiktiyiLogla = false
            };
        }

        /// <summary>KorumaliDizin sahiplik devri: 60 sn, yalnız hatada stderr loglanır, tüm arızalar UnauthorizedAccessException olur.</summary>
        public static void Sahiplen(IKomut komut, Func<string, string> sistemAraci, string yol, Action<string> log)
        {
            try
            {
                var sonuc = komut.HamCalistir(SahiplenmeIstegi(sistemAraci, yol, TimeSpan.FromSeconds(60)));
                if (sonuc.Kod != 0)
                {
                    if (!string.IsNullOrWhiteSpace(sonuc.Hata)) log?.Invoke(sonuc.Hata.Trim());
                    throw new UnauthorizedAccessException("Dizin sahipliği alınamadı: " + yol);
                }
            }
            catch (Exception hata) when (hata is TimeoutException || hata is FileNotFoundException)
            {
                throw new UnauthorizedAccessException("Dizin sahipliği alınamadı: " + yol, hata);
            }
        }

        /// <summary>PowerShell'in CLIXML stderr çıktısından hata metnini ayıklar. Diğer metni olduğu gibi döndürür.</summary>
        internal static string PowerShellHatasi(string hata)
        {
            if (hata == null || !hata.TrimStart().StartsWith("#< CLIXML", StringComparison.Ordinal)) return hata;
            var metin = string.Concat(Regex.Matches(hata, "<S S=\"Error\">([^<]*)</S>").Cast<Match>().Select(m => m.Groups[1].Value));
            metin = WebUtility.HtmlDecode(metin.Replace("_x000D_", "").Replace("_x000A_", "\n"));
            var satirlar = metin.Split('\n').Where(s => s.Trim().Length > 0 && !s.TrimStart().StartsWith("+", StringComparison.Ordinal)).ToArray();
            return satirlar.Length == 0 ? hata : string.Join(Environment.NewLine, satirlar);
        }

        private static InvalidOperationException KisaHataOlustur(int kod, string hata)
        {
            hata = PowerShellHatasi(hata);
            var detay = string.IsNullOrWhiteSpace(hata) ? "" : " • " + hata.Trim();
            return new InvalidOperationException("Çıkış " + kod + detay);
        }

        private static InvalidOperationException HataOlustur(KomutAraci arac, int kod, string hata)
        {
            var detay = string.IsNullOrWhiteSpace(hata) ? "" : " • " + hata.Trim();
            return new InvalidOperationException(AracAdi(arac) + " başarısız. Çıkış kodu " + kod + detay);
        }
    }
}
