using Xunit;

namespace KartOnar
{
    public class TeshisGorunumuTests
    {
        private static readonly TeshisSatiri Kart = new TeshisSatiri("COM", new Sonuc(Durum.Hata, "", PortKontrol.KartYok), new PortKontrol(null, null));
        private static readonly TeshisSatiri Hazir = new TeshisSatiri("IDE", new Sonuc(Durum.Tamam, ""));
        private static readonly TeshisSatiri Elle = new TeshisSatiri("Disk", new Sonuc(Durum.Hata, ""));
        private static readonly TeshisSatiri Uyari = new TeshisSatiri("Çakışma", new Sonuc(Durum.Uyari, ""));

        [Fact]
        public void BosListeHazirSayilmaz()
        {
            var g = new TeshisGorunumu(System.Array.Empty<TeshisSatiri>());
            Assert.Equal("Kontrol gerekiyor", g.Baslik);
            Assert.Equal(AnaIslem.Tara, g.Islem);
        }

        [Fact]
        public void BilgiSatirlariListeyeVeSayacaGirmez()
        {
            var bilgi = new TeshisSatiri("Sistem", new Sonuc(Durum.Bilgi, "Windows"));
            var g = new TeshisGorunumu(new[] { bilgi, Hazir });
            Assert.Same(Hazir, Assert.Single(g.Satirlar));
            Assert.Equal("1 kontrol tamamlandı", g.Ozet);
        }

        [Theory]
        [InlineData("COM portu", "Desteklenen kart takılı değil.")]
        [InlineData("Bağlantı", "Aygıt bulunamadı.")]
        public void KartYokkenYalnizUstCubuktaBilgiVerilir(string ad, string mesaj)
        {
            var log = new CanliGunluk(ogrenci: true);
            var satir = new TeshisSatiri(ad, new Sonuc(Durum.Hata, mesaj, PortKontrol.KartYok), kimlik: "port");
            var liste = new TeshisGorunumu(new[] { satir });
            Assert.Empty(liste.Satirlar);
            Assert.Equal("Kart bağlı değil", TeshisGorunumu.Baglanti(satir));
            Assert.Equal("0 kontrol tamamlandı", liste.Ozet);
            log.EkranaEkle(new OturumLogu("", new[] { satir }));
            Assert.Null(log.YeniOzet());
            Assert.Contains(GunlukSatiri.Teshis(ad, satir.Sonuc), log.ToString());
        }

        [Fact]
        public void KarmaHatalarKararliSiralanir()
        {
            var ide = new TeshisSatiri("IDE", new Sonuc(Durum.Hata, ""), new IdeKontrol(null, ""));
            var g = new TeshisGorunumu(new[] { Hazir, Kart, Elle, Uyari, ide });
            Assert.Equal(new[] { Elle, ide, Uyari, Hazir }, g.Satirlar);
            Assert.Equal(AnaIslem.Onar, g.Islem);
            Assert.Equal("2 sorun bulundu", g.Baslik);
            Assert.Contains("1 bileşen onarılacak", g.Ozet);
        }

        [Fact]
        public void KartYokkenOnarimYok()
        {
            var g = new TeshisGorunumu(new[] { Hazir, Kart });
            Assert.Equal(AnaIslem.IdeAc, g.Islem);
            Assert.Equal("Sistem hazır", g.Baslik);
            Assert.Equal("1 kontrol tamamlandı", g.Ozet);
            Assert.Same(Hazir, Assert.Single(g.Satirlar));
        }

        [Fact]
        public void ElleKontrolKarttanOnceGelir()
        {
            foreach (var s in new[] { Elle, Uyari })
            {
                var g = new TeshisGorunumu(new[] { Kart, s });
                Assert.Equal("Kontrol gerekiyor", g.Baslik);
                Assert.Equal(AnaIslem.Tara, g.Islem);
            }
        }

        [Fact]
        public void SonKontrolHazirsaIdeAc()
        {
            var g = new TeshisGorunumu(new[] { Hazir });
            Assert.Equal("Sistem hazır", g.Baslik);
            Assert.Equal(AnaIslem.IdeAc, g.Islem);
        }

        [Fact]
        public void HizmetBaslatmakWindowsUyarisiUretmez()
        {
            var log = new CanliGunluk();
            log.Ekle("SSH hizmetini yeniden başlat");
            Assert.Null(log.YeniOzet());
        }
    }
}
