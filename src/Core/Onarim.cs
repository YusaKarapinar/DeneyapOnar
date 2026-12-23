using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;

namespace KartOnar
{
    public interface IOnarimOrtami
    {
        string PayloadDizini { get; }
        string KorumaliKok { get; }
        string GenelIdeDizini { get; }
        SinifSunucusu Sinif { get; }
        string SistemAraci(string ad);
        void Indir(Uri url, Stream hedef, CancellationToken iptal, Action<IndirmeDurumu> bildir, long? boyut = null);
        IKapatilacakSurec[] SurecleriListele(string[] adlar);
        // İlk sahip sorgusunun hatası diğer portları engellemez. Kapatma hataları yayılır.
        string PortSahipleriniKapat(string port, Func<string, bool> sor, Action<string> log);
        void OgrenciDiziniHazirla(string yol, string sid);
        void OgrenciYazmaIzniDogrula(string yol, string sid);
        void KorumaliYolDogrula(string yol);
    }

    public sealed class OnarimMotoru
    {
        private readonly ArduinoAraclari arduino;
        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly ISistem sistem;
        private readonly IKomut komut;
        private readonly IOnarimOrtami ortam;
        private readonly Func<string, bool> sor;
        private readonly Action<string> log;
        private readonly bool etkilesimli;
        private readonly Action<TimeSpan> kalpAtisi;
        private readonly Action<IndirmeDurumu> indirme;
        public bool YenidenBaslat { get; private set; }
        // Yalnız test: üst dizinler kilitlenip denetlendikten sonra, hedef açılmadan hemen önce çağrılır.
        internal Action<string> KopyaOncesi { get; set; }

        public OnarimMotoru(Profil profil, Manifest manifest, ISistem sistem, IKomut komut,
            IOnarimOrtami ortam, Func<string, bool> sor, Action<string> log, bool etkilesimli,
            Action<IndirmeDurumu> indirme = null, Action<TimeSpan> kalpAtisi = null)
        {
            arduino = new ArduinoAraclari(profil, manifest, sistem, ortam, log, indirme);
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.komut = komut;
            this.ortam = ortam;
            this.sor = sor;
            this.log = log;
            this.etkilesimli = etkilesimli;
            this.indirme = indirme;
            this.kalpAtisi = kalpAtisi;
        }

        public void Calistir(IKontrol kontrol, CancellationToken iptal, Action<string> adim)
            => kontrol.Onar(this, iptal, adim);

        private static Action<string, Action> AdimYurutucu(CancellationToken iptal, Action<string> adim) =>
            (ad, eylem) =>
            {
                iptal.ThrowIfCancellationRequested();
                adim(ad);
                var sure = System.Diagnostics.Stopwatch.StartNew();
                try { eylem(); }
                finally { adim(ad + " • " + sure.ElapsedMilliseconds + " ms"); }
            };

        private void IdeKapat() => SurecKapatma.Kapat(ortam.SurecleriListele(new[] { "Arduino IDE", "arduino-ide", "arduino-cli" }),
            "IDE dosyaları değiştirilecek.", sor, log);

        internal void IdeOnar(CancellationToken iptal, Action<string> adim)
        {
            var yap = AdimYurutucu(iptal, adim);
            yap("IDE kapatılıyor", IdeKapat);
            yap("Ayarlar ve önbellek yedekleniyor", AyarlariYedekle);
            if (IdeSaglam()) return;
            string msi = null;
            yap("IDE kurucusu doğrulanıyor", () => msi = arduino.Depo(iptal).Al(manifest.Bul("arduino-ide")));
            // Kaldırma ile yeniden kurma arasında iptal edilmez.
            yap("IDE yeniden kuruluyor", () => { Kaldir(); Kur(msi); });
        }

        internal void PortlariBosalt(CancellationToken iptal, Action<string> adim) =>
            AdimYurutucu(iptal, adim)("Seri portlar kontrol ediliyor", PortlariBosalt);

