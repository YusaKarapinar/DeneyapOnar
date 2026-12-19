using System;

namespace DeneyapOnar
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
        public string LogMetni { get; set; }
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

        /// <summary>HamCalistir + KomutPolitikasi.Degerlendir; bilgi varsa loglar, hata varsa fırlatır.</summary>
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
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true, "Windows yeniden başlatılmalı.");
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.MsiKaldir:
                    MsiMesgulKontrol(kod);
                    if (kod == 1605) return new CikisKarari(false, "MSI zaten kaldırılmış.");
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true, "Windows yeniden başlatılmalı.");
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.Nsis:
                    if (MsiYenidenBaslat(kod)) return new CikisKarari(true, "Windows yeniden başlatılmalı.");
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.Pnputil:
                    if (kod == 259)
                        return new CikisKarari(false,
                            "Bilgi: Sürücü depoya eklendi. Takılı uygun aygıt yok veya daha yeni sürücü kurulu (pnputil 259).");
                    if (kod == 3010)
                        return new CikisKarari(true, "Sürücü kuruldu. Yeniden başlatma gerekli (pnputil 3010).");
                    throw HataOlustur(arac, kod, hata);
                case KomutAraci.PowerShell:
                    if (kod == 1072) throw new InvalidOperationException(DestekPlani.BekleyenKurulum);
                    throw HataOlustur(arac, kod, hata);
                default:
                    throw HataOlustur(arac, kod, hata);
            }
        }

        private static InvalidOperationException HataOlustur(KomutAraci arac, int kod, string hata)
        {
            var detay = string.IsNullOrWhiteSpace(hata) ? "" : " • " + hata.Trim();
            return new InvalidOperationException(AracAdi(arac) + " başarısız. Çıkış kodu " + kod + detay);
        }
    }
}
