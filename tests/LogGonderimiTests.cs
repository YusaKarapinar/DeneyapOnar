using System;
using System.IO;
using System.Net;
using KartOnar;
using Xunit;

public sealed class LogGonderimiTests : IDisposable, ILogAktarici
{
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private const string Yanit = "{\"kod\":\"K7M2QX\",\"url\":\"https://ornek.test/log/K7M2QX\",\"silinme\":\"2027-01-01T00:00:00Z\"}";
    private int kalan, cagrilar;
    private LogKuyrugu kuyruk;
    public LogGonderimiTests()
    {
        Directory.CreateDirectory(Path.Combine(kok, "logs"));
        Directory.CreateDirectory(Path.Combine(kok, "kuyruk"));
        kuyruk = new LogKuyrugu(kok);
    }
    public void Dispose() => Directory.Delete(kok, true);
    public string Gonder(byte[] json)
    {
        cagrilar++;
        if (kalan-- <= 0) throw new WebException();
        return Yanit;
    }

    [Fact]
    public void OnaySonrasiEklenenVeyaDegisenKayitGonderilmez()
    {
        foreach (var ad in new[] { "a", "b", "c" }) kuyruk.Gonder(ad, new byte[1], this);
        var onay = kuyruk.Onizle("c");
        Assert.Equal(2, onay.Count);
        kuyruk.Gonder("b", new byte[2], this);
        kuyruk.Gonder("d", new byte[1], this);
        kalan = 10;
        kuyruk.Gonder("c", new byte[1], this, onay);
        Assert.Equal(7, cagrilar);
        Assert.Equal(2, kuyruk.Adet);
    }

    [Fact]
    public void KuyrukSiniriKismiHataVeTekrar()
    {
        for (int i = 0; i < 11; i++) Assert.Null(kuyruk.Gonder($"{i:D2}.log", new byte[1], this));
        Assert.Equal(10, kuyruk.Adet);
        Assert.False(File.Exists(Path.Combine(kok, "kuyruk", "00.log.json")));
        kalan = 2;
        Assert.Equal("K7M2QX", kuyruk.Gonder("11.log", new byte[1], this).kod);
        Assert.Equal(9, kuyruk.Adet);
        Assert.False(File.Exists(Path.Combine(kok, "kuyruk", "01.log.json")));
        kalan = 10;
        kuyruk.Gonder("11.log", new byte[1], this);
        Assert.Equal(0, kuyruk.Adet);
        Assert.Equal(23, cagrilar);
    }

    [Fact]
    public void BaglantiEngellenir()
    {
        if (OperatingSystem.IsWindows()) return;
        File.CreateSymbolicLink(Path.Combine(kok, "kuyruk", "x.log.json"), Path.Combine(kok, "logs"));
        Assert.Throws<InvalidDataException>(() => kuyruk.Gonder("x.log", new byte[1], this));
    }

    [Fact]
    public void KirpmaHamLoguKorur()
    {
        string ham = new string('ş', 600000) + "son";
        var p = new LogPaketi { log = ham };
        var json = LogGonderimi.HazirlaJson(p);
        Assert.True(json.Length <= 1048576);
        var log = LogGonderimi.Oku<LogPaketi>(json).log;
        Assert.StartsWith("_Log başı", log);
        Assert.EndsWith("son", log);
        Assert.Equal(ham, p.log);
    }

    [Fact]
    public void YanitVeAdres()
    {
        Assert.False(LogGonderimi.Adres(null));
        Assert.False(LogGonderimi.Adres("http://ornek.test"));
        Assert.True(LogGonderimi.Adres("https://ornek.test"));
        Assert.Throws<InvalidDataException>(() => LogGonderimi.SonucOku(Yanit.Replace("https", "http")));
        Assert.Throws<InvalidDataException>(() => LogGonderimi.SonucOku(Yanit.Replace("K7M2QX", "000000")));
        var s = LogGonderimi.SonucOku(Yanit);
        var b = new BildirimBilgisi { LogKodu = s.kod, LogUrl = s.url, Bilgisayar = "PC", Surum = "1", Windows = "11", Log = "" };
        Assert.Contains(s.url, Uri.UnescapeDataString(SorunBildirimi.Url(b)));
    }

    [Fact]
    public void EskiLoglarTemizlenir()
    {
        var logs = Path.Combine(kok, "logs");
        for (int i = 0; i < 52; i++) File.WriteAllText(Path.Combine(logs, i + ".log"), "");
        File.SetLastWriteTimeUtc(Path.Combine(logs, "1.log"), DateTime.UtcNow.AddDays(-31));
        LogKuyrugu.Temizle(logs);
        Assert.False(File.Exists(Path.Combine(logs, "1.log")));
        Assert.Equal(50, Directory.GetFiles(logs).Length);
    }
}
