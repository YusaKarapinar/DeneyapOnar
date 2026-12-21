using System;
using KartOnar;
using Xunit;

public class GunlukTests
{
    public static TheoryData<string, string, bool, string> Bicimler()
    {
        const string teknik = " tamamlanamadı. Teknik detayı kontrol edin ve logu kopyalayıp destek ekibiyle paylaşın.";
        const string paylas = " Logu kopyalayıp destek ekibiyle paylaşın.";
        const string baslat = "⚠ Bilgisayarı yeniden başlatın.";
        var tablo = new TheoryData<string, string, bool, string>();
        void Ekle(string satir, string ozet, bool hata = false, string ham = null) =>
            tablo.Add(satir, ozet, hata, ham);

        var expand = Surucu.ExpandIstegi(@"C:\Windows\expand.exe", "a.cab", "tmp");
        var pnp = Surucu.PnpIstegi("pnputil.exe", "a.inf");
        var nsis = new KomutIstegi(KomutAraci.Nsis, "Uninstall Arduino IDE.exe", "/S");
        var exe = new KomutIstegi(KomutAraci.Varsayilan, "sc.exe", "query") { CiktiyiLogla = false };
        Ekle(KomutPolitikasi.BaslangicLogu(expand), "⟳ Sürücü hazırlanıyor…");
        Ekle(KomutPolitikasi.BaslangicLogu(pnp), "⟳ Sürücü Windows’a kuruluyor…");
        Ekle(KomutPolitikasi.BitisLogu(pnp, 0, 42), null, ham: "pnputil çıkış 0 • 42 ms");
        Ekle(KomutPolitikasi.BitisLogu(exe, 1, 7), null, ham: "sc.exe • çıkış 1 • 7 ms");
        Ekle(KomutPolitikasi.BitisLogu(nsis, null, 8), null, ham: "NSIS çıkış alınamadı • 8 ms");
        var sure = KomutPolitikasi.ZamanAsimiMesaji(nsis);
        Ekle(sure, null, ham: "NSIS 30 dakika içinde tamamlanmadı.");
        Ekle(GunlukSatiri.OnarimHatasi("Arduino IDE", sure), "✕ Arduino IDE" + teknik, true);
        Ekle(GunlukSatiri.OnarimHatasi("IDE", "Arduino IDE.exe bulunamadı."),
            "✕ IDE tamamlanamadı. Arduino IDE’yi yükleyip yeniden deneyin.", true);

        Ekle(GunlukSatiri.Indiriliyor(new Uri("https://example.org/CH340.cab")), "⟳ CH340 sürücüsü indiriliyor…");
        Ekle(GunlukSatiri.Dogrulandi(@"C:\cache\CH340.cab"), "✓ CH340 sürücüsü doğrulandı");
        Ekle(GunlukSatiri.Kuruluyor("CH340"), "⟳ CH340 sürücüsü hazırlanıyor…");
        Ekle(GunlukSatiri.Kuruldu("CH340", "1.0"), "✓ CH340 sürücüsü kuruldu");
        Ekle(GunlukSatiri.Uyari("Alan az."), "⚠ Uyarı: Alan az." + paylas, ham: "Uyarı: Alan az.");
        Ekle(GunlukSatiri.OnarimHatasi("Disk alanı", "Yetersiz disk alanı."), "✕ Disk alanı" + teknik, true);
        Ekle(GunlukSatiri.Bilgi(PortKontrol.KartYok), "– COM portu atlandı: kart takılı değil");
        Ekle(GunlukSatiri.Teshis("IDE", new Sonuc(Durum.Tamam, "Kurulu")), "✓ IDE hazır");
        Ekle(GunlukSatiri.Teshis("IDE", new Sonuc(Durum.Uyari, "Eski")),
            "⚠ IDE  Eski  Kurulum teşhisinde ilgili satırı kontrol edip yeniden deneyin.");
        Ekle(GunlukSatiri.Teshis("COM portu", new Sonuc(Durum.Hata, "Kart takılı değil.")),
            "✕ COM portu  Kart takılı değil.  USB kablosunu kontrol edip kartı yeniden bağlayın.");
        Ekle("Ports=[]", "⚠ Kart takılı değil. USB kablosunu kontrol edip kartı yeniden bağlayın.");
        Ekle(GunlukSatiri.DestekBasladi(true), "⟳ Uzak destek açılıyor…");
        Ekle(GunlukSatiri.DestekBasladi(false), "⟳ Uzak destek kapatılıyor…");
        Ekle(GunlukSatiri.DestekBitti(true), "✓ Uzak destek açıldı.");
        Ekle(GunlukSatiri.DestekBitti(false), "✓ Uzak destek kapatıldı.");
        Ekle(GunlukSatiri.DestekHatasi("SSH", 42, "izin"), "✕ SSH başarısız" + teknik);
        Ekle(GunlukSatiri.KapatmaHatasi("izin"), "✕ İşlem" + teknik);
        Ekle(GunlukSatiri.WindowsBaslat, baslat);
        Ekle(GunlukSatiri.YenidenBaslat, baslat);
        Ekle(KomutPolitikasi.MsiMesgul, baslat);
        Ekle(GunlukSatiri.OnarimHatasi("IDE", KomutPolitikasi.MsiMesgul),
            "✕ IDE tamamlanamadı. Bilgisayarı yeniden başlatın.", true);
        Ekle(UzakDestek.BekleyenKurulum, "✕ İşlem tamamlanamadı. Bilgisayarı yeniden başlatın.");
        Ekle(GunlukSatiri.Durduruldu, "⚠ Onarım durduruldu." + paylas);
        Ekle(GunlukSatiri.LogHatasi("disk"), "⚠ Log yazılamadı: disk" + paylas);
        Ekle(GunlukSatiri.DizinHatasi("izin"),
            "⚠ Uyarı: Güvenli çalışma dizini hazırlanamadı. Log dosyasına yazılmayacak. izin" + paylas);
        Ekle(Oturum.ProfilDegisti, "✕ Konsol kullanıcısı değişti.");
        Ekle(Oturum.ManifestOkunamadi, "✕ Manifest okunamadı; onarım durduruldu.");
        Ekle("System.IO.IOException: disk", "✕ İşlem" + teknik);
        Ekle("Hata: erişim", "✕ İşlem" + teknik);
        return tablo;
    }

    [Fact]
    public void AyniHamMetindeKartBeklemeYalnizTeshisNedenindenGelir()
    {
        var gunluk = new CanliGunluk(ogrenci: true);
        var sonuc = new Sonuc(Durum.Hata, "Kart takılı değil.", PortKontrol.KartYok);
        var satir = new TeshisSatiri("COM portu", sonuc, kimlik: "port");
        var ham = GunlukSatiri.Teshis(satir.Ad, sonuc);
        gunluk.Ekle(new OturumLogu("", new[] { satir }));
        Assert.Equal("◷ Kart algılanmadı. USB bağlantısı bekleniyor.", gunluk.YeniOzet());
        gunluk.Ekle(ham);
        Assert.Contains("✕ COM portu", gunluk.YeniOzet());
        Assert.Equal(ham + Environment.NewLine + ham + Environment.NewLine, gunluk.ToString());
    }

    [Theory]
    [MemberData(nameof(Bicimler))]
    public void UreticiSatiriVeOzeti(string satir, string ozet, bool hata, string ham)
    {
        if (ham != null) Assert.Equal(ham, satir);
        var gunluk = new CanliGunluk();
        gunluk.Ekle(satir, hata);
        Assert.Equal(ozet, gunluk.YeniOzet());
    }
}
