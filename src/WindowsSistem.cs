using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using static System.Environment;

namespace KartOnar
{
    internal sealed partial class WindowsSistem : ISistem
    {
        private readonly Manifest manifest;
        public Profil Hedef { get; }
        private readonly Lazy<Dictionary<string, List<string>>> tarama;

        public WindowsSistem(Manifest manifest, Profil hedef, bool teshis = false)
        {
            this.manifest = manifest;
            Hedef = hedef;
            // Yalnız tek teşhis boyunca paylaş. Onarım sonrası doğrulama diski yeniden okumalı.
            if (teshis) tarama = new Lazy<Dictionary<string, List<string>>>(() =>
                Surucu.Tara(manifest, InfDosyalari().Select(yol => File.ReadLines(yol))));
        }

        private static IEnumerable<string> InfDosyalari() =>
            Directory.EnumerateFiles(Path.Combine(GetFolderPath(SpecialFolder.Windows), "INF"), "oem*.inf");

        public IEnumerable<string> SurucuSurumleri(string ad) =>
            tarama == null ? GuncelSurumler(ad) : tarama.Value[ad];

        private IEnumerable<string> GuncelSurumler(string ad)
        {
            var kimlikler = manifest.SurucuKimlikleri(ad);
            // pnputil eski oemNN.inf dosyasını silmez; hepsi döndürülür, değerlendirme en yeniye bakar.
            foreach (var yol in InfDosyalari())
            {
                var surum = Surucu.Surum(File.ReadLines(yol), kimlikler, out var eslesti);
                if (eslesti) yield return surum;
            }
        }

        private static string SurecAdi(int pid)
        {
            try
            {
                using (var surec = Process.GetProcessById(pid)) return $"{surec.ProcessName} ({pid})";
            }
            catch (ArgumentException) { return ""; }
            catch (InvalidOperationException) { return ""; }
        }

        public IEnumerable<Port> Portlar()
        {
            using (var sorgu = new ManagementObjectSearcher(
                @"SELECT PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity
                  WHERE Present=True AND PNPDeviceID LIKE 'USB\\VID[_]%'"))
            using (var sonuc = sorgu.Get())
            {
                foreach (ManagementObject aygit in sonuc)
                    using (aygit)
                    {
                        var id = (string)aygit["PNPDeviceID"];
                        if (manifest.Eslesmeler(id).Length == 0)
                        {
                            if (aygit["ConfigManagerErrorCode"] is uint kod && kod != 0)
                                yield return new Port { Kimlik = id, Kod = kod };
                            continue;
                        }
                        var yol = @"SYSTEM\CurrentControlSet\Enum\" + id;
                        var port = new Port { Kimlik = id, Kod = aygit["ConfigManagerErrorCode"] as uint? };
                        try
                        {
                            using (var dugum = Registry.LocalMachine.OpenSubKey(yol))
                            using (var anahtar = dugum?.OpenSubKey("Device Parameters"))
                            {
                                var ad = anahtar?.GetValue("PortName") as string;
                                port.Ad = Regex.IsMatch(ad ?? "", @"^COM[1-9][0-9]*$") ? ad : null;
                                port.Kapsayici = dugum?.GetValue("ContainerID") as string;
                            }
                            if (port.Ad != null && port.Kod == 0)
                                port.Sahip = string.Join(", ", PortSahibi.Bul(port.Ad).Select(SurecAdi).Where(s => s.Length > 0));
                        }
                        catch (Exception hata) { port.SorguHatasi = hata.Message; }
                        yield return port;
                    }
            }
        }

        private static string IdeSurumu(string dizin, string surum = null)
        {
            try
            {
                if (!Path.IsPathRooted(dizin)) return null;
                var exe = Path.Combine(dizin, "Arduino IDE.exe");
                if (!File.Exists(exe)) return null;
                if (string.IsNullOrWhiteSpace(surum))
                    surum = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
                return string.IsNullOrWhiteSpace(surum) ? "Bilinmiyor" : surum;
            }
            catch (Exception hata) when (hata is ArgumentException || hata is IOException ||
                hata is NotSupportedException || hata is UnauthorizedAccessException)
            {
                // Geçersiz veya artık erişilemeyen bir kurulum diğerlerini gizlemesin.
                return null;
            }
        }

        public IEnumerable<IdeKurulum> IdeKurulumlari()
        {
            var genel = Path.Combine(GetFolderPath(SpecialFolder.ProgramFiles), "Arduino IDE");
            yield return new IdeKurulum(genel, IdeSurumu(genel));
            yield return new IdeKurulum(Hedef.IdeKurulum, IdeSurumu(Hedef.IdeKurulum), kullaniciKapsami: true);

            foreach (var kurulum in KurulumKayitlari(IdeKaydi))
                if (kurulum != null) yield return kurulum;
        }

        private static IdeKurulum IdeKaydi(RegistryKey kayit, string id, bool kullanici)
        {
            var ad = kayit.GetValue("DisplayName") as string;
            if (ad == null || !Regex.IsMatch(ad, @"^Arduino IDE(?:\s+\d.*)?$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            var dizin = (kayit.GetValue("InstallLocation") as string)?.Trim('"');
            var surum = kayit.GetValue("DisplayVersion") as string;
            if (!string.IsNullOrWhiteSpace(dizin)) surum = IdeSurumu(dizin, surum);
            Guid? msi = Guid.TryParse(id, out var guid) && Equals(kayit.GetValue("WindowsInstaller"), 1)
                ? guid : (Guid?)null;
            return new IdeKurulum(dizin, surum, msi, kullanici);
        }

        private IEnumerable<T> KurulumKayitlari<T>(Func<RegistryKey, string, bool, T> oku)
        {
            foreach (var gorunum in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.Users })
                {
                    bool kullanici = hive == RegistryHive.Users;
                    var yol = (kullanici ? Hedef.Sid + @"\" : "") + @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
                    using (var kok = TeshisOkuma.Dene(() => RegistryKey.OpenBaseKey(hive, gorunum)))
                    using (var liste = TeshisOkuma.Dene(() => kok?.OpenSubKey(yol)))
                    {
                        var kimlikler = TeshisOkuma.Dene(() => liste?.GetSubKeyNames());
                        if (kimlikler == null) continue;
                        foreach (var id in kimlikler)
                            yield return TeshisOkuma.Dene(() =>
                            {
                                using (var kayit = liste.OpenSubKey(id))
                                    return kayit == null ? default(T) : oku(kayit, id, kullanici);
                            });
                    }
                }
        }

        public IEnumerable<string> PaketSurumleri(Paket paket)
        {
            var ad = paket.id.Split(':');
            var kok = Path.Combine(Hedef.Arduino15, "packages", ad[0], "hardware", ad[1]);
            if (!Directory.Exists(kok)) yield break;
            foreach (var dizin in Directory.EnumerateDirectories(kok))
                if (File.Exists(Path.Combine(dizin, "platform.txt")) && File.Exists(Path.Combine(dizin, "boards.txt")))
                    yield return Path.GetFileName(dizin);
        }
    }
}
