using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading;
using KartOnar;
using Xunit;

public sealed class KartOnarimTests
{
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

    private static string DosyaAdi(string url) => Path.GetFileName(new Uri(url).AbsolutePath);
    private static string Ozet(byte[] veri) => Convert.ToHexString(SHA256.HashData(veri));

    private static void PayloadYaz(OnarimOrtami o, string hata = null)
    {
        var ek = Path.Combine(o.PayloadDizini, "Arduino15");
        var araclar = Directory.CreateDirectory(Path.Combine(ek, "staging", "packages")).FullName;
        foreach (var dosya in o.Dosyalar)
            File.WriteAllBytes(Path.Combine(o.PayloadDizini, Path.GetFileName(dosya.Key.AbsolutePath)), dosya.Value);
        byte[] arac = [1, 2, 3];
        File.WriteAllBytes(Path.Combine(araclar, "arac.zip"), hata == "arac" ? [0] : arac);
        File.WriteAllText(Path.Combine(araclar, "arac.zip.sha256"), "yan dosya");
        foreach (var p in o.Liste.packages.Where(p => p.index != null))
        {
            var ozet = hata == "belirsiz" && p.id == "arduino:avr" ? Ozet([4]) : Ozet(arac);
            var veri = OnarimOrtami.Dizin(p, ozet);
            if (hata == "platform" && p.id == "deneyap:esp32")
                veri = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(veri).Replace(p.sha256, Ozet([5])));
            File.WriteAllBytes(Path.Combine(ek, DosyaAdi(p.index)), veri);
            if (hata != "dizin" || p.id != "arduino:avr") p.indexSha256 = Ozet(veri);
        }
    }

    private static string IdeCliYaz(string dizin)
    {
        var cli = Path.Combine(dizin, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(cli));
        File.WriteAllText(cli, "ide");
        return cli;
    }

    [Theory]
    [InlineData("2.3.2", false)]
    [InlineData("2.3.3", true)]
    [InlineData(null, true)]
    [InlineData("bilinmiyor", true)]
    public void ProfilIdeSurumuneGoreCliSecilir(string surum, bool ide)
    {
        using var o = new OnarimOrtami();
        var cli = IdeCliYaz(o.Hedef.IdeKurulum);
        o.Kurulumlar = [new IdeKurulum(o.Hedef.IdeKurulum.ToUpperInvariant() + "\\", surum)];
        var araclar = new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log);
        var secilen = araclar.Cli(araclar.Depo(default));
        if (ide) Assert.Equal(cli, secilen);
        else Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(secilen));
    }

    [Fact]
    public void EskiGenelIdeAtlanipYeniProfilCliSecilir()
    {
        using var o = new OnarimOrtami();
        IdeCliYaz(o.GenelIdeDizini);
        var cli = IdeCliYaz(o.Hedef.IdeKurulum);
        o.Kurulumlar = [new IdeKurulum(o.GenelIdeDizini, "2.3.2"), new IdeKurulum(o.Hedef.IdeKurulum, "2.3.4")];
        var araclar = new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log);
        Assert.Equal(cli, araclar.Cli(araclar.Depo(default)));
    }

    private static void Kart(OnarimOrtami o) =>
        o.Motor().Calistir(new PaketKontrol(o, o.Liste.Bul("deneyap:esp32")), default, o.Gunluk.Add);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KartKaynaklariYamlVeKurulumDogrulanir(bool cevrimdisi)
    {
        using var o = new OnarimOrtami();
        var p = o.Liste.Bul("deneyap:esp32");
        var veri = o.Hedef.Arduino15;
        var staging = Path.Combine(veri, "staging", "packages");
        var index = Path.Combine(veri, DosyaAdi(p.index));
        var cli = Path.Combine(o.GenelIdeDizini, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
        if (cevrimdisi)
        {
            PayloadYaz(o);
            o.Dosyalar.Clear();
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cli));
            File.WriteAllText(cli, "ide");
        }

        var izinler = new List<string>();
        o.IzinKontrolu = izinler.Add;
        o.Komutta = k =>
        {
            Assert.True(k.KullaniciOturumu);
            Assert.Equal(KomutAraci.ArduinoCli, k.Arac);
            if (cevrimdisi) Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(k.Exe));
            else Assert.Equal(cli, k.Exe);
            var yaml = Assert.Single(Directory.GetFiles(veri, "*.yaml"));
            Assert.StartsWith("--config-file \"" + yaml + "\" core ", k.Arguman);
            var metin = File.ReadAllText(yaml);
            Assert.Contains("data: '" + veri.Replace("'", "''") + "'", metin);
            Assert.Contains(cevrimdisi ? new Uri(index).AbsoluteUri.Replace("'", "''") : p.index, metin);
            Assert.Equal(cevrimdisi, metin.Contains("proxy: 'http://127.0.0.1:1'"));
        };
        Kart(o);
        Assert.Equal(new[] { (veri, o.Hedef.Sid), (staging, o.Hedef.Sid) }, o.HazirlananDizinler);
        if (cevrimdisi)
        {
            Assert.Single(o.Komutlar);
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(staging, "arac.zip")));
            Assert.False(File.Exists(Path.Combine(staging, "arac.zip.sha256")));
            Assert.Equal(p.indexSha256, Ozet(File.ReadAllBytes(index)));
        }
        else
        {
            Assert.Equal(2, o.Komutlar.Count);
            Assert.EndsWith("core update-index", o.Komutlar[0].Arguman);
        }
        Assert.EndsWith("core install --skip-pre-uninstall --skip-post-install " + p.id + "@" + p.version,
            o.Komutlar.Last().Arguman);
        Assert.Equal(p.sha256, Ozet(File.ReadAllBytes(Path.Combine(staging, DosyaAdi(p.url)))));
        var hedef = Path.Combine(veri, "packages", "deneyap", "hardware", "esp32", p.version);
        Assert.Equal(new[] { hedef, Path.Combine(hedef, "boards.txt") }, izinler);
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
    }

    [Theory]
    [InlineData("dizin", "SHA256 uyuşmuyor")]
    [InlineData("arac", "SHA256 uyuşmuyor")]
    [InlineData("belirsiz", "Araç özeti belirsiz")]
    [InlineData("platform", "Kart dizini manifest ile uyuşmuyor")]
    public void BozukPayloadKurulumuDurdururVeEskiDiziniGeriAlir(string hata, string mesaj)
    {
        using var o = new OnarimOrtami();
        PayloadYaz(o, hata);
        var veri = Directory.CreateDirectory(o.Hedef.Arduino15).FullName;
        var index = Path.Combine(veri, DosyaAdi(o.Liste.Bul("deneyap:esp32").index));
        File.WriteAllText(index, "eski");
        Assert.StartsWith(mesaj, Assert.Throws<InvalidDataException>(() => Kart(o)).Message);
        Assert.Empty(o.Komutlar);
        Assert.Equal("eski", File.ReadAllText(index));
        Assert.Contains("Geri yüklendi " + index, o.Gunluk);
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CliHatasindaDonanimGeriYuklenirVeGeciciYamlSilinir(bool cevrimdisi)
    {
        using var o = new OnarimOrtami();
        if (cevrimdisi) PayloadYaz(o);
        var veri = o.Hedef.Arduino15;
        var eski = Path.Combine(veri, "packages", "deneyap", "hardware", "esp32", "1.0");
        Directory.CreateDirectory(eski);
        var platform = Path.Combine(eski, "platform.txt");
        File.WriteAllText(platform, "eski sürüm");
        o.Komutta = k =>
        {
            if (!k.Arguman.Contains("core install")) return;
            Assert.False(Directory.Exists(eski));
            Directory.CreateDirectory(eski);
            File.WriteAllText(platform, "yarım");
            throw new IOException("CLI hatası");
        };
        Assert.Equal("CLI hatası", Assert.Throws<IOException>(() => Kart(o)).Message);
        Assert.Equal("eski sürüm", File.ReadAllText(platform));
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
    }

    [Fact]
    public void KartYazmaIzniHatasindaEskiSurumGeriGelir()
    {
        using var o = new OnarimOrtami();
        var veri = o.Hedef.Arduino15;
        var donanim = Path.Combine(veri, "packages", "deneyap", "hardware", "esp32");
        var eski = Directory.CreateDirectory(Path.Combine(donanim, "1.0")).FullName;
        var platform = Path.Combine(eski, "platform.txt");
        File.WriteAllText(platform, "eski");
        var hedef = Path.Combine(donanim, o.Liste.Bul("deneyap:esp32").version);
        o.IzinKontrolu = yol =>
        {
            if (yol != Path.Combine(hedef, "boards.txt")) return;
            Assert.False(Directory.Exists(eski));
            throw new UnauthorizedAccessException(yol);
        };
        Assert.Equal(Path.Combine(hedef, "boards.txt"), Assert.Throws<UnauthorizedAccessException>(() => Kart(o)).Message);
        Assert.Equal("eski", File.ReadAllText(platform));
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
    }

    [Fact]
    public void CevrimdisiIptaldeDizinGeriGelirVeAracKopyalanmaz()
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        PayloadYaz(o);
        var veri = Directory.CreateDirectory(o.Hedef.Arduino15).FullName;
        var paket = o.Liste.Bul("deneyap:esp32");
        var index = Path.Combine(veri, DosyaAdi(paket.index));
        File.WriteAllText(index, "eski");
        o.Log = s => { if (s.StartsWith("Yedek " + index)) iptal.Cancel(); };
        Assert.Throws<OperationCanceledException>(() =>
            o.Motor().Calistir(new PaketKontrol(o, paket), iptal.Token, o.Gunluk.Add));
        Assert.Equal("eski", File.ReadAllText(index));
        Assert.Empty(Directory.GetFiles(Path.Combine(veri, "staging", "packages")));
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
        Assert.Empty(o.Komutlar);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KartIptalindeDonanimaDokunulmazVeYamlSilinir(bool guncellemede)
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        var veri = o.Hedef.Arduino15;
        var eski = Directory.CreateDirectory(Path.Combine(veri, "packages", "deneyap", "hardware", "esp32", "1.0"));
        var platform = Path.Combine(eski.FullName, "platform.txt");
        File.WriteAllText(platform, "eski");
        o.Komutta = k =>
        {
            Assert.EndsWith("core update-index", k.Arguman);
            Assert.Single(Directory.GetFiles(veri, "*.yaml"));
            if (guncellemede) iptal.Cancel();
        };
        bool dizinAcildi = false;
        Stream DizinAc(string yol)
        {
            dizinAcildi = true;
            iptal.Cancel();
            return File.OpenRead(yol);
        }
        var kart = o.Liste.Bul("deneyap:esp32");
        Assert.Throws<OperationCanceledException>(() => o.Motor().KartKur(kart, iptal.Token, o.Gunluk.Add, DizinAc));
        Assert.Equal(!guncellemede, dizinAcildi);
        Assert.Single(o.Komutlar);
        Assert.False(Directory.Exists(Path.Combine(o.KorumaliKok, "yedek")));
        Assert.Equal("eski", File.ReadAllText(platform));
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
    }

    [Fact]
    public void KartGVeHataAyiklamaAraclariKurulmaz()
    {
        using var o = new OnarimOrtami();
        var p = o.Liste.Bul("deneyap:esp32");
        Assert.Equal(["esp-rv32", "esp32c3-libs", "riscv32-esp-elf-gdb", "xtensa-esp-elf-gdb", "openocd-esp32"], p.atlananAraclar);
        // Adı yol olan araç atlanmaz; dizinin dışına klasör açılmasın.
        var json = """
            {"packages":[{"name":"deneyap","platforms":[{"architecture":"esp32","version":"SURUM",
            "archiveFileName":"DOSYA","checksum":"SHA-256:HASH","toolsDependencies":[
            {"packager":"deneyap","name":"esp-x32","version":"1"},{"packager":"deneyap","name":"esp-rv32","version":"2"},
            {"packager":"..","name":"openocd-esp32","version":"3"}]}],"tools":[
            {"name":"esp-x32","version":"1","systems":[{"host":"i686-mingw32","size":"10","archiveFileName":"x"}]},
            {"name":"esp-rv32","version":"2","systems":[{"host":"i686-mingw32","size":"700","archiveFileName":"rv"}]}]}]}
            """.Replace("SURUM", p.version).Replace("DOSYA", DosyaAdi(p.url)).Replace("HASH", p.sha256);
        var kart = KartDizini.Dogrula(new MemoryStream(Encoding.UTF8.GetBytes(json)), p);
        Assert.Equal(10, kart.BeklenenBoyut(new Dictionary<string, long>()));

        var araclar = Path.Combine(o.Hedef.Arduino15, "packages", "deneyap", "tools");
        bool? hazir = null;
        o.Komutta = k =>
        {
            if (k.Arguman.Contains(" core install ")) hazir = Directory.Exists(Path.Combine(araclar, "esp-rv32", "2"));
        };

        o.Motor().KartKur(p, default, _ => { }, _ => new MemoryStream(Encoding.UTF8.GetBytes(json)));

        Assert.True(hazir);
        // arduino-cli boş dizini kurulu sayar. İzin yazılmaz.
        Assert.Equal([Path.Combine(araclar, "esp-rv32", "2")], Directory.GetDirectories(araclar, "*", SearchOption.AllDirectories)
            .Where(d => Path.GetFileName(d) != "esp-rv32"));
        Assert.DoesNotContain(o.HazirlananDizinler, d => d.Yol.StartsWith(araclar));
        Assert.DoesNotContain(Directory.GetDirectories(o.Hedef.Arduino15, "openocd*", SearchOption.AllDirectories), _ => true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KartDizinleriManifestleAyniysaYenidenIndirilmez(bool ikincisiAyni)
    {
        using var o = new OnarimOrtami();
        Directory.CreateDirectory(o.Hedef.Arduino15);
        foreach (var p in o.Liste.packages.Where(p => p.index != null))
        {
            var veri = OnarimOrtami.Dizin(p);
            File.WriteAllBytes(Path.Combine(o.Hedef.Arduino15, DosyaAdi(p.index)), veri);
            p.indexSha256 = ikincisiAyni || p.id != "arduino:avr" ? Ozet(veri) : Ozet([1]);
        }
        Kart(o);
        Assert.Equal(ikincisiAyni ? 0 : 1, o.Komutlar.Count(k => k.Arguman.EndsWith("core update-index")));
        Assert.Contains(" core install ", o.Komutlar.Last().Arguman);
    }
}
