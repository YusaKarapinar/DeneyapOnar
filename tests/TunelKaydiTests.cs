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
}
