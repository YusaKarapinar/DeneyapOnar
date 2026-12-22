using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Xunit;

namespace KartOnar
{
    public class CanliTeshisTests
    {
        private static CanliSatir Bul(CanliTeshis canli, string kimlik) => canli.Satirlar.Single(s => s.Kimlik == kimlik);

        [Fact]
        public void BeklenenSatirlarGercekTaramaylaAyni()
        {
            using var ortam = new OturumTests.SahteOrtam();
            var sonuc = new Oturum(ortam).Tara();
            Assert.Equal(sonuc.Satirlar.Select(s => (s.Kimlik, s.Ad, s.Bolum)), Kontroller.TaramaSatirlari);
        }

        [Fact]
        public void IlkTaramaSatirlariManifestOkunmadanBeklerGorunur()
        {
            var canli = new CanliTeshis();
            Assert.Equal("0/10 kontrol edildi", canli.Sayac);
            Assert.Equal(new[] { "CP210x", "CH340", "COM portu", "Arduino IDE", "deneyap:esp32", "arduino:avr",
                "Atölye kütüphaneleri", "Disk alanı", "Çakışan kurulumlar" }, canli.Satirlar.Select(s => s.Ad));
            Assert.All(canli.Satirlar, s =>
            {
                Assert.Equal("○ Bekliyor", s.Rozet);
                Assert.False(s.KartBekliyor);
                Assert.False(s.OnarGorunur);
            });
        }

        [Fact]
        public void HerSonucSonrakiKontrolBaslamadanSatirinaYazilir()
        {
            using var ortam = new OturumTests.SahteOrtam();
            var canli = new CanliTeshis();
            var sayaclar = new List<string>();
            bool bitti = false;
            var sonuc = new Oturum(ortam).Tara(guncellendi: _ => bitti = true, kontrolDegisti: adim =>
            {
                Assert.False(bitti);
                var satir = canli.Uygula(adim);
                Assert.Equal(adim.Kimlik == "sistem", satir == null);
                if (satir != null)
                    Assert.Equal(adim.Basladi ? SatirHali.KontrolEdiliyor : SatirHali.Sonuclu, satir.Hal);
                Assert.Equal(adim.Basladi && satir != null ? 1 : 0, canli.Satirlar.Count(s => s.Hal == SatirHali.KontrolEdiliyor));
                if (!adim.Basladi) sayaclar.Add(canli.Sayac);
            });

            Assert.True(bitti);
            Assert.Equal(Enumerable.Range(1, 10).Select(i => i + "/10 kontrol edildi"), sayaclar);
            Assert.All(canli.Satirlar, s => Assert.Same(sonuc.Satirlar.Single(x => x.Kimlik == s.Kimlik), s.Satir));
            Assert.Equal("◷ Kart bekleniyor", Bul(canli, "port").Rozet);
        }

        [Fact]
        public void BostaOlanPortSonrakiTaramadaHataVerirseListeyeGirer()
        {
            var bos = new TeshisSatiri("COM portu", new Sonuc(Durum.Hata, "", PortKontrol.KartYok), kimlik: "port");
            var canli = new CanliTeshis(new[] { bos });
            Assert.DoesNotContain(canli.Satirlar, s => s.Kimlik == "port");
            var hata = new TeshisSatiri("COM portu", new Sonuc(Durum.Hata, "Meşgul"), kimlik: "port");
            Assert.Same(hata, canli.Uygula(new TaramaAdimi(hata)).Satir);
            Assert.Same(hata, Bul(canli, "port").Satir);
            var bagli = new TeshisSatiri("COM portu", new Sonuc(Durum.Tamam, "COM3"), kimlik: "port");
            Assert.False(TeshisGorunumu.Listede("port", canli.Uygula(new TaramaAdimi(bagli)).Satir));
        }

        [Fact]
        public void YoneticiProfiliUyarisiToplamaGirer()
        {
            using var ortam = new OturumTests.SahteOrtam
            {
                Profil = new Profil("admin", "S-1-5-21-9", "/admin", yoneticiyeDonuldu: true),
                Sistem = { IdeHata = true }
            };
            var canli = new CanliTeshis();
            var sonuc = new Oturum(ortam).Tara(kontrolDegisti: a => canli.Uygula(a));
            Assert.Equal(11, sonuc.Satirlar.Count);
            Assert.Equal("11/11 kontrol edildi", canli.Sayac);
            Assert.Equal("! Uyarı", Bul(canli, "arduino-ide").Rozet);
        }

