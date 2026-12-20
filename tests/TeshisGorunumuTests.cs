using System.Threading;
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

        [Fact]
        public void GecGelenIlerlemeSonucuVeyaYeniIslemiEzemez()
        {
            using var ilk = new CancellationTokenSource();
            using var yeni = new CancellationTokenSource();
            var etkin = ilk;
            string baslik = "", bilgi = "";
            var adim = IslemBildirimi.Hazirla(() => etkin, () => bilgi = "İndiriliyor");
            var kontrol = IslemBildirimi.Hazirla(() => etkin, () => baslik = "Onarılıyor");
            adim();
            kontrol();
            Assert.Equal("İndiriliyor", bilgi);
            Assert.Equal("Onarılıyor", baslik);

            baslik = "Kontrol gerekiyor";
            bilgi = "Kabloyu değiştir";
            foreach (var kaynak in new[] { null, yeni })
            {
                etkin = kaynak;
                adim();
                kontrol();
                Assert.Equal("Kabloyu değiştir", bilgi);
                Assert.Equal("Kontrol gerekiyor", baslik);
            }
            etkin = ilk;
            ilk.Cancel();
            adim();
            kontrol();
            Assert.Equal("Kabloyu değiştir", bilgi);
            Assert.Equal("Kontrol gerekiyor", baslik);
        }

        [Fact]
        public void OgrenciOzetindeBaglantiBeklenir()
        {
            var log = new CanliGunluk(ogrenci: true);
            var satir = GunlukSatiri.Teshis("COM portu", new Sonuc(Durum.Hata, "Desteklenen kart takılı değil.", PortKontrol.KartYok));
            log.Ekle(satir);
            Assert.Contains("USB bağlantısı bekleniyor", log.YeniOzet());
            Assert.Contains(satir, log.ToString());
        }

        [Fact]
        public void KarmaHatalarKararliSiralanir()
        {
            var ide = new TeshisSatiri("IDE", new Sonuc(Durum.Hata, ""), new IdeKontrol(null, ""));
            var g = new TeshisGorunumu(new[] { Hazir, Kart, Elle, Uyari, ide });
            Assert.Equal(new[] { Elle, ide, Kart, Uyari, Hazir }, g.Satirlar);
            Assert.Equal(AnaIslem.Onar, g.Islem);
            Assert.Equal("2 sorun bulundu", g.Baslik);
            Assert.Contains("1 bileşen onarılacak", g.Ozet);
        }

        [Fact]
        public void KartYokkenOnarimYok()
        {
            var g = new TeshisGorunumu(new[] { Hazir, Kart });
            Assert.Equal(AnaIslem.Tara, g.Islem);
            Assert.Equal("Kart bekleniyor", g.Baslik);
            Assert.DoesNotContain("hata", g.Ozet);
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
            Assert.Equal("Her şey hazır", g.Baslik);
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
