using System;
using System.IO;
using System.Linq;
using DeneyapOnar;
using Xunit;

public sealed class PortOnarimTests
{
    [Fact]
    public void PortSorguHatalariniBirlestirirVeSaglamPortuBosaltir()
    {
        using var o = new OnarimOrtami();
        o.Aygitlar = [
            new Port { Kod = 0, Ad = "COM1", SorguHatasi = "COM1 okunamadı" },
            new Port { Kod = 0, Ad = "COM2", Sahip = "terminal" },
            new Port { Kod = 0, Ad = "COM3", Sahip = "IDE" }
        ];
        o.PortHatalari["COM2"] = "COM2 sahibi bulunamadı";
        var hata = Assert.Throws<IOException>(() => o.Motor().Calistir(new PortKontrol(o, o.Liste), default, o.Gunluk.Add));
        Assert.Equal("COM1 okunamadı, COM2 sahibi bulunamadı", hata.Message);
        Assert.Equal("COM3", Assert.Single(o.PortAdlari));
    }

    [Theory]
    [InlineData(259)]
    [InlineData(3010)]
    public void SurucuDeposuVeYenidenBaslatmaDogrulanir(int kod)
    {
        using var o = new OnarimOrtami { PnpKodu = kod };
        var motor = o.Motor();
        void Kur() => motor.Calistir(new SurucuKontrol(o, o.Liste.Bul("CH340")), default, o.Gunluk.Add);
        if (kod == 259) Assert.Contains("bulunamadı", Assert.Throws<IOException>(Kur).Message);
        else Kur();
        Assert.Equal(kod == 3010, motor.YenidenBaslat);
        Assert.Equal(new[] { KomutAraci.Expand, KomutAraci.Pnputil }, o.Komutlar.Select(k => k.Arac));
        Assert.All(o.Komutlar, k => Assert.Null(k.LogMetni));
        Assert.Contains(o.Gunluk, a => a.StartsWith("CH340 sürücüsü kuruluyor"));
        var ust = Path.Combine(o.KorumaliKok, "surucu");
        var gecici = o.Komutlar[0].Arguman.Split('"')[3];
        Assert.Equal(ust, Path.GetDirectoryName(gecici));
        Assert.Equal(new[] { ust, gecici, Path.Combine(gecici, o.Liste.Bul("CH340").inf) }, o.KorumaliYollar);
        Assert.Empty(Directory.GetDirectories(ust));
    }

    [Fact]
    public void CabHashTutmazsaExpandCalismaz()
    {
        using var o = new OnarimOrtami();
        var p = o.Liste.Bul("CH340");
        o.Dosyalar[new Uri(p.url)] = [0];
        Assert.Throws<InvalidDataException>(() => o.Motor().Calistir(new SurucuKontrol(o, p), default, o.Gunluk.Add));
        Assert.Empty(o.Komutlar);
    }

    [Fact]
    public void PortYoksaHataVerirVeYalnizMesgulPortuBosaltir()
    {
        using var o = new OnarimOrtami();
        void Bosalt() => o.Motor().Calistir(new PortKontrol(o, o.Liste), default, o.Gunluk.Add);
        Assert.Throws<IOException>(Bosalt);
        o.Aygitlar = [new Port { Kod = 0, Ad = "COM1" }, new Port { Kod = 0, Ad = "COM2", Sahip = "IDE" }];
        Bosalt();
        Assert.Equal("COM2", Assert.Single(o.PortAdlari));
    }
}
