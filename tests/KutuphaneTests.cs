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

    [Theory]
    [InlineData(true, Durum.Bilgi)]
    [InlineData(false, Durum.Uyari)]
    public void UygunOlmayanOturumdaKomutCalismaz(bool cevrimdisi, Durum beklenen)
    {
        using var ortam = new OnarimOrtami();
        if (cevrimdisi) Directory.CreateDirectory(ortam.PayloadDizini);
        else ortam.Hedef = new Profil("admin", "S-1-5-21-9", ortam.Hedef.Kok, yoneticiyeDonuldu: true);
        Directory.CreateDirectory(Path.Combine(Yollar.Eskiz(ortam.Hedef), "libraries"));
        var arduino = new ArduinoAraclari(ortam.Hedef, ortam.Liste, ortam, ortam, ortam.Log);
        var kontrol = new AtolyeKutuphaneleri(ortam.Hedef, ortam.Liste, ortam, arduino, default).Kontrol();

        Assert.False(kontrol.Onarilabilir);
        Assert.Equal(beklenen, kontrol.Calistir().Durum);
        Assert.Throws<InvalidOperationException>(() => ortam.Motor().KutuphaneleriOnar(default, _ => { }));
        Assert.Empty(ortam.Komutlar);
    }

    [Fact]
    public void ListelemeHatasindaYamlSilinir()
    {
        using var ortam = new OnarimOrtami();
        ortam.CikisKodlari[KomutAraci.ArduinoCli] = 1;
        Assert.Throws<InvalidOperationException>(() => ortam.Motor().KutuphaneleriOnar(default, _ => { }));
        Assert.EndsWith(" lib list --json", Assert.Single(ortam.Komutlar).Arguman);
        Assert.Empty(Directory.GetFiles(ortam.Hedef.Arduino15, "*.yaml"));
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
