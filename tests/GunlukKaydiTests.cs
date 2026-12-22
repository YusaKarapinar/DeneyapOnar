using System;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;

/// <summary>Gerçek Oturum çıktısının dosyaya yazılıp geçmiş, teknik detay ve özet olarak okunması.</summary>
public class GunlukKaydiTests : IDisposable
{
    private readonly OturumTests.SahteOrtam ortam = new();
    private readonly Oturum oturum;

    public GunlukKaydiTests()
    {
        oturum = new Oturum(ortam);
        oturum.CalismaDiziniHazirla(yazan: true);
    }

    public void Dispose() => ortam.Dispose();

    private string Dosya => string.Concat(ortam.Yazilanlar.Select(x => x.Satir));
    private GecmisOturumu Gecmis() => OturumGecmisi.Ozetle("x.log", Dosya, ortam.Zaman);

    private void HepsiKurulu()
    {
        ortam.Sistem.KuruluSuruculer.UnionWith(["CP210x", "CH340"]);
        ortam.Sistem.KuruluPaketler.UnionWith(["deneyap:esp32", "arduino:avr"]);
    }

    [Fact]
    public void OnarimYapilmayanHataliTaramaOnarildiSayilmaz()
    {
        ortam.Sistem.Kurulumlar = [];
        oturum.Tara();
        Assert.Contains("Sistem | Bilgi | ", Dosya);

        var gecmis = Gecmis();
        Assert.False(gecmis.Onarildi);
        Assert.Equal(5, gecmis.SorunSayisi);
        Assert.Equal(AdimDurumu.Hata, gecmis.Durum);
        Assert.Equal("5 sorun · onarım yapılmadı", gecmis.AltBaslik);
    }

    [Fact]
    public void OnarimdanSonrakiTemizTaramaOnarildiSayilir()
    {
        HepsiKurulu();
        ortam.Sistem.KuruluSuruculer.Remove("CH340");
        ortam.Sistem.OnarimSonrasi = ad => ortam.Sistem.KuruluSuruculer.Add(ad);
        oturum.Tara();
        Assert.False(oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, default).HataVar);

