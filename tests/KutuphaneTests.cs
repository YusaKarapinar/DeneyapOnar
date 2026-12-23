using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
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
        // Katalog yoksa eski yolla sürer.
        Assert.Contains(ortam.Gunluk, s => s.Contains("Kütüphaneler tek tek kurulacak."));
    }

    // arduino-cli'nin yazdığı biçim: "name" bağımlılıklarda ve başka alanların değerinde de geçer.
    private const string Katalog = """
        {
          "libraries": [
            { "name": "A", "version": "1", "sentence": "\"name\": \"Z\" {[", "architectures": ["*"], "size": 1,
              "dependencies": [ { "name": "B" } ], "checksum": "SHA-256:a1" },
            { "name": "A", "version": "2", "checksum": "SHA-256:a2" },
            { "name": "Z", "version": "1", "types": ["name", "A"], "checksum": "SHA-256:z" },
            { "name": "B", "version": "1", "dependencies": [ { "name": "C", "version": "1.0" }, { "name": "A" } ], "checksum": "SHA-256:b" },
            { "version": "3", "name": "C", "checksum": "SHA-256:c" }
          ]
        }
        """;

    private static string Daralt(string katalog, params string[] adlar) =>
        KutuphaneKatalogu.Daralt(new MemoryStream(Encoding.UTF8.GetBytes(katalog)), adlar);

    [Theory]
    [InlineData("A", "a1 a2 b c")]
    [InlineData("C", "c")]
    [InlineData("Z", "z")]
    public void KatalogdaYalnizIstenenVeBagimliliklarKalir(string ad, string beklenen)
    {
        using var kucuk = JsonDocument.Parse(Daralt(Katalog, ad));
        Assert.Equal(beklenen.Split(' '), kucuk.RootElement.GetProperty("libraries").EnumerateArray()
            .Select(k => k.GetProperty("checksum").GetString()["SHA-256:".Length..]));
    }

    [Theory]
    [InlineData(Katalog, "Yok")]
    [InlineData("{\"libraries\":[{\"name\":\"A\"}", "A")]
    [InlineData("", "A")]
    public void EksikVeyaYarimKatalogReddedilir(string katalog, string ad) =>
        Assert.Throws<InvalidDataException>(() => Daralt(katalog, ad));

    [Fact]
    public void AsiriUzunKayitVeIptalTaramayiDurdurur()
    {
        var uzun = "{\"libraries\":[{\"name\":\"A\",\"x\":\"" + new string('a', 2 << 20) + "\"}]}";
        Assert.Throws<InvalidDataException>(() => Daralt(uzun, "A"));
        Assert.Throws<OperationCanceledException>(() => KutuphaneKatalogu.Daralt(
            new MemoryStream(Encoding.UTF8.GetBytes(Katalog)), ["A"], new CancellationToken(true)));
    }

    [Fact]
    public void GeciciDizinYazilamazsaTekTekKurarVeSiler()
    {
        using var ortam = new OnarimOrtami { KutuphaneJson = Json };
        ortam.Liste.kutuphaneler = ["A", "C"];
        Directory.CreateDirectory(ortam.Hedef.Arduino15);
        File.WriteAllText(Path.Combine(ortam.Hedef.Arduino15, "library_index.json"), Katalog);
        ortam.IzinKontrolu = yol =>
        {
            if (Path.GetFileName(yol).StartsWith("kartonar-")) throw new UnauthorizedAccessException("izin yok");
        };

        ortam.Motor().KutuphaneleriOnar(default, _ => { });

        Assert.Equal(new[] { "install --no-overwrite \"A\"", "install --no-overwrite \"C\"" },
            ortam.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()).TakeLast(2));
        Assert.Empty(Directory.GetDirectories(ortam.Hedef.Arduino15, "kartonar-*"));
    }

    [Fact]
    public void YeniInenKatalogBozuksaBirKezDahaIndirilir()
    {
        using var ortam = new OnarimOrtami { KutuphaneJson = Json };
        ortam.Liste.kutuphaneler = ["C"];
        Directory.CreateDirectory(ortam.Hedef.Arduino15);
        var tam = Path.Combine(ortam.Hedef.Arduino15, "library_index.json");
        File.WriteAllText(tam, "{");
        ortam.Komutta = k => { if (k.Arguman.EndsWith("update-index")) File.WriteAllText(tam, Katalog); };

        ortam.Motor().KutuphaneleriOnar(default, _ => { });

        Assert.Equal(new[] { "list --json", "update-index", "install --no-overwrite \"C\"" },
            ortam.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()));
        Assert.Contains("kartonar-", ortam.Komutlar.Last().Arguman);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void KucukKataloglaTekKomuttaKurarVeDiziniSiler(int kurulumKodu, bool taze)
    {
        using var ortam = new OnarimOrtami { KutuphaneJson = Json };
        ortam.Liste.kutuphaneler = ["A", "Deneyap Servo", "C"];
        Directory.CreateDirectory(ortam.Hedef.Arduino15);
        var tam = Path.Combine(ortam.Hedef.Arduino15, "library_index.json");
        File.WriteAllText(tam, Katalog);
        // Yarıda kesilen onarımdan kalan dizin.
        var eski = Path.Combine(ortam.Hedef.Arduino15, "kartonar-eski");
        Directory.CreateDirectory(Path.Combine(eski, "packages"));
        Directory.SetLastWriteTimeUtc(eski, DateTime.UtcNow.AddHours(-2));
        var suren = Directory.CreateDirectory(Path.Combine(ortam.Hedef.Arduino15, "kartonar-suren")).FullName;
        if (!taze) File.SetLastWriteTimeUtc(tam, DateTime.UtcNow.AddHours(-2));
        ortam.Komutta = k =>
        {
            if (!k.Arguman.Contains(" install ")) return;
            var yaml = k.Arguman.Split('"')[1];
            var veri = Path.GetDirectoryName(yaml);
            var ayar = File.ReadAllText(yaml);
            Assert.Contains("data: '" + veri.Replace("'", "''") + "'", ayar);
            Assert.DoesNotContain("additional_urls", ayar);
            Assert.Equal(4, JsonDocument.Parse(File.ReadAllText(Path.Combine(veri, "library_index.json")))
                .RootElement.GetProperty("libraries").GetArrayLength());
            // Yeni dizine izin yazılmaz, devralınan izin denetlenir.
            Assert.DoesNotContain((veri, ortam.Hedef.Sid), ortam.HazirlananDizinler);
            // arduino-cli de dizine yazar.
            Directory.CreateDirectory(Path.Combine(veri, "packages", "builtin"));
            File.WriteAllText(Path.Combine(veri, "inventory.yaml"), "");
            if (kurulumKodu != 0) ortam.CikisKodlari[KomutAraci.ArduinoCli] = kurulumKodu;
        };

        var hata = Record.Exception(() => ortam.Motor().KutuphaneleriOnar(default, _ => { }));

        Assert.Equal(kurulumKodu != 0, hata != null);
        Assert.Equal(new[] { "list --json", "update-index", "install --no-overwrite \"A\" \"C\"" }
            .Where(k => !taze || k != "update-index"), ortam.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()));
        Assert.Equal(new[] { suren }, Directory.GetDirectories(ortam.Hedef.Arduino15, "kartonar-*"));
        Assert.Equal(Katalog, File.ReadAllText(tam));
    }
}
