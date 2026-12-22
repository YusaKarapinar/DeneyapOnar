using KartOnar;
using Xunit;

public class PaylasimOnayiTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    public void OzetHamMetniAcmazVeGonderimKapsaminiBelirtir(int ek, bool kirpildi)
    {
        const string json = "{\"log\":\"ozel kayit\"}";
        var onizleme = new LogAktarimi.Onizleme(json, kirpildi, ek, null);
        var ozet = onizleme.Ozet("https://sunucu.test/");
        Assert.DoesNotContain("ozel kayit", ozet);
        Assert.Contains("Maskelenmeden", ozet);
        Assert.Contains("• Bilgisayar adı", ozet);
        Assert.Contains("• Teşhis sonuçları", ozet);
        Assert.Contains("kullanıcı adı ve dosya yolları", ozet);
        Assert.Contains("https://sunucu.test/log", ozet);
        Assert.Contains("7 gün", ozet);
        Assert.Equal(ek > 0, ozet.Contains($"Kuyruktan {ek} ek kayıt"));
        Assert.Equal(kirpildi, ozet.Contains("kırpıldı"));
        Assert.Equal(json, onizleme.Icerik);
    }
}
