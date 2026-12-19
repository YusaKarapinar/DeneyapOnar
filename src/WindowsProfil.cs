using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace DeneyapOnar
{
    internal static class WindowsProfil
    {
        [DllImport("kernel32.dll")]
        private static extern uint WTSGetActiveConsoleSessionId();

        private enum Bilgi { WTSUserName = 5, WTSDomainName = 7 }

        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool WTSQuerySessionInformation(IntPtr sunucu, uint oturum,
            Bilgi alan, out IntPtr veri, out uint boyut);

        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr veri);

        private static string Oku(uint oturum, Bilgi alan)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, oturum, alan, out var veri, out _) || veri == IntPtr.Zero)
                return null;
            try { return Marshal.PtrToStringUni(veri); }
            finally { WTSFreeMemory(veri); }
        }

        private static Profil Konsol()
        {
            var oturum = WTSGetActiveConsoleSessionId();
            if (oturum == uint.MaxValue) throw new InvalidOperationException("Etkin konsol oturumu yok.");
            var ad = Oku(oturum, Bilgi.WTSUserName);
            var alan = Oku(oturum, Bilgi.WTSDomainName);
            if (string.IsNullOrWhiteSpace(ad)) throw new InvalidOperationException("Konsol kullanıcı adı alınamadı.");
            var hesap = string.IsNullOrWhiteSpace(alan) ? new NTAccount(ad) : new NTAccount(alan, ad);
            var sid = hesap.Translate(typeof(SecurityIdentifier)).Value;
            const string yol = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\";
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var anahtar = hklm.OpenSubKey(yol + sid))
            {
                var kok = anahtar?.GetValue("ProfileImagePath") as string;
                if (!Directory.Exists(kok) || !Path.IsPathRooted(kok))
                    throw new DirectoryNotFoundException("ProfileImagePath geçersiz veya profil dizinine erişilemiyor.");
                return new Profil(hesap.Value, sid, kok);
            }
        }

        public static Profil Bul(Action<string> kaydet)
        {
            Profil konsol;
            try { konsol = Konsol(); }
            catch (Exception hata)
            {
                kaydet($"Konsol profili çözülemedi. Yönetici profili denenecek. {hata.GetType().Name}: {hata.Message}");
                konsol = null;
            }
            using (var hesap = WindowsIdentity.GetCurrent())
                return Profil.Sec(konsol, new Profil(hesap.Name, hesap.User.Value,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        }
    }
}
