using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace DeneyapOnar
{
    public sealed class PaketDeposu
    {
        private readonly string payload, cache;
        private readonly Action<Uri, Stream> indir;
        public bool Cevrimdisi => Directory.Exists(payload);

        public PaketDeposu(string payload, string cache, Action<Uri, Stream> indir)
        {
            this.payload = payload;
            this.cache = cache;
            this.indir = indir;
        }

        public static void Dogrula(string dosya, string sha)
        {
            using (var hash = SHA256.Create())
            using (var akim = File.OpenRead(dosya))
                if (!string.Equals(BitConverter.ToString(hash.ComputeHash(akim)).Replace("-", ""),
                    sha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA256 uyuşmuyor: " + Path.GetFileName(dosya));
        }

        public string Al(Paket p)
        {
            if (string.IsNullOrWhiteSpace(p.sha256))
                throw new InvalidDataException("SHA256 pinlenmedi: " + p.id);
            var url = new Uri(p.url);
            var ad = Path.GetFileName(url.AbsolutePath);
            var kaynak = Path.Combine(payload, ad);
            Yollar.BaglantiEngelle(kaynak);
            var dizin = Path.Combine(cache, p.sha256);
            var hedef = Path.Combine(dizin, ad);
            Yollar.BaglantiEngelle(dizin);
            Directory.CreateDirectory(dizin);
            Yollar.BaglantiEngelle(hedef);
            if (Cevrimdisi) Dogrula(kaynak, p.sha256);
            if (File.Exists(hedef))
            {
                try { Dogrula(hedef, p.sha256); return hedef; }
                catch (InvalidDataException) { File.Delete(hedef); }
            }
            var gecici = hedef + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write))
                {
                    if (Cevrimdisi)
                    {
                        using (var veri = File.OpenRead(kaynak)) veri.CopyTo(dosya);
                    }
                    else indir(url, dosya);
                }
                Dogrula(gecici, p.sha256);
                File.Move(gecici, hedef);
                return hedef;
            }
            finally { File.Delete(gecici); }
        }
    }

    public static class Yollar
    {
        public static string Eskiz(Profil p) => Path.Combine(p.Kok, "Documents", "Arduino");
        public static string Yedek(string kok, DateTime zaman) =>
            Path.Combine(kok, "yedek", zaman.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture));

        public static void BaglantiEngelle(string yol)
        {
            for (var ad = Path.GetFullPath(yol); ad != null; ad = Path.GetDirectoryName(ad))
            {
                try
                {
                    if ((File.GetAttributes(ad) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Bağlantılı yol reddedildi: " + ad);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        public static string Yazilabilir(Profil p, string yol)
        {
            var tam = Path.GetFullPath(yol).TrimEnd(Path.DirectorySeparatorChar);
            var izinli = new[] { p.IdeAyar, Path.Combine(p.Kok, ".arduinoIDE"),
                Path.Combine(p.Yerel, "arduino"), p.Arduino15 };
            if (!izinli.Any(k => string.Equals(k, tam, StringComparison.OrdinalIgnoreCase) ||
                tam.StartsWith(k + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Profilde korunan yol: " + tam);
            BaglantiEngelle(tam);
            return tam;
        }

        private static string Deger(string yol) => "'" + yol.Replace("'", "''") + "'";
        public static string Yaml(Profil p, string index, bool offline)
        {
            return "directories:\n  data: " + Deger(p.Arduino15) + "\n  user: " + Deger(Eskiz(p)) +
                "\n  downloads: " + Deger(Path.Combine(p.Arduino15, "staging")) +
                "\nboard_manager:\n  additional_urls:\n    - " + Deger(index) + "\n" +
                (offline ? "network:\n  proxy: 'http://127.0.0.1:1'\n" : "");
        }
    }

    public interface IOnarimOrtami
    {
        string PayloadDizini { get; }
        string KorumaliKok { get; }
        string GenelIdeDizini { get; }
        string SistemAraci(string ad);
        void Indir(Uri url, Stream hedef, CancellationToken iptal);
        void SurecleriKapat(string[] adlar, string neden, Func<string, bool> sor, Action<string> log);
        // İlk sahip sorgusunun hatası diğer portları engellemez. Kapatma hataları yayılır.
        string PortSahipleriniKapat(string port, Func<string, bool> sor, Action<string> log);
        void OgrenciDiziniHazirla(string yol, string sid);
        void OgrenciYazmaIzniDogrula(string yol, string sid);
        void KorumaliYolDogrula(string yol);
    }

    public sealed class OnarimMotoru
    {
        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly ISistem sistem;
        private readonly IKomut komut;
        private readonly IOnarimOrtami ortam;
        private readonly Func<string, bool> sor;
        private readonly Action<string> log;
        private readonly bool etkilesimli;
        public bool YenidenBaslat { get; private set; }

        public OnarimMotoru(Profil profil, Manifest manifest, ISistem sistem, IKomut komut,
            IOnarimOrtami ortam, Func<string, bool> sor, Action<string> log, bool etkilesimli)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.komut = komut;
            this.ortam = ortam;
            this.sor = sor;
            this.log = log;
            this.etkilesimli = etkilesimli;
        }

        public void Calistir(IKontrol kontrol, CancellationToken iptal, Action<string> adim)
        {
            void Yap(string ad, Action eylem)
            {
                iptal.ThrowIfCancellationRequested();
                adim(ad);
                var sure = System.Diagnostics.Stopwatch.StartNew();
                try { eylem(); }
                finally { adim(ad + " • " + sure.ElapsedMilliseconds + " ms"); }
            }

            if (kontrol is PortKontrol) Yap("Seri portlar kontrol ediliyor", PortlariBosalt);
            else if (kontrol is IdeKontrol) IdeOnar(iptal, Yap);
            else if (kontrol is PaketKontrol kart) KartKur(kart, iptal, Yap, File.OpenRead);
            else if (kontrol is SurucuKontrol surucu) SurucuKur(surucu.Paket, iptal, Yap);
            else throw new NotSupportedException("Bu kontrol onarılamaz: " + kontrol.Ad);
        }

        private PaketDeposu Depo(CancellationToken iptal) =>
            new PaketDeposu(ortam.PayloadDizini, Path.Combine(ortam.KorumaliKok, "cache"), (url, hedef) =>
            {
                log(GunlukSatiri.Indiriliyor(url));
                ortam.Indir(url, hedef, iptal);
            });

        private void IdeKapat() => ortam.SurecleriKapat(new[] { "Arduino IDE", "arduino-ide", "arduino-cli" },
            "IDE dosyaları değiştirilecek.", sor, log);

        internal void IdeOnar(CancellationToken iptal, Action<string, Action> yap)
        {
            yap("IDE kapatılıyor", IdeKapat);
            yap("Ayarlar ve önbellek yedekleniyor", AyarlariYedekle);
            if (IdeSaglam()) return;
            string msi = null;
            yap("IDE kurucusu doğrulanıyor", () => msi = Depo(iptal).Al(manifest.Bul("arduino-ide")));
            // Kaldırma ile yeniden kurma arasında iptal edilmez.
            yap("IDE yeniden kuruluyor", () => { Kaldir(); Kur(msi); });
        }

        internal void PortlariBosalt()
        {
            var portlar = sistem.Portlar().Where(p => p.Kod == 0 && p.Ad != null).ToArray();
            if (portlar.Length == 0) throw new IOException("COM portu bulunamadı. Kabloyu ve sürücüyü kontrol edin.");
            var hatalar = new List<string>();
            foreach (var port in portlar)
            {
                if (port.SorguHatasi != null) { hatalar.Add(port.SorguHatasi); continue; }
                if (string.IsNullOrEmpty(port.Sahip)) continue;
                var hata = ortam.PortSahipleriniKapat(port.Ad, sor, log);
                if (hata != null) hatalar.Add(hata);
            }
            if (hatalar.Count > 0) throw new IOException(string.Join(", ", hatalar));
        }

        private string YedekKoku()
        {
            string yol = Yollar.Yedek(ortam.KorumaliKok, DateTime.Now) + "-" + Guid.NewGuid().ToString("N");
            Yollar.BaglantiEngelle(yol);
            Directory.CreateDirectory(yol);
            return yol;
        }

        private void AyarlariYedekle()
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
                ortam.OgrenciYazmaIzniDogrula(yaml, profil.Sid);
            });
        }

        private bool HedefIdeVar() => new IdeKontrol(sistem, manifest.Bul("arduino-ide").version)
            .Calistir().Durum == Durum.Tamam;

        private bool IdeSaglam()
        {
            if (!HedefIdeVar()) return false;
            if (!etkilesimli) return true;
            if (!sor("Ayarlar sıfırlandı. Hedef sürüm kurulu. IDE’yi deneyin. Sorun sürüyorsa yeniden kurulsun mu?"))
                return true;
            IdeKapat();
            return false;
        }

        // MSI ve NSIS sessiz kurulum seçenekleri VM'de doğrulanacak.
        private const string Sessiz = " /qn /norestart";
        private const string TumKullanicilar = " ALLUSERS=1";
        private const string Nsis = "/S";

        private IEnumerable<string> IdeDizinleri() => sistem.IdeKurulumlari()
            .Where(k => !string.IsNullOrWhiteSpace(k.Dizin) && k.Surum != null).Select(k => k.Dizin);

        private void Kaldir()
        {
            var msi = ortam.SistemAraci("msiexec.exe");
            var kaldirilan = new HashSet<Guid>();
            // OrderByDescending tüm kayıtları kullanıcı MSI'larını kaldırmadan önce okur.
            // Bu işlem makine kaydını da silerse fazladan /x için 1605 (zaten kaldırılmış) kabul edilir.
            foreach (var kayit in sistem.IdeKurulumlari().Where(k => k.MsiKodu.HasValue)
                .OrderByDescending(k => k.KullaniciKapsami))
            {
                var guid = kayit.MsiKodu.Value;
                if (kaldirilan.Add(guid))
                    YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.MsiKaldir, msi, "/x " + guid.ToString("B") + Sessiz)
                    { KullaniciOturumu = kayit.KullaniciKapsami }).YenidenBaslat;
            }
            foreach (var dizin in new[] { profil.IdeKurulum, ortam.GenelIdeDizini }.Concat(IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var exe = Path.Combine(dizin, "Uninstall Arduino IDE.exe");
                if (!File.Exists(exe)) continue;
                Yollar.BaglantiEngelle(exe);
                // Yalnız korunan varsayılan Program Files yolu yükseltilmiş çalışabilir.
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.Nsis, exe, Nsis + " _?=" + dizin)
                { KullaniciOturumu = !string.Equals(dizin, ortam.GenelIdeDizini, StringComparison.OrdinalIgnoreCase) }).YenidenBaslat;
            }
        }

        private void Kur(string dosya)
        {
            using (var kilit = File.OpenRead(dosya))
            {
                PaketDeposu.Dogrula(dosya, manifest.Bul("arduino-ide").sha256);
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.MsiKur,
                    ortam.SistemAraci("msiexec.exe"), "/i \"" + dosya + "\"" + TumKullanicilar + Sessiz)).YenidenBaslat;
            }
            if (!YenidenBaslat && !HedefIdeVar()) throw new IOException("IDE kurulumu doğrulanamadı.");
        }

        private string Cli(PaketDeposu depo)
        {
            foreach (var dizin in new[] { ortam.GenelIdeDizini, profil.IdeKurulum }.Concat(IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var cli = Path.Combine(dizin, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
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
            ortam.OgrenciDiziniHazirla(yol, profil.Sid);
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

        private void CevrimdisiHazirla(string staging, YedekIslemi islem, CancellationToken iptal)
        {
            var ek = Path.Combine(ortam.PayloadDizini, "Arduino15");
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

        internal void SurucuKur(Paket paket, CancellationToken iptal, Action<string, Action> yap)
        {
            string cab = null;
            yap(paket.id + " sürücü paketi doğrulanıyor", () =>
            {
                cab = Depo(iptal).Al(paket);
                log(GunlukSatiri.Dogrulandi(cab));
            });
            yap(GunlukSatiri.Kuruluyor(paket.id), () => SurucuKur(paket, cab));
        }

        private void SurucuKur(Paket paket, string cab)
        {
            // surucu\ açılışta KorumaliDizin.Hazirla ile yalnız Yöneticiler/SYSTEM yazabilir hâle getirildi.
            var ust = Path.Combine(ortam.KorumaliKok, "surucu");
            ortam.KorumaliYolDogrula(ust);
            var gecici = Path.Combine(ust, Guid.NewGuid().ToString("N"));
            // Doğrulama ile açma arasında CAB değiştirilemesin.
            using (File.Open(cab, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                PaketDeposu.Dogrula(cab, paket.sha256);
                var yenidenBaslat = Surucu.Kur(paket, cab, gecici, komut, ortam.SistemAraci,
                    log, ortam.KorumaliYolDogrula);
                if (yenidenBaslat) YenidenBaslat = true;
                // 259 sessiz eksik kurulumu gizlemesin: INF sürücü deposunda görünmeli.
                else if (!sistem.SurucuSurumleri(paket.id).Any())
                    throw new IOException(paket.id + " sürücüsü kurulduktan sonra bulunamadı.");
            }
            log(GunlukSatiri.Kuruldu(paket.id, paket.version));
        }

        internal void KartKur(PaketKontrol kart, CancellationToken iptal, Action<string, Action> yap,
            Func<string, Stream> dizinAc)
        {
            yap("IDE kapatılıyor", IdeKapat);
            yap(kart.Ad + " kuruluyor", () =>
            {
                var islem = new YedekIslemi(profil, log);
                islem.Calistir(() => KartKur(kart.Paket, islem, iptal, dizinAc));
            });
        }

        private void KartKur(Paket paket, YedekIslemi islem, CancellationToken iptal,
            Func<string, Stream> dizinAc)
        {
            Yollar.BaglantiEngelle(profil.Arduino15);
            var depo = Depo(iptal);
            var cli = Cli(depo);
            var arsiv = depo.Al(paket);
            log(GunlukSatiri.Dogrulandi(arsiv));
            var staging = Path.Combine(profil.Arduino15, "staging", "packages");
            Dizin(profil.Arduino15);
            Dizin(staging);
            var index = manifest.Bul("deneyap:esp32").index;
            if (depo.Cevrimdisi)
            {
                CevrimdisiHazirla(staging, islem, iptal);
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
                using (var akim = dizinAc(dizin)) KartDizini.Dogrula(akim, paket);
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
                ortam.OgrenciYazmaIzniDogrula(hedef, profil.Sid);
                ortam.OgrenciYazmaIzniDogrula(Path.Combine(hedef, "boards.txt"), profil.Sid);
            }
            finally { File.Delete(Yollar.Yazilabilir(profil, yaml)); }
        }
    }
}