        [Fact]
        public void YenidenTaramaEskiSonuclariVeSirayiKorur()
        {
            using var ortam = new OturumTests.SahteOrtam();
            var oturum = new Oturum(ortam);
            var ilk = oturum.Tara();
            var canli = new CanliTeshis(ilk.Satirlar);
            var sira = new TeshisGorunumu(ilk.Satirlar).Satirlar.Select(s => s.Kimlik).ToArray();
            Assert.Equal("0/10 kontrol edildi", canli.Sayac);
            Assert.All(canli.Satirlar, s => Assert.Equal(SatirHali.Sonuclu, s.Hal));

            ortam.Sistem.KuruluSuruculer.Add("CP210x");
            oturum.Tara(kontrolDegisti: adim =>
            {
                var satir = canli.Uygula(adim);
                Assert.Equal(sira, canli.Satirlar.Select(s => s.Kimlik));
                Assert.DoesNotContain(canli.Satirlar, s => s.Hal == SatirHali.Bekliyor);
                if (adim.Kimlik != "CP210x") return;
                Assert.Equal(adim.Basladi ? "Sürücü bulunamadı." : satir.Satir.Sonuc.Mesaj, satir.Mesaj);
                Assert.Equal(adim.Basladi ? "↻ Kontrol ediliyor" : "✓ Tamam", satir.Rozet);
                Assert.Equal("× Hata", Bul(canli, "CH340").Rozet);
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ErkenBitenTaramadaBekleyenKalmazSonrakiTaramadaGelir(bool manifest)
        {
            using var ortam = new OturumTests.SahteOrtam { ManifestHatasi = manifest };
            if (!manifest) ortam.ProfilSec = () => throw new InvalidOperationException("profil");
            var adimlar = new List<TaramaAdimi>();
            var sonuc = new Oturum(ortam).Tara(kontrolDegisti: adimlar.Add);
            Assert.Empty(adimlar);
            Assert.Equal("Teşhis", Assert.Single(new TeshisGorunumu(sonuc.Satirlar).Satirlar).Ad);

            var canli = new CanliTeshis(sonuc.Satirlar);
            Assert.Equal("× Hata", canli.Satirlar[0].Rozet);
            Assert.Equal(9, canli.Satirlar.Count(s => s.Hal == SatirHali.Bekliyor));
        }

        [Fact]
        public void OnarimSonrasiTeshisDeSatirSatirBildirilir()
        {
            using var ortam = new OturumTests.SahteOrtam();
            var oturum = new Oturum(ortam);
            var canli = new CanliTeshis(oturum.Tara().Satirlar);
            var bitis = new List<string>();
            oturum.Onar(OnarimHedefi.Tek("CP210x"), _ => true, false, CancellationToken.None,
                teshisGuncellendi: _ => bitis.Add(canli.Sayac), kontrolDegisti: a => canli.Uygula(a));
            Assert.Equal("10/10 kontrol edildi", Assert.Single(bitis));
        }

        [Fact]
        public void SonucGosterildiktenSonraGelenKontrolElenir()
        {
            var ekran = new EkranKoordinatoru();
            var canli = new CanliTeshis();
            Assert.True(ekran.Baslat(EkranIslemi.Tara));
            var gec = ekran.Ilerleme(() => canli.Uygula(new TaramaAdimi("port", "COM portu")));
            ekran.TeshisSonucunuGoster();
            gec();
            Assert.Equal("○ Bekliyor", Bul(canli, "port").Rozet);
        }

        [Fact]
        public void HazirlikAdimiBildirilirGunlugeYazilmaz()
        {
            using var ortam = new OturumTests.SahteOrtam();
            var oturum = new Oturum(ortam);
            var adimlar = new List<string>();
            ortam.HazirlaEylem = () => Assert.Equal(Oturum.DizinHazirlaniyor, Assert.Single(adimlar));
            Assert.True(oturum.CalismaDiziniHazirla(yazan: false, adim: adimlar.Add));
            Assert.Single(adimlar);
            Assert.Empty(oturum.LogMetni);
        }
    }
}
