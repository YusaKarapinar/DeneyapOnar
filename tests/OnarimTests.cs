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
    private Paket Dosya => new Paket { id = "test", url = "https://example.com/ide.msi",
        sha256 = Convert.ToHexString(SHA256.HashData(veri)) };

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
    public void YedekTarihi() => Assert.Equal(Path.Combine(kok, "yedek", "20261219-080409"),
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
    public void SurucuKapali()
    {
        var s = new Sahte();
        Assert.Throws<NotSupportedException>(() =>
            Onarim.Calistir(new SurucuKontrol(null, "CH340"), s, default, _ => { }));
        Assert.Empty(s.Adimlar);
        Assert.Throws<InvalidOperationException>(() => Onarim.Cikis("msiexec", 1603));
    }
}
