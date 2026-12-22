using System;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace KartOnar
{
    internal sealed partial class WindowsOturumOrtami
    {
        internal static OtomatikGonderim OtomatikGonderimOlustur(string surum)
        {
            var logUrl = Manifest.Oku().logUrl;
            return new OtomatikGonderim(KorumaliDizin.Kok, surum, logUrl, () => new HttpLogAktarici(logUrl),
                WindowsAtolye.Dosya.Oku, GizlenecekleriOku, () => WindowsSistem.WindowsOku().Surum);
        }

        /// <summary>
        /// Bekleyen günlük başka bir öğrencinin olabilir; bu bilgisayarda profili bulunan her hesap gizlenir.
        /// Okuma hatası gönderimi durdurur, adlar eksik gizlenmez.
        /// </summary>
        private static GizlenecekAdlar GizlenecekleriOku()
        {
            var adlar = new GizlenecekAdlar();
            adlar.Bilgisayarlar.Add(Environment.MachineName);
            adlar.Hesaplar.Add(Environment.UserDomainName + "\\" + Environment.UserName);
            using (var kimlik = WindowsIdentity.GetCurrent()) adlar.Hesaplar.Add(kimlik.Name);
            adlar.Profiller.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var liste = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
            {
                if (liste == null) throw new IOException("Profil listesi okunamadı.");
                foreach (var sid in liste.GetSubKeyNames())
                {
                    // S-1-5-18 gibi hizmet hesapları kişi değildir; Azure AD hesapları S-1-12-1 ile başlar.
                    if (!sid.StartsWith("S-1-5-21-", StringComparison.Ordinal) && !sid.StartsWith("S-1-12-1-", StringComparison.Ordinal)) continue;
                    using (var profil = liste.OpenSubKey(sid))
                    {
                        if (profil?.GetValue("ProfileImagePath") is string yol) adlar.Profiller.Add(yol);
                        // Hesap yeniden adlandırılırsa profil klasörü eski adı korur.
                        try { adlar.Hesaplar.Add(new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value); }
                        catch (IdentityNotMappedException) { }
                        catch (ArgumentException) { } // ".bak" ekli eski profil kaydı
                        catch (SystemException hata) when (hata.GetType() == typeof(SystemException)) { } // Etki alanına ulaşılamadı.
                    }
                }
            }
            return adlar;
        }
    }
}
