using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace DeneyapOnar
{
    public static class DestekPlani
    {
        public const string Anahtar = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIJCxZjNDFnMZwXT8HB+R17YJj6X0Eis3o3vf0/3jeTy/ deneyap-egitmen";
        public const string Yoneticiler = "S-1-5-32-544";
        public const string Sistem = "S-1-5-18";
        public const string BekleyenKurulum = "Windows bekleyen bir OpenSSH kurulumunu tamamlamak için yeniden başlatılmalı.";

        public static bool Bekliyor(string durum, int hizmetKodu) =>
            hizmetKodu == 1072 || string.Equals(durum, "InstallPending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(durum, "UninstallPending", StringComparison.OrdinalIgnoreCase);

        public sealed class DosyaIzni
        {
            // Win32 FILE_WRITE_*, DELETE_CHILD, DELETE, WRITE_DAC, WRITE_OWNER, GENERIC_WRITE/ALL
            public bool Degistirebilir(int maske) => (maske & 0x500D0156) != 0;
            public bool Miras => false;
            public bool Guvenilir(string sahip, IEnumerable<string> yazabilenler) =>
                TamYetkili.Contains(sahip) && yazabilenler.All(s => TamYetkili.Contains(s));
            public string[] TamYetkili => new[] { Yoneticiler, Sistem };
        }
        public static readonly DosyaIzni Acl = new DosyaIzni();
        public static DateTimeOffset Bitis(DateTimeOffset simdi) => simdi.AddHours(2);

        public static bool Yerel(IPAddress ip)
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) return false;
            var b = ip.GetAddressBytes();
            return b[0] > 0 && b[0] < 224 && !(b[0] == 169 && b[1] == 254);
        }

        public static string Ayarla(string metin, string grup = "administrators")
        {
            if (!Regex.IsMatch(grup, @"\A[\p{L}\p{M}\p{N} _-]+\z"))
                throw new InvalidDataException("Yerel yönetici grubu adı geçersiz.");
            string izin = "AllowGroups administrators";
            if (grup != "administrators") izin += " \"" + grup + "\"";
            var satirlar = new List<string> {
                "PasswordAuthentication no", "PubkeyAuthentication yes", "AuthenticationMethods publickey",
                "AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys",
                izin
            };
            foreach (var satir in metin.Replace("\r\n", "\n").Split('\n'))
            {
                var komut = Regex.Split(satir.TrimStart(), @"[\s=]+")[0].ToLowerInvariant();
                switch (komut)
                {
                    case "listenaddress":
                    case "include":
                    case "authorizedkeyscommand":
                    case "trustedusercakeys":
                        throw new InvalidDataException("Özel SSH yapılandırması otomatik değiştirilemiyor: " + komut);
                    case "allowgroups":
                        if (!satir.Equals(izin, StringComparison.Ordinal))
                            throw new InvalidDataException("Özel SSH grup kısıtlaması bulundu.");
                        continue;
                    case "port":
                        if (!Regex.IsMatch(satir, @"^\s*Port\s+22\s*(#.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                            throw new InvalidDataException("SSH portu 22 olmalıdır.");
                        break;
                    case "passwordauthentication":
                    case "pubkeyauthentication":
                    case "authenticationmethods":
                    case "authorizedkeysfile":
                        continue;
                }
                satirlar.Add(satir);
            }
            return string.Join("\r\n", satirlar).TrimEnd() + "\r\n";
        }

        // Windows bileşeni Installed olsa bile hizmet kaydı eksik olabilir.
        internal static bool SshdKur(Func<bool> hizmetVar, Func<string, int> msi)
        {
            if (hizmetVar()) return false;
            int ilk = msi("/i");
            KomutPolitikasi.MsiMesgulKontrol(ilk);
            if (hizmetVar()) return KomutPolitikasi.MsiYenidenBaslat(ilk);
            if (KomutPolitikasi.MsiYenidenBaslat(ilk)) throw new InvalidOperationException(BekleyenKurulum);

            int onar = msi("/fa");
            KomutPolitikasi.MsiMesgulKontrol(onar);
            if (hizmetVar()) return KomutPolitikasi.MsiYenidenBaslat(onar);
            int kaldir = msi("/x");
            KomutPolitikasi.MsiMesgulKontrol(kaldir);
            int son = msi("/i");
            CikisKarari karar;
            try { karar = KomutPolitikasi.Degerlendir(KomutAraci.MsiKur, son); }
            catch (InvalidOperationException hata) when (son != 1618)
            { throw new InvalidOperationException("OpenSSH kurulumu başarısız. Çıkış kodu " + son, hata); }
            bool yenidenBaslat = KomutPolitikasi.MsiYenidenBaslat(onar) ||
                KomutPolitikasi.MsiYenidenBaslat(kaldir) || karar.YenidenBaslat;
            if (hizmetVar()) return yenidenBaslat;
            if (yenidenBaslat) throw new InvalidOperationException(BekleyenKurulum);
            throw new InvalidOperationException("MSI onarımından sonra sshd hizmeti bulunamadı. Bilgisayarı yeniden başlatıp tekrar deneyin.");
        }
    }

    /// <summary>
    /// ProgramData dizin hazırlığının hata politikası. Salt okur ve acil yollar (teşhis, SSH kapatma/durum)
    /// hazırlık başarısız olsa da log dosyası olmadan sürer. Yazan/kuran yollar hiçbir şey yapmaz.
    /// </summary>
    public static class Hazirlik
    {
        public static bool Yazan(Secenekler s) =>
            s.Islem == "--onar" || (s.Islem == "--uzak-destek" && s.Hedef == "ac");

        /// <summary>true: güvenli dizin ve log dizini hazır. false: salt okur yol, log dosyası yok.</summary>
        public static bool Calistir(Action hazirla, bool yazan, Action<string> uyar)
        {
            try
            {
                hazirla();
                return true;
            }
            catch (Exception hata) when (!(hata is OperationCanceledException))
            {
                if (yazan)
                    throw new InvalidOperationException(
                        "Güvenli çalışma dizini hazırlanamadı; işlem yapılmadı. " + hata.Message, hata);
                uyar("Uyarı: Güvenli çalışma dizini hazırlanamadı. Log dosyasına yazılmayacak. " + hata.Message);
                return false;
            }
        }
    }

    public sealed class Secenekler
    {
        public string Islem, Hedef;
        public bool Json, Zorla;
        public static Secenekler Oku(string[] args)
        {
            if (args.Length == 0) return null;
            var s = new Secenekler { Islem = args[0], Hedef = args.ElementAtOrDefault(1) };
            switch (s.Islem)
            {
                case "--teshis":
                    s.Json = s.Hedef == "--json";
                    return args.Length == 1 || (args.Length == 2 && s.Json) ? s : null;
                case "--onar":
                    s.Zorla = args.Length == 3 && args[2] == "--zorla";
                    return (args.Length == 2 || s.Zorla) &&
                        new[] { "arduino-ide", "deneyap:esp32", "arduino:avr", "port", "hepsi", "CP210x", "CH340" }
                        .Contains(s.Hedef) ? s : null;
                case "--bildir":
                    return args.Length == 1 ? s : null;
                case "--uzak-destek":
                    return args.Length == 2 && new[] { "ac", "kapat", "durum" }.Contains(s.Hedef) ? s : null;
                default: return null;
            }
        }

        public static string Kimlik(IKontrol kontrol, string ad) =>
            kontrol is PortKontrol ? "port" : kontrol is IdeKontrol ? "arduino-ide" : ad;

        public bool Onar(Func<List<(string Ad, Sonuc Sonuc, IKontrol Kontrol)>> liste,
            Action<IKontrol> uygula, Func<bool> yenile, Action<string> yaz)
        {
            bool hataVar = false;
            foreach (var satir in liste().ToArray())
            {
                var kontrol = satir.Kontrol;
                if (kontrol == null) continue;
                if (Hedef == "hepsi")
                {
                    var guncel = liste().FirstOrDefault(s => s.Ad == satir.Ad).Sonuc;
                    if (guncel?.Durum != Durum.Hata) continue;
                    if (guncel.KartTakiliDegil)
                    {
                        yaz("Bilgi: Kart takılı değil. Port onarımı atlandı.");
                        continue;
                    }
                }
                else if (Kimlik(kontrol, satir.Ad) != Hedef) continue;
                try { uygula(kontrol); }
                catch (OperationCanceledException) { throw; }
                catch (Exception hata) { hataVar = true; yaz("Hata: " + hata.Message); }
                if (!yenile()) return true;
            }
            return hataVar;
        }

        public static int Cikis(Secenekler s, IEnumerable<Durum> durumlar) =>
            s == null ? 2 : durumlar.Any(d => d != Durum.Tamam) ? 1 : 0;
    }
}
