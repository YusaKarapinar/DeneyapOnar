using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    private static void Ide(OnarimOrtami o, Func<string, bool> sor = null, CancellationToken token = default) =>
        o.Motor(sor).Calistir(new IdeKontrol(o, o.Liste.Bul("arduino-ide").version), token, o.Gunluk.Add);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IdeDortAyarDizininiYedeklerVeIzinHatasindaGeriAlir(bool izin)
    {
        using var o = new OnarimOrtami();
        var p = o.Hedef;
        var ayar = Path.Combine(p.Kok, ".arduinoIDE");
        var yollar = new[] { p.IdeAyar, ayar, Path.Combine(p.Arduino15, "staging"), Path.Combine(p.Yerel, "arduino") };
        foreach (var yol in yollar)
        {
            Directory.CreateDirectory(yol);
            File.WriteAllText(Path.Combine(yol, "eski"), yol);
        }
        o.Kurulumlar = [new IdeKurulum(null, o.Liste.Bul("arduino-ide").version)];
        var yaml = Path.Combine(ayar, "arduino-cli.yaml");
        o.IzinKontrolu = yol =>
        {
            Assert.Equal(yaml, yol);
            Assert.Equal("board_manager:\n  additional_urls:\n    - " + o.Liste.Bul("deneyap:esp32").index +
                Environment.NewLine, File.ReadAllText(yol));
            if (!izin) throw new UnauthorizedAccessException();
        };
        if (izin)
        {
            var soruldu = false;
            Ide(o, _ => { soruldu = true; return false; });
            Assert.True(soruldu);
            var yedek = Assert.Single(Directory.GetDirectories(Path.Combine(o.KorumaliKok, "yedek")));
            foreach (var yol in yollar)
            {
                Assert.Equal(yol, File.ReadAllText(Path.Combine(yedek, Path.GetFileName(yol), "eski")));
                Assert.False(File.Exists(Path.Combine(yol, "eski")));
            }
            Assert.True(File.Exists(yaml));
        }
        else
        {
            Assert.Throws<UnauthorizedAccessException>(() => Ide(o));
            foreach (var yol in yollar) Assert.Equal(yol, File.ReadAllText(Path.Combine(yol, "eski")));
            Assert.False(File.Exists(yaml));
        }
        Assert.Empty(o.Komutlar);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KurucuBozuksaVeyaIptalEdilirseMsiKaldirilmaz(bool iptal)
    {
        using var o = new OnarimOrtami();
        using var kaynak = new CancellationTokenSource();
        o.Kurulumlar = [new IdeKurulum(null, null, Guid.NewGuid())];
        if (iptal)
        {
            o.Indirmede = token => { Assert.Equal(kaynak.Token, token); kaynak.Cancel(); };
            Assert.Throws<OperationCanceledException>(() => Ide(o, token: kaynak.Token));
        }
        else
        {
            o.Dosyalar[new Uri(o.Liste.Bul("arduino-ide").url)] = [0];
            Assert.Throws<InvalidDataException>(() => Ide(o));
        }
        Assert.Empty(o.Komutlar);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IdeOnceKullaniciMsiSonraMakineMsiVeNsisKaldirirVeSonucuDogrular(bool kuruldu)
    {
        using var o = new OnarimOrtami();
        var kullanici = Guid.NewGuid();
        var makine = Guid.NewGuid();
        var ozel = Path.Combine(o.KorumaliKok, "özel");
        o.Kurulumlar = [new IdeKurulum(null, null, makine), new IdeKurulum(null, null, kullanici),
            new IdeKurulum(ozel, "1.0", kullanici, true)];
        var dizinler = new[] { o.Hedef.IdeKurulum, o.GenelIdeDizini, ozel };
        foreach (var yol in dizinler)
        {
            Directory.CreateDirectory(yol);
            File.WriteAllText(Path.Combine(yol, "Uninstall Arduino IDE.exe"), "nsis");
        }
        var paket = o.Liste.Bul("arduino-ide");
        o.Komutta = k =>
        {
            if (kuruldu && k.Arac == KomutAraci.MsiKur) o.Kurulumlar = [new IdeKurulum(o.GenelIdeDizini, paket.version)];
        };
        if (kuruldu) Ide(o);
        else Assert.Equal("IDE kurulumu doğrulanamadı.", Assert.Throws<IOException>(() => Ide(o)).Message);
        Assert.Equal(new[] { KomutAraci.MsiKaldir, KomutAraci.MsiKaldir, KomutAraci.Nsis, KomutAraci.Nsis,
            KomutAraci.Nsis, KomutAraci.MsiKur }, o.Komutlar.Select(k => k.Arac));
        Assert.Equal(new[] { true, false, true, false, true, false }, o.Komutlar.Select(k => k.KullaniciOturumu));
        Assert.Equal($"/x {kullanici:B} /qn /norestart", o.Komutlar[0].Arguman);
        Assert.Equal($"/x {makine:B} /qn /norestart", o.Komutlar[1].Arguman);
        for (int i = 0; i < dizinler.Length; i++)
        {
            Assert.Equal(Path.Combine(dizinler[i], "Uninstall Arduino IDE.exe"), o.Komutlar[i + 2].Exe);
            Assert.Equal("/S _?=" + dizinler[i], o.Komutlar[i + 2].Arguman);
        }
        var msi = Path.Combine(o.KorumaliKok, "cache", paket.sha256, Path.GetFileName(new Uri(paket.url).AbsolutePath));
        Assert.Equal("/i \"" + msi + "\" ALLUSERS=1 /qn /norestart", o.Komutlar.Last().Arguman);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HedefIdeKuruluysaYalnizOnaylaTekrarKapatirVeKurar(bool etkilesimli)
    {
        using var o = new OnarimOrtami();
        var surum = o.Liste.Bul("arduino-ide").version;
        o.Kurulumlar = [new IdeKurulum(o.GenelIdeDizini, surum)];
        int soru = 0;
        var motor = new OnarimMotoru(o.Hedef, o.Liste, o, o, o, _ => { soru++; return true; }, o.Log, etkilesimli);
        motor.Calistir(new IdeKontrol(o, surum), default, o.Gunluk.Add);
        Assert.Equal((Path.Combine(o.Hedef.Kok, ".arduinoIDE"), o.Hedef.Sid), Assert.Single(o.HazirlananDizinler));
        Assert.Equal(etkilesimli ? 1 : 0, soru);
        Assert.Equal(etkilesimli ? 2 : 1, o.KapatmaSayisi);
        if (etkilesimli) Assert.Equal(KomutAraci.MsiKur, Assert.Single(o.Komutlar).Arac);
        else Assert.Empty(o.Komutlar);
    }

    [Theory]
    [InlineData(3010)]
    [InlineData(1641)]
    public void MsiYenidenBaslatmaIsterseKurulumSonrasiKayitOkunmaz(int kod)
    {
        using var o = new OnarimOrtami();
        o.CikisKodlari[KomutAraci.MsiKur] = kod;
        o.Komutta = k => o.IdeHata = k.Arac == KomutAraci.MsiKur;
        var motor = o.Motor();
        motor.Calistir(new IdeKontrol(o, o.Liste.Bul("arduino-ide").version), default, o.Gunluk.Add);
        Assert.True(o.IdeHata);
        Assert.True(motor.YenidenBaslat);
    }

    [Theory]
    [InlineData(KomutAraci.MsiKaldir, 1618, KomutPolitikasi.MsiMesgul)]
    [InlineData(KomutAraci.MsiKaldir, 1603, "msiexec başarısız. Çıkış kodu 1603")]
    [InlineData(KomutAraci.Nsis, 2, "NSIS başarısız. Çıkış kodu 2")]
    public void IdeKaldirmaHatasiYenidenKurmayiEngeller(KomutAraci arac, int kod, string mesaj)
    {
        using var o = new OnarimOrtami();
        if (arac == KomutAraci.MsiKaldir) o.Kurulumlar = [new IdeKurulum(null, "1.0", Guid.NewGuid())];
        Directory.CreateDirectory(o.GenelIdeDizini);
        File.WriteAllText(Path.Combine(o.GenelIdeDizini, "Uninstall Arduino IDE.exe"), "NSIS");
        o.CikisKodlari[arac] = kod;
        Assert.Equal(mesaj, Assert.Throws<InvalidOperationException>(() => Ide(o)).Message);
        Assert.Equal(arac, Assert.Single(o.Komutlar).Arac);
    }

    [Fact]
    public void PortSorguHatalariniBirlestirirVeSaglamPortuBosaltir()
    {
        using var o = new OnarimOrtami();
        o.Aygitlar = [
            new Port { Kod = 0, Ad = "COM1", SorguHatasi = "COM1 okunamadı" },
            new Port { Kod = 0, Ad = "COM2", Sahip = "terminal" },
            new Port { Kod = 0, Ad = "COM3", Sahip = "IDE" }
        ];
        o.PortHatalari["COM2"] = "COM2 sahibi bulunamadı";
        var hata = Assert.Throws<IOException>(() => o.Motor().Calistir(new PortKontrol(o, o.Liste), default, o.Gunluk.Add));
        Assert.Equal("COM1 okunamadı, COM2 sahibi bulunamadı", hata.Message);
        Assert.Equal("COM3", Assert.Single(o.PortAdlari));
    }

    [Theory]
    [InlineData(259)]
    [InlineData(3010)]
    public void SurucuDeposuVeYenidenBaslatmaDogrulanir(int kod)
    {
        using var o = new OnarimOrtami { PnpKodu = kod };
        var motor = o.Motor();
        void Kur() => motor.Calistir(new SurucuKontrol(o, o.Liste.Bul("CH340")), default, o.Gunluk.Add);
        if (kod == 259) Assert.Contains("bulunamadı", Assert.Throws<IOException>(Kur).Message);
        else Kur();
        Assert.Equal(kod == 3010, motor.YenidenBaslat);
        Assert.Equal(new[] { KomutAraci.Expand, KomutAraci.Pnputil }, o.Komutlar.Select(k => k.Arac));
        Assert.All(o.Komutlar, k => Assert.Null(k.LogMetni));
        Assert.Contains(o.Gunluk, a => a.StartsWith("CH340 sürücüsü kuruluyor"));
        var ust = Path.Combine(o.KorumaliKok, "surucu");
        var gecici = o.Komutlar[0].Arguman.Split('"')[3];
        Assert.Equal(ust, Path.GetDirectoryName(gecici));
        Assert.Equal(new[] { ust, gecici, Path.Combine(gecici, o.Liste.Bul("CH340").inf) }, o.KorumaliYollar);
        Assert.Empty(Directory.GetDirectories(ust));
    }

    [Fact]
    public void CabHashTutmazsaExpandCalismaz()
    {
        using var o = new OnarimOrtami();
        var p = o.Liste.Bul("CH340");
        o.Dosyalar[new Uri(p.url)] = [0];
        Assert.Throws<InvalidDataException>(() => o.Motor().Calistir(new SurucuKontrol(o, p), default, o.Gunluk.Add));
        Assert.Empty(o.Komutlar);
    }

    [Fact]
    public void PortYoksaHataVerirVeYalnizMesgulPortuBosaltir()
    {
        using var o = new OnarimOrtami();
        void Bosalt() => o.Motor().Calistir(new PortKontrol(o, o.Liste), default, o.Gunluk.Add);
        Assert.Throws<IOException>(Bosalt);
        o.Aygitlar = [new Port { Kod = 0, Ad = "COM1" }, new Port { Kod = 0, Ad = "COM2", Sahip = "IDE" }];
        Bosalt();
        Assert.Equal("COM2", Assert.Single(o.PortAdlari));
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
        var kart = new PaketKontrol(o, o.Liste.Bul("deneyap:esp32"));
        Assert.Throws<OperationCanceledException>(() => o.Motor().KartKur(kart, iptal.Token, (_, yap) => yap(), DizinAc));
        Assert.Equal(!guncellemede, dizinAcildi);
        Assert.Single(o.Komutlar);
        Assert.False(Directory.Exists(Path.Combine(o.KorumaliKok, "yedek")));
        Assert.Equal("eski", File.ReadAllText(platform));
        Assert.Empty(Directory.GetFiles(veri, "*.yaml"));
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
