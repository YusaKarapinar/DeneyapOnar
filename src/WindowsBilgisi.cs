using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static System.Environment;
using static DeneyapOnar.TeshisOkuma;

namespace DeneyapOnar
{
    internal sealed partial class WindowsSistem
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Bellek
        {
            public uint Boyut, Yuk;
            public ulong Toplam, Bos, Takas, BosTakas, Sanal, BosSanal, Ek;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref Bellek bellek);

        public static SistemBilgisi WindowsOku()
        {
            var bilgi = new SistemBilgisi();
            try
            {
                using (var kok = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = kok.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int.TryParse((k?.GetValue("CurrentBuildNumber") ?? k?.GetValue("CurrentBuild"))?.ToString(), out bilgi.WindowsBuild);
                    var ad = k?.GetValue("ProductName") as string ?? "Windows";
                    if (bilgi.WindowsBuild >= 22000) ad = ad.Replace("Windows 10", "Windows 11");
                    bilgi.WindowsAd = (ad + " " + k?.GetValue("DisplayVersion")).Trim();
                    bilgi.WindowsUbr = k?.GetValue("UBR")?.ToString();
                }
            }
            catch (Exception hata) when (OkumaHatasi(hata)) { bilgi.WindowsAd = OSVersion.VersionString; }
            return bilgi;
        }

        public SistemBilgisi SistemBilgisiOku()
        {
            var bilgi = WindowsOku();
            try
            {
                if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CI\Policy",
                    "VerifiedAndReputablePolicyState", null) is int sac && sac >= 0 && sac <= 2)
                    bilgi.Sac = (SacDurumu)sac;
            }
            catch (Exception hata) when (OkumaHatasi(hata)) { bilgi.Sac = SacDurumu.Bilinmiyor; }
            var ram = new Bellek { Boyut = (uint)Marshal.SizeOf(typeof(Bellek)) };
            if (GlobalMemoryStatusEx(ref ram))
            {
                bilgi.RamToplamMb = (long)(ram.Toplam >> 20);
                bilgi.RamBosMb = (long)(ram.Bos >> 20);
            }
            var profil = Path.GetPathRoot(Hedef.Kok);
            var sistem = Path.GetPathRoot(KorumaliDizin.Kok);
            var karsilastir = StringComparer.OrdinalIgnoreCase;
            bilgi.Diskler = new[] { profil, sistem }.Distinct(karsilastir).Select(kok =>
            {
                var disk = new DiskBilgisi { Kok = kok, Profil = karsilastir.Equals(profil, kok), Sistem = karsilastir.Equals(sistem, kok) };
                try
                {
                    var surucu = new DriveInfo(kok);
                    disk.BosBayt = surucu.AvailableFreeSpace;
                    disk.ToplamBayt = surucu.TotalSize;
                }
                catch (Exception hata) when (OkumaHatasi(hata) || hata is ArgumentException) { disk.BosBayt = null; }
                return disk;
            }).ToArray();
            return bilgi;
        }

        private static bool Calisiyor(string ad) => TeshisOkuma.Surec(() =>
        {
            var surecler = Process.GetProcessesByName(ad);
            foreach (var surec in surecler) surec.Dispose();
            return surecler.Length > 0;
        });

        public CakisimBilgisi CakisimlariOku()
        {
            var bilgi = new CakisimBilgisi { Ajanlar = new[] { "Arduino_Create_Agent", "mLink" }.Where(Calisiyor).ToArray() };
            bilgi.Ide1x = Dene(() =>
            {
                var exe = Path.Combine(GetFolderPath(SpecialFolder.ProgramFilesX86), "Arduino", "arduino.exe");
                return File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).FileMajorPart == 1;
            });
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.Users })
            {
                var makine = hive == RegistryHive.LocalMachine;
                var yol = makine ? @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications"
                    : Hedef.Sid + @"\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
                foreach (var gorunum in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    bilgi.StoreIde |= Dene(() =>
                {
                    using (var kok = RegistryKey.OpenBaseKey(hive, gorunum))
                    using (var depo = kok.OpenSubKey(yol))
                        return depo?.GetSubKeyNames().Any(ad => ad.StartsWith("ArduinoLLC.ArduinoIDE_", StringComparison.OrdinalIgnoreCase)) == true;
                });
            }
            if (!bilgi.Ide1x)
                bilgi.Ide1x = KurulumKayitlari((k, id, kullanici) =>
                {
                    var ad = k.GetValue("DisplayName") as string;
                    if (ad == null || !Regex.IsMatch(ad, @"^Arduino(?:$|\s+1\.)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
                    var surum = k.GetValue("DisplayVersion") as string;
                    return System.Version.TryParse(surum, out var v) ? v.Major == 1 : ad.Contains("1.");
                }).Any(eslesti => eslesti);
            return bilgi;
        }
    }
}
