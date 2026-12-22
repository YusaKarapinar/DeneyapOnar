using System;
using Xunit;

namespace KartOnar
{
    public class EkranKoordinatoruTests
    {
        private readonly EkranKoordinatoru ekran = new EkranKoordinatoru();
        private readonly DateTime simdi = new DateTime(2026, 1, 1);
        private readonly SurumBilgisi yeni = new SurumBilgisi("v0.5.2", false, null, null, null);

        [Theory]
        [InlineData("a", "a", true, false)]
        [InlineData("a", "a", false, true)]
        [InlineData("a", "b", true, true)]
        [InlineData(null, null, true, true)]
        public void AygitTaramalariYalnizPaylasilmamisOnarimiSurdurur(string yol, string paylasilan, bool sonuc, bool surdur)
        {
            Assert.True(ekran.Baslat(EkranIslemi.Onar));
            ekran.Bitir();
            for (int i = 0; i < 2; i++)
            {
                Assert.True(ekran.Baslat(EkranIslemi.Tara, aygitTaramasi: true, logYolu: yol,
                    paylasilanYol: paylasilan, sonLog: sonuc ? new LogSonucu() : null));
                Assert.Equal(surdur, ekran.GunluguSurdur);
                Assert.Equal(surdur, ekran.OnarimGunlugu);
                ekran.Bitir();
            }
        }

        [Fact]
        public void AcilisElleTaramaVeYeniOnarimYeniGunlukAcar()
        {
            void Baslat(EkranIslemi islem, bool aygit = false)
            {
                Assert.True(ekran.Baslat(islem, aygitTaramasi: aygit));
                Assert.False(ekran.GunluguSurdur);
                Assert.Equal(islem == EkranIslemi.Onar, ekran.OnarimGunlugu);
                ekran.Bitir();
            }
            Baslat(EkranIslemi.Tara);
            Assert.False(ekran.Baslat(EkranIslemi.Onar, () => false));
            Baslat(EkranIslemi.Tara, true);
            Baslat(EkranIslemi.Onar);
            Assert.False(ekran.Baslat(EkranIslemi.Onar, () => false));
            Assert.True(ekran.OnarimGunlugu);
            Baslat(EkranIslemi.Onar);
            Baslat(EkranIslemi.Tara);
            Baslat(EkranIslemi.Tara, true);
        }

        [Theory]
        [InlineData("Tara", true, false)]
        [InlineData("Onar", true, true)]
        [InlineData("Guncelle", true, true)]
        [InlineData("Destek", false, false)]
        [InlineData("Gonder", false, false)]
        public void DugmeYalnizBostaEtkin(string ad, bool iptalEdilebilir, bool iptalEtkin)
        {
            Assert.True(ekran.GuncelleEtkin);
            Assert.True(ekran.Baslat(Enum.Parse<EkranIslemi>(ad)));
            var token = ekran.Token;
            Assert.Equal(iptalEdilebilir, token.CanBeCanceled);
            Assert.Equal(iptalEtkin, ekran.IptalEtkin);
            Assert.Equal(ad == "Gonder", ekran.AnaDugmelerEtkin);
            Assert.Equal(ad != "Gonder", ekran.GonderEtkin);
            Assert.Equal(ad != "Destek", ekran.BaglantiKapanabilir);
            Assert.False(ekran.GuncelleEtkin);
            ekran.AygitDegisti(simdi);
            foreach (var islem in Enum.GetValues<EkranIslemi>())
                Assert.False(ekran.Baslat(islem, () => throw new Exception()));
            Assert.False(ekran.TaramaGerekiyor(simdi.AddSeconds(2), true));
            Assert.False(ekran.KapatmayiDene());
            Assert.Equal(iptalEdilebilir, token.IsCancellationRequested);
            Assert.False(ekran.IptalEtkin);
            Assert.False(ekran.KapatmayiDene());
            ekran.Bitir();
            Assert.True(ekran.KapatmayiDene());
            Assert.True(ekran.GuncelleEtkin);
            Assert.True(ekran.TaramaGerekiyor(simdi.AddSeconds(2), true));
        }

        [Fact]
        public void GecGelenIlerlemeSonucuVeyaYeniIslemiEzemez()
        {
            ekran.Baslat(EkranIslemi.Onar);
            string baslik = "", bilgi = "";
            var adim = ekran.Ilerleme(() => bilgi = "İndiriliyor");
            var kontrol = ekran.Ilerleme(() => baslik = "Onarılıyor");
            adim();
            kontrol();
            Assert.Equal("İndiriliyor", bilgi);
            Assert.Equal("Onarılıyor", baslik);
            baslik = "Kontrol gerekiyor";
            bilgi = "Kabloyu değiştir";
            void Degismedi()
            {
                adim();
                kontrol();
                Assert.Equal("Kabloyu değiştir", bilgi);
                Assert.Equal("Kontrol gerekiyor", baslik);
            }
            ekran.TeshisSonucunuGoster();
            Assert.False(ekran.Baslat(EkranIslemi.Destek));
            Degismedi();
            ekran.Bitir();
            Degismedi();
            ekran.Baslat(EkranIslemi.Onar);
            Degismedi();
            var son = ekran.Ilerleme(() => bilgi = "İndiriliyor");
            ekran.IptalEt();
            son();
            Degismedi();
            ekran.Bitir();
        }

