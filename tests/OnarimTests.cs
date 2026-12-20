using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using KartOnar;
using Xunit;

public sealed class OnarimTests : IDisposable
{
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private string Payload => Path.Combine(kok, "payload");
    private string Cache => Path.Combine(kok, "cache");
    private Profil Profil => new Profil("öğrenci", "S1", Path.Combine(kok, "O'Brien"));
    private readonly byte[] veri = { 1, 2, 3 };
    private Paket Dosya => new Paket
    {
        id = "test",
        url = "https://example.com/ide.msi",
        sha256 = Convert.ToHexString(SHA256.HashData(veri))
    };

    public void Dispose() => Directory.Delete(kok, true);

    [Fact]
    public void PayloadOncelikli()
    {
        Directory.CreateDirectory(Payload);
        File.WriteAllBytes(Path.Combine(Payload, "ide.msi"), veri);
        var olaylar = new List<IndirmeDurumu>();
        var depo = new PaketDeposu(Payload, Cache, (_, _) => throw new Exception(), olaylar.Add);
        Assert.Equal(veri, File.ReadAllBytes(depo.Al(Dosya)));
        Assert.Equal(100, Assert.Single(olaylar, o => o.Son).Yuzde);
        File.WriteAllText(Path.Combine(Payload, "ide.msi"), "bozuk");
        Assert.Throws<InvalidDataException>(() => depo.Al(Dosya));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YerelPaketDogrulanirVeOnbellegeAlinir(bool saglam)
    {
        int ag = 0, yerel = 0;
        var depo = new PaketDeposu(Payload, Cache, (_, akim) => { ag++; akim.Write(veri); });
        bool Dagit(string yol)
        {
            yerel++;
            File.WriteAllBytes(yol, saglam ? veri : new byte[] { 0 });
            return true;
        }
        var hedef = depo.Al(Dosya, Dagit);
        Assert.Equal(veri, File.ReadAllBytes(hedef));
        Assert.Equal(hedef, depo.Al(Dosya, Dagit));
        Assert.Equal(1, yerel);
        Assert.Equal(saglam ? 0 : 1, ag);
    }

    [Fact]
    public void PinYoksaIndirmeYok()
    {
        var depo = new PaketDeposu(Payload, Cache, (_, _) => throw new Exception());
        var p = Dosya;
        p.sha256 = null;
        Assert.Throws<InvalidDataException>(() => depo.Al(p));
        Assert.False(Directory.Exists(Cache));
    }

    [Fact]
    public void YarimIndirmeTemizlenirVeCacheDogrulanir()
    {
        int sayi = 0;
        var depo = new PaketDeposu(Payload, Cache, (_, akim) =>
        {
            akim.Write(veri);
            if (++sayi == 1) throw new IOException();
        });
        Assert.Throws<IOException>(() => depo.Al(Dosya));
        Assert.Empty(Directory.GetFiles(Cache, "*", SearchOption.AllDirectories));
        var yol = depo.Al(Dosya);
        Assert.Equal(yol, depo.Al(Dosya));
        Assert.Equal(2, sayi);
        File.WriteAllText(yol, "bozuk");
        Assert.Equal(veri, File.ReadAllBytes(depo.Al(Dosya)));
        Assert.Equal(3, sayi);
    }

    [Fact]
    public void YedekTarihi() => Assert.Equal(Path.Combine(kok, "yedek", "20261219-080409-000"),
        Yollar.Yedek(kok, new DateTime(2026, 12, 19, 8, 4, 9)));

    [Theory]
    [InlineData("Documents")]
    [InlineData("Documents/Arduino")]
    [InlineData("documents/ARDUINO/deneme.ino")]
    [InlineData(".arduinoIDE/../Documents/Arduino/x")]
    [InlineData("AppData/Local/Arduino15/../../../Documents/Arduino")]
    public void KodKorunur(string yol) => Assert.Throws<InvalidDataException>(() =>
        Yollar.Yazilabilir(Profil, Path.Combine(Profil.Kok, yol)));

    [Fact]
    public void BaglantiUzerindenYazilamaz()
    {
        if (OperatingSystem.IsWindows()) return; // Sembolik bağlantı ayrıcalığı gerektirir.
        Directory.CreateDirectory(Yollar.Eskiz(Profil));
        Directory.CreateDirectory(Profil.Yerel);
        Directory.CreateSymbolicLink(Profil.Arduino15, Yollar.Eskiz(Profil));
        Assert.Throws<InvalidDataException>(() => Yollar.Yazilabilir(Profil, Path.Combine(Profil.Arduino15, "x")));
    }

    [Fact]
    public void YamlHedefProfiliKullanir()
    {
        var yaml = Yollar.Yaml(Profil, "https://example.com/index.json", false);
        Assert.Contains("data: '" + Profil.Arduino15.Replace("'", "''") + "'", yaml);
        Assert.Contains("user: '" + Yollar.Eskiz(Profil).Replace("'", "''") + "'", yaml);
        Assert.Contains("https://example.com/index.json", yaml);
        Assert.DoesNotContain("proxy:", yaml);
        Assert.Contains("proxy:", Yollar.Yaml(Profil, "file:///index.json", true));
    }

    private sealed class SurucuKomutu(Func<string, string, int> calistir) : IKomut
    {
        public KomutSonucu HamCalistir(KomutIstegi istek) =>
            new KomutSonucu(calistir(Path.GetFileNameWithoutExtension(istek.Exe), istek.Arguman), "", "");
        public KomutSonucu Calistir(KomutIstegi istek) =>
            KomutPolitikasi.Uygula(istek, HamCalistir(istek), null);
    }

    private Paket Surucu1 => new Paket { id = "CH340", version = "3.9.2024.09", inf = "CH341SER.INF" };

    [Fact]
    public void InfYoluManifesttenGelir()
    {
        Assert.Equal(Path.Combine("d", "CH341SER.INF"), Surucu.InfYolu("d", Surucu1));
        foreach (var kotu in new[] { null, "..", @"..\x.inf", "a/b.inf", "x.exe" })
        {
            var p = Surucu1;
            p.inf = kotu;
            Assert.Throws<InvalidDataException>(() => Surucu.InfYolu("d", p));
        }
    }

    [Theory]
    [InlineData(0, 0, true, false)]
    [InlineData(0, 3010, true, true)]
    [InlineData(5, 0, false, false)]
    [InlineData(0, 2, false, false)]
    public void SurucuKurulumu(int expand, int pnputil, bool basarili, bool yenidenBaslat)
    {
        var gecici = Path.Combine(kok, "tmp");
        var cagrilar = new List<string>();
        int Calistir(string arac, string arg)
        {
            cagrilar.Add(arac + " " + arg);
            if (arac == "expand") File.WriteAllText(Path.Combine(gecici, "CH341SER.INF"), "x");
            return arac == "expand" ? expand : pnputil;
        }
        if (basarili) Assert.Equal(yenidenBaslat, Surucu.Kur(Surucu1, "a.cab", gecici, new SurucuKomutu(Calistir), ad => ad, _ => { }));
        else Assert.ThrowsAny<Exception>(() => Surucu.Kur(Surucu1, "a.cab", gecici, new SurucuKomutu(Calistir), ad => ad, _ => { }));
        Assert.False(Directory.Exists(gecici));
        Assert.Equal("expand -F:* \"a.cab\" \"" + gecici + "\"", cagrilar[0]);
        if (expand != 0) Assert.Single(cagrilar);
        else Assert.Equal("pnputil /add-driver \"" + Path.Combine(gecici, "CH341SER.INF") + "\" /install", cagrilar[1]);
    }

    [Fact]
    public void DogrulamaReddederseKurulumYok()
    {
        var gecici = Path.Combine(kok, "tmp");
        var cagrilar = new List<string>();
        int Calistir(string arac, string arg)
        {
            cagrilar.Add(arac);
            File.WriteAllText(Path.Combine(gecici, "CH341SER.INF"), "x");
            return 0;
        }
        var dogrulanan = new List<string>();
        Assert.Throws<UnauthorizedAccessException>(() => Surucu.Kur(Surucu1, "a.cab", gecici, new SurucuKomutu(Calistir), ad => ad, _ => { }, yol =>
        {
            dogrulanan.Add(yol);
            if (yol.EndsWith(".INF")) throw new UnauthorizedAccessException();
        }));
        Assert.Equal(new[] { gecici, Path.Combine(gecici, "CH341SER.INF") }, dogrulanan);
        Assert.Equal(new[] { "expand" }, cagrilar);
        Assert.False(Directory.Exists(gecici));
    }

    [Fact]
    public void InfYoksaPnputilYok()
    {
        var gecici = Path.Combine(kok, "tmp");
        var cagrilar = new List<string>();
        Assert.Throws<FileNotFoundException>(() =>
            Surucu.Kur(Surucu1, "a.cab", gecici, new SurucuKomutu((a, _) => { cagrilar.Add(a); return 0; }), ad => ad, _ => { }));
        Assert.Equal(new[] { "expand" }, cagrilar);
        Assert.False(Directory.Exists(gecici));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void YedekGeriAlinir(bool kurulum)
    {
        var eski = Path.Combine(Profil.Arduino15, "packages", "arduino", "hardware", "avr", "1.8.8");
        Directory.CreateDirectory(eski);
        var dosya = Path.Combine(eski, "boards.txt");
        File.WriteAllText(dosya, "eski");
        var islem = new YedekIslemi(Profil, _ => { });
        Assert.ThrowsAny<IOException>(() => islem.Calistir(() =>
        {
            islem.Al(eski, Path.Combine(kok, "yedek"));
            if (!kurulum) islem.Al(Path.Combine(Profil.Arduino15, "yok"), Path.Combine(kok, "ikinci"));
            Directory.CreateDirectory(eski);
            File.WriteAllText(dosya, "yarım");
            throw new IOException("CLI başarısız");
        }));
        Assert.Equal("eski", File.ReadAllText(dosya));
    }

    [Fact]
    public void YanOzetDiziniGuvenilirYapmaz()
    {
        var yol = Path.Combine(kok, "package_index.json");
        File.WriteAllBytes(yol, veri);
        File.WriteAllText(yol + ".sha256", Dosya.sha256);
        foreach (var id in new[] { "arduino:avr", "deneyap:esp32" })
        {
            var paket = Manifest.Oku().Bul(id);
            Assert.Equal(64, paket.indexSha256.Length);
            Assert.Throws<InvalidDataException>(() => PaketDeposu.Dogrula(yol, paket.indexSha256));
        }
    }
}
