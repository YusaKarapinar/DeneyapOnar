using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using KartOnar;
using Microsoft.Win32.SafeHandles;
using Xunit;

public sealed class SinifSunucusuTests : IDisposable
{
    private enum Tur { Tam, Yarim, Durgun, Yonlendir, Buyuk, Yavas }

    private readonly TcpListener dinleyici = new(IPAddress.Loopback, 0);
    private readonly ConcurrentDictionary<string, (byte[] Veri, Tur Tur)> dosyalar = new();
    private readonly ConcurrentQueue<string> istekler = new();
    private readonly ManualResetEventSlim bitti = new();
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private int arama;

    public SinifSunucusuTests()
    {
        dinleyici.Start();
        new Thread(Dinle) { IsBackground = true }.Start();
    }

    public void Dispose()
    {
        bitti.Set();
        dinleyici.Stop();
        Directory.Delete(kok, true);
    }

    private void Dinle()
    {
        while (true)
        {
            TcpClient istemci;
            try { istemci = dinleyici.AcceptTcpClient(); }
            catch (Exception) { return; }
            new Thread(() =>
            {
                using (istemci)
                    try { Yanitla(istemci.GetStream()); }
                    catch (IOException) { }
            })
            { IsBackground = true }.Start();
        }
    }

    private void Yanitla(NetworkStream akim)
    {
        using var okuyucu = new StreamReader(akim, Encoding.ASCII, false, 1024, true);
        // İstemci isteği göndermeden kapanabilir (ör. iptal). Arka plandaki hata test sürecini düşürmesin.
        var istek = okuyucu.ReadLine();
        if (istek == null) return;
        var yol = istek.Split(' ')[1];
        while (!string.IsNullOrEmpty(okuyucu.ReadLine())) { }
        istekler.Enqueue(yol);
        void Baslik(string durum, long boyut, string ek = "") =>
            akim.Write(Encoding.ASCII.GetBytes($"HTTP/1.0 {durum}\r\nContent-Length: {boyut}\r\n{ek}\r\n"));
        if (!dosyalar.TryGetValue(yol, out var dosya))
        {
            Baslik("404 Not Found", 0);
            return;
        }
        if (dosya.Tur == Tur.Yonlendir)
        {
            Baslik("302 Found", 1, "Location: /baska\r\n");
            akim.WriteByte(1);
            return;
        }
        Baslik("200 OK", dosya.Tur == Tur.Buyuk ? 1L << 40 : dosya.Veri.Length);
        if (dosya.Tur == Tur.Yavas)
        {
            // Yaklaşık 150 KiB/sn: eski 256 KiB/20 sn eşiğini aşar.
            for (int i = 0; i < dosya.Veri.Length && !bitti.Wait(100); i += 15360)
                akim.Write(dosya.Veri, i, Math.Min(15360, dosya.Veri.Length - i));
            return;
        }
        akim.Write(dosya.Veri, 0, dosya.Tur == Tur.Tam ? dosya.Veri.Length : dosya.Veri.Length / 2);
        if (dosya.Tur == Tur.Durgun) bitti.Wait();
    }

    private static string Ozet(byte[] veri) => Convert.ToHexString(SHA256.HashData(veri));

    private void Sun(string sha, byte[] veri, Tur tur = Tur.Tam) => dosyalar["/sha/" + sha.ToLowerInvariant()] = (veri, tur);

    private SinifSunucusu Sunucu(int durgunluk = 5000, Func<long, TimeSpan> sureSiniri = null) => new(_ =>
    {
        arama++;
        return (IPEndPoint)dinleyici.LocalEndpoint;
    }, durgunluk, sureSiniri);

    private void KartKur(OnarimOrtami o, byte[] dizin = null, CancellationToken iptal = default)
    {
        var paket = o.Liste.Bul("deneyap:esp32");
        if (dizin != null) paket.indexSha256 = Ozet(dizin);
        o.Motor().KartKur(paket, iptal, o.Gunluk.Add, dizin == null ? null : _ => new MemoryStream(dizin));
    }