        [Fact]
        public void DestekIlerlemesiYalnizIslemSurerkenGosterilir()
        {
            int sayi = 0;
            ekran.Baslat(EkranIslemi.Destek);
            var goster = ekran.Ilerleme(() => sayi++);
            goster();
            Assert.Equal(1, sayi);
            ekran.Bitir();
            goster();
            ekran.Baslat(EkranIslemi.Destek);
            goster();
            Assert.Equal(1, sayi);
            ekran.Bitir();
        }

        [Fact]
        public void AygitSonBildirimdenIkiSaniyeSonraBirKezTaranir()
        {
            ekran.AygitDegisti(simdi);
            ekran.AygitDegisti(simdi.AddSeconds(1));
            Assert.False(ekran.TaramaGerekiyor(simdi.AddMilliseconds(2999), true));
            Assert.False(ekran.TaramaGerekiyor(simdi.AddSeconds(3), false));
            Assert.True(ekran.TaramaGerekiyor(simdi.AddSeconds(3), true));
            Assert.False(ekran.TaramaGerekiyor(simdi.AddSeconds(4), true));
        }

        [Fact]
        public void OnayBaglantiyiKorurVeYeniAygitiErteler()
        {
            ekran.AygitDegisti(simdi);
            ekran.DenetimeBasla(false);
            Assert.False(ekran.Baslat(EkranIslemi.Onar, () =>
            {
                Assert.False(ekran.BaglantiKapanabilir);
                ekran.DenetimiBitir(null);
                Assert.True(ekran.Bosta);
                Assert.True(ekran.GuncelleEtkin);
                Assert.False(ekran.Baslat(EkranIslemi.Tara));
                ekran.AygitDegisti(simdi.AddSeconds(5));
                Assert.False(ekran.TaramaGerekiyor(simdi.AddSeconds(7), true));
                return false;
            }));
            Assert.True(ekran.BaglantiKapanabilir);
            Assert.True(ekran.TaramaGerekiyor(simdi.AddSeconds(7), true));
            Assert.Throws<InvalidOperationException>(() => ekran.Onayla(() => throw new InvalidOperationException()));
            Assert.True(ekran.BaglantiKapanabilir);
            Assert.True(ekran.Bosta);
        }

        [Fact]
        public void DestekVeGuncellemeTopluDugmeninOncekiDurumunuKorur()
        {
            foreach (bool etkin in new[] { false, true })
            {
                foreach (var islem in new[] { EkranIslemi.Destek, EkranIslemi.Guncelle })
                {
                    ekran.Baslat(islem);
                    Assert.False(ekran.HepsiEtkin);
                    ekran.Bitir();
                    Assert.Equal(etkin, ekran.HepsiEtkin);
                }
                ekran.AygitDegisti(simdi);
                ekran.Baslat(EkranIslemi.Tara);
                ekran.TeshisSonucunuGoster();
                Assert.True(ekran.HepsiEtkin);
                ekran.Bitir();
                Assert.False(ekran.TaramaGerekiyor(simdi.AddSeconds(3), true));
            }
        }

        [Fact]
        public void DugmeDenetimSonucunuGosterir()
        {
            Assert.Equal("Güncellemeleri denetle", ekran.GuncelleMetni);
            Assert.True(ekran.DenetimeBasla(true));
            Assert.Equal("Denetleniyor…", ekran.GuncelleMetni);
            Assert.False(ekran.GuncelleEtkin);
            Assert.False(ekran.DenetimeBasla(false));
            ekran.DenetimiBitir(null);
            Assert.Equal("Denetlenemedi", ekran.GuncelleMetni);
            Assert.True(ekran.GuncelleEtkin);
            ekran.DenetimeBasla(true);
            ekran.DenetimiBitir(new GuncellemeKontrolSonucu("0.5.1", null));
            Assert.Equal("Güncel (0.5.1)", ekran.GuncelleMetni);
            ekran.DenetimeBasla(true);
            ekran.DenetimiBitir(new GuncellemeKontrolSonucu("0.5.1", yeni));
            Assert.Equal("Güncelle (v0.5.2)", ekran.GuncelleMetni);
            Assert.Same(yeni, ekran.HedefSurum);
        }

        [Fact]
        public void OtomatikDenetimYalnizYeniSurumuGosterirVeTaramaylaCalisir()
        {
            ekran.Baslat(EkranIslemi.Tara);
            Assert.True(ekran.DenetimeBasla(false));
            ekran.DenetimiBitir(null);
            Assert.False(ekran.GuncelleEtkin);
            ekran.DenetimeBasla(false);
            ekran.DenetimiBitir(new GuncellemeKontrolSonucu("0.5.1", null));
            Assert.Equal("Güncellemeleri denetle", ekran.GuncelleMetni);
            ekran.DenetimeBasla(false);
            ekran.Bitir();
            Assert.False(ekran.GuncelleEtkin);
            ekran.DenetimiBitir(new GuncellemeKontrolSonucu("0.5.1", yeni));
            Assert.True(ekran.GuncelleEtkin);
            Assert.Equal("Güncelle (v0.5.2)", ekran.GuncelleMetni);
        }
    }
}
