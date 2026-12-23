using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal sealed class AtolyeKutuphaneleri
    {
        private const string GeciciOnEk = "kartonar-";
        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly IKomut komut;
        private readonly ArduinoAraclari arduino;
        private readonly PaketDeposu depo;
        private readonly Action<TimeSpan> kalpAtisi;
        private readonly Action<string> log;
        private readonly CancellationToken iptal;
        private long? hazirlikMs;
        private long komutMs;
        private string not;

        internal AtolyeKutuphaneleri(Profil profil, Manifest manifest, IKomut komut, ArduinoAraclari arduino,
            CancellationToken iptal, Action<TimeSpan> kalpAtisi = null, Action<string> log = null)
        {
            this.log = log ?? (_ => { });
            this.profil = profil;
            this.manifest = manifest;
            this.komut = komut;
            this.arduino = arduino;
            this.iptal = iptal;
            depo = arduino.Depo(iptal);
            this.kalpAtisi = kalpAtisi;
        }

        // Teşhis iptal edilemez ve ilerleme göstermez. Ağdan bir şey indirmez, sınıf sunucusunu aramaz.
        internal static KutuphaneKontrol Teshis(Profil profil, Manifest manifest, ISistem sistem, IKomut komut, IOnarimOrtami ortam) =>
            new AtolyeKutuphaneleri(profil, manifest, komut,
                new ArduinoAraclari(profil, manifest, sistem, ortam, _ => { }), CancellationToken.None).Kontrol();

        internal KutuphaneKontrol Kontrol() =>
            new KutuphaneKontrol(depo.Cevrimdisi, Tara, profil.YoneticiyeDonuldu,
                () => hazirlikMs == null ? null : $"hazırlık {hazirlikMs} ms, komut {komutMs} ms", () => not);

        private string KutuphaneDizini()
        {
            var yol = Path.Combine(Yollar.Eskiz(profil), "libraries");
            Yollar.BaglantiEngelle(yol);
            return yol;
        }

        private string[] Tara()
        {
            var dizin = KutuphaneDizini();
            if (!Directory.Exists(dizin)) return manifest.kutuphaneler;
            // arduino-cli her listelemede bütün kütüphane kataloğunu okur. Hepsi klasörde bulunursa çalıştırılmaz,
            // eksik veya okunamayan varsa kararı o verir. Kurulu değilse indirilmez, klasörden okunan geçerli olur.
            var adlar = KlasordekiAdlar(dizin).ToArray();
            var eksik = manifest.kutuphaneler.Except(adlar, StringComparer.OrdinalIgnoreCase).ToArray();
            if (eksik.Length == 0) return eksik;
            var cli = arduino.KuruluCli();
            if (cli != null) return Komutlarla(cli, true, EksikleriBul);
            var okunamayan = adlar.Count(ad => ad == null);
            if (okunamayan > 0) not = $"Adı okunamayan klasör: {okunamayan}. Eksik görünen kütüphane kurulu olabilir.";
            return eksik;
        }

        // Adı okunamayan klasör için null verir.
        private static IEnumerable<string> KlasordekiAdlar(string dizin)
        {
            foreach (var klasor in new DirectoryInfo(dizin).EnumerateDirectories())
            {
                // arduino-cli de gizli klasörleri saymaz.
                if (klasor.Name.StartsWith(".", StringComparison.Ordinal)) continue;
                string ad = null;
                try
                {
                    var bilgi = new FileInfo(Path.Combine(klasor.FullName, "library.properties"));
                    if (bilgi.Exists && bilgi.Length <= 64 * 1024) ad = KutuphaneAdi(HedefKilidi.MetinOku(bilgi.FullName));
                }
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException ||
                    hata is InvalidDataException || hata is Win32Exception)
                { /* Bu kütüphane bulunmamış sayılır. */ }
                yield return ad;
            }
        }

        private static string KutuphaneAdi(string metin) =>
            metin.Split('\n').Select(s => s.Split(new[] { '=' }, 2))
                .LastOrDefault(p => p.Length == 2 && p[0].Trim() == "name")?[1].Trim();

        private delegate KomutSonucu LibKomutu(string arg);

        private string[] EksikleriBul(LibKomutu calistir) =>
            KutuphaneKontrol.Eksikler(manifest.kutuphaneler, calistir("list --json").Cikti);

        internal void Onar(Action<string, Action> yap)
        {
            if (depo.Cevrimdisi) throw new InvalidOperationException("Çevrimdışı kütüphane onarımı desteklenmiyor.");
            if (profil.YoneticiyeDonuldu) throw new InvalidOperationException("Hedef oturum belirlenemedi.");
            KutuphaneDizini();
            var cli = arduino.Cli(depo);
            Komutlarla(cli, false, calistir =>
            {
                var eksik = EksikleriBul(calistir);
                if (eksik.Length == 0) return eksik;
                bool taze = KatalogTaze();
                void Guncelle() => yap("Kütüphane dizini güncelleniyor", () => calistir("update-index"));
                if (!taze) Guncelle();
                var veri = Yollar.Yazilabilir(profil,
                    Path.Combine(profil.Arduino15, GeciciOnEk + Guid.NewGuid().ToString("N")));
                try
                {
                    string yaml = null;
                    yap("Kütüphane kataloğu hazırlanıyor", () =>
                    {
                        // Aynı anda süren başka bir onarımın dizinine dokunulmaz.
                        foreach (var kalan in Directory.GetDirectories(profil.Arduino15, GeciciOnEk + "*"))
                            if (!Yeni(Directory.GetLastWriteTimeUtc(kalan))) GeciciyiSil(kalan);
                        yaml = KucukKatalogHazirla(veri, eksik);
                    });
                    if (yaml == null && taze)
                    {
                        // Yeni inmiş dosya bozuk olabilir.
                        Guncelle();
                        yap("Kütüphane kataloğu hazırlanıyor", () => yaml = KucukKatalogHazirla(veri, eksik));
                    }
                    if (yaml != null)
                        yap(eksik.Length + " kütüphane kuruluyor", () => LibCalistir(cli, yaml,
                            "install --no-overwrite " + string.Join(" ", eksik.Select(ad => "\"" + ad + "\""))));
                    else
                        foreach (var ad in eksik)
                            yap(ad + " kuruluyor", () => calistir("install --no-overwrite \"" + ad + "\""));
                }
                finally { GeciciyiSil(veri); }
                return eksik;
            });
        }

        // arduino-cli eksik kataloğu kart kurulumunda da indirir; aynı onarımda ikinci kez indirilmez.
        private bool KatalogTaze() => Yeni(File.GetLastWriteTimeUtc(Path.Combine(profil.Arduino15, "library_index.json")));

        private static bool Yeni(DateTime yazma)
        {
            var yas = DateTime.UtcNow - yazma;
            return yas >= TimeSpan.Zero && yas < TimeSpan.FromHours(1);
        }

        /// <summary>
        /// Küçük kataloğu ve ayar dosyasını geçici dizine yazar, ayar dosyasının yolunu verir. Katalog beklenen
        /// biçimde değilse veya dizin hazırlanamazsa null döner; kütüphaneler tam katalogla tek tek kurulur.
        /// </summary>
        private string KucukKatalogHazirla(string veri, string[] adlar)
        {
            try
            {
                var tam = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, "library_index.json"));
                var katalog = HedefKilidi.Oku(tam, akim => KutuphaneKatalogu.Daralt(akim, adlar, iptal));
                // arduino-cli kataloğu data dizininden okur. Öğrencinin kataloğu değişmesin diye ayrı dizin kullanılır.
                arduino.GeciciDizin(veri);
                HedefKilidi.MetinYaz(Path.Combine(veri, "library_index.json"), katalog);
                // Boş kart dizini, kütüphane için gereksiz kart araçlarının inmesini önler. arduino-cli bulamadığı
                // discovery araçları için uyarı yazar ve kurulumu sürdürür.
                HedefKilidi.MetinYaz(Path.Combine(veri, "package_index.json"), "{\"packages\":[]}");
                var yaml = Path.Combine(veri, "arduino-cli.yaml");
                HedefKilidi.MetinYaz(yaml, Yollar.Yaml(profil, null, false, veri));
                return yaml;
            }
            catch (Exception hata) when (DosyaHatasi(hata))
            {
                log(GunlukSatiri.Bilgi("Kütüphaneler tek tek kurulacak. " + hata.Message));
                return null;
            }
        }

        private void GeciciyiSil(string dizin)
        {
            try { HedefKilidi.DizinSil(Yollar.Yazilabilir(profil, dizin)); }
            catch (Exception hata) when (DosyaHatasi(hata))
            { log("Dizin temizlenemedi " + dizin + " • " + hata.Message); }
        }

        private static bool DosyaHatasi(Exception hata) => hata is IOException ||
            hata is UnauthorizedAccessException || hata is InvalidDataException || hata is Win32Exception;

        private KomutSonucu LibCalistir(string cli, string yaml, string arg) =>
            komut.Calistir(new KomutIstegi(KomutAraci.ArduinoCli, cli, "--config-file \"" + yaml + "\" lib " + arg)
            {
                KullaniciOturumu = true,
                KalpAtisi = kalpAtisi,
                CiktiyiLogla = arg != "list --json"
            });

        // arduino-cli eksik kart ve kütüphane dizinlerini açılışta kendisi indirir. Hata verirse uyarıp sürer
        // (arduino-cli 1.6.1, commands/instances.go). agsiz bu yüzden erişilemeyen bir proxy yazar.
        private string[] Komutlarla(string cli, bool agsiz, Func<LibKomutu, string[]> islem)
        {
            var saat = Stopwatch.StartNew();
            arduino.Dizin(profil.Arduino15);
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Guid.NewGuid().ToString("N") + ".yaml"));
            KomutSonucu Calistir(string arg)
            {
                var sure = Stopwatch.StartNew();
                try { return LibCalistir(cli, yaml, arg); }
                finally { komutMs += sure.ElapsedMilliseconds; }
            }
            HedefKilidi.MetinYaz(yaml, Yollar.Yaml(profil, manifest.Bul("deneyap:esp32").index, agsiz));
            hazirlikMs = saat.ElapsedMilliseconds;
            try { return islem(Calistir); }
            finally { HedefKilidi.DosyaSil(Yollar.Yazilabilir(profil, yaml)); }
        }
    }

    public sealed class KutuphaneKontrol : IKontrol
    {
        private readonly Func<string[]> eksikleriBul;
        public KontrolBolumu Bolum => KontrolBolumu.Kurulum;
        private readonly bool cevrimdisi;
        private readonly Func<string> sureAyrintisi;
        private readonly Func<string> not;
        /// <summary>CLI hazırlığı ve komut süreleri. Komut çalışmadıysa null.</summary>
        internal string SureAyrintisi => sureAyrintisi?.Invoke();
        public bool Onarilabilir { get; }
        public string Kimlik => "kutuphaneler";
        public string Ad => "Atölye kütüphaneleri";

        public KutuphaneKontrol(bool cevrimdisi, Func<string[]> eksikleriBul, bool yoneticiyeDonuldu = false,
            Func<string> sureAyrintisi = null, Func<string> not = null)
        {
            this.not = not;
            this.sureAyrintisi = sureAyrintisi;
            this.cevrimdisi = cevrimdisi;
            Onarilabilir = !cevrimdisi && !yoneticiyeDonuldu;
            this.eksikleriBul = eksikleriBul;
        }

        public Sonuc Calistir()
        {
            if (cevrimdisi) return new Sonuc(Durum.Bilgi, "Çevrimdışı kipte kütüphane onarımı desteklenmiyor.");
            if (!Onarilabilir) return new Sonuc(Durum.Uyari, "Kütüphaneler için hedef oturum belirlenemedi.");
            var eksikler = eksikleriBul();
            return eksikler.Length == 0 ? new Sonuc(Durum.Tamam, "Atölye kütüphaneleri kurulu.")
                : new Sonuc(Durum.Hata, "Eksik: " + string.Join(", ", eksikler) + (not?.Invoke() is string ek ? " • " + ek : ""));
        }

        public void Onar(OnarimMotoru motor, CancellationToken iptal, Action<string> adim) =>
            motor.KutuphaneleriOnar(iptal, adim);

        [DataContract]
        private sealed class Liste
        {
            [DataMember(IsRequired = true)] public Kayit[] installed_libraries { get; set; }
        }

        [DataContract]
        private sealed class Kayit
        {
            [DataMember] public Kutuphane library { get; set; }
        }

        [DataContract]
        private sealed class Kutuphane
        {
            [DataMember] public string name { get; set; }
            [DataMember] public string location { get; set; }
        }

        internal static string[] Eksikler(string[] hedef, string json)
        {
            using (var akim = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var liste = (Liste)new DataContractJsonSerializer(typeof(Liste)).ReadObject(akim);
                var kurulu = (liste.installed_libraries ?? Array.Empty<Kayit>())
                    .Where(x => x.library.location == "user").Select(x => x.library.name);
                return hedef.Except(kurulu, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
    }
}
