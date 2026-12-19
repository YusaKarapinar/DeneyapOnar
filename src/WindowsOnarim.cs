using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
        private readonly bool etkilesimli;
        private readonly Action<string> log;
        private readonly CancellationToken iptal;
        private readonly PaketDeposu depo;
        private readonly Komut komut;
        private readonly string payload = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "payload");
        private readonly string kok = KorumaliDizin.Kok;
        private static readonly string genel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arduino IDE");
        public bool YenidenBaslat { get; private set; }

        public WindowsOnarim(Profil profil, Manifest manifest, Func<string, bool> sor,
            Action<string> log, CancellationToken iptal, bool etkilesimli = true)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sor = sor;
            this.etkilesimli = etkilesimli;
            this.log = log;
            this.iptal = iptal;
            sistem = new WindowsSistem(manifest, profil);
            komut = new Komut(log, iptal, profil);
            depo = new PaketDeposu(payload, Path.Combine(kok, "cache"), Indir);
        }

        private void Indir(Uri url, Stream hedef)
        {
            log("İndiriliyor " + url);
            var istek = WebRequest.CreateHttp(url);
            istek.ReadWriteTimeout = 30000;
            using (iptal.Register(istek.Abort))
                try
                {
                    Indir(istek, hedef);
                }
                catch (Exception) when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }
        }

        private void Indir(HttpWebRequest istek, Stream hedef)
        {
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
            foreach (var ad in new[] { "Arduino IDE", "arduino-ide", "arduino-cli" })
            {
                var surecler = Process.GetProcessesByName(ad);
                try
                {
                    foreach (var surec in surecler)
                        try { Kapat(surec, "IDE dosyaları değiştirilecek."); }
                        catch (InvalidOperationException) when (surec.HasExited) { }
                        catch (ArgumentException) when (surec.HasExited) { }
                }
                finally { foreach (var surec in surecler) surec.Dispose(); }
            }
        }

        public void PortlariBosalt()
        {
            var portlar = sistem.Portlar().Where(p => p.Kod == 0 && p.Ad != null).ToArray();
            if (portlar.Length == 0) throw new IOException("COM portu bulunamadı. Kabloyu ve sürücüyü kontrol edin.");
            var hatalar = new List<string>();
            foreach (var port in portlar)
            {
                if (port.SorguHatasi != null) { hatalar.Add(port.SorguHatasi); continue; }
                if (string.IsNullOrEmpty(port.Sahip)) continue;
                HashSet<int> sahipler;
                try { sahipler = PortSahibi.Bul(port.Ad); }
                catch (Exception hata) { hatalar.Add(hata.Message); continue; }
                foreach (var pid in sahipler)
                {
                    Process surec;
                    try { surec = Process.GetProcessById(pid); }
                    catch (ArgumentException) { continue; }
                    using (surec)
                        try
                        {
                            if (PortSahibi.Bul(port.Ad).Contains(pid)) Kapat(surec, port.Ad + " kullanımda.");
                        }
                        catch (InvalidOperationException) when (surec.HasExited) { }
                }
            }
            if (hatalar.Count > 0) throw new IOException(string.Join(", ", hatalar));
        }

        private string YedekKoku()
        {
            string yol = Yollar.Yedek(kok, DateTime.Now) + "-" + Guid.NewGuid().ToString("N");
            Yollar.BaglantiEngelle(yol);
            Directory.CreateDirectory(yol);
            return yol;
        }

        public void AyarlariYedekle()
        {
            var islem = new YedekIslemi(profil, log);
            islem.Calistir(() =>
            {
                var yedek = YedekKoku();
                foreach (var yol in new[] { profil.IdeAyar, Path.Combine(profil.Kok, ".arduinoIDE"),
                    Path.Combine(profil.Arduino15, "staging"), Path.Combine(profil.Yerel, "arduino") })
                    if (Directory.Exists(yol)) islem.Al(yol, Path.Combine(yedek, Path.GetFileName(yol)));
                var ayar = Path.Combine(profil.Kok, ".arduinoIDE");
                Dizin(ayar);
                var yaml = Yollar.Yazilabilir(profil, Path.Combine(ayar, "arduino-cli.yaml"));
                using (var dosya = new StreamWriter(new FileStream(yaml, FileMode.CreateNew), new UTF8Encoding(false)))
                    dosya.WriteLine("board_manager:\n  additional_urls:\n    - " + manifest.Bul("deneyap:esp32").index);
                YazmaIzni.Dogrula(yaml, profil.Sid);
            });
        }

        private bool HedefIdeVar() => new IdeKontrol(sistem, manifest.Bul("arduino-ide").version)
            .Calistir().Durum == Durum.Tamam;

        public bool IdeSaglam()
        {
            if (!HedefIdeVar()) return false;
            if (!etkilesimli) return true;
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

        public void Kaldir()
        {
            var msi = Komut.SistemAraci("msiexec.exe");
            var kaldirilan = new HashSet<Guid>();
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
                                if (ad == null || !Regex.IsMatch(ad, @"^Arduino IDE(?:\s+\d.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) continue;
                                var kullanici = hive == RegistryHive.Users;
                                if (Guid.TryParse(id, out var guid) && Equals(kayit.GetValue("WindowsInstaller"), 1) && kaldirilan.Add(guid))
                                    YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.MsiKaldir, msi, "/x " + guid.ToString("B") + Sessiz)
                                    { KullaniciOturumu = kullanici }).YenidenBaslat;
                            }
                    }
            foreach (var dizin in new[] { profil.IdeKurulum, genel }.Concat(sistem.IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var exe = Path.Combine(dizin, "Uninstall Arduino IDE.exe");
                if (!File.Exists(exe)) continue;
                Yollar.BaglantiEngelle(exe);
                // Yalnız korunan varsayılan Program Files yolu yükseltilmiş çalışabilir.
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.Nsis, exe, Nsis + " _?=" + dizin)
                { KullaniciOturumu = !string.Equals(dizin, genel, StringComparison.OrdinalIgnoreCase) }).YenidenBaslat;
            }
        }

        public void Kur(string dosya)
        {
            using (var kilit = File.OpenRead(dosya))
            {
                PaketDeposu.Dogrula(dosya, manifest.Bul("arduino-ide").sha256);
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.MsiKur,
                    Komut.SistemAraci("msiexec.exe"), "/i \"" + dosya + "\"" + TumKullanicilar + Sessiz)).YenidenBaslat;
            }
            if (!YenidenBaslat && !HedefIdeVar()) throw new IOException("IDE kurulumu doğrulanamadı.");
        }

        private string Cli()
        {
            foreach (var dizin in new[] { genel, profil.IdeKurulum }.Concat(sistem.IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var cli = Path.Combine(dizin, @"resources\app\lib\backend\resources\arduino-cli.exe");
                Yollar.BaglantiEngelle(cli);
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

        private void Kopyala(string kaynak, string hedef, string sha, YedekIslemi islem)
        {
            Yollar.BaglantiEngelle(kaynak);
            Yollar.Yazilabilir(profil, hedef);
            PaketDeposu.Dogrula(kaynak, sha);
            if (File.Exists(hedef))
            {
                try { PaketDeposu.Dogrula(hedef, sha); return; }
                catch (InvalidDataException) { islem.Al(hedef, Path.Combine(YedekKoku(), Path.GetFileName(hedef))); }
            }
            File.Copy(kaynak, hedef);
            PaketDeposu.Dogrula(hedef, sha);
        }

        private void CevrimdisiHazirla(string staging, YedekIslemi islem)
        {
            var ek = Path.Combine(payload, "Arduino15");
            var araclar = Path.Combine(ek, "staging", "packages");
            Yollar.BaglantiEngelle(araclar);
            if (!Directory.Exists(ek) || !Directory.Exists(araclar))
                throw new DirectoryNotFoundException("Çevrimdışı araç dizini eksik: " + araclar);
            var sistemler = new List<KartDizini.Platform>();
            foreach (var paket in manifest.packages.Where(p => p.index != null))
            {
                var ad = Path.GetFileName(new Uri(paket.index).AbsolutePath);
                var kaynak = Path.Combine(ek, ad);
                var hedef = Path.Combine(profil.Arduino15, ad);
                Kopyala(kaynak, hedef, paket.indexSha256, islem);
                using (var akim = File.OpenRead(hedef)) sistemler.AddRange(KartDizini.Araclar(akim));
            }
            foreach (var dosya in Directory.EnumerateFiles(araclar))
            {
                iptal.ThrowIfCancellationRequested();
                var ad = Path.GetFileName(dosya);
                if (ad.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) continue;
                var ozetler = sistemler.Where(a => a.archiveFileName == ad &&
                    a.checksum != null && a.checksum.StartsWith("SHA-256:", StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.checksum.Substring(8)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (ozetler.Length != 1) throw new InvalidDataException("Araç özeti belirsiz veya eksik: " + ad);
                Kopyala(dosya, Path.Combine(staging, ad), ozetler[0], islem);
            }
        }

        public string SurucuHazirla(Paket paket)
        {
            var cab = depo.Al(paket);
            log("SHA256 doğrulandı " + cab);
            return cab;
        }

        public void SurucuKur(Paket paket, string cab)
        {
            // surucu\ açılışta KorumaliDizin.Hazirla ile yalnız Yöneticiler/SYSTEM yazabilir hâle getirildi.
            var ust = Path.Combine(kok, "surucu");
            KorumaliDizin.Dogrula(ust);
            var gecici = Path.Combine(ust, Guid.NewGuid().ToString("N"));
            // Doğrulama ile açma arasında CAB değiştirilemesin.
            using (File.Open(cab, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                PaketDeposu.Dogrula(cab, paket.sha256);
                var araclar = new Dictionary<string, (KomutAraci Tur, string Exe)> {
                    { "expand", (KomutAraci.Expand, Komut.SistemAraci("expand.exe")) },
                    { "pnputil", (KomutAraci.Pnputil, Komut.SistemAraci("pnputil.exe")) } };
                var yenidenBaslat = Surucu.Kur(paket, cab, gecici,
                    (arac, arg) => komut.HamCalistir(new KomutIstegi(araclar[arac].Tur, araclar[arac].Exe, arg)).Kod,
                    log, KorumaliDizin.Dogrula);
                if (yenidenBaslat) YenidenBaslat = true;
                // 259 sessiz eksik kurulumu gizlemesin: INF sürücü deposunda görünmeli.
                else if (!sistem.SurucuSurumleri(paket.id).Any())
                    throw new IOException(paket.id + " sürücüsü kurulduktan sonra bulunamadı.");
            }
            log(paket.id + " sürücüsü " + paket.version + " kuruldu.");
        }

        public void KartKur(Paket paket)
        {
            var islem = new YedekIslemi(profil, log);
            islem.Calistir(() => KartKur(paket, islem));
        }

        private void KartKur(Paket paket, YedekIslemi islem)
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
                CevrimdisiHazirla(staging, islem);
                index = new Uri(Path.Combine(profil.Arduino15, Path.GetFileName(new Uri(index).AbsolutePath))).AbsoluteUri;
            }
            Kopyala(arsiv, Path.Combine(staging, Path.GetFileName(arsiv)), paket.sha256, islem);
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Guid.NewGuid().ToString("N") + ".yaml"));
            using (var dosya = new StreamWriter(new FileStream(yaml, FileMode.CreateNew), new UTF8Encoding(false)))
                dosya.Write(Yollar.Yaml(profil, index, depo.Cevrimdisi));
            try
            {
                var arg = "--config-file \"" + yaml + "\" core ";
                if (!depo.Cevrimdisi)
                    komut.Calistir(new KomutIstegi(KomutAraci.ArduinoCli, cli, arg + "update-index") { KullaniciOturumu = true });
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
                            islem.Al(surum, Path.Combine(yedek, parca[0] + "-" + Path.GetFileName(surum)));
                }
                komut.Calistir(new KomutIstegi(KomutAraci.ArduinoCli, cli,
                    arg + "install --skip-pre-uninstall --skip-post-install " + paket.id + "@" + paket.version)
                { KullaniciOturumu = true });
                if (!sistem.PaketSurumleri(paket).Contains(paket.version)) throw new IOException("Kart kurulumu doğrulanamadı.");
                YazmaIzni.Dogrula(hedef, profil.Sid);
                YazmaIzni.Dogrula(Path.Combine(hedef, "boards.txt"), profil.Sid);
            }
            finally { File.Delete(Yollar.Yazilabilir(profil, yaml)); }
        }
    }
}