        var gecmis = Gecmis();
        Assert.True(gecmis.Onarildi);
        Assert.Equal("1 sorun onarıldı · her şey hazır", gecmis.AltBaslik);
        Assert.Equal(2, TeknikGunluk.Ayristir(Dosya).Count(a => a.Baslik == "Teşhis · 10 kontrol"));
    }

    [Fact]
    public void UyariliTaramaUyariOlarakOkunur()
    {
        HepsiKurulu();
        // Disk satırı, Sistem | Bilgi satırından sonra gelir.
        ortam.Sistem.Bilgi.Diskler[0].BosBayt = 900L << 20;
        oturum.Tara();

        Assert.Equal("1 uyarı", Gecmis().AltBaslik);
        var teshis = Assert.Single(TeknikGunluk.Ayristir(Dosya), a => a.Baslik.StartsWith("Teşhis"));
        Assert.Equal(AdimDurumu.Uyari, teshis.Durum);
        Assert.Equal("UYARI", Assert.Single(teshis.Detaylar, d => d.Metin.StartsWith("Disk alanı — ")).EtiketMetni);
        Assert.True(OtomatikGonderim.Degerli(Dosya));
    }

    [Fact]
    public void TaramaTeknikDetaydaTekTeshisKartidir()
    {
        ortam.Sistem.Kurulumlar = [];
        oturum.Tara();

        var adimlar = TeknikGunluk.Ayristir(Dosya);
        var teshis = Assert.Single(adimlar, a => a.Baslik.StartsWith("Teşhis"));
        Assert.Equal("Teşhis · 10 kontrol", teshis.Baslik);
        Assert.Equal(AdimDurumu.Hata, teshis.Durum);
        Assert.Equal(ortam.Zaman, teshis.Baslangic);
        Assert.Equal(5, teshis.Detaylar.Count(d => d.Etiket == GunlukEtiketi.Hata));
        Assert.Equal(5, teshis.Detaylar.Count(d => d.Etiket == GunlukEtiketi.Teshis));
        Assert.DoesNotContain(adimlar.SelectMany(a => a.Detaylar), d => d.Metin.Contains(" | Hata | "));
    }

    [Fact]
    public void CokSatirliTeshisMesajiTaramayiBolmez()
    {
        var satirlar = new[]
        {
            new TeshisSatiri("Arduino IDE", new Sonuc(Durum.Hata, "Okunamadı: ilk\r\nikinci satır")),
            new TeshisSatiri("Disk alanı", new Sonuc(Durum.Tamam, "Yeterli"))
        };
        var metin = new OturumLogu(GunlukKaydi.Damgala(ortam.Zaman, "PC KartOnar 1.0\n"), satirlar).Satir;
        Assert.Equal("1 sorun · onarım yapılmadı", OturumGecmisi.Ozetle("x.log", metin, ortam.Zaman).AltBaslik);
        Assert.Single(TeknikGunluk.Ayristir(metin), a => a.Baslik == "Teşhis · 2 kontrol");
    }

    [Fact]
    public void OnarimHatasiDosyadanHataOlarakOkunur()
    {
        ortam.Sistem.Bilgi.Diskler[0].BosBayt = 1 << 20;
        var canli = new CanliGunluk(ogrenci: true);
        oturum.Tara();
        oturum.LogSifirla(canli.Ekle);
        ortam.Yazilanlar.Clear();
        oturum.CalismaDiziniHazirla(yazan: true);
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, default);

        Assert.True(sonuc.HataVar);
        Assert.DoesNotContain(sonuc.Bildirimler, b => b.Contains(GunlukSatiri.OnarimHatasiBasi));
        Assert.Contains(" " + GunlukSatiri.OnarimHatasiBasi + "Disk alanı • Yetersiz disk alanı.", Dosya);

        var adim = Assert.Single(TeknikGunluk.Ayristir(Dosya), a => a.Durum == AdimDurumu.Hata);
        Assert.StartsWith("Disk alanı • Yetersiz disk alanı.", adim.Baslik);
        Assert.Equal("HATA", Assert.Single(adim.Detaylar).EtiketMetni);

        const string ozet = "10:00  ✕ Disk alanı tamamlanamadı. Teknik detayı kontrol edin ve logu kopyalayıp destek ekibiyle paylaşın.";
        Assert.Equal(ozet, canli.YeniOzet());
        Assert.Equal(ozet, OturumGecmisi.OzetMetni(Dosya));
    }

    [Fact]
    public void CokSatirliOnarimHatasiTekHatadir()
    {
        oturum.Kaydet(GunlukSatiri.OnarimHatasi("CH340", "ilk satır\r\nikinci başarısız"), onarimHatasi: true);
        oturum.Kaydet("sonraki adım");

        Assert.Single(OturumGecmisi.OzetMetni(Dosya).Split('✕').Skip(1));
        var adimlar = TeknikGunluk.Ayristir(Dosya);
        Assert.Equal(2, adimlar.Count);
        Assert.Equal(new[] { "CH340 • ilk satır", "ikinci başarısız" }, adimlar[0].Detaylar.Select(d => d.Metin));
        Assert.Equal(AdimDurumu.Tamam, adimlar[1].Durum);
    }

    [Fact]
    public void OnEksizEskiOnarimHatasiTahminEdilmez()
    {
        const string eski = "2026-12-01T10:00:00 Disk alanı • Yetersiz disk alanı.";
        Assert.Equal(AdimDurumu.Tamam, Assert.Single(TeknikGunluk.Ayristir(eski)).Durum);
        Assert.Equal("", OturumGecmisi.OzetMetni(eski));
    }

    [Fact]
    public void KonsolunYineledigiSonucYeniTaramaSayilmaz()
    {
        HepsiKurulu();
        oturum.Tara();
        var tarama = Dosya;
        Konsol.TeshisSonucunuYaz(Secenekler.Oku(["--teshis"]), oturum, _ => { });
        // Tarama kartsız portu bilgi, CLI sözleşmesi hata olarak yazar.
        Assert.Contains("port | Hata | ", Dosya[tarama.Length..]);

        Assert.Equal("Sorun yok", Gecmis().AltBaslik);
        Assert.Equal(OturumGecmisi.OzetMetni(tarama), OturumGecmisi.OzetMetni(Dosya));
        Assert.False(OtomatikGonderim.Degerli(Dosya));
        var adimlar = TeknikGunluk.Ayristir(Dosya);
        Assert.Single(adimlar, a => a.Baslik == "Teşhis · 10 kontrol" && a.Durum == AdimDurumu.Tamam);
        var konsol = Assert.Single(adimlar, a => a.Baslik == "Konsol sonucu · 10 kontrol");
        Assert.Equal(AdimDurumu.Bilgi, konsol.Durum);
        Assert.All(konsol.Detaylar, d => Assert.Equal(GunlukEtiketi.Cikti, d.Etiket));
    }

    [Fact]
    public void EskiBicimDosyaDogruOkunur()
    {
        string Tarama(string saat, string ch340) => string.Join("\r\n",
            $"2026-11-02T{saat} ATOLYE-07 KartOnar 0.12.0",
            @"Hedef kullanıcı: ATOLYE-07\ogrenci | Profil: C:\Users\ogrenci",
            "CP210x | Tamam | Kurulu: 11.3.0.176",
            "CH340 | " + ch340,
            "COM portu | Bilgi | Desteklenen kart takılı değil.",
            "Sistem | Bilgi | Windows 11 Pro build 26200",
            "Disk alanı | Tamam | C: 42100 MB boş, en az 256 MB gerekli.",
            "Çakışan kurulumlar | Tamam | Çakışma bulunamadı.") + "\r\n";
        var ilk = Tarama("10:00:00", "Hata | Sürücü bulunamadı.");
        var tamam = ilk + string.Join("\r\n",
            @"2026-11-02T10:01:00 KartOnar 0.12.0 ATOLYE-07 ATOLYE-07\ogrenci C:\Users\ogrenci",
            "2026-11-02T10:01:01 İndiriliyor https://ornek.test/CH340.cab",
            "2026-11-02T10:02:00 CH340 sürücüsü 3.9 kuruldu.") + "\r\n" + Tarama("10:02:05", "Tamam | Kurulu: 3.9");

        Assert.Equal("1 sorun · onarım yapılmadı", OturumGecmisi.Ozetle("x.log", ilk, ortam.Zaman).AltBaslik);
        Assert.Equal("1 sorun onarıldı · her şey hazır", OturumGecmisi.Ozetle("x.log", tamam, ortam.Zaman).AltBaslik);
        var teshis = TeknikGunluk.Ayristir(tamam).Where(a => a.Baslik == "Teşhis · 6 kontrol").ToArray();
        Assert.Equal(new[] { AdimDurumu.Hata, AdimDurumu.Tamam }, teshis.Select(a => a.Durum));
    }

    [Theory]
    [InlineData("sshd başarısız • 42 ms • C:\\x\\kur.ps1:3", "HATA")]
    [InlineData("Yerel ağ SSH açık · Tünel açılamadı. C:\\x\\tunel.ps1:3", "UYARI")]
    [InlineData("C:\\x\\kur.ps1 -Ac", "KOMUT")]
    public void BetikAdiGecenHataKomutSayilmaz(string satir, string etiket) =>
        Assert.Equal(etiket, Assert.Single(Assert.Single(
            TeknikGunluk.Ayristir(GunlukKaydi.Damgala(ortam.Zaman, satir))).Detaylar).EtiketMetni);

    [Theory]
    [InlineData("#< CLIXML<Objs><S S=\"Error\">Uyarı: disk azalıyor_x000D__x000A_</S></Objs>")]
    [InlineData("  Uyarı: disk azalıyor")]
    public void KomutCiktisindakiUyariEtiketlenir(string satir)
    {
        var adim = Assert.Single(TeknikGunluk.Ayristir(GunlukKaydi.Damgala(ortam.Zaman, "powershell.exe -File x.ps1") + "\n" + satir));
        Assert.Equal(AdimDurumu.Uyari, adim.Durum);
        Assert.Equal("UYARI", adim.Detaylar.Last().EtiketMetni);
        Assert.Equal("Uyarı: disk azalıyor", adim.Detaylar.Last().Metin);
    }

    [Fact]
    public void ClixmlHatasininKonusuHamMetinTasimaz()
    {
        var ozet = OturumGecmisi.OzetMetni(GunlukKaydi.Damgala(ortam.Zaman,
            "#< CLIXML<Objs><S S=\"Error\">Hata • erişim yok_x000D__x000A_</S></Objs>"));
        Assert.Contains("✕ Hata tamamlanamadı.", ozet);
        Assert.DoesNotContain("CLIXML", ozet);
    }

    [Fact]
    public void UreticininBasliklariGizlenir()
    {
        var metin = GunlukKaydi.Damgala(ortam.Zaman, GunlukSatiri.TaramaBasligi("ESKIPC", "0.9.0")) + "\n" +
            GunlukSatiri.HedefKullanici("ESKIPC\\fatma", "D:\\Ev\\fatos") + "\n" +
            GunlukKaydi.Damgala(ortam.Zaman, GunlukSatiri.OnarimHatasi("CH340", "D:\\Ev\\fatos ESKIPC fatma"), onarimHatasi: true);
        var gizli = OtomatikGizleme.Gizle(metin, new GizlenecekAdlar());
        foreach (var ad in new[] { "ESKIPC", "fatma", "fatos" })
            Assert.DoesNotContain(ad, gizli, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(GunlukSatiri.OnarimHatasiBasi, gizli);
    }
}
