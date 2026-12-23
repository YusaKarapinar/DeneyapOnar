using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace KartOnar
{
    /// <summary>
    /// Takılı karta küçük bir deneme kodu derleyip yükler ve kartın yanıtını seri porttan okur. Karttaki kod silinir;
    /// onay almak çağıranın işidir. Derleme ve yükleme öğrencinin kendi oturumunda, IDE'nin kullandığı araçlarla yapılır.
    /// </summary>
    internal sealed class KartDenemesi
    {
        internal const string Ad = "KartOnar-Deneme";

        // Hiçbir pin kullanılmaz: karta bağlı motor veya röle çalışmasın, aynı USB kimliğini taşıyan
        // kartların farklı LED pinleri sorun olmasın.
        internal const string Kod = @"// KartOnar kart denemesi. Hiçbir pini kullanmaz, gelen satırı geri gönderir.
void setup() {
  Serial.begin(115200);
  Serial.setTimeout(200);
}

void loop() {
  if (Serial.available() == 0) return;
  String satir = Serial.readStringUntil('\n');
  satir.trim();
  Serial.println(""KartOnar "" + satir);
}
";

        /// <summary>Porta soru satırını yineleyerek yazar. Yanıt süre dolmadan gelirse true, port açılamazsa IOException verir.
        /// dtr, veriyi ancak DTR hattı açıkken gönderen kartlar içindir.</summary>
        internal delegate bool SeriSoru(string port, bool dtr, string soru, string yanit, TimeSpan sinir);

        internal static readonly TimeSpan YanitSiniri = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan TurSiniri = TimeSpan.FromSeconds(5);

        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly ISistem sistem;
        private readonly IKomut komut;
        private readonly ArduinoAraclari arduino;
        private readonly SeriSoru sor;
        private readonly Action<string> adim;
        private readonly Func<TimeSpan> gecen;
        private readonly Action<TimeSpan> bekle;

        internal KartDenemesi(Profil profil, Manifest manifest, ISistem sistem, IKomut komut, IOnarimOrtami ortam,
            SeriSoru sor, Action<string> adim, Func<TimeSpan> gecen = null, Action<TimeSpan> bekle = null)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.komut = komut;
            this.sor = sor;
            this.adim = adim;
            arduino = new ArduinoAraclari(profil, manifest, sistem, ortam, adim);
            var saat = System.Diagnostics.Stopwatch.StartNew();
            this.gecen = gecen ?? (() => saat.Elapsed);
            this.bekle = bekle ?? Thread.Sleep;
        }

        private Kart KartBul(Port port) => manifest.Eslesmeler(port.Kimlik).FirstOrDefault(k => k.fqbn != null);

        private Port[] Baglilar() => sistem.Portlar()
            .Where(p => p.Kod == 0 && !string.IsNullOrEmpty(p.Ad) && KartBul(p) != null).ToArray();

        private Port PortSec(string istenen)
        {
            var bagli = Baglilar();
            if (istenen != null)
                return bagli.FirstOrDefault(p => string.Equals(p.Ad, istenen, StringComparison.OrdinalIgnoreCase)) ??
                    throw new InvalidOperationException(istenen + " portunda desteklenen kart yok.");
            if (bagli.Length == 0) throw new InvalidOperationException("Desteklenen kart takılı değil.");
            if (bagli.Length > 1)
                throw new InvalidOperationException("Birden çok kart takılı (" + string.Join(", ", bagli.Select(p => p.Ad)) +
                    "). Denenecek portu belirtin.");
            return bagli[0];
        }

        /// <summary>Başarılıysa sonuç cümlesini döndürür, değilse hangi aşamada kaldığını söyleyen hata verir.</summary>
        internal string Calistir(string istenenPort, CancellationToken iptal)
        {
            if (profil.YoneticiyeDonuldu) throw new InvalidOperationException("Hedef oturum belirlenemedi.");
            var port = PortSec(istenenPort);
            // Sahip okunamadıysa port başka bir programda açık olabilir.
            if (port.SorguHatasi != null) throw new InvalidOperationException(port.Ad + " sorgulanamadı: " + port.SorguHatasi);
            if (!string.IsNullOrEmpty(port.Sahip))
                throw new InvalidOperationException(port.Ad + " meşgul: " + port.Sahip + ". Seri monitörü kapatıp yeniden deneyin.");
            var kart = KartBul(port);
            var paket = manifest.Bul(kart.Paket);
            if (!sistem.PaketSurumleri(paket).Any())
                throw new InvalidOperationException(paket.id + " kurulu değil. Önce onu onarın.");
            var adlar = string.Join(" / ", manifest.Eslesmeler(port.Kimlik).Select(k => k.name));
            adim(port.Ad + " • " + adlar);
            var onceki = Baglilar().Select(p => p.Ad).ToArray();
            Yukle(kart, port.Ad, iptal);

            adim("Kartın yanıtı bekleniyor");
            var yanitlayan = YanitBekle(kart, port.Ad, onceki, iptal);
            if (yanitlayan == null)
                throw new InvalidOperationException("Kod yüklendi ancak karttan yanıt gelmedi. USB kablosunu çıkarıp takın ve yeniden deneyin.");
            return "Kart çalışıyor. Kod derlendi, yüklendi ve " + yanitlayan + " portundan yanıt geldi.";
        }

        private void Yukle(Kart kart, string port, CancellationToken iptal)
        {
            var depo = arduino.Depo(iptal);
            var cli = arduino.Cli(depo);
            // Dizin adı değişmez, böylece arduino-cli önceki denemenin derlemesini yeniden kullanır.
            var dizin = Path.Combine(profil.Arduino15, Ad);
            arduino.Dizin(profil.Arduino15);
            arduino.Dizin(dizin);
            // Klasördeki başka dosyalar da derlenir ve deneme kodunu değiştirebilir.
            var yabanci = Directory.EnumerateFileSystemEntries(dizin).Select(Path.GetFileName)
                .FirstOrDefault(ad => !string.Equals(ad, Ad + ".ino", StringComparison.OrdinalIgnoreCase));
            if (yabanci != null)
                throw new InvalidOperationException("Deneme klasöründe beklenmeyen öğe var: " + Path.Combine(dizin, yabanci));
            var eskiz = Yollar.Yazilabilir(profil, Path.Combine(dizin, Ad + ".ino"));
            var yaml = Yollar.Yazilabilir(profil, Path.Combine(profil.Arduino15, Guid.NewGuid().ToString("N") + ".yaml"));
            void Cli(string ad, string hata, string arg, int dakika)
            {
                iptal.ThrowIfCancellationRequested();
                adim(ad);
                try
                {
                    komut.Calistir(new KomutIstegi(KomutAraci.ArduinoCli, cli,
                        "--config-file \"" + yaml + "\" " + arg + " \"" + dizin + "\"")
                    {
                        KullaniciOturumu = true,
                        SureSiniri = TimeSpan.FromMinutes(dakika)
                    });
                }
                catch (Exception neden) when (neden is InvalidOperationException || neden is TimeoutException)
                { throw new InvalidOperationException(hata + " " + neden.Message, neden); }
            }
            try
            {
                // Yarıda kalan önceki denemenin dosyası kalmış olabilir.
                HedefKilidi.DosyaSil(eskiz);
                HedefKilidi.MetinYaz(eskiz, Kod);
                HedefKilidi.MetinYaz(yaml, Yollar.Yaml(profil, manifest.Bul("deneyap:esp32").index, depo.Cevrimdisi));
                Cli("Deneme kodu derleniyor", "Deneme kodu derlenemedi.", "compile -b " + kart.fqbn, 10);
                Cli("Deneme kodu yükleniyor", "Kod karta yüklenemedi.", "upload -b " + kart.fqbn + " -p " + port, 3);
            }
            finally
            {
                Temizle(yaml);
                Temizle(eskiz);
            }
        }

        /// <summary>Silinemeyen geçici dosya denemenin sonucunu değiştirmez, yalnız yazılır.</summary>
        private void Temizle(string dosya)
        {
            try { HedefKilidi.DosyaSil(dosya); }
            catch (Exception hata) { adim(Path.GetFileName(dosya) + " silinemedi: " + hata.Message); }
        }

        /// <summary>Yanıt veren portu, yanıt yoksa null döndürür.</summary>
        private string YanitBekle(Kart kart, string ilk, string[] onceki, CancellationToken iptal)
        {
            // Rastgele sayı, eski bir yanıtın veya açılış çıktısının başarı sayılmasını önler.
            var soru = Guid.NewGuid().ToString("N").Substring(0, 8);
            var bas = gecen();
            // Uno'nun USB çipi DTR açık olmadan karttan geleni iletmeyebilir.
            var dtr = kart.Paket == "arduino:avr";
            var port = ilk;
            while (true)
            {
                iptal.ThrowIfCancellationRequested();
                try
                {
                    if (sor(port, dtr, soru, "KartOnar " + soru, TurSiniri)) return port;
                }
                // Kart yeniden başlarken port kısa süre kaybolur.
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException) { bekle(TimeSpan.FromSeconds(1)); }
                if (gecen() - bas >= YanitSiniri) return null;
                // USB'si çipin içinde olan kart, yeni kodla başka bir port adı alabilir. Yüklemeden önce takılı olan
                // başka kart izlenmez: üzerinde önceki denemenin kodu varsa o da doğru yanıtı verir.
                var adaylar = Baglilar().Where(p => KartBul(p).fqbn == kart.fqbn).Select(p => p.Ad).ToArray();
                var yeni = adaylar.Except(onceki).ToArray();
                if (adaylar.Contains(ilk)) port = ilk;
                else if (yeni.Length == 1) port = yeni[0];
            }
        }

        internal static bool PortAdi(string ad) =>
            Regex.IsMatch(ad ?? "", @"\ACOM[1-9][0-9]{0,2}\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
