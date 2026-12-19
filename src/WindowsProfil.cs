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
            if (!WTSQuerySessionInformation(IntPtr.Zero, oturum, alan, out var veri, out _))
                return null;
            try { return Marshal.PtrToStringUni(veri); }
            finally { WTSFreeMemory(veri); }
        }

        private static Profil Konsol()
        {
            var oturum = WTSGetActiveConsoleSessionId();
            if (oturum == uint.MaxValue) return null;
            var ad = Oku(oturum, Bilgi.WTSUserName);
            var alan = Oku(oturum, Bilgi.WTSDomainName);
            if (string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(alan)) return null;
            var hesap = new NTAccount(alan, ad);
            var sid = hesap.Translate(typeof(SecurityIdentifier)).Value;
            const string yol = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\";
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var anahtar = hklm.OpenSubKey(yol + sid))
            {
                var kok = anahtar?.GetValue("ProfileImagePath") as string;
                return Directory.Exists(kok) ? new Profil(hesap.Value, sid, kok) : null;
            }
        }

        public static Profil Bul()
        {
            Profil konsol;
            try { konsol = Konsol(); }
            catch (Exception) { konsol = null; } // Profil uyarısı ekrana ve loga yazılır.
            using (var hesap = WindowsIdentity.GetCurrent())
                return Profil.Sec(konsol, new Profil(hesap.Name, hesap.User.Value,
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        }
    }
}
