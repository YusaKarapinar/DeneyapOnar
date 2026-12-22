using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using KartOnar;
using Xunit;

public sealed class LogGonderimiTests : IDisposable, ILogAktarici
{
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private const string Yanit = "{\"kod\":\"K7M2QX\",\"url\":\"https://ornek.test/log/K7M2QX\",\"silinme\":\"2027-01-01T00:00:00Z\"}";
    private readonly List<byte[]> denemeler = new();
    private int kalan, cagrilar;
    private LogKuyrugu kuyruk;
    public LogGonderimiTests()
    {
        Directory.CreateDirectory(Path.Combine(kok, "logs"));
        Directory.CreateDirectory(Path.Combine(kok, "kuyruk"));
        kuyruk = new LogKuyrugu(kok);
    }
    public void Dispose() => Directory.Delete(kok, true);
    public string KokAdres => "https://ornek.test";
    public string Gonder(byte[] json)
    {
        denemeler.Add(json);
        cagrilar++;
        if (kalan-- <= 0) throw new WebException();
        return json[0] == 1 ? yanit : Yanit;
    }

    private string yanit = Yanit.Replace("ornek.test", "baska.test");

    private LogAktarimi Aktarim(Oturum oturum)
    {
        oturum.CalismaDiziniHazirla(true);
        oturum.Tara();
        return new LogAktarimi(oturum, this, kok, () => throw new InvalidOperationException());
    }

    [Fact]
    public void KirpilanGunlukVeBekleyenKayitOnizlendigiGibiGonderilir()
    {
        using var ortam = new OturumTests.SahteOrtam();
        var oturum = new Oturum(ortam);
        var aktarim = Aktarim(oturum);
        var ek = LogGonderimi.Yaz(new LogPaketi { log = "önceki" });
        Assert.Null(kuyruk.Gonder("eski.log", ek, this));
        var onizleme = aktarim.Onizle(new string('ş', 600000) + "son");
        Assert.True(onizleme.Kirpildi);
        Assert.Equal(1, onizleme.EkSayisi);
        Assert.Equal(1, cagrilar);
        Assert.Null(kuyruk.Gonder("yeni.log", new byte[1], this));
        kalan = 3;
        Assert.Equal("K7M2QX", onizleme.Gonder().kod);
        Assert.Equal(4, cagrilar);
        var json = denemeler[2];
        Assert.True(json.Length <= LogGonderimi.Sinir);
        var paket = LogGonderimi.Oku<LogPaketi>(json);
        Assert.EndsWith("son", paket.log);
        Assert.Equal(ortam.UygulamaSurumu, paket.commit);
        Assert.Equal(oturum.SonTeshis.Satirlar.Count, paket.teshis.Length);
        Assert.Equal(ek, denemeler[3]);
        Assert.Equal(Encoding.UTF8.GetString(json) + Environment.NewLine + Environment.NewLine +
            Encoding.UTF8.GetString(ek), onizleme.Icerik);
        Assert.Equal(1, LogAktarimi.BekleyenSayisi(kok));
        Assert.Contains("Log gönderildi: K7M2QX", oturum.LogMetni);
    }

    [Fact]
    public void BaglantiHatasindaOnaylananBaytlarSaklanirVeKonsolKuyruguGonderir()
    {
        using var ortam = new OturumTests.SahteOrtam();
        var oturum = new Oturum(ortam);
        var aktarim = Aktarim(oturum);
        var onizleme = aktarim.Onizle("kısa günlük");
        Assert.False(onizleme.Kirpildi);
        Assert.Equal(0, onizleme.EkSayisi);
        Assert.Null(onizleme.Gonder());
        var yol = Path.Combine(kok, "kuyruk", Path.GetFileName(oturum.LogYolu) + ".json");
        var veri = File.ReadAllBytes(yol);
        Assert.Equal(Encoding.UTF8.GetBytes(onizleme.Icerik), veri);
        Assert.Equal("kısa günlük", LogGonderimi.Oku<LogPaketi>(veri).log);
        Assert.Contains("Log gönderilemedi, kuyruğa alındı.", oturum.LogMetni);
        Assert.Equal(0, aktarim.Onizle("tekrar").EkSayisi);

        kalan = 2;
        Assert.Equal("K7M2QX", Aktarim(new Oturum(ortam)).Gonder("yeni").kod);
        Assert.Equal(veri, denemeler[2]);
        Assert.Equal(0, kuyruk.Adet);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GecersizYanitBasariOlarakKaydedilmez(bool tarih)
    {
        if (tarih) yanit = Yanit.Replace("2027-01-01T00:00:00Z", "bozuk");
        kalan = 1;
        Assert.Throws<InvalidDataException>(() => kuyruk.Gonder("x", new byte[] { 1 }, this));
        Assert.False(File.Exists(Path.Combine(kok, "logs", "gonderilenler.json")));
    }

    [Fact]
    public void TekrardaFarkliSunucuBekleyenDosyayiKorur()
    {
        Assert.Null(kuyruk.Gonder("x", new byte[] { 1 }, this));
        kalan = 2;
        Assert.Throws<InvalidDataException>(() => kuyruk.Gonder("y", new byte[1], this));
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Path.Combine(kok, "kuyruk", "x.json")));
        yanit = Yanit;
        kalan = 1;
        kuyruk.Gonder("y", new byte[1], this);
        Assert.Equal(4, cagrilar);
        Assert.Equal(0, kuyruk.Adet);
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
        Assert.Throws<InvalidDataException>(() => LogGonderimi.SonucOku(Yanit.Replace("https", "http"), KokAdres));
        Assert.Throws<InvalidDataException>(() => LogGonderimi.SonucOku(Yanit.Replace("K7M2QX", "000000"), KokAdres));
        var s = LogGonderimi.SonucOku(Yanit, KokAdres);
        var b = new BildirimBilgisi { LogKodu = s.kod, LogUrl = s.url, Bilgisayar = "PC", Surum = "1", Windows = "11", Log = "" };
        Assert.Contains(s.url, Uri.UnescapeDataString(SorunBildirimi.Url(b)));
    }

    [Fact]
    public void EskiLoglarTemizlenir()
    {
        var logs = Path.Combine(kok, "logs");
        var simdi = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        var eski = Path.Combine(logs, "eski.log");
        var yeni1 = Path.Combine(logs, "yeni1.log");
        var yeni2 = Path.Combine(logs, "yeni2.log");
        var yeni3 = Path.Combine(logs, "yeni3.log");
        File.WriteAllText(eski, new string('a', 100));
        File.WriteAllText(yeni1, new string('b', 600));
        File.WriteAllText(yeni2, new string('c', 600));
        File.WriteAllText(yeni3, new string('d', 600));
        File.SetLastWriteTimeUtc(eski, simdi.AddDays(-91));
        File.SetLastWriteTimeUtc(yeni1, simdi.AddDays(-89));
        File.SetLastWriteTimeUtc(yeni2, simdi.AddDays(-2));
        File.SetLastWriteTimeUtc(yeni3, simdi.AddDays(-1));

        // 90 günden eski dosya silinir; kalanlarda 1300 bayt sınırı en yeni 2 dosyayı (1200 bayt) tutar.
        LogKuyrugu.Temizle(logs, simdi, azamiBayt: 1300);
        Assert.False(File.Exists(eski));
        Assert.False(File.Exists(yeni1));
        Assert.True(File.Exists(yeni2));
        Assert.True(File.Exists(yeni3));
        Assert.Equal(90, LogKuyrugu.SaklamaGunu);
        Assert.Equal(50L * 1024 * 1024, LogKuyrugu.AzamiToplamBayt);
    }
}
