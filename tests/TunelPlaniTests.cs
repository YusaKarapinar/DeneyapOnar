using System;
using KartOnar;
using Xunit;

public class TunelPlaniTests
{
    [Fact]
    public void GunluktenAdresVeSshKomutu()
    {
        const string alan = "bright-river-stone-lamp.trycloudflare.com";
        var metin = $"INF https://api.trycloudflare.com \n2026-12-19T08:00:00Z INF |  https://{alan}   |\r\n";
        Assert.Equal("https://" + alan, TunelPlani.TunelUrlAyristir(metin));
        Assert.Equal($"ssh -o ProxyCommand=\"cloudflared access ssh --hostname {alan}\" hesap@{alan}",
            TunelPlani.SshKomutu(alan, "hesap"));
        Assert.Throws<ArgumentException>(() => TunelPlani.SshKomutu(alan, "ad & komut"));
        Assert.Throws<ArgumentException>(() => TunelPlani.SshKomutu(alan + ";komut", "hesap"));
    }

    [Theory]
    [InlineData("http://a.trycloudflare.com")]
    [InlineData("https://api.trycloudflare.com")]
    [InlineData("https://evil.com")]
    [InlineData("https://a.trycloudflare.com.evil.com")]
    [InlineData("https://a.trycloudflare.com;cmd")]
    [InlineData("https://a.trycloudflare.com/path")]
    [InlineData("https://a.trycloudflare.com@evil.com")]
    [InlineData("https://-a.trycloudflare.com")]
    [InlineData("https://a.b.trycloudflare.com")]
    public void SahteAdresiGostermez(string adres)
    {
        Assert.Null(TunelPlani.TunelUrlAyristir(adres));
        var durum = DestekDurumu.Olustur(new SshDurumAnlik
        {
            HizmetAcik = true,
            TunelDenenmis = true,
            TunelAdresi = adres
        });
        Assert.Null(durum.TunelAdresi);
        Assert.Contains("Yerel ağ SSH açık · Tünel açılamadı", durum.Metin(DateTime.Now));
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("http2")]
    public void ProtokolYalnizAcarkenSecilir(string protokol)
    {
        Assert.Equal(protokol, Secenekler.Oku(new[] { "--uzak-destek", "ac", "--protokol", protokol }).Protokol);
        Assert.Null(Secenekler.Oku(new[] { "--uzak-destek", "durum", "--protokol", protokol }));
        Assert.Null(Secenekler.Oku(new[] { "--uzak-destek", "ac", "--protokol", "quic" }));
    }
}
