using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace KartOnar
{
    public sealed class AtolyeKimligiTests : IDisposable, ILogAktarici
    {
        private const string Kimlik = "0123456789abcdef0123456789abcdef";
        private const string Url = "https://ornek.trycloudflare.com";
        private static readonly DateTimeOffset Bitis = DateTimeOffset.FromUnixTimeSeconds(1798000000);
        // scripts/test_baglan.py aynı satırı çözer; biçim değişirse iki taraf birlikte güncellenir.
        private const string Duyuru = "KartOnar/1 12 " + Kimlik + " 1798000000 UEMtMDc w5bEn3JlbmNp";

        private readonly string dizin = Directory.CreateTempSubdirectory().FullName;
        private readonly string yol;
        private byte[] giden;

        public AtolyeKimligiTests() => yol = Path.Combine(dizin, "atolye.txt");
        public void Dispose() => Directory.Delete(dizin, true);

        public string KokAdres => "https://ornek.test";
        public string Gonder(byte[] json)
        {
            giden = json;
            return "{\"kod\":\"K7M2QX\",\"url\":\"https://ornek.test/log/K7M2QX\",\"silinme\":\"2027-01-01T00:00:00Z\"}";
        }

        private AtolyeDosyasi Dosya(Action<string> dogrula = null) => new(yol, dogrula ?? (_ => { }));

        [Theory]
        [InlineData("1", 1)]
        [InlineData(" 07 ", 7)]
        [InlineData("999", 999)]
        [InlineData("0", null)]
        [InlineData("000", null)]
        [InlineData("1000", null)]
        [InlineData("-1", null)]
        [InlineData("1.5", null)]
        [InlineData("١٢", null)]
        [InlineData("", null)]
        [InlineData(null, null)]
        public void NumaraSinirlari(string metin, int? beklenen) =>
            Assert.Equal(beklenen, AtolyeBilgisi.NumaraCoz(metin));

        [Fact]
        public void KimlikVeNumaraBirKezYazilir()
        {
            Assert.Null(Dosya().Oku().Kimlik);
            var ilk = Dosya().KimlikHazirla();
            Assert.Null(ilk.Numara);
            Assert.True(AtolyeBilgisi.KimlikGecerli(ilk.Kimlik));
            Assert.Equal(ilk.Kimlik, Dosya().KimlikHazirla().Kimlik);

            Dosya().NumaraYaz(12);
            Assert.Throws<InvalidOperationException>(() => Dosya().NumaraYaz(13));
            Assert.Throws<InvalidOperationException>(() => Dosya().NumaraYaz(12));
            var son = Dosya().KimlikHazirla();
            Assert.Equal((12, ilk.Kimlik), (son.Numara, son.Kimlik));
            Assert.Equal("PC 12 · Kimlik " + ilk.Kimlik.Substring(0, 8), son.Metin);
            Assert.Equal(new[] { yol }, Directory.GetFiles(dizin));
            Assert.Throws<ArgumentOutOfRangeException>(() => Dosya().NumaraYaz(1000));
        }

        [Theory]
        [InlineData("çöp")]
        [InlineData("NUMARA 1000\nKIMLIK kisa")]
        [InlineData("")]
        public void BozukDosyaNumaraGirDurumunaDoner(string icerik)
        {
            File.WriteAllText(yol, icerik);
            Assert.Equal("", Dosya().Oku().Metin);
            Assert.Equal(5, Dosya().NumaraYaz(5).Numara);
            Assert.NotNull(Dosya().Oku().Kimlik);
        }

        [Fact]
        public void BozukNumaraKimligiKaybettirmez()
        {
            File.WriteAllText(yol, "KIMLIK " + Kimlik + "\nNUMARA on iki");
            var bilgi = Dosya().Oku();
            Assert.Null(bilgi.Numara);
            Assert.Equal(Kimlik, bilgi.Kimlik);
        }

        [Fact]
        public void GuvenilmeyenDosyaYokSayilirVeYenidenOlusturulur()
        {
            File.WriteAllText(yol, "KIMLIK " + Kimlik + "\nNUMARA 12");
            var dosya = Dosya(_ => throw new UnauthorizedAccessException());
            Assert.Null(dosya.Oku().Numara);
            Assert.NotEqual(Kimlik, dosya.KimlikHazirla().Kimlik);
        }

        [Fact]
        public void GeciciOkumaHatasiKaydiEzmez()
        {
            var icerik = "KIMLIK " + Kimlik + "\nNUMARA 12";
            File.WriteAllText(yol, icerik);
            var dosya = Dosya(_ => throw new IOException());
            Assert.Null(dosya.Oku().Numara);
            Assert.Throws<IOException>(dosya.KimlikHazirla);
            Assert.Throws<IOException>(() => dosya.NumaraYaz(3));
            Assert.Equal(icerik, File.ReadAllText(yol));
        }

        [Fact]
        public void DuyuruBicimi()
        {
            var atolye = new AtolyeBilgisi(12, Kimlik);
            Assert.Equal(Duyuru, AtolyeDuyurusu.Olustur(atolye, "PC-07", @"PC-07\Öğrenci", Bitis));
            Assert.StartsWith("KartOnar/1 - " + Kimlik,
                AtolyeDuyurusu.Olustur(new AtolyeBilgisi(null, Kimlik), "PC", "a", Bitis));
            Assert.Null(AtolyeDuyurusu.Olustur(AtolyeBilgisi.Bos, "PC", "a", Bitis));
            Assert.Null(AtolyeDuyurusu.Olustur(atolye, "PC", new string('a', 200), Bitis));
        }

        [Fact]
        public void DuyuruAyarinBasindaBirKezBulunur()
        {
            var ayar = UzakDestek.Ayarla("Port 22\nVersionAddendum okul\nMatch User a\n  X11Forwarding no\n");
            var ilk = AtolyeDuyurusu.Ekle(ayar, "KartOnar/1 eski");
            var son = AtolyeDuyurusu.Ekle(UzakDestek.Ayarla(ilk), Duyuru);
            Assert.StartsWith("VersionAddendum " + Duyuru + "\r\n", son);
            Assert.DoesNotContain("eski", son);
            Assert.Contains("VersionAddendum okul", son);
            Assert.Equal(ayar, AtolyeDuyurusu.Ekle(son, null));
        }

        [Fact]
        public void DestekAcilincaDuyuruYapilandirmayaGirer()
        {
            var ortam = new DestekTests.SahteSsh();
            DateTimeOffset? bitis = null;
            new UzakDestek(ortam, _ => { }, () => Bitis.AddHours(-2), duyuru: b => { bitis = b; return Duyuru; }).Ac();
            Assert.Equal(Bitis, bitis);
            Assert.StartsWith("VersionAddendum " + Duyuru, ortam.YazilanAyar);
        }

        [Fact]
        public void TunelKaydiNumaraKimlikVeBitisTasir()
        {
            var paket = Tunel.Olustur("PC", Url, @"PC\a", new AtolyeBilgisi(12, Kimlik), Bitis.LocalDateTime);
            Tunel.KodAl(this, paket);
            var giden = LogGonderimi.Oku<LogPaketi>(this.giden);
            Assert.Equal((12, Kimlik, 1798000000L), (giden.numara, giden.kimlik, giden.bitis));
            Assert.Equal(Tunel.Olustur("PC", Url, @"PC\a").log, giden.log);
            Assert.Contains("\"numara\":12", Encoding.UTF8.GetString(this.giden));
        }

        [Fact]
        public async Task OturumTunelKaydinaAtolyeBilgisiniEkler()
        {
            var simdi = new DateTime(2026, 1, 1);
            var ortam = new DestekTests.SahteSsh();
            ortam.Anlik.HizmetAcik = true;
            ortam.Anlik.Bitis = simdi.AddHours(1);
            ortam.Anlik.TunelAdresi = Url;
            using var oturum = new UzakDestekOturumu(_ => ortam, _ => { }, Array.Empty<TcpConnectionInformation>,
                () => this, () => @"PC\a", yol, atolye: () => new AtolyeBilgisi(7, Kimlik));
            await oturum.Yenile(simdi);
            await oturum.KodIslemi;
            var kayit = LogGonderimi.Oku<LogPaketi>(giden);
            Assert.Equal((7, Kimlik), (kayit.numara, kayit.kimlik));
            Assert.Equal(new DateTimeOffset(DateTime.SpecifyKind(simdi.AddHours(1), DateTimeKind.Local)).ToUnixTimeSeconds(), kayit.bitis);
        }

        [Fact]
        public void GonderilenGunlukBilgiyiTasirHamGunlukTasimaz()
        {
            Directory.CreateDirectory(Path.Combine(dizin, "logs"));
            Directory.CreateDirectory(Path.Combine(dizin, "kuyruk"));
            using var ortam = new OturumTests.SahteOrtam();
            var oturum = new Oturum(ortam);
            oturum.CalismaDiziniHazirla(true);
            oturum.Tara();
            var aktarim = new LogAktarimi(oturum, this, dizin, () => throw new InvalidOperationException(),
                new AtolyeBilgisi(12, Kimlik));
            // Kırpılan kopya da alanları korur.
            foreach (var metin in new[] { "kısa", new string('ş', 600000) })
            {
                var paket = LogGonderimi.Oku<LogPaketi>(Encoding.UTF8.GetBytes(aktarim.Onizle(metin).Icerik));
                Assert.Equal((12, Kimlik), (paket.numara, paket.kimlik));
                Assert.DoesNotContain(Kimlik, paket.log);
            }
            Assert.Contains("atölye numarası ve kurulum kimliği", aktarim.Onizle("kısa").Ozet(KokAdres));
            aktarim.Gonder(oturum.LogMetni);
            Assert.DoesNotContain(Kimlik, oturum.LogMetni);
            Assert.DoesNotContain("PC 12", oturum.LogMetni);
        }
    }
}
