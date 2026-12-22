using System;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace KartOnar
{
    public class CanliGunlukTests
    {
        [Theory]
        [InlineData("port", "COM portu", "Kart takılı değil.", PortKontrol.KartYok, true)]
        [InlineData("port", "Bağlantı", "Aygıt bulunamadı.", PortKontrol.KartYok, true)]
        [InlineData("port", "COM portu", "Kart takılı değil. Port atlandı.", "Başka neden", false)]
        [InlineData("usb", "COM portu", "Kart takılı değil.", PortKontrol.KartYok, false)]
        public void KartBeklemeKimlikVeAtlamaNedenineBaglidir(string kimlik, string ad, string mesaj, string neden, bool bekler)
        {
            var satir = new TeshisSatiri(ad, new Sonuc(Durum.Hata, mesaj, neden), kimlik: kimlik);
            var log = new CanliGunluk(ogrenci: true);
            log.Ekle(new OturumLogu("2026-01-01T10:00:00 PC\n", new[] { satir }));
            var ozet = log.YeniOzet();
            Assert.Equal(bekler, ozet.Contains("USB bağlantısı bekleniyor"));
            Assert.Equal(!bekler, ozet.Contains("✕ " + ad));
            Assert.Equal(bekler, new TeshisGorunumu(new[] { satir }).Satirlar.Length == 0);
            var ekran = new CanliGunluk(ogrenci: true);
            ekran.EkranaEkle(new OturumLogu("", new[] { satir }));
            Assert.Equal(!bekler, ekran.YeniOzet()?.Contains("✕ " + ad) == true);
        }

        [Theory]
        [InlineData(UzakDestek.BekleyenKurulum, true)]
        [InlineData(UzakDestek.BekleyenKurulum, false)]
        [InlineData("Uzak destek işlemi başarısız. " + UzakDestek.BekleyenKurulum, false)]
        [InlineData("Hata Windows başka bir kurulum yapıyor, yeniden başlatın.", false)]
        [InlineData("Kurulum tamamlanamadı. Bilgisayarı yeniden başlatın.", false)]
        public void YenidenBaslatmaOnerisiDestekHatasiniGizlemez(string mesaj, bool hata)
        {
            var log = new CanliGunluk();
            log.Ekle("Uzak destek açılıyor…");
            log.Ekle(mesaj, hata);
            var ozet = log.YeniOzet();
            Assert.Contains("✕", ozet);
            Assert.Contains("yeniden başlatın", ozet);
            Assert.DoesNotContain("⟳", ozet);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TekKayittakiCokSatirliHataBirKezOzetlenir(bool onarimHatasi)
        {
            var log = new CanliGunluk();
            const string mesaj = "Hata • CLI başarısız\r\nException: ayrıntı\nUSB | Hata | bağlantı yok";
            log.Ekle(mesaj, onarimHatasi);
            Assert.Equal(1, log.YeniOzet().Split('✕').Length - 1);
            Assert.Equal(mesaj + Environment.NewLine, log.ToString());
            log.Ekle("Hata ikinci kayıt");
            Assert.Equal(2, log.YeniOzet().Split('✕').Length - 1);
        }

        [Fact]
        public void PaketlerBagimsizBirlesirVeHamVeriKorunur()
        {
            var log = new CanliGunluk();
            var ilk = "2026-01-01T10:20:01 İndiriliyor https://ornek/CH340.cab?x=1";
            log.Ekle(ilk);
            log.Sonraki(3);
            log.Ekle("İndiriliyor https://site/CP210x.cab");
            log.Ekle(@"2026-01-01T10:20:04 SHA256 doğrulandı C:\cache\CH340.cab");
            var ozet = log.YeniOzet();
            Assert.Contains("10:20  ✓ CH340 sürücüsü indirildi ve doğrulandı  ·  3 sn", ozet);
            Assert.Contains("⟳ CP210x sürücüsü indiriliyor", ozet);
            Assert.DoesNotContain("CH340 sürücüsü indiriliyor", ozet);
            Assert.StartsWith(ilk + Environment.NewLine, log.ToString());
            Assert.Null(log.YeniOzet());
        }

        private static IndirmeDurumu Indirilen(long alinan, int sn, bool son = false) =>
            new IndirmeDurumu(alinan, 56000000, TimeSpan.FromSeconds(sn), son);

        private static readonly DateTime Baslangic = new DateTime(2026, 1, 1, 10, 20, 0);

        [Fact]
        public void IndirmeTekSatirdaGuncellenirVeDogrulanincaBiter()
        {
            var log = new CanliGunluk();
            log.Adlandir(Manifest.Oku());
            var url = Manifest.Oku().Bul("cloudflared").url;
            log.Ekle("2026-01-01T10:20:00 İndiriliyor " + url);
            var ham = log.ToString();
            log.Indirme(Indirilen(14000000, 2), Baslangic.AddSeconds(2));
            log.Indirme(Indirilen(28000000, 4), Baslangic.AddSeconds(4));
            Assert.Equal("10:20  ⟳ cloudflared indiriliyor · 28 MB / 56 MB · %50 · 7 MB/sn · ~4 sn kaldı", log.YeniOzet());
            log.Indirme(Indirilen(56000000, 8, son: true), Baslangic.AddSeconds(8));
            Assert.Equal("10:20  ✓ cloudflared indirildi  ·  8 sn", log.YeniOzet());
            Assert.Equal(ham, log.ToString());
            log.Ekle("2026-01-01T10:20:09 SHA256 doğrulandı " + url);
            Assert.Equal("10:20  ✓ cloudflared indirildi ve doğrulandı  ·  9 sn", log.YeniOzet());

            // Adı bilinmeyen sonraki indirme biten paketin satırını ezmez.
            log.Indirme(Indirilen(14000000, 2), Baslangic.AddSeconds(12));
            Assert.Contains("✓ cloudflared indirildi ve doğrulandı", log.YeniOzet());
            log.Indirme(Indirilen(28000000, 4), Baslangic.AddSeconds(14));
            Assert.Contains("⟳ Paket dosyaları indiriliyor · 28 MB", log.YeniOzet());
        }

        [Theory]
        [InlineData("Yerel ağ SSH açık · Tünel açılamadı. Uzak sunucu hatası", "⚠ Tünel açılamadı")]
        [InlineData("Hata: bağlantı kesildi", "✕ İşlem tamamlanamadı")]
        [InlineData("Uzak destek kapatıldı.", "✓ Uzak destek kapatıldı")]
        public void YaridaKalanIndirmeAsiliKalmaz(string satir, string beklenen)
        {
            var log = new CanliGunluk(Manifest.Oku());
            log.Ekle("İndiriliyor " + Manifest.Oku().Bul("cloudflared").url);
            log.Indirme(Indirilen(14000000, 2), Baslangic);
            log.Ekle(satir);
            var ozet = log.YeniOzet();
            Assert.DoesNotContain("⟳", ozet);
            Assert.Contains("– cloudflared indirmesi sona erdi", ozet);
            Assert.Contains(beklenen, ozet);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void IptalEdilenIndirmeTeshisleKapanir(bool ozetle)
        {
            var log = new CanliGunluk();
            log.Indirme(Indirilen(14000000, 2), Baslangic);
            log.Ekle(new OturumLogu("", new TeshisSatiri[0], ozetle));
            Assert.Equal("10:20  – Paket dosyaları indirmesi sona erdi", log.YeniOzet());
        }

        [Fact]
        public void DestekOlaylariVeTekrarlananEgitmenBaglantisiTekSatirdaToplanir()
        {
            var log = new CanliGunluk();
            log.Ekle("2026-01-01T10:20:00 " + GunlukSatiri.DestekKodu("K7M2QX"));
            log.Ekle("2026-01-01T10:20:01 " + GunlukSatiri.EgitmenBaglandi);
            log.Ekle("2026-01-01T10:20:07 " + GunlukSatiri.EgitmenAyrildi);
            log.Ekle("2026-01-01T10:21:00 " + GunlukSatiri.EgitmenBaglandi);
            log.Ekle("2026-01-01T10:24:10 " + GunlukSatiri.EgitmenAyrildi);
            log.Ekle("2026-01-01T10:25:00 " + GunlukSatiri.LogGonderildi("6453JN"));
            log.Ekle("2026-01-01T10:26:00 " + GunlukSatiri.LogKuyrukta);
            log.Ekle("2026-01-01T10:27:00 " + GunlukSatiri.DestekKoduYok("Timeout"));
            Assert.Equal(new[]
            {
                "10:20  ✓ Destek kodu alındı: K7M2QX",
                "10:24  ✓ Eğitmen 2 kez bağlandı",
                "10:25  ✓ Log gönderildi: 6453JN",
                "10:26  ⚠ Log gönderilemedi, kuyruğa alındı.",
                "10:27  ⚠ Destek kodu alınamadı, tünel adresi kullanılabilir (Timeout)."
            }, log.YeniOzet().Split(new[] { Environment.NewLine }, StringSplitOptions.None));
            // Ham logda her bağlantı ayrı kalır.
            Assert.Equal(2, log.ToString().Split(new[] { GunlukSatiri.EgitmenBaglandi }, StringSplitOptions.None).Length - 1);
            Assert.Equal(2, log.ToString().Split(new[] { GunlukSatiri.EgitmenAyrildi }, StringSplitOptions.None).Length - 1);
        }

        [Fact]
        public void KurulumYalnizDogrulanincaBiter()
        {
            var log = new CanliGunluk(Manifest.Oku());
            var paket = Manifest.Oku().Bul("CH340");
            log.Ekle("İndiriliyor " + paket.url);
            log.Ekle("SHA256 doğrulandı " + paket.url);
            log.Ekle(@"C:\Windows\System32\expand.exe -F:* x");
            Assert.Contains("CH340 sürücüsü hazırlanıyor", log.YeniOzet());
            log.Ekle(@"C:\Windows\System32\pnputil.exe /add-driver x");
            log.Ekle(KomutPolitikasi.BitisLogu(new KomutIstegi(KomutAraci.Pnputil, @"C:\Windows\System32\pnputil.exe", "/add-driver x"), 0, 45));
            var ara = log.YeniOzet();
            Assert.Contains("⟳ CH340 sürücüsü Windows’a kuruluyor", ara);
            Assert.DoesNotContain("hazırlanıyor", ara);
            log.Ekle("CH340 sürücüsü 3.8 kuruldu.");
            var son = log.YeniOzet();
            Assert.Contains("✓ CH340 sürücüsü kuruldu", son);
            Assert.DoesNotContain("⟳", son);
        }

        [Fact]
        public void CokSatirliTeshisVeHatalarOneriIcerir()
        {
            var log = new CanliGunluk();
            log.Ekle("2026-01-01T09:01:00 PC\\profil\r\nIDE | Tamam | yol\r\nUSB | Uyari | Kart takılı değil.");
            log.Ekle("FileNotFoundException: Arduino IDE.exe");
            var ozet = log.YeniOzet();
            Assert.Contains("09:01  ✓ IDE hazır", ozet);
            Assert.Contains("⚠ USB", ozet);
            Assert.Contains("yeniden bağlayın", ozet);
            Assert.Contains("✕", ozet);
            Assert.Contains("Arduino IDE’yi yükleyip", ozet);
            Assert.DoesNotContain("profil", ozet);
        }

        [Fact]
        public async Task EszamanliYazilanUzunKayitlarEksiksizAktarilir()
        {
            var log = new CanliGunluk();
            var satir = new string('x', 8191) + "🔧";
            var yazma = Task.Run(() => Parallel.For(0, 32, i => log.Ekle(satir + i)));
            var ekran = new StringBuilder();
            do
            {
                ekran.Append(log.Sonraki(8192));
                await Task.Yield();
            } while (!yazma.IsCompleted);
            await yazma;
            string parca;
            while ((parca = log.Sonraki(8192)).Length > 0) ekran.Append(parca);
            Assert.Equal(log.ToString(), ekran.ToString());
            var satirlar = ekran.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(32, satirlar.Length);
            for (int i = 0; i < 32; i++) Assert.Contains(satir + i, satirlar);
        }

        [Fact]
        public void ParcalarSiraliVeTekilKopyaEksiksiz()
        {
            var log = new CanliGunluk();
            log.Ekle("ab🔧cd\r\nef");
            Assert.Equal("ab", log.Sonraki(3));
            Assert.Equal("🔧cd", log.Sonraki(5));
            Assert.Equal("\r\nef" + Environment.NewLine, log.Sonraki(100));
            Assert.Empty(log.Sonraki(100));
            log.Ekle("son");
            Assert.Equal("son" + Environment.NewLine, log.Sonraki(100));
            Assert.Equal("ab🔧cd\r\nef" + Environment.NewLine + "son" + Environment.NewLine, log.ToString());
        }

        [Fact]
        public void NsisZamanAsimiEksikIdeOnerisiUretmez()
        {
            var istek = new KomutIstegi(KomutAraci.Nsis, @"C:\Program Files\Arduino IDE\Uninstall Arduino IDE.exe", "/S");
            var mesaj = KomutPolitikasi.ZamanAsimiMesaji(istek);
            Assert.Equal("NSIS 30 dakika içinde tamamlanmadı.", mesaj);
            var log = new CanliGunluk();
            log.Ekle("Arduino IDE • " + mesaj, onarimHatasi: true);
            var ozet = log.YeniOzet();
            Assert.Contains("✕ Arduino IDE tamamlanamadı.", ozet);
            Assert.DoesNotContain("Arduino IDE’yi yükleyip", ozet);
        }

        [Fact]
        public void TopluOnarimdaAtlananPortHataDegilBilgiOlarakOzetlenir()
        {
            var log = new CanliGunluk();
            log.Ekle("2026-01-01T10:00:00 " + GunlukSatiri.Bilgi(PortKontrol.KartYok));
            log.Ekle(new OturumLogu("2026-01-01T10:00:05 PC\n", new[]
            {
                new TeshisSatiri("CP210x", new Sonuc(Durum.Tamam, "Kurulu: 11.3.0.176")),
                new TeshisSatiri("COM portu", new Sonuc(Durum.Hata, "Desteklenen kart takılı değil.", PortKontrol.KartYok), kimlik: "port"),
                new TeshisSatiri("Arduino IDE", new Sonuc(Durum.Hata, "Kurulum bulunamadı."))
            }));
            var ozet = log.YeniOzet();
            Assert.Contains("– COM portu atlandı: kart takılı değil", ozet);
            Assert.DoesNotContain("✕ COM portu", ozet);
            Assert.Contains("✓ CP210x hazır", ozet);
            Assert.Contains("✕ Arduino IDE", ozet);
            Assert.Equal(1, ozet.Split('–').Length - 1);
        }

        [Fact]
        public void AraYenidenTeshisHamLogdaKalirOzeteHataDusmez()
        {
            var log = new CanliGunluk();
            const string ara = "2026-01-01T10:01:00 CP210x | Tamam | Kurulu: 11.3.0.176\r\nCH340 | Hata | Sürücü bulunamadı.";
            log.Ekle(ara, onarimHatasi: false, ozetle: false);
            Assert.Null(log.YeniOzet());
            Assert.Contains("CH340 | Hata | Sürücü bulunamadı.", log.ToString());

            log.Ekle("2026-01-01T10:01:10 CP210x | Tamam | Kurulu: 11.3.0.176\r\nCH340 | Tamam | Kurulu: 3.9.2024.09");
            var ozet = log.YeniOzet();
            Assert.DoesNotContain("✕ CH340", ozet);
            Assert.Contains("✓ CH340 hazır", ozet);
        }
    }
}
