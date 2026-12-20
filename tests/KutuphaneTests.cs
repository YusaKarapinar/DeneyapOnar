using System;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;

public class KutuphaneTests
{
    private const string Json = """
        {"installed_libraries":[
          {"library":{"name":"Deneyap Servo","location":"user","version":"0.1"}},
          {"library":{"name":"LiquidCrystal I2C","location":"builtin"}},
          {"library":{"name":"Öğrenci","location":"user"}}]}
        """;

    [Fact]
    public void EksiklerTopluOnarimaGirer()
    {
        var kontrol = new KutuphaneKontrol(false, () =>
            KutuphaneKontrol.Eksikler(["Deneyap Servo", "LiquidCrystal I2C"], Json));
        var sonuc = kontrol.Calistir();
        Assert.True(new TeshisSatiri(kontrol.Ad, sonuc, kontrol).TopluUygun);
        Assert.Equal("Eksik: LiquidCrystal I2C", sonuc.Mesaj);
    }

    [Fact]
    public void CevrimdisiKomutCalismaz()
    {
        var kontrol = new KutuphaneKontrol(true, () => throw new Exception());
        Assert.False(kontrol.Onarilabilir);
        Assert.Equal(Durum.Bilgi, kontrol.Calistir().Durum);
    }

    [Fact]
    public void YalnizEksigiOturumdaKurar()
    {
        using var ortam = new OnarimOrtami { KutuphaneJson = Json };
        ortam.Liste.kutuphaneler = ["Deneyap Servo", "LiquidCrystal I2C"];
        ortam.Motor().KutuphaneleriOnar(default, _ => { });
        Assert.Equal(new[] { "list --json", "update-index", "install --no-overwrite \"LiquidCrystal I2C\"" },
            ortam.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()));
        Assert.All(ortam.Komutlar, k => Assert.True(k.KullaniciOturumu));
        Assert.Empty(Directory.GetFiles(ortam.Hedef.Arduino15, "*.yaml"));
    }
}
