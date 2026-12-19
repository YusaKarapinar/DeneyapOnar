using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DeneyapOnar
{
    internal sealed class WindowsOnarim : IOnarim
    {
        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly WindowsSistem sistem;
        private readonly Func<string, bool> sor;
        private readonly Action<string> log;
        private readonly CancellationToken iptal;
        private readonly PaketDeposu depo;
        private readonly Komut komut;
        private readonly string payload = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "payload");
        private readonly string kok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeneyapOnar");
        private static readonly string genel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arduino IDE");
        public bool YenidenBaslat => komut.YenidenBaslat;

        public WindowsOnarim(Profil profil, Manifest manifest, Func<string, bool> sor,
            Action<string> log, CancellationToken iptal)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sor = sor;
            this.log = log;
            this.iptal = iptal;
            sistem = new WindowsSistem(manifest, profil);
            komut = new Komut(profil, log);
            depo = new PaketDeposu(payload, Path.Combine(kok, "cache"), Indir);
        }

        private void Indir(Uri url, Stream hedef)
        {
            log("İndiriliyor " + url);
            var istek = WebRequest.CreateHttp(url);
            using (var yanit = istek.GetResponse())
            using (var kaynak = yanit.GetResponseStream())
            {
                var tampon = new byte[81920];
                int n;
                while ((n = kaynak.Read(tampon, 0, tampon.Length)) > 0)
                {
                    iptal.ThrowIfCancellationRequested();
                    hedef.Write(tampon, 0, n);
                }
            }
        }

        private void Kapat(Process surec, string neden)
        {
            if (surec.HasExited) return;
            var ad = $"{surec.ProcessName} (PID {surec.Id})";
            // Onay beklerken PID yeniden kullanılsa da aynı süreç nesnesini tut.
            var tutamac = surec.Handle;
            log(neden + " • " + ad);
            if (!sor(neden + "\n" + ad + " kapatılsın mı? Önce çalışmalarınızı kaydedin."))
                throw new OperationCanceledException();
            if (surec.HasExited) return;
            if (surec.CloseMainWindow() && surec.WaitForExit(10000)) return;
            if (!sor(ad + " hâlâ açık. Zorla kapatılırsa kaydedilmemiş veriler kaybolabilir. Zorla kapatılsın mı?"))
                throw new OperationCanceledException();
            if (!surec.HasExited) surec.Kill();
            if (!surec.WaitForExit(5000)) throw new IOException(ad + " kapanmadı.");
            log(ad + " zorla kapatıldı.");
        }

        public void IdeKapat()
        {
            foreach (var ad in new[] { "Arduino IDE", "arduino-ide" })
            foreach (var surec in Process.GetProcessesByName(ad).OrderByDescending(p => p.MainWindowHandle != IntPtr.Zero))
            using (surec) Kapat(surec, "IDE dosyaları değiştirilecek.");
        }

        public void PortlariBosalt()
        {
            var portlar = sistem.Portlar().Where(p => p.Kod == 0 && p.Ad != null).ToArray();
            if (portlar.Length == 0) throw new IOException("COM portu bulunamadı. Kabloyu ve sürücüyü kontrol edin.");
            foreach (var port in portlar)
            {
                var sahipler = PortSahibi.Bul(port.Ad);
                if (sahipler.Count == 0) log(port.Ad + " için açık tutamaç bulunamadı.");
                foreach (var pid in sahipler)
                using (var surec = Process.GetProcessById(pid))
                {
                    if (PortSahibi.Bul(port.Ad).Contains(pid)) Kapat(surec, port.Ad + " kullanımda.");
                }
            }
        }

        private string YedekKoku()
        {
            string yol = Yollar.Yedek(kok, DateTime.Now);
            Yollar.BaglantiEngelle(yol);
            Directory.CreateDirectory(yol);
            return yol;
        }

        private void Tasi(string kaynak, string hedef)
        {
            Yollar.Yazilabilir(profil, kaynak);
            Yollar.BaglantiEngelle(hedef);
            log("Yedek " + kaynak + " → " + hedef);
            if (Directory.Exists(kaynak)) Directory.Move(kaynak, hedef);
            else File.Move(kaynak, hedef);
        }

        public void AyarlariYedekle()
        {
            var yedek = YedekKoku();
            foreach (var yol in new[] { profil.IdeAyar, Path.Combine(profil.Kok, ".arduinoIDE"),
                Path.Combine(profil.Arduino15, "staging"), Path.Combine(profil.Yerel, "arduino") })
                if (Directory.Exists(yol)) Tasi(yol, Path.Combine(yedek, Path.GetFileName(yol)));
            var ayar = Path.Combine(profil.Kok, ".arduinoIDE");
            Dizin(ayar);
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(ayar, "arduino-cli.yaml"));
            using (var dosya = new StreamWriter(new FileStream(yaml, FileMode.CreateNew), new UTF8Encoding(false)))
                dosya.WriteLine("board_manager:\n  additional_urls:\n    - " + manifest.Bul("deneyap:esp32").index);
            YazmaIzni.Dogrula(yaml, profil.Sid);
        }

        private bool HedefIdeVar() => new IdeKontrol(sistem, manifest.Bul("arduino-ide").version)
            .Calistir().Durum == Durum.Tamam;

        public bool IdeSaglam()
        {
            if (!HedefIdeVar()) return false;
            if (!sor("Ayarlar sıfırlandı. Hedef sürüm kurulu. IDE’yi deneyin. Sorun sürüyorsa yeniden kurulsun mu?"))
                return true;
            IdeKapat();
            return false;
        }
        public string KurucuHazirla() => depo.Al(manifest.Bul("arduino-ide"));

        // MSI ve NSIS sessiz kurulum seçenekleri VM'de doğrulanacak.
        private const string Sessiz = " /qn /norestart";
        private const string TumKullanicilar = " ALLUSERS=1";
        private const string Nsis = "/S";
        private static readonly string msi = Path.Combine(Environment.SystemDirectory, "msiexec.exe");

        public void Kaldir()
        {
            foreach (var hive in new[] { RegistryHive.Users, RegistryHive.LocalMachine })
            foreach (var gorunum in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var temel = RegistryKey.OpenBaseKey(hive, gorunum))
            using (var liste = temel.OpenSubKey((hive == RegistryHive.Users ? profil.Sid + @"\" : "") +
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
            {
                if (liste == null) continue;
                foreach (var id in liste.GetSubKeyNames())
                using (var kayit = liste.OpenSubKey(id))
                {
                    var ad = kayit?.GetValue("DisplayName") as string;
                    if (ad == null || !System.Text.RegularExpressions.Regex.IsMatch(ad, @"^Arduino IDE(?:\s+\d.*)?$")) continue;
                    var kullanici = hive == RegistryHive.Users;
                    if (Guid.TryParse(id, out var guid) && Equals(kayit.GetValue("WindowsInstaller"), 1))
                        komut.Calistir("msiexec", msi, "/x " + guid.ToString("B") + Sessiz, kullanici);
                }
            }
            foreach (var dizin in new[] { profil.IdeKurulum, genel }.Concat(sistem.IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var exe = Path.Combine(dizin, "Uninstall Arduino IDE.exe");
                if (!File.Exists(exe)) continue;
                Yollar.BaglantiEngelle(exe);
                // Yalnız korunan varsayılan Program Files yolu yükseltilmiş çalışabilir.
                komut.Calistir("NSIS", exe, Nsis, !string.Equals(dizin, genel, StringComparison.OrdinalIgnoreCase));
            }
        }

        public void Kur(string dosya)
        {
            using (var kilit = File.OpenRead(dosya))
            {
                PaketDeposu.Dogrula(dosya, manifest.Bul("arduino-ide").sha256);
                komut.Calistir("msiexec", msi, "/i \"" + dosya + "\"" + TumKullanicilar + Sessiz, false);
            }
            if (!YenidenBaslat && !HedefIdeVar()) throw new IOException("IDE kurulumu doğrulanamadı.");
        }

        private string Cli()
        {
            foreach (var dizin in new[] { genel, profil.IdeKurulum }.Concat(sistem.IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var cli = Path.Combine(dizin, @"resources\app\lib\backend\resources\arduino-cli.exe");
                if (File.Exists(cli)) return cli;
            }
            var zip = depo.Al(manifest.Bul("arduino-cli"));
            var hedef = Path.Combine(Path.GetDirectoryName(zip), "arduino-cli.exe");
            Yollar.BaglantiEngelle(hedef);
            if (File.Exists(hedef)) File.Delete(hedef);
            using (var arsiv = ZipFile.OpenRead(zip))
                arsiv.Entries.Single(e => e.Name == "arduino-cli.exe").ExtractToFile(hedef);
            return hedef;
        }

        private void Dizin(string yol)
        {
            Yollar.Yazilabilir(profil, yol);
            if (Directory.Exists(yol))
            {
                YazmaIzni.Dogrula(yol, profil.Sid);
                return;
            }
            var dizin = Directory.CreateDirectory(yol);
            var acl = dizin.GetAccessControl();
            var sid = new SecurityIdentifier(profil.Sid);
            var hak = FileSystemRights.Modify;
            foreach (FileSystemAccessRule kural in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (!sid.Equals(kural.IdentityReference)) continue;
                if (kural.AccessControlType == AccessControlType.Deny && (kural.FileSystemRights & hak) != 0)
                    throw new UnauthorizedAccessException("Öğrencinin yazma izni reddedildi: " + yol);
            }
            acl.SetAccessRuleProtection(false, true);
            acl.AddAccessRule(new FileSystemAccessRule(sid, hak,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            dizin.SetAccessControl(acl);
            YazmaIzni.Dogrula(yol, profil.Sid);
        }

        private void Kopyala(string kaynak, string hedef, string sha)
        {
            Yollar.Yazilabilir(profil, hedef);
            PaketDeposu.Dogrula(kaynak, sha);
            if (File.Exists(hedef))
            {
                try { PaketDeposu.Dogrula(hedef, sha); return; }
                catch (InvalidDataException) { Tasi(hedef, Path.Combine(YedekKoku(), Path.GetFileName(hedef))); }
            }
            File.Copy(kaynak, hedef);
            PaketDeposu.Dogrula(hedef, sha);
        }

        private void CevrimdisiHazirla(string staging)
        {
            var ek = Path.Combine(payload, "Arduino15");
            foreach (var dizin in new[] { ek, Path.Combine(ek, "staging", "packages") })
            foreach (var dosya in Directory.EnumerateFiles(dizin))
            {
                if (dosya.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) continue;
                var ad = Path.GetFileName(dosya);
                if (dizin == ek && !System.Text.RegularExpressions.Regex.IsMatch(ad,
                    @"^(package(_deneyapkart)?|library)_index\.json(\.sig)?$")) continue;
                iptal.ThrowIfCancellationRequested();
                var sha = File.ReadAllText(dosya + ".sha256").Trim();
                Kopyala(dosya, Path.Combine(dizin == ek ? profil.Arduino15 : staging, ad), sha);
            }
        }

        public void KartKur(Paket paket)
        {
            Yollar.BaglantiEngelle(profil.Arduino15);
            var cli = Cli();
            var arsiv = depo.Al(paket);
            log("SHA256 doğrulandı " + arsiv);
            var staging = Path.Combine(profil.Arduino15, "staging", "packages");
            Dizin(profil.Arduino15);
            Dizin(staging);
            var index = manifest.Bul("deneyap:esp32").index;
            if (depo.Cevrimdisi)
            {
                CevrimdisiHazirla(staging);
                foreach (var isim in new[] { "package_index.json", Path.GetFileName(new Uri(index).AbsolutePath) })
                    if (!File.Exists(Path.Combine(payload, "Arduino15", isim)))
                        throw new FileNotFoundException("Çevrimdışı dizin eksik: " + isim);
                index = new Uri(Path.Combine(profil.Arduino15, Path.GetFileName(new Uri(index).AbsolutePath))).AbsoluteUri;
            }
            Kopyala(arsiv, Path.Combine(staging, Path.GetFileName(arsiv)), paket.sha256);
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Guid.NewGuid().ToString("N") + ".yaml"));
            using (var dosya = new StreamWriter(new FileStream(yaml, FileMode.CreateNew), new UTF8Encoding(false)))
                dosya.Write(Yollar.Yaml(profil, index, depo.Cevrimdisi));
            try
            {
                var arg = "--config-file \"" + yaml + "\" core ";
                if (!depo.Cevrimdisi) komut.Calistir("arduino-cli", cli, arg + "update-index", true);
                iptal.ThrowIfCancellationRequested();
                var dizin = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15,
                    Path.GetFileName(new Uri(paket.index).AbsolutePath)));
                using (var akim = File.OpenRead(dizin)) KartDizini.Dogrula(akim, paket);
                PaketDeposu.Dogrula(Path.Combine(staging, Path.GetFileName(arsiv)), paket.sha256);
                var parca = paket.id.Split(':');
                var hedef = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, "packages", parca[0], "hardware", parca[1], paket.version));
                iptal.ThrowIfCancellationRequested();
                var donanim = Path.GetDirectoryName(hedef);
                if (Directory.Exists(donanim))
                {
                    var yedek = YedekKoku();
                    foreach (var surum in Directory.GetDirectories(donanim))
                        if (surum == hedef || File.Exists(Path.Combine(surum, "platform.txt")))
                            Tasi(surum, Path.Combine(yedek, parca[0] + "-" + Path.GetFileName(surum)));
                }
                komut.Calistir("arduino-cli", cli, arg + "install --skip-pre-uninstall --skip-post-install " + paket.id + "@" + paket.version, true);
                if (!sistem.PaketSurumleri(paket).Contains(paket.version)) throw new IOException("Kart kurulumu doğrulanamadı.");
                YazmaIzni.Dogrula(hedef, profil.Sid);
                YazmaIzni.Dogrula(Path.Combine(hedef, "boards.txt"), profil.Sid);
            }
            finally { File.Delete(Yollar.Yazilabilir(profil, yaml)); }
        }
    }
}
