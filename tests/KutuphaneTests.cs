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

    [Theory]
    [InlineData("name= Deneyap Servo \r\nversion=1.1.1\r\n", "Servo", 0)]
    [InlineData("version=1.1.1\nname=deneyap servo", "Servo", 0)]
    [InlineData("name=Başka", "Deneyap Servo", 1)]
    [InlineData("#name=Deneyap Servo", "Servo", 1)]
    [InlineData("name=Deneyap Servo", ".Servo", 1)]
    [InlineData(null, "Deneyap Servo", 1)]
    public void HepsiKlasordeBulunursaKomutCalismaz(string ozellikler, string klasor, int komutSayisi)
    {
        using var ortam = new OnarimOrtami { KutuphaneJson = Json };
        ortam.IdeCliKoy();
        ortam.Liste.kutuphaneler = ["Deneyap Servo"];
        // arduino-cli açılışta eksik dizinleri indirmesin.
        ortam.Komutta = k => Assert.Contains("proxy: 'http://127.0.0.1:1'", File.ReadAllText(k.Arguman.Split('"')[1]));
        var dizin = Path.Combine(Yollar.Eskiz(ortam.Hedef), "libraries", klasor);
        Directory.CreateDirectory(dizin);
        if (ozellikler != null) File.WriteAllText(Path.Combine(dizin, "library.properties"), ozellikler);
        var arduino = new ArduinoAraclari(ortam.Hedef, ortam.Liste, ortam, ortam, ortam.Log);

        var sonuc = new AtolyeKutuphaneleri(ortam.Hedef, ortam.Liste, ortam, arduino, default).Kontrol().Calistir();

        // Klasörden anlaşılamayanı arduino-cli bulur.
        Assert.Equal(Durum.Tamam, sonuc.Durum);
        Assert.Equal(komutSayisi, ortam.Komutlar.Count);
    }

    [Theory]
    [InlineData("name=Deneyap Servo", "Eksik: LCD")]
    [InlineData("version=1", "Eksik: Deneyap Servo, LCD • Adı okunamayan klasör: 1. Eksik görünen kütüphane kurulu olabilir.")]
    public void CliYoksaTaramaIndirmezKlasordenOkunaniBildirir(string ozellikler, string beklenen)
    {
        using var ortam = new OnarimOrtami();
        ortam.Indirmede = _ => Assert.Fail("Tarama indirme yaptı.");
        ortam.Liste.kutuphaneler = ["Deneyap Servo", "LCD"];
        var dizin = Path.Combine(Yollar.Eskiz(ortam.Hedef), "libraries", "Servo");
        Directory.CreateDirectory(dizin);
        File.WriteAllText(Path.Combine(dizin, "library.properties"), ozellikler);

        var kontrol = AtolyeKutuphaneleri.Teshis(ortam.Hedef, ortam.Liste, ortam, ortam, ortam);
        var sonuc = kontrol.Calistir();

        Assert.Equal(beklenen, sonuc.Mesaj);
        Assert.True(new TeshisSatiri(kontrol.Ad, sonuc, kontrol).TopluUygun);
        Assert.Empty(ortam.Komutlar);
        Assert.False(Directory.Exists(Path.Combine(ortam.KorumaliKok, "cache")));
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
        var indirilen = 0;
        ortam.Indirmede = _ => indirilen++;
        ortam.Komutta = k => Assert.DoesNotContain("proxy", File.ReadAllText(k.Arguman.Split('"')[1]));
        ortam.Motor().KutuphaneleriOnar(default, _ => { });
        Assert.Equal(1, indirilen);
        Assert.Equal(new[] { "list --json", "update-index", "install --no-overwrite \"LiquidCrystal I2C\"" },
            ortam.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()));
        Assert.All(ortam.Komutlar, k => Assert.True(k.KullaniciOturumu));
        Assert.Empty(Directory.GetFiles(ortam.Hedef.Arduino15, "*.yaml"));
    }
}