    private static byte[] Dizin(Paket p, params (string Uretici, string Ad, string Dosya, byte[] Veri)[] araclar)
    {
        object Arac((string Uretici, string Ad, string Dosya, byte[] Veri) a) => new
        {
            name = a.Ad,
            version = "1",
            systems = new[] { new { host = "x86_64-mingw32", archiveFileName = a.Dosya, checksum = "SHA-256:" + Ozet(a.Veri), size = a.Veri.Length.ToString() } }
        };
        var platform = new
        {
            architecture = "esp32",
            p.version,
            archiveFileName = Path.GetFileName(new Uri(p.url).AbsolutePath),
            checksum = "SHA-256:" + p.sha256,
            toolsDependencies = araclar.Select(a => new { packager = a.Uretici, name = a.Ad, version = "1" })
        };
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            packages = araclar.Select(a => a.Uretici).Append("deneyap").Distinct().Select(u => new
            {
                name = u,
                platforms = u == "deneyap" ? new object[] { platform } : [],
                tools = araclar.Where(a => a.Uretici == u).Select(Arac)
            })
        });
    }

    private static string Staging(OnarimOrtami o, string ad) => Path.Combine(o.Hedef.Arduino15, "staging", "packages", ad);

    [Fact]
    public void PaketlerTekAramaylaSiniftanAlinirVeKaynakGunlukteGorunur()
    {
        using var o = new OnarimOrtami();
        foreach (var p in o.Liste.packages) Sun(p.sha256, o.Dosyalar[new Uri(p.url)]);
        o.Dosyalar.Clear();
        o.Liste.builtinTools = [];
        o.Sinif = Sunucu();
        KartKur(o);
        Assert.Equal(1, arama);
        Assert.Equal(new[] { "arduino-cli", "deneyap:esp32" }.Select(id => "/sha/" + o.Liste.Bul(id).sha256.ToLowerInvariant()), istekler);
        Assert.Contains(GunlukSatiri.SiniftanIndiriliyor("deneyapkart-2.1.1.zip"), o.Gunluk);
        Assert.DoesNotContain(o.Gunluk, s => s.StartsWith("İndiriliyor "));
    }

    [Fact]
    public void SunucuYoksaBirKezAranirVeGunlukDegismez()
    {
        using var o = new OnarimOrtami();
        o.Sinif = new SinifSunucusu(_ => { arama++; return null; });
        KartKur(o);
        Assert.Equal(1, arama);
        Assert.Equal(2, o.Gunluk.Count(s => s.StartsWith("İndiriliyor ")));
        Assert.DoesNotContain(o.Gunluk, s => s.Contains("ınıf sunucusu"));
    }

    [Fact]
    public void KucukPaketSunucuyuBeklemezBuyukPaketOnceSunucuyaSorar()
    {
        using var o = new OnarimOrtami();
        foreach (var p in o.Liste.packages) Sun(p.sha256, o.Dosyalar[new Uri(p.url)]);
        o.Sinif = Sunucu();
        var depo = new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log).Depo(default);
        var surucu = o.Liste.Bul("CP210x");
        depo.Al(surucu);
        Assert.Equal(0, arama);
        Assert.Equal(GunlukSatiri.Indiriliyor(new Uri(surucu.url)), Assert.Single(o.Gunluk));

        o.Indirmede = _ => Assert.Fail("Sunucudaki paket internetten istendi.");
        depo.Al(o.Liste.Bul("arduino:avr"));
        // Sunucu bulunduktan sonra beklenmez, küçük paket de oradan alınır.
        depo.Al(o.Liste.Bul("CH340"));
        Assert.Equal(1, arama);
        Assert.Equal(new[] { "arduino:avr", "CH340" }.Select(id => "/sha/" + o.Liste.Bul(id).sha256.ToLowerInvariant()), istekler);
    }

    [Theory]
    [InlineData("hata")]
    [InlineData("içerik")]
    [InlineData("süre")]
    public void KucukPaketteInternetOlmazsaSunucuDenenir(string ariza)
    {
        using var o = new OnarimOrtami();
        var surucu = o.Liste.Bul("CP210x");
        var veri = o.Dosyalar[new Uri(surucu.url)];
        Sun(surucu.sha256, veri);
        o.Sinif = Sunucu();
        if (ariza == "içerik") o.Dosyalar[new Uri(surucu.url)] = [9, 9];
        else o.Indirmede = iptal =>
        {
            if (ariza == "hata") throw new WebException("Ağ yok.");
            Assert.True(iptal.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)));
            iptal.ThrowIfCancellationRequested();
        };
        var araclar = new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log);
        if (ariza == "süre") araclar.Kaynak.KucukPaketSiniri = TimeSpan.FromMilliseconds(50);
        var yol = araclar.Depo(default).Al(surucu);
        Assert.Equal(veri, File.ReadAllBytes(yol));
        Assert.Equal(yol, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(yol))));
        Assert.Equal(1, arama);
        Assert.StartsWith(GunlukSatiri.Uyari(Path.GetFileName(yol) + " internetten alınamadı."), o.Gunluk[1]);
        Assert.Equal(GunlukSatiri.SiniftanIndiriliyor(Path.GetFileName(yol)), o.Gunluk[2]);
    }

    [Fact]
    public void KucukPaketteSunucuDaYoksaInternetYenidenDenenirVeHatasiYayilir()
    {
        using var o = new OnarimOrtami();
        o.Sinif = new SinifSunucusu(_ => { arama++; return null; });
        var deneme = 0;
        o.Indirmede = _ => { deneme++; throw new WebException("Ağ yok."); };
        var hata = Assert.Throws<WebException>(() =>
            new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log).Depo(default).Al(o.Liste.Bul("CP210x")));
        Assert.Equal("Ağ yok.", hata.Message);
        Assert.Equal((2, 1), (deneme, arama));
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void KucukPaketIptalindeSunucuAranmaz()
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        o.Sinif = Sunucu();
        o.Indirmede = belirtec => { iptal.Cancel(); belirtec.ThrowIfCancellationRequested(); };
        Assert.ThrowsAny<OperationCanceledException>(() =>
            new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log).Depo(iptal.Token).Al(o.Liste.Bul("CP210x")));
        Assert.Equal(0, arama);
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Tur.Tam)]
    [InlineData(Tur.Yarim)]
    [InlineData(Tur.Durgun)]
    [InlineData(Tur.Yonlendir)]
    [InlineData(Tur.Buyuk)]
    public void BozukAktarimdaInterneteDonulur(object tur)
    {
        using var o = new OnarimOrtami();
        var cli = o.Liste.Bul("arduino-cli");
        // Tam aktarımda içerik yanlış, diğerlerinde aktarımın kendisi bozuk.
        if (tur != null) Sun(cli.sha256, (Tur)tur == Tur.Tam ? [9, 9] : o.Dosyalar[new Uri(cli.url)], (Tur)tur);
        dosyalar["/baska"] = (o.Dosyalar[new Uri(cli.url)], Tur.Tam);
        o.Sinif = Sunucu(500);
        var araclar = new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log);
        var yol = araclar.Depo(default).Al(cli);
        Assert.Equal(o.Dosyalar[new Uri(cli.url)], File.ReadAllBytes(yol));
        Assert.Equal(yol, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(yol))));
        Assert.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi, o.Gunluk[1]);
        Assert.Equal(GunlukSatiri.Indiriliyor(new Uri(cli.url)), o.Gunluk[2]);
        Assert.DoesNotContain("/baska", istekler);
    }

    [Fact]
    public void ArtArdaIkiHatadanSonraSunucuBirakilirEksikDosyaSayilmaz()
    {
        var sunucu = Sunucu();
        byte[] veri = [1, 2, 3];
        string Hedef() => Path.Combine(kok, Guid.NewGuid().ToString("N"));
        Assert.True(sunucu.Var(default));
        for (int i = 0; i < 3; i++)
            Assert.Throws<FileNotFoundException>(() => sunucu.Al(Ozet(veri), Hedef(), null, default, null));
        Assert.True(sunucu.Var(default));
        Sun(Ozet(veri), [0]);
        Assert.Throws<InvalidDataException>(() => sunucu.Al(Ozet(veri), Hedef(), null, default, null));
        Assert.True(sunucu.Var(default));
        Assert.Throws<InvalidDataException>(() => sunucu.Al(Ozet(veri), Hedef(), null, default, null));
        Assert.False(sunucu.Var(default));
        Assert.Equal(1, arama);
    }

    [Fact]
    public void BilinenBoyutuAsanYanitReddedilir()
    {
        var sunucu = Sunucu();
        byte[] veri = [1, 2, 3];
        Sun(Ozet(veri), veri);
        Assert.True(sunucu.Var(default));
        Assert.Throws<InvalidDataException>(() => sunucu.Al(Ozet(veri), Path.Combine(kok, "a"), 2, default, null));
        IndirmeDurumu son = default;
        sunucu.Al(Ozet(veri), Path.Combine(kok, "b"), 3, default, d => son = d);
        Assert.True(son.Son);
        Assert.Equal(100, son.Yuzde);
    }

    [Fact]
    public void IptalDurgunAktarimiKeserVeInterneteDonmez()
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        var cli = o.Liste.Bul("arduino-cli");
        Sun(cli.sha256, o.Dosyalar[new Uri(cli.url)], Tur.Durgun);
        o.Sinif = Sunucu(60000);
        o.Indirmede = _ => Assert.Fail("İptalden sonra internet denendi.");
        o.Log = _ => iptal.CancelAfter(200);
        var saat = Stopwatch.StartNew();
        Assert.Throws<OperationCanceledException>(() =>
            new ArduinoAraclari(o.Hedef, o.Liste, o, o, s => o.Log(s)).Depo(iptal.Token).Al(cli));
        Assert.True(saat.Elapsed < TimeSpan.FromSeconds(30));
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*", SearchOption.AllDirectories));
    }

    private static string TunelHazirla(OnarimOrtami o, Action<IndirmeDurumu> indirme, CancellationToken iptal = default) =>
        Tunel.ProgramiHazirla(o, o.Liste, s => o.Log(s), indirme, iptal);

    [Fact]
    public void TunelProgramiSiniftanAlinirIlerlemeVeSureYazilir()
    {
        using var o = new OnarimOrtami();
        var paket = o.Liste.Bul("cloudflared");
        var veri = o.Dosyalar[new Uri(paket.url)];
        Sun(paket.sha256, veri);
        o.Sinif = Sunucu();
        o.Indirmede = _ => Assert.Fail("Sınıftan alınan dosya internetten istendi.");
        var durumlar = new List<IndirmeDurumu>();
        var exe = TunelHazirla(o, durumlar.Add);
        Assert.Equal(veri, File.ReadAllBytes(exe));
        Assert.True(Assert.Single(durumlar).Son);
        Assert.Collection(o.Gunluk,
            s => Assert.Equal(GunlukSatiri.SiniftanIndiriliyor("cloudflared-windows-amd64.exe"), s),
            s => Assert.Equal(durumlar[0].Metin, s),
            s => Assert.StartsWith(GunlukSatiri.SureBasi + "Tünel programı • yerel ağ, ", s),
            s => Assert.Equal(GunlukSatiri.Dogrulandi(exe), s));
        var gunluk = new CanliGunluk(o.Liste);
        o.Gunluk.ForEach(s => gunluk.Ekle(s));
        Assert.Equal("✓ cloudflared sınıf sunucusundan indirildi ve doğrulandı", gunluk.YeniOzet());

        // Hazır dosya için ağ yeniden aranmaz.
        Assert.Equal(exe, TunelHazirla(o, durumlar.Add));
        Assert.Equal(1, arama);
    }

    [Fact]
    public void TunelProgramiBozukAktarimdaNedeniYazipInterneteDoner()
    {
        using var o = new OnarimOrtami();
        var paket = o.Liste.Bul("cloudflared");
        Sun(paket.sha256, [9, 9]);
        o.Sinif = Sunucu();
        var exe = TunelHazirla(o, _ => { });
        Assert.Equal(o.Dosyalar[new Uri(paket.url)], File.ReadAllBytes(exe));
        Assert.Equal(exe, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(exe))));
        Assert.Collection(o.Gunluk,
            s => Assert.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi, s),
            s => Assert.StartsWith("İndirme • ", s),
            s => Assert.Equal(GunlukSatiri.SiniftanAlinamadi("cloudflared-windows-amd64.exe", "SHA256 uyuşmuyor."), s),
            s => Assert.StartsWith(GunlukSatiri.SureBasi + "Tünel programı • yerel ağ, ", s),
            s => Assert.Equal(GunlukSatiri.Indiriliyor(new Uri(paket.url)), s),
            s => Assert.StartsWith("İndirme • ", s),
            s => Assert.StartsWith(GunlukSatiri.SureBasi + "Tünel programı • internet, ", s),
            s => Assert.Equal(GunlukSatiri.Dogrulandi(exe), s));
        var gunluk = new CanliGunluk(o.Liste);
        o.Gunluk.ForEach(s => gunluk.Ekle(s));
        Assert.Equal("✓ cloudflared indirildi ve doğrulandı", gunluk.YeniOzet());
    }

    [Fact]
    public void TunelProgramiIptalindeYarimDosyaSilinirInternetDenenmez()
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        var paket = o.Liste.Bul("cloudflared");
        Sun(paket.sha256, o.Dosyalar[new Uri(paket.url)], Tur.Durgun);
        o.Sinif = Sunucu(60000);
        o.Indirmede = _ => Assert.Fail("İptalden sonra internet denendi.");
        o.Log = s =>
        {
            o.Gunluk.Add(s);
            if (s.StartsWith(GunlukSatiri.SiniftanIndiriliyorBasi)) iptal.CancelAfter(200);
        };
        var saat = Stopwatch.StartNew();
        Assert.Throws<OperationCanceledException>(() => TunelHazirla(o, _ => { }, iptal.Token));
        Assert.True(saat.Elapsed < TimeSpan.FromSeconds(30));
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*", SearchOption.AllDirectories));
        Assert.DoesNotContain(o.Gunluk, s => s.StartsWith(GunlukSatiri.SiniftanAlinamadiBasi));
    }

    [Fact]
    public void TunelProgramiFlastaAgiAramazIndirmeGostermez()
    {
        using var o = new OnarimOrtami();
        var paket = o.Liste.Bul("cloudflared");
        Directory.CreateDirectory(o.PayloadDizini);
        File.WriteAllBytes(Path.Combine(o.PayloadDizini, Path.GetFileName(new Uri(paket.url).AbsolutePath)), o.Dosyalar[new Uri(paket.url)]);
        o.Sinif = Sunucu();
        var exe = TunelHazirla(o, _ => Assert.Fail("Flaştan kopyalama indirme gibi gösterildi."));
        Assert.Equal(0, arama);
        Assert.Equal(new[] { GunlukSatiri.Dogrulandi(exe) }, o.Gunluk);
    }

    [Fact]
    public void AraclarStagingeKonurKuruluVeHazirOlanIstenmez()
    {
        using var o = new OnarimOrtami();
        byte[] gcc = [1], hazir = [2], kurulu = [3], sd = [4], eksik = [5], kotu = [6];
        o.Liste.builtinTools = [new YerlesikArac { name = "serial-discovery", version = "1", archiveFileName = "sd.zip", sha256 = Ozet(sd), size = sd.Length }];
        var dizin = Dizin(o.Liste.Bul("deneyap:esp32"), ("deneyap", "gcc", "gcc.zip", gcc), ("deneyap", "hazir", "hazir.zip", hazir),
            ("arduino", "kurulu", "kurulu.zip", kurulu), ("deneyap", "eksik", "eksik.zip", eksik),
            ("deneyap", "kotu", "../kotu.zip", kotu));
        foreach (var veri in new[] { gcc, hazir, kurulu, sd, kotu }) Sun(Ozet(veri), veri);
        Directory.CreateDirectory(Path.Combine(o.Hedef.Arduino15, "packages", "arduino", "tools", "kurulu", "1"));
        Directory.CreateDirectory(Path.GetDirectoryName(Staging(o, "x")));
        File.WriteAllBytes(Staging(o, "hazir.zip"), hazir);
        File.WriteAllBytes(Staging(o, "gcc.zip"), [0]);
        o.Sinif = Sunucu();
        o.Komutta = k =>
        {
            if (!k.Arguman.Contains("core install")) return;
            Assert.Equal(gcc, File.ReadAllBytes(Staging(o, "gcc.zip")));
            Assert.Equal(sd, File.ReadAllBytes(Staging(o, "sd.zip")));
            Assert.False(File.Exists(Staging(o, "eksik.zip")));
        };
        KartKur(o, dizin);
        Assert.Equal(1, arama);
        Assert.Equal(new[] { gcc, eksik, sd }.Select(v => "/sha/" + Ozet(v).ToLowerInvariant()), istekler.Skip(2));
        Assert.False(File.Exists(Path.Combine(o.Hedef.Arduino15, "staging", "kotu.zip")));
        Assert.Contains(GunlukSatiri.Dogrulandi(Staging(o, "gcc.zip")), o.Gunluk);
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*.part"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void OgrencininDegistirdigiDizindenAracAlinmaz(bool anaDizin, bool pinTutuyor)
    {
        using var o = new OnarimOrtami();
        byte[] sahte = [6, 6, 6];
        Sun(Ozet(sahte), sahte);
        var paket = o.Liste.Bul("deneyap:esp32");
        var ana = o.Liste.Bul("arduino:avr");
        // Platform özeti doğru, araç kaydı değiştirilmiş. Ana dizin durumunda yalnız package_index.json değişir.
        var dizin = Dizin(paket, (anaDizin ? "arduino" : "deneyap", "gcc", "saldirgan.dll", sahte));
        if (anaDizin)
        {
            var arac = dizin;
            if (pinTutuyor) ana.indexSha256 = Ozet(arac);
            dizin = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(dizin).Replace("\"name\":\"arduino\"", "\"name\":\"yok\""));
            paket.indexSha256 = Ozet(dizin);
            o.Sinif = Sunucu();
            o.Motor().KartKur(paket, default, o.Gunluk.Add, _ =>
            {
                File.WriteAllBytes(Path.Combine(o.Hedef.Arduino15, "package_index.json"), arac);
                return new MemoryStream(dizin);
            });
        }
        else
        {
            o.Sinif = Sunucu();
            o.Motor().KartKur(paket, default, o.Gunluk.Add, _ => new MemoryStream(dizin));
            Assert.Contains(o.Gunluk, s => s.StartsWith(GunlukSatiri.SiniftanAlinamadi("kart araçları", "Kart dizini")));
        }
        Assert.Equal(anaDizin && !pinTutuyor, o.Gunluk.Contains(
            GunlukSatiri.SiniftanAlinamadi("kart araçları", "package_index.json manifestteki özetle uyuşmuyor.")));
        Assert.Equal(pinTutuyor, File.Exists(Staging(o, "saldirgan.dll")));
        Assert.Equal(pinTutuyor, istekler.Contains("/sha/" + Ozet(sahte).ToLowerInvariant()));
        Assert.Contains("core install", o.Komutlar.Last().Arguman);
    }

    [Theory]
    [InlineData("deneyapkart-2.1.1.zip")]
    [InlineData("gcc.zip")]
    public void KopyaSirasindaBaglantiHedefineYazilmaz(string ad)
    {
        using var o = new OnarimOrtami();
        byte[] gcc = [1, 2, 3];
        Sun(Ozet(gcc), gcc);
        o.Liste.builtinTools = [];
        o.Sinif = Sunucu();
        var paket = o.Liste.Bul("deneyap:esp32");
        var dizin = Dizin(paket, ("deneyap", "gcc", "gcc.zip", gcc));
        paket.indexSha256 = Ozet(dizin);
        var packages = Path.GetDirectoryName(Staging(o, ad));
        var korumali = Directory.CreateDirectory(Path.Combine(kok, "korumali")).FullName;
        var motor = o.Motor();
        bool denendi = false, cevrildi = false;
        motor.KopyaOncesi = hedef =>
        {
            if (Path.GetFileName(hedef) != ad) return;
            denendi = true;
            if (!OperatingSystem.IsWindows())
            {
                Directory.Move(packages, packages + "-asil");
                Directory.CreateSymbolicLink(packages, korumali);
                return;
            }
            foreach (var ata in new[] { packages, Path.GetDirectoryName(packages), o.Hedef.Arduino15 })
                Assert.True(Record.Exception(() => Directory.Move(ata, ata + "-asil")) is IOException or UnauthorizedAccessException);
            using var yazma = YedekIslemi.CreateFile(packages, 0x40000000, FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero, FileMode.Open, 0x02200000, IntPtr.Zero);
            Assert.True(yazma.IsInvalid);
            // Yalnız öznitelik erişimi paylaşım denetimine girmez, boş dizin yine de çevrilebilir.
            cevrildi = Cevir(packages, korumali);
        };
        var hata = Record.Exception(() => motor.KartKur(paket, default, o.Gunluk.Add, _ => new MemoryStream(dizin)));
        Assert.True(denendi);
        Assert.Empty(Directory.GetFileSystemEntries(korumali));
        if (OperatingSystem.IsWindows() && !cevrildi)
        {
            Assert.Null(hata);
            Assert.Equal(gcc, File.ReadAllBytes(Staging(o, "gcc.zip")));
            Directory.Move(packages, packages + "-asil");
        }
        else if (cevrildi)
        {
            Assert.IsType<InvalidDataException>(hata);
            // Directory.Delete kalan bağlantıda hata verir.
            Assert.True(Cevir(packages, null));
            Assert.Empty(Directory.GetFileSystemEntries(packages));
        }
        else Assert.NotNull(hata);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle aygit, uint kod, byte[] giris, int boyut,
        IntPtr cikis, int cikisBoyutu, out int donen, IntPtr es);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string uzun, StringBuilder kisa, uint boyut);

    // Dizini yalnız FILE_WRITE_ATTRIBUTES ile açıp junction yapar, hedef null ise geri alır.
    internal static bool Cevir(string dizin, string hedef)
    {
        using var tanitici = YedekIslemi.CreateFile(dizin, 0x100, FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero, FileMode.Open, 0x02200000, IntPtr.Zero);
        if (tanitici.IsInvalid) return false;
        using var bellek = new MemoryStream();
        using var yaz = new BinaryWriter(bellek);
        yaz.Write(0xA0000003);
        if (hedef == null) yaz.Write(0);
        else
        {
            var asil = Encoding.Unicode.GetBytes(@"\??\" + hedef);
            var gorunen = Encoding.Unicode.GetBytes(hedef);
            foreach (var sayi in new[] { asil.Length + gorunen.Length + 12, 0, 0, asil.Length, asil.Length + 2, gorunen.Length })
                yaz.Write((ushort)sayi);
            yaz.Write(asil);
            yaz.Write((ushort)0);
            yaz.Write(gorunen);
            yaz.Write((ushort)0);
        }
        var veri = bellek.ToArray();
        return DeviceIoControl(tanitici, hedef == null ? 0x000900ACu : 0x000900A4u, veri, veri.Length, IntPtr.Zero, 0, out _, IntPtr.Zero);
    }

    [Fact]
    public void GeriAlinanBaglantininHedefindeDosyaKalmaz()
    {
        if (!OperatingSystem.IsWindows()) return;
        var packages = Directory.CreateDirectory(Path.Combine(kok, "packages")).FullName;
        var korumali = Directory.CreateDirectory(Path.Combine(kok, "korumali")).FullName;
        var kaynak = Path.Combine(kok, "kaynak");
        byte[] veri = [1, 2, 3];
        File.WriteAllBytes(kaynak, veri);
        bool cevrildi = false, acildi = false;
        Exception hata;
        using (var kilit = new HedefKilidi(Path.Combine(packages, "a.zip")))
            hata = Record.Exception(() => kilit.Kopyala(kaynak, Ozet(veri), _ => cevrildi = Cevir(packages, korumali), () =>
            {
                acildi = true;
                if (!cevrildi) return;
                Assert.Equal(0, new FileInfo(Assert.Single(Directory.GetFiles(korumali))).Length);
                Assert.True(Cevir(packages, null));
                Yollar.BaglantiEngelle(packages);
            }));
        Assert.True(acildi);
        Assert.Empty(Directory.GetFileSystemEntries(korumali));
        if (cevrildi)
        {
            Assert.IsType<InvalidDataException>(hata);
            Assert.Empty(Directory.GetFileSystemEntries(packages));
        }
        else
        {
            Assert.Null(hata);
            Assert.Equal(veri, File.ReadAllBytes(Path.Combine(packages, "a.zip")));
        }
    }

    [Fact]
    public void YolunFarkliYazimiKopyayiBozmaz()
    {
        var dizin = Directory.CreateDirectory(Path.Combine(kok, "Uzun Adli Paketler")).FullName;
        var kaynak = Path.Combine(kok, "kaynak");
        byte[] veri = [1, 2, 3];
        File.WriteAllBytes(kaynak, veri);
        var yazimlar = new List<string> { dizin };
        if (OperatingSystem.IsWindows())
        {
            var kisa = new StringBuilder(1024);
            Assert.NotEqual(0u, GetShortPathName(dizin, kisa, 1024));
            yazimlar.AddRange([dizin.ToUpperInvariant(), @"\\?\" + dizin, kisa.ToString(), @"\\?\" + kisa]);
        }
        for (int i = 0; i < yazimlar.Count; i++)
        {
            using (var kilit = new HedefKilidi(Path.Combine(yazimlar[i], i + ".zip"))) kilit.Kopyala(kaynak, Ozet(veri));
            Assert.Equal(veri, File.ReadAllBytes(Path.Combine(dizin, i + ".zip")));
        }
    }

    [Fact]
    public void OzetiTutmayanKopyaSilinir()
    {
        var kaynak = Path.Combine(kok, "kaynak");
        File.WriteAllBytes(kaynak, [1]);
        var hedef = Path.Combine(kok, "hedef");
        using (var kilit = new HedefKilidi(hedef))
            Assert.Throws<InvalidDataException>(() => kilit.Kopyala(kaynak, Ozet([2])));
        Assert.False(File.Exists(hedef));
    }

    [Fact]
    public void SaltOkunurBozukDosyaYedeklenirVeHatadaGeriYuklenir()
    {
        using var o = new OnarimOrtami();
        var paket = o.Liste.Bul("deneyap:esp32");
        var hedef = Staging(o, Path.GetFileName(new Uri(paket.url).AbsolutePath));
        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
        File.WriteAllBytes(hedef, [7, 7]);
        File.SetAttributes(hedef, FileAttributes.ReadOnly);
        bool kopyalandi = false;
        o.Komutta = k =>
        {
            if (!k.Arguman.Contains("core install")) return;
            kopyalandi = File.ReadAllBytes(hedef).SequenceEqual(o.Dosyalar[new Uri(paket.url)]);
            throw new IOException("kurulum hatası");
        };
        Assert.Throws<IOException>(() => KartKur(o));
        Assert.True(kopyalandi);
        Assert.Equal(new byte[] { 7, 7 }, File.ReadAllBytes(hedef));
    }

    [Theory]
    [InlineData(3000, null)]
    [InlineData(60000, 1)]
    public void YavasSunucuBirKezdeBirakilir(int pencereMs, int? sinirSn)
    {
        var veri = new byte[768 * 1024];
        Sun(Ozet(veri), veri, Tur.Yavas);
        var sunucu = Sunucu(pencereMs, sinirSn == null ? null : _ => TimeSpan.FromSeconds(sinirSn.Value));
        Assert.True(sunucu.Var(default));
        Assert.Throws<TimeoutException>(() => sunucu.Al(Ozet(veri), Path.Combine(kok, "a"), null, default, null));
        Assert.False(sunucu.Var(default));
    }

    [Fact]
    public void SureSiniriNormalYavasAgaYeterVeSaatlerceBeklemez()
    {
        // En büyük paket: riscv32-esp-elf, 706 MB.
        const long boyut = 705866147;
        var sinir = SinifSunucusu.SureSiniri(boyut);
        Assert.True(sinir > TimeSpan.FromSeconds(1.5 * boyut / 1e6));
        Assert.True(sinir < TimeSpan.FromMinutes(25));
        Assert.True(SinifSunucusu.SureSiniri(1) >= TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void TeshisSinifSunucusunuAramaz()
    {
        using var o = new OnarimOrtami { KutuphaneJson = "{\"installed_libraries\":[]}" };
        o.Sinif = Sunucu();
        o.IdeCliKoy();
        Directory.CreateDirectory(Path.Combine(Yollar.Eskiz(o.Hedef), "libraries"));
        var sonuc = AtolyeKutuphaneleri.Teshis(o.Hedef, o.Liste, o, o, o).Calistir();
        Assert.StartsWith("Eksik: ", sonuc.Mesaj);
        Assert.Single(o.Komutlar);
        Assert.Equal(0, arama);
        Assert.Empty(istekler);
    }

    [Fact]
    public void AracAktariminiIptalDonanimaDokunmaz()
    {
        using var o = new OnarimOrtami();
        using var iptal = new CancellationTokenSource();
        byte[] gcc = [1, 2, 3, 4];
        Sun(Ozet(gcc), gcc, Tur.Durgun);
        var platform = Path.Combine(o.Hedef.Arduino15, "packages", "deneyap", "hardware", "esp32", "1.0", "platform.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(platform));
        File.WriteAllText(platform, "eski");
        o.Sinif = Sunucu(60000);
        o.Log = s => { if (s == GunlukSatiri.SiniftanIndiriliyor("gcc.zip")) iptal.CancelAfter(200); };
        Assert.Throws<OperationCanceledException>(() =>
            KartKur(o, Dizin(o.Liste.Bul("deneyap:esp32"), ("deneyap", "gcc", "gcc.zip", gcc)), iptal.Token));
        Assert.Single(o.Komutlar);
        Assert.Equal("eski", File.ReadAllText(platform));
        Assert.False(File.Exists(Staging(o, "gcc.zip")));
        Assert.Empty(Directory.GetFiles(Path.Combine(o.KorumaliKok, "cache"), "*.part"));
    }

    [Fact]
    public void CevrimdisiPaketteSunucuAranmaz()
    {
        using var o = new OnarimOrtami();
        var cli = o.Liste.Bul("arduino-cli");
        Directory.CreateDirectory(o.PayloadDizini);
        File.WriteAllBytes(Path.Combine(o.PayloadDizini, Path.GetFileName(new Uri(cli.url).AbsolutePath)), o.Dosyalar[new Uri(cli.url)]);
        o.Sinif = Sunucu();
        new ArduinoAraclari(o.Hedef, o.Liste, o, o, o.Log).Depo(default).Al(cli);
        Assert.Equal(0, arama);
    }

    [Theory]
    [InlineData("10.1.2.3", SinifSunucusu.Port, SinifSunucusu.Yanit, true)]
    [InlineData("172.16.0.1", SinifSunucusu.Port, SinifSunucusu.Yanit, true)]
    [InlineData("172.31.0.1", SinifSunucusu.Port, SinifSunucusu.Yanit, true)]
    [InlineData("192.168.1.2", SinifSunucusu.Port, SinifSunucusu.Yanit, true)]
    [InlineData("192.168.1.2", 80, SinifSunucusu.Yanit, false)]
    [InlineData("192.168.1.2", SinifSunucusu.Port, SinifSunucusu.Yanit + "x", false)]
    [InlineData("127.0.0.1", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    [InlineData("169.254.169.254", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    [InlineData("172.15.0.1", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    [InlineData("172.32.0.1", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    [InlineData("8.8.8.8", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    [InlineData("::1", SinifSunucusu.Port, SinifSunucusu.Yanit, false)]
    public void YalnizOzelAdresVeBeklenenPortKabulEdilir(string ip, int port, string yanit, bool gecerli) =>
        Assert.Equal(gecerli, SinifSunucusu.GecerliYanit(new IPEndPoint(IPAddress.Parse(ip), port), Encoding.ASCII.GetBytes(yanit)));

    [Fact]
    public void KesifGecersizYanitiAtlarVeIptalEdilir()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var hedef = (IPEndPoint)udp.Client.LocalEndPoint;
        new Thread(() =>
        {
            var uc = new IPEndPoint(IPAddress.Any, 0);
            if (Encoding.ASCII.GetString(udp.Receive(ref uc)) != SinifSunucusu.Soru) return;
            foreach (var yanit in new[] { "sahte", SinifSunucusu.Yanit })
            {
                var veri = Encoding.ASCII.GetBytes(yanit);
                udp.Send(veri, veri.Length, uc);
            }
        })
        { IsBackground = true }.Start();
        var gorulen = new List<string>();
        Assert.Equal(hedef, SinifSunucusu.Ara(hedef, (_, veri) =>
        {
            gorulen.Add(Encoding.ASCII.GetString(veri));
            return gorulen.Last() == SinifSunucusu.Yanit;
        }, default));
        Assert.Equal(new[] { "sahte", SinifSunucusu.Yanit }, gorulen);
        Assert.Throws<OperationCanceledException>(() => SinifSunucusu.Ara(hedef, (_, _) => true, new CancellationToken(true)));
    }

    [Fact]
    public void OzetKaynagiGosterirVeInternetAyniSatirdaSurer()
    {
        var paket = Manifest.Oku().Bul("arduino-ide");
        var ad = Path.GetFileName(new Uri(paket.url).AbsolutePath);
        var gunluk = new CanliGunluk(Manifest.Oku());
        gunluk.Ekle(GunlukSatiri.SiniftanIndiriliyor(ad));
        Assert.Equal("⟳ arduino-ide sınıf sunucusundan indiriliyor…", gunluk.YeniOzet());
        var saat = new DateTime(2026, 1, 1, 10, 20, 0);
        gunluk.Indirme(new IndirmeDurumu(50, 100, TimeSpan.FromSeconds(1), false), saat);
        Assert.Contains("⟳ arduino-ide sınıf sunucusundan indiriliyor · 50 bayt / 100 bayt · %50", gunluk.YeniOzet());
        gunluk.Ekle(GunlukSatiri.SiniftanAlinamadi(ad, "Aktarım başarısız • yarıda kaldı."));
        Assert.Equal("– arduino-ide sınıf sunucusundan alınamadı", gunluk.YeniOzet());
        gunluk.Ekle(GunlukSatiri.Indiriliyor(new Uri(paket.url)));
        Assert.Equal("⟳ arduino-ide indiriliyor…", gunluk.YeniOzet());
        gunluk.Ekle(GunlukSatiri.Dogrulandi(@"C:\cache\" + ad));
        Assert.Equal("✓ arduino-ide indirildi ve doğrulandı", gunluk.YeniOzet());

        gunluk.Ekle(GunlukSatiri.SiniftanIndiriliyor("gcc.zip"));
        gunluk.Ekle(GunlukSatiri.Dogrulandi(@"C:\staging\gcc.zip"));
        Assert.EndsWith("✓ gcc.zip sınıf sunucusundan indirildi ve doğrulandı", gunluk.YeniOzet());
    }
}
