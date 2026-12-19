using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static System.Environment;

namespace DeneyapOnar
{
    internal sealed class WindowsSistem : ISistem
    {
        private readonly string yerel = GetFolderPath(SpecialFolder.LocalApplicationData);

        public bool SurucuVar(string ad)
        {
            // Aygıt takılı değilken de önceden yüklenmiş OEM paketlerini tara.
            var kimlik = ad == "CP210x" ? "VID_10C4&PID_EA60" : "VID_1A86&PID_7523";
            var inf = Path.Combine(GetFolderPath(SpecialFolder.Windows), "INF");
            foreach (var yol in Directory.EnumerateFiles(inf, "oem*.inf"))
                foreach (var satir in File.ReadLines(yol))
                    if (satir.Split(';')[0].IndexOf(@"USB\" + kimlik, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
            return false;
        }

        public IEnumerable<Port> Portlar()
        {
            using (var sorgu = new ManagementObjectSearcher(
                "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass='Ports' AND Present=True AND ConfigManagerErrorCode=0"))
            using (var sonuc = sorgu.Get())
            {
                foreach (ManagementObject aygit in sonuc)
                using (aygit)
                {
                    var id = (string)aygit["PNPDeviceID"];
                    var yol = @"SYSTEM\CurrentControlSet\Enum\" + id + @"\Device Parameters";
                    using (var anahtar = Registry.LocalMachine.OpenSubKey(yol))
                    {
                        var ad = anahtar?.GetValue("PortName") as string;
                        if (Regex.IsMatch(ad ?? "", @"^COM[1-9][0-9]*$"))
                            yield return new Port { Ad = ad, Kimlik = id };
                    }
                }
            }
        }

        public IEnumerable<string> IdeSurumleri()
        {
            foreach (var kok in new[] { GetFolderPath(SpecialFolder.ProgramFiles), Path.Combine(yerel, "Programs") })
            {
                var exe = Path.Combine(kok, "Arduino IDE", "Arduino IDE.exe");
                if (File.Exists(exe))
                    yield return FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? "Bilinmiyor";
            }
        }

        public bool PaketVar(Paket paket)
        {
            var ad = paket.id.Split(':');
            var dizin = Path.Combine(yerel, "Arduino15", "packages", ad[0], "hardware", ad[1], paket.version);
            return File.Exists(Path.Combine(dizin, "platform.txt")) && File.Exists(Path.Combine(dizin, "boards.txt"));
        }
    }
}
