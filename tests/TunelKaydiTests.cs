using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using KartOnar;
using Xunit;

public sealed class TunelKaydiTests : ILogAktarici
{
    private const string Url = "https://ornek-tunel.trycloudflare.com";
    // scripts/baglan.py içindeki ifadelerin birebir kopyası; sözleşme değişirse iki taraf birlikte güncellenir.
    private const string BaglanTunel = @"TUNEL https://((?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com)";
    private const string BaglanKullanici = @"[\w][\w. -]*";
    private byte[] giden;

    public string KokAdres => "https://ornek.test";
    public string Gonder(byte[] json)
    {
        giden = json;
        return "{\"kod\":\"K7M2QX\",\"url\":\"https://ornek.test/log/K7M2QX\",\"silinme\":\"2027-01-01T00:00:00Z\"}";
    }

    [Fact]
    public void KayitBaglanPyIleCozulur()
    {
        var paket = TunelKaydi.Olustur("PC-07", Url, @"PC-07\Öğrenci");
        Assert.Equal("tunel-kod", paket.surum);
        Assert.Equal("PC-07", paket.bilgisayar);
        Assert.Empty(paket.teshis);
        Assert.Equal(
            "TUNEL " + Url + "\n" +
            "SSH ssh -o ProxyCommand=\"cloudflared access ssh --hostname ornek-tunel.trycloudflare.com\" \"Öğrenci@ornek-tunel.trycloudflare.com\"\n" +
            @"KULLANICI PC-07\Öğrenci", paket.log);
        var satirlar = paket.log.Split('\n');
        var tunel = Assert.Single(satirlar, s => s.StartsWith("TUNEL "));
        var hesap = Assert.Single(satirlar, s => s.StartsWith("KULLANICI "));
        Assert.Matches(@"\A" + BaglanTunel + @"\z", tunel);
        Assert.Matches(@"\A" + BaglanKullanici + @"\z", hesap.Substring("KULLANICI ".Length).Split('\\').Last());
    }

    [Fact]
    public void GonderilenJsonWorkerBiciminde()
    {
        Assert.Equal("K7M2QX", TunelKaydi.KodAl(this, TunelKaydi.Olustur("PC", Url, "PC\\ogrenci")));
        var json = Encoding.UTF8.GetString(giden);
        Assert.Contains("\"surum\":\"tunel-kod\"", json);
        Assert.Contains("\"teshis\":[]", json);
        Assert.Equal("TUNEL " + Url, LogGonderimi.Oku<LogPaketi>(giden).log.Split('\n')[0]);
    }

    [Theory]
    [InlineData("https://api.trycloudflare.com", "PC\\a")]
    [InlineData("https://ornek.trycloudflare.com/", "PC\\a")]
    [InlineData("http://ornek.trycloudflare.com", "PC\\a")]
    [InlineData(Url, "")]
    [InlineData(Url, "PC\\a\nTUNEL https://baska.trycloudflare.com")]
    public void GecersizGirdiReddedilir(string url, string kimlik) =>
        Assert.Throws<ArgumentException>(() => TunelKaydi.Olustur("PC", url, kimlik));

    [Fact]
    public void NedenDildenBagimsizdir()
    {
        Assert.Equal("NameResolutionFailure", TunelKaydi.Neden(new WebException("Uzak ad çözümlenemedi", WebExceptionStatus.NameResolutionFailure)));
        Assert.Equal("sunucu tanımlı değil", TunelKaydi.Neden(new InvalidOperationException("x")));
        Assert.Equal("geçersiz yanıt", TunelKaydi.Neden(new InvalidDataException("x")));
    }

    [Theory]
    [InlineData("HTTP 403")]
    [InlineData("NameResolutionFailure")]
    [InlineData("IOException")]
    public void KodSatirlariOzetteHataGorunmez(string neden)
    {
        var log = new CanliGunluk();
        log.Ekle(GunlukSatiri.DestekKodu("K7M2QX"));
        log.Ekle(GunlukSatiri.DestekKoduYok(neden));
        Assert.DoesNotContain("✕", log.YeniOzet());
    }

    private const string Diger = "https://diger.trycloudflare.com";

    [Fact]
    public void YalnizAyniAdresinGecerliKoduOkunur()
    {
        var yol = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(TunelKaydi.SonKod(yol, Url));
            TunelKaydi.KoduSakla(yol, Url, "K7M2QX");
            var durum = new TunelKoduDurumu();
            Assert.Null(durum.Guncelle(true, Url, yol));
            Assert.Equal("K7M2QX", durum.Kod);
            Assert.NotNull(durum.Guncelle(true, Diger, yol));
            File.WriteAllLines(yol, new[] { Url, "bozuk!" });
            Assert.NotNull(durum.Guncelle(true, Url, yol));
            Assert.NotNull(durum.Guncelle(true, Diger, Path.GetTempPath()));
        }
        finally { File.Delete(yol); }
    }

    [Fact]
    public void AyniAdresIcinBirKezGonderilir()
    {
        var d = new TunelKoduDurumu();
        var sira = d.Guncelle(true, Url);
        Assert.NotNull(sira);
        Assert.Equal("Destek kodu alınıyor…", d.Metin(Url));
        Assert.Null(d.Guncelle(true, Url));
        Assert.True(d.Tamamla(sira.Value, "K7M2QX"));
        Assert.Null(d.Guncelle(true, Url));
        Assert.Equal("Destek kodu: K7M2QX", d.Metin(Url));
        Assert.True(d.KodVar(Url));
    }

    [Fact]
    public void BasarisizlikYenidenDenenmez()
    {
        var d = new TunelKoduDurumu();
        Assert.True(d.Tamamla(d.Guncelle(true, Url).Value, null));
        Assert.Null(d.Guncelle(true, Url));
        Assert.Equal("Kod alınamadı, adresi kullan.", d.Metin(Url));
        Assert.False(d.KodVar(Url));
    }

    [Fact]
    public void OkunamayanDurumKoduSilmezVeYenidenGondermez()
    {
        var d = new TunelKoduDurumu();
        d.Tamamla(d.Guncelle(true, Url).Value, "K7M2QX");
        Assert.Null(d.Guncelle(null, null));
        Assert.Null(d.Guncelle(true, Url));
        Assert.Equal("Destek kodu: K7M2QX", d.Metin(Url));
    }

    [Theory]
    [InlineData(false, Url)]
    [InlineData(true, null)]
    public void KapanincaKodSilinir(bool acik, string adres)
    {
        var d = new TunelKoduDurumu();
        d.Tamamla(d.Guncelle(true, Url).Value, "K7M2QX");
        Assert.Null(d.Guncelle(acik, adres));
        Assert.Null(d.Kod);
        Assert.False(d.KodVar(Url));
        Assert.NotNull(d.Guncelle(true, Url));
    }

    [Fact]
    public void EskiAdresinGecYanitiAtilir()
    {
        var d = new TunelKoduDurumu();
        var eski = d.Guncelle(true, Url).Value;
        var yeni = d.Guncelle(true, Diger);
        Assert.NotNull(yeni);
        Assert.False(d.Tamamla(eski, "ESKI22"));
        Assert.Equal("Destek kodu alınıyor…", d.Metin(Diger));
        Assert.True(d.Tamamla(yeni.Value, "YENI33"));
        Assert.Equal("Destek kodu: YENI33", d.Metin(Diger));
        Assert.False(d.KodVar(Url));
    }
}