        private void PortlariBosalt()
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
                arduino.Dizin(ayar);
                var yaml = Yollar.Yazilabilir(profil, Path.Combine(ayar, "arduino-cli.yaml"));
                HedefKilidi.MetinYaz(yaml, "board_manager:\n  additional_urls:\n    - " + manifest.Bul("deneyap:esp32").index + Environment.NewLine);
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

        private const string Sessiz = " /qn /norestart";
        private const string TumKullanicilar = " ALLUSERS=1";
        private const string Nsis = "/S";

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
                    { KalpAtisi = kalpAtisi, KullaniciOturumu = kayit.KullaniciKapsami }).YenidenBaslat;
            }
            foreach (var dizin in new[] { profil.IdeKurulum, ortam.GenelIdeDizini }.Concat(arduino.IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var exe = Path.Combine(dizin, "Uninstall Arduino IDE.exe");
                if (!File.Exists(exe)) continue;
                Yollar.BaglantiEngelle(exe);
                // Yalnız korunan varsayılan Program Files yolu yükseltilmiş çalışabilir.
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.Nsis, exe, Nsis + " _?=" + dizin)
                { KalpAtisi = kalpAtisi, KullaniciOturumu = !string.Equals(dizin, ortam.GenelIdeDizini, StringComparison.OrdinalIgnoreCase) }).YenidenBaslat;
            }
        }

        private void Kur(string dosya)
        {
            using (var kilit = File.OpenRead(dosya))
            {
                PaketDeposu.Dogrula(dosya, manifest.Bul("arduino-ide").sha256);
                YenidenBaslat |= komut.Calistir(new KomutIstegi(KomutAraci.MsiKur,
                    ortam.SistemAraci("msiexec.exe"), "/i \"" + dosya + "\"" + TumKullanicilar + Sessiz)
                { KalpAtisi = kalpAtisi }).YenidenBaslat;
            }
            if (!YenidenBaslat && !HedefIdeVar()) throw new IOException("IDE kurulumu doğrulanamadı.");
        }

        internal void KutuphaneleriOnar(CancellationToken iptal, Action<string> adim) =>
            new AtolyeKutuphaneleri(profil, manifest, komut, arduino, iptal, kalpAtisi, log)
                .Onar(AdimYurutucu(iptal, adim));

        private void Kopyala(string kaynak, string hedef, string sha, YedekIslemi islem)
        {
            Yollar.BaglantiEngelle(kaynak);
            Yollar.Yazilabilir(profil, hedef);
            using (var kilit = new HedefKilidi(hedef))
            {
                PaketDeposu.Dogrula(kaynak, sha);
                if (File.Exists(hedef))
                {
                    try { PaketDeposu.Dogrula(hedef, sha); return; }
                    catch (InvalidDataException) { islem.Al(hedef, Path.Combine(YedekKoku(), Path.GetFileName(hedef))); }
                }
                kilit.Kopyala(kaynak, sha, KopyaOncesi);
            }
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

        internal void SurucuKur(Paket paket, CancellationToken iptal, Action<string> adim)
        {
            var yap = AdimYurutucu(iptal, adim);
            string cab = null;
            yap(paket.id + " sürücü paketi doğrulanıyor", () =>
            {
                cab = arduino.Depo(iptal).Al(paket);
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
                    log, ortam.KorumaliYolDogrula, kalpAtisi);
                if (yenidenBaslat) YenidenBaslat = true;
                // 259 sessiz eksik kurulumu gizlemesin: INF sürücü deposunda görünmeli.
                else if (!sistem.SurucuSurumleri(paket.id).Any())
                    throw new IOException(paket.id + " sürücüsü kurulduktan sonra bulunamadı.");
            }
            log(GunlukSatiri.Kuruldu(paket.id, paket.version));
        }

        internal void KartKur(Paket paket, CancellationToken iptal, Action<string> adim,
            Func<string, Stream> dizinAc = null)
        {
            var yap = AdimYurutucu(iptal, adim);
            yap("IDE kapatılıyor", IdeKapat);
            yap(paket.id + " kuruluyor", () =>
            {
                var islem = new YedekIslemi(profil, log);
                islem.Calistir(() => KartKur(paket, islem, iptal, dizinAc ?? File.OpenRead));
            });
        }

        // Deneyap dizini bazı araçları Arduino'nun ana dizininden ister.
        private KartDizini AnaDizin(Paket paket)
        {
            if (paket.id != "deneyap:esp32") return null;
            var yol = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, "package_index.json"));
            if (!File.Exists(yol)) return null;
            using (var akim = File.OpenRead(yol)) return KartDizini.Oku(akim, manifest.Bul("arduino:avr"));
        }

        // arduino-cli staging'de özeti tutan arşivi yeniden indirmez, tutmayanı silip indirir
        // (arduino-cli 1.6.1, internal/arduino/resources/download.go). Buradaki eksik kurulumu bozmaz.
        private void AraclariSiniftanAl(KartDizini kart, Paket paket, string staging, YedekIslemi islem, CancellationToken iptal)
        {
            if (!ortam.Sinif.Var(iptal)) return;
            try
            {
                if (!kart.Guvenilir) log(GunlukSatiri.SiniftanAlinamadi("kart araçları", "Kart dizini manifestteki özetle uyuşmuyor."));
                var ana = AnaDizin(paket);
                if (kart.Guvenilir && ana?.Guvenilir == false)
                    log(GunlukSatiri.SiniftanAlinamadi("kart araçları", "package_index.json manifestteki özetle uyuşmuyor."));
                foreach (var arac in kart.GerekenAraclar(ana, manifest.builtinTools))
                {
                    iptal.ThrowIfCancellationRequested();
                    if (Directory.Exists(Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, arac.Dizin)))) continue;
                    var hedef = Yollar.Yazilabilir(profil, Path.Combine(staging, arac.Dosya));
                    if (File.Exists(hedef))
                    {
                        try { PaketDeposu.Dogrula(hedef, arac.Sha); continue; }
                        catch (InvalidDataException) { /* Kopyala eski dosyayı yedeğe alır. */ }
                    }
                    var gecici = Path.Combine(ortam.KorumaliKok, "cache", Guid.NewGuid().ToString("N") + ".part");
                    Yollar.BaglantiEngelle(gecici);
                    try
                    {
                        if (!arduino.Kaynak.SiniftanAl(arac.Dosya, arac.Sha, arac.Boyut, gecici, iptal)) continue;
                        Kopyala(gecici, hedef, arac.Sha, islem);
                        log(GunlukSatiri.Dogrulandi(hedef));
                    }
                    finally { File.Delete(gecici); }
                }
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                hata is InvalidDataException || hata is System.Runtime.Serialization.SerializationException)
            {
                log(GunlukSatiri.SiniftanAlinamadi("kart araçları", hata.Message));
            }
        }

        private Action<TimeSpan> KartIlerlemesi(string staging, KartDizini kart, Paket paket)
        {
            if (indirme == null) return kalpAtisi;
            try
            {
                var baslangic = KartIlerlemesiOlcumu.Dosyalar(staging);
                var toplam = kart.BeklenenBoyut(baslangic);
                if (!toplam.HasValue && AnaDizin(paket) is KartDizini ana) toplam = kart.BeklenenBoyut(baslangic, ana);
                var olcum = new KartIlerlemesiOlcumu(baslangic, toplam);
                return sure =>
                {
                    var durum = olcum.Olc(staging, sure);
                    if (durum.HasValue) indirme(durum.Value);
                    else kalpAtisi?.Invoke(sure);
                };
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                hata is InvalidDataException || hata is System.Runtime.Serialization.SerializationException)
            {
                return kalpAtisi;
            }
        }

        // Önceki adım dizinleri indirdiyse ve ikisi de manifestteki özetle aynıysa yeniden indirilmez.
        private bool KartDizinleriGuncel() => manifest.packages.Where(p => p.index != null).All(p =>
        {
            var yol = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Path.GetFileName(new Uri(p.index).AbsolutePath)));
            if (!File.Exists(yol)) return false;
            try
            {
                using (var akim = File.OpenRead(yol)) return KartDizini.Oku(akim, p).Guvenilir;
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                hata is System.Runtime.Serialization.SerializationException)
            { return false; }
        });

        // arduino-cli dizini bulunan aracı kurulu sayar (1.6.1, commands/service_platform_install.go), boş olsa da indirmez.
        // Böylece yalnız Deneyap Kart G'nin derleyicisi ve hata ayıklama araçları inmez.
        private void AraclariAtla(KartDizini kart)
        {
            try
            {
                foreach (var dizin in kart.AtlananDizinler()) arduino.AltDizin(Path.Combine(profil.Arduino15, dizin));
            }
            catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                hata is InvalidDataException || hata is System.ComponentModel.Win32Exception)
            {
                log(GunlukSatiri.Bilgi("Kullanılmayan kart araçları da kurulacak. " + hata.Message));
            }
        }

        private void KartKur(Paket paket, YedekIslemi islem, CancellationToken iptal,
            Func<string, Stream> dizinAc)
        {
            Yollar.BaglantiEngelle(profil.Arduino15);
            var depo = arduino.Depo(iptal);
            var cli = arduino.Cli(depo);
            var arsiv = depo.Al(paket);
            log(GunlukSatiri.Dogrulandi(arsiv));
            var staging = Path.Combine(profil.Arduino15, "staging", "packages");
            arduino.Dizin(profil.Arduino15);
            arduino.Dizin(staging);
            var index = manifest.Bul("deneyap:esp32").index;
            if (depo.Cevrimdisi)
            {
                CevrimdisiHazirla(staging, islem, iptal);
                index = new Uri(Path.Combine(profil.Arduino15, Path.GetFileName(new Uri(index).AbsolutePath))).AbsoluteUri;
            }
            Kopyala(arsiv, Path.Combine(staging, Path.GetFileName(arsiv)), paket.sha256, islem);
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Guid.NewGuid().ToString("N") + ".yaml"));
            HedefKilidi.MetinYaz(yaml, Yollar.Yaml(profil, index, depo.Cevrimdisi));
            try
            {
                var arg = "--config-file \"" + yaml + "\" core ";
                if (!depo.Cevrimdisi && !KartDizinleriGuncel())
                    komut.Calistir(new KomutIstegi(KomutAraci.ArduinoCli, cli, arg + "update-index") { KalpAtisi = kalpAtisi, KullaniciOturumu = true });
                iptal.ThrowIfCancellationRequested();
                var dizin = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15,
                    Path.GetFileName(new Uri(paket.index).AbsolutePath)));
                KartDizini kart;
                using (var akim = dizinAc(dizin)) kart = KartDizini.Dogrula(akim, paket);
                AraclariAtla(kart);
                if (!depo.Cevrimdisi) AraclariSiniftanAl(kart, paket, staging, islem, iptal);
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
                {
                    KalpAtisi = depo.Cevrimdisi ? kalpAtisi : KartIlerlemesi(staging, kart, paket),
                    KullaniciOturumu = true
                });
                if (!sistem.PaketSurumleri(paket).Contains(paket.version)) throw new IOException("Kart kurulumu doğrulanamadı.");
                ortam.OgrenciYazmaIzniDogrula(hedef, profil.Sid);
                ortam.OgrenciYazmaIzniDogrula(Path.Combine(hedef, "boards.txt"), profil.Sid);
            }
            finally { HedefKilidi.DosyaSil(Yollar.Yazilabilir(profil, yaml)); }
        }
    }
}
