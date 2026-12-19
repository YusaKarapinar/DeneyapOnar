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
}
