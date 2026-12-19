using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using DeneyapOnar;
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
        var depo = new PaketDeposu(Payload, Cache, (_, _) => throw new Exception());
        Assert.Equal(veri, File.ReadAllBytes(depo.Al(Dosya)));
        File.WriteAllText(Path.Combine(Payload, "ide.msi"), "bozuk");
        Assert.Throws<InvalidDataException>(() => depo.Al(Dosya));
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

    private sealed class Sahte : IOnarim
    {
        public readonly List<string> Adimlar = new List<string>();
        public Func<string> Hazirla = () => "ide.msi";
        public bool Saglam;
        public void IdeKapat() => Adimlar.Add("kapat");
        public void AyarlariYedekle() => Adimlar.Add("yedek");
        public bool IdeSaglam() { Adimlar.Add("kontrol"); return Saglam; }
        public string KurucuHazirla() { Adimlar.Add("doğrula"); return Hazirla(); }
        public void Kaldir() => Adimlar.Add("kaldır");
        public void Kur(string dosya) => Adimlar.Add(dosya);
        public void PortlariBosalt() => Adimlar.Add("port");
        public void KartKur(Paket paket) => Adimlar.Add(paket.id);
        public Func<Paket, string> Cab = p => p.id + ".cab";
        public string SurucuHazirla(Paket paket) { Adimlar.Add("cab"); return Cab(paket); }
        public void SurucuKur(Paket paket, string cab) => Adimlar.Add("pnputil " + cab);
    }

    private static void Ide(Sahte s, CancellationToken token = default) =>
        Onarim.Calistir(new IdeKontrol(null, "2"), s, token, _ => { });

    [Fact]
    public void HashTutmazsaKaldirmaVeKurulumYok()
    {
        var depo = new PaketDeposu(Payload, Cache, (_, akim) => akim.WriteByte(4));
        var s = new Sahte { Hazirla = () => depo.Al(Dosya) };
        Assert.Throws<InvalidDataException>(() => Ide(s));
        Assert.Equal(new[] { "kapat", "yedek", "kontrol", "doğrula" }, s.Adimlar);
    }

    [Fact]
    public void IdeSirasi()
    {
        var s = new Sahte();
        Ide(s);
        Assert.Equal(new[] { "kapat", "yedek", "kontrol", "doğrula", "kaldır", "ide.msi" }, s.Adimlar);
        s.Adimlar.Clear();
        s.Saglam = true;
        Ide(s);
        Assert.Equal(new[] { "kapat", "yedek", "kontrol" }, s.Adimlar);
    }

    [Fact]
    public void IptalKaldirmadanOnceDurur()
    {
        using var iptal = new CancellationTokenSource();
        var s = new Sahte { Hazirla = () => { iptal.Cancel(); return "ide.msi"; } };
        Assert.Throws<OperationCanceledException>(() => Ide(s, iptal.Token));
        Assert.DoesNotContain("kaldır", s.Adimlar);
    }

    [Theory]
    [InlineData("pnputil", 259, false)]
    [InlineData("msiexec", 3010, true)]
    [InlineData("NSIS", 0, false)]
    public void CikisKodu(string arac, int kod, bool reboot) => Assert.Equal(reboot, Onarim.Cikis(arac, kod));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KartDiziniManifestleEslesmeli(bool dogru)
    {
        var paket = Manifest.Oku().Bul("arduino:avr");
        var json = @"{""packages"":[{""name"":""arduino"",""platforms"":[{""architecture"":""avr"",
            ""version"":""1.8.8"",""archiveFileName"":""avr-1.8.8.tar.bz2"",""checksum"":""SHA-256:HASH""}]}]}";
        using var akim = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace("HASH", dogru ? paket.sha256 : "00")));
        if (dogru) KartDizini.Dogrula(akim, paket);
        else Assert.Throws<InvalidDataException>(() => KartDizini.Dogrula(akim, paket));
    }

    [Fact]
    public void SurucuSirasi()
    {
        var s = new Sahte();
        var adimlar = new List<string>();
        Onarim.Calistir(new SurucuKontrol(null, Manifest.Oku().Bul("CH340")), s, default, adimlar.Add);
        Assert.Equal(new[] { "cab", "pnputil CH340.cab" }, s.Adimlar);
        Assert.Contains(adimlar, a => a.StartsWith("CH340 sürücüsü kuruluyor"));
        Assert.Throws<InvalidOperationException>(() => Onarim.Cikis("msiexec", 1603));
    }

    [Fact]
    public void CabHashTutmazsaKurulumYok()
    {
        var depo = new PaketDeposu(Payload, Cache, (_, akim) => akim.WriteByte(4));
        var p = Dosya;
        p.url = "https://example.com/surucu.cab";
        var s = new Sahte { Cab = depo.Al };
        Assert.Throws<InvalidDataException>(() =>
            Onarim.Calistir(new SurucuKontrol(null, p), s, default, _ => { }));
        Assert.Equal(new[] { "cab" }, s.Adimlar);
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
    [InlineData(0, false, false)]
    [InlineData(259, false, true)]
    [InlineData(3010, true, true)]
    public void PnputilKodu(int kod, bool yenidenBaslat, bool bilgi)
    {
        var log = new List<string>();
        Assert.Equal(yenidenBaslat, Surucu.Pnputil(kod, log.Add));
        Assert.Equal(bilgi, log.Count > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1641)]
    [InlineData(-536870353)]
    public void PnputilHatasi(int kod) =>
        Assert.Throws<InvalidOperationException>(() => Surucu.Pnputil(kod, _ => { }));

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
        if (basarili) Assert.Equal(yenidenBaslat, Surucu.Kur(Surucu1, "a.cab", gecici, Calistir, _ => { }));
        else Assert.ThrowsAny<Exception>(() => Surucu.Kur(Surucu1, "a.cab", gecici, Calistir, _ => { }));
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
        Assert.Throws<UnauthorizedAccessException>(() => Surucu.Kur(Surucu1, "a.cab", gecici, Calistir, _ => { }, yol =>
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
            Surucu.Kur(Surucu1, "a.cab", gecici, (a, _) => { cagrilar.Add(a); return 0; }, _ => { }));
        Assert.Equal(new[] { "expand" }, cagrilar);
        Assert.False(Directory.Exists(gecici));
    }

    [Theory]
    [InlineData(3, 267011, false)]
    [InlineData(2, 0, false)]
    [InlineData(4, 0, false)]
    [InlineData(3, 0, true)]
    [InlineData(3, 1, true)]
    public void GorevSonucu(int durum, int kod, bool bitti) =>
        Assert.Equal(bitti, Onarim.GorevBitti(durum, kod));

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
