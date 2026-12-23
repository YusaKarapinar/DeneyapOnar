using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KartOnar;
using Xunit;

public class OturumTests
{
    internal sealed class SahteOrtam : IOturumOrtami, IDisposable
    {
        public string MakineAdi => "ATOLYE-01";
        public string UygulamaSurumu => "0.1.0";
        public string LogDizini => "/tmp/kartonar-logs";
        public DateTime Zaman = new DateTime(2026, 12, 19, 10, 0, 0);
        public Profil Profil;
        public Func<Profil> ProfilSec;
        public Action HazirlaEylem;
        public readonly ZamanliGunluk HazirlikSatirlari = new ZamanliGunluk();
        public Action<string, string> DosyaYaz;
        public OnarimOrtami Sistem { get; } = new();
        public SahteOrtam()
        {
            Profil = Sistem.Hedef;
            Sistem.Kurulumlar = [new IdeKurulum(null, "2.3.11")];
        }
        public void Dispose() => Sistem.Dispose();
        public readonly List<(string Yol, string Satir)> Yazilanlar = new List<(string, string)>();

        public DateTime Simdi() => Zaman;
        public ZamanliGunluk CalismaDiziniHazirla(Action<string> adim) { HazirlaEylem?.Invoke(); return HazirlikSatirlari; }
        public Profil ProfilBul(Action<string> log) => ProfilSec != null ? ProfilSec() : Profil;
        public KutuphaneKontrol Kutuphaneler(Profil profil, Manifest manifest, ISistem sistem) =>
            Sistem.KutuphaneJson == null ? new(false, () => [], profil.YoneticiyeDonuldu)
                : new AtolyeKutuphaneleri(profil, manifest, Sistem,
                    new ArduinoAraclari(profil, manifest, sistem, Sistem, _ => { }), default).Kontrol();
        public bool ManifestHatasi;
        public Manifest ManifestOku() => ManifestHatasi ? throw new IOException("manifest") : Sistem.Liste;
        public ISistem SistemOlustur(Manifest manifest, Profil profil, bool teshis) { Sistem.Hedef = profil; return Sistem; }
        public (IKomut Komut, IOnarimOrtami Ortam) OnarimOlustur(Profil profil, Action<string> log, CancellationToken iptal)
        {
            Sistem.Log = log;
            return (Sistem, Sistem);
        }
        public void DosyayaEkle(string yol, string satir)
        {
            DosyaYaz?.Invoke(yol, satir);
            Yazilanlar.Add((yol, satir));
        }
    }

    [Fact]
    public async Task EszamanliKayitlarBellekVeDosyadaAyniSirada()
    {
        using var ortam = new SahteOrtam();
        using var basla = new Barrier(2);
        int yazan = 0;
        ortam.DosyaYaz = (_, _) =>
        {
            if (Interlocked.Increment(ref yazan) != 1) throw new IOException("Çakışma");
            Thread.Yield();
            Interlocked.Decrement(ref yazan);
        };
        var oturum = new Oturum(ortam);
        oturum.CalismaDiziniHazirla(true);
        Task Yaz(string ad) => Task.Run(() =>
        {
            basla.SignalAndWait();
            for (int i = 0; i < 100; i++) oturum.Kaydet(ad + i);
        });
        await Task.WhenAll(Yaz("onarım"), Yaz("destek"));
        Assert.NotNull(oturum.LogYolu);
        Assert.Equal(200, ortam.Yazilanlar.Count);
        Assert.Equal(oturum.LogMetni, string.Concat(ortam.Yazilanlar.Select(x => x.Satir)));
    }

    [Fact]
    public void EskiYazimHatasiYeniYoluKapatmaz()
    {
        using var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        oturum.CalismaDiziniHazirla(true);
        var eski = oturum.LogYolu;
        ortam.DosyaYaz = (_, _) =>
        {
            oturum.LogSifirla(null);
            oturum.CalismaDiziniHazirla(true);
            throw new IOException("Eski dosya");
        };
        oturum.Kaydet("eski");
        Assert.NotEqual(eski, oturum.LogYolu);
        Assert.NotNull(oturum.LogYolu);
        Assert.Empty(oturum.LogMetni);
    }

    [Fact]
    public void DinleyiciBaskaIsParcacigindanKaydiEngellemez()
    {
        using var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        var ikinci = new Thread(() => oturum.Kaydet("ikinci"));
        oturum.LogSifirla(k =>
        {
            if (!k.Satir.EndsWith("ilk")) return;
            ikinci.Start();
            Assert.True(ikinci.Join(TimeSpan.FromSeconds(5)));
        });
        oturum.Kaydet("ilk");
    }

    [Fact]
    public void AcikOkuyucuylaGunlugeEklerVeTekBomYazar()
    {
        var yol = Path.GetTempFileName();
        try
        {
            var ortam = new WindowsOturumOrtami();
            using var okuyucu = File.Open(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            ortam.DosyayaEkle(yol, "ö");
            ortam.DosyayaEkle(yol, "ç");
            var utf8 = System.Text.Encoding.UTF8;
            Assert.Equal(utf8.GetPreamble().Concat(utf8.GetBytes("öç")), File.ReadAllBytes(yol));
        }
        finally { File.Delete(yol); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CalismaDiziniHazirlamaHatasiYolaGore(bool yazan)
    {
        using var ortam = new SahteOrtam { HazirlaEylem = () => throw new UnauthorizedAccessException("ACL") };
        var uyarilar = new List<string>();
        var oturum = new Oturum(ortam);
        if (yazan)
        {
            var hata = Assert.Throws<InvalidOperationException>(() => oturum.CalismaDiziniHazirla(true, true, uyarilar.Add));
            Assert.Contains("işlem yapılmadı", hata.Message);
            Assert.Null(oturum.LogYolu);
            Assert.Empty(uyarilar);
        }
        else
        {
            Assert.False(oturum.CalismaDiziniHazirla(false, true, uyarilar.Add));
            Assert.Null(oturum.LogYolu);
            Assert.Contains("ACL", Assert.Single(uyarilar));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DestekHazirligiYeniLogAcmaz(bool oncekiLogVar)
    {
        using var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        if (oncekiLogVar)
        {
            Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
            Assert.NotNull(oturum.LogYolu);
        }
        var onceki = oturum.LogYolu;
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false));
        Assert.Equal(onceki, oturum.LogYolu);
        oturum.Kaydet("destek");
        if (oncekiLogVar) Assert.Equal(onceki, Assert.Single(ortam.Yazilanlar).Yol);
        else Assert.Empty(ortam.Yazilanlar);
    }

    [Fact]
    public void DestekAcilirkenLogDiziniHatasiIslemiEngeller()
    {
        using var ortam = new SahteOrtam { HazirlaEylem = () => throw new IOException("logs") };
        var oturum = new Oturum(ortam);
        var hata = Assert.Throws<InvalidOperationException>(() =>
            oturum.CalismaDiziniHazirla(yazan: true, yeniLogDosyasi: false));
        Assert.Contains("logs", hata.Message);
        Assert.Null(oturum.LogYolu);
    }

    [Fact]
    public void YazanHazirlikYeniLogAcarVeHazirlikSatirlariniYazar()
    {
        using var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
        var ilkYol = oturum.LogYolu;
        Assert.NotNull(ilkYol);
        ortam.HazirlikSatirlari.Add("Dizin hazır");
        ortam.HazirlikSatirlari.Add("İzinler hazır");
        Assert.True(oturum.CalismaDiziniHazirla(yazan: true));
        Assert.NotNull(oturum.LogYolu);
        Assert.NotEqual(ilkYol, oturum.LogYolu);
        Assert.All(ortam.Yazilanlar, kayit => Assert.Equal(oturum.LogYolu, kayit.Yol));
        // Satırlar yazıldıkları anın değil, oluştukları anın saatini taşır.
        Assert.Equal(ortam.HazirlikSatirlari.Select(x => $"{x.Zaman:s} {x.Satir}"), ortam.Yazilanlar.Select(k => k.Satir.TrimEnd()));
        Assert.Equal(oturum.LogMetni, string.Concat(ortam.Yazilanlar.Select(k => k.Satir)));
    }

    [Fact]
    public void CalismaDiziniIptaliYutulmaz()
    {
        using var ortam = new SahteOrtam { HazirlaEylem = () => throw new OperationCanceledException() };
        var oturum = new Oturum(ortam);
        Assert.Throws<OperationCanceledException>(() => oturum.CalismaDiziniHazirla(false));
    }

    [Fact]
    public void DosyaYazimHatasindaLogYoluKapanirBellekSurer()
    {
        using var ortam = new SahteOrtam { DosyaYaz = (_, _) => throw new IOException("disk dolu") };
        var logHatalari = new List<string>();
        var oturum = new Oturum(ortam, logHatasi: logHatalari.Add);
        Assert.True(oturum.CalismaDiziniHazirla(false));
        Assert.NotNull(oturum.LogYolu);
        oturum.Kaydet("ilk");
        Assert.Null(oturum.LogYolu);
        Assert.Single(logHatalari);
        oturum.Kaydet("ikinci");
        Assert.Contains("ilk", oturum.LogMetni);
        Assert.Contains("ikinci", oturum.LogMetni);
        Assert.Single(logHatalari);
    }

    [Fact]
    public void TaraYoneticiProfiliVeTekKontrolHatasiniRaporlar()
    {
        using var ortam = new SahteOrtam
        {
            Profil = new Profil("admin", "S-1-5-21-9", "/admin", yoneticiyeDonuldu: true),
            Sistem = { IdeHata = true }
        };
        var oturum = new Oturum(ortam);
        var sonuc = oturum.Tara();
        Assert.Contains(sonuc.Satirlar, s => s.Ad == "Profil" && s.Sonuc.Durum == Durum.Uyari && s.Kontrol == null);
        Assert.Contains(sonuc.Satirlar, s => s.Ad == "Arduino IDE" && s.Sonuc.Durum == Durum.Uyari && s.Sonuc.Mesaj.Contains("Okunamadı"));
        Assert.Contains(sonuc.Satirlar, s => s.Kimlik == "kutuphaneler" && !s.Kontrol.Onarilabilir);
        Assert.Equal(11, sonuc.Satirlar.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KutuphaneOnarimiGuncelEksikleriKurar(bool eksikKaldi)
    {
        using var ortam = new SahteOrtam();
        var sistem = ortam.Sistem;
        Directory.CreateDirectory(Path.Combine(Yollar.Eskiz(ortam.Profil), "libraries"));
        sistem.IdeCliKoy();
        sistem.Liste.kutuphaneler = ["Servo", "LCD"];
        sistem.KutuphaneJson = """{"installed_libraries":[{"library":{"name":"Servo","location":"builtin"}}]}""";
        var oturum = new Oturum(ortam);
        var ilk = oturum.Tara().Satirlar.Single(s => s.Kimlik == "kutuphaneler");
        Assert.Equal("Eksik: Servo, LCD", ilk.Sonuc.Mesaj);
        Assert.EndsWith(" lib list --json", Assert.Single(sistem.Komutlar).Arguman);

        const string tam = """
            {"installed_libraries":[{"library":{"name":"servo","location":"user","version":"0.1"}},
                                    {"library":{"name":"LCD","location":"user"}}]}
            """;
        sistem.KutuphaneJson = eksikKaldi
            ? """{"installed_libraries":[{"library":{"name":"servo","location":"user","version":"0.1"}}]}"""
            : tam;
        sistem.Komutta = k =>
        {
            if (k.Arguman.Contains(" lib install ")) sistem.KutuphaneJson = tam;
        };
        oturum.Onar(OnarimHedefi.Tek("kutuphaneler"), _ => true, false, default);

        string[] beklenen = eksikKaldi
            ? ["list --json", "list --json", "update-index", "install --no-overwrite \"LCD\"", "list --json"]
            : ["list --json", "list --json", "list --json"];
        Assert.Equal(beklenen, sistem.Komutlar.Select(k => k.Arguman.Split(" lib ").Last()));
        Assert.All(sistem.Komutlar, k =>
        {
            Assert.True(k.KullaniciOturumu);
            if (k.Arguman.EndsWith("list --json")) Assert.False(k.CiktiyiLogla);
        });
        Assert.DoesNotContain("installed_libraries", oturum.LogMetni);
        Assert.Equal(Durum.Tamam, oturum.SonTeshis.Satirlar.Single(s => s.Kimlik == "kutuphaneler").Sonuc.Durum);
        Assert.Empty(Directory.GetFiles(ortam.Profil.Arduino15, "*.yaml"));
    }

    [Fact]
    public void TopluOnarimAtlananPortuBilgiOlarakYazarVeAraTeshisiOzetlemez()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Sistem.OnarimSonrasi = ad =>
        {
            if (ad == "CP210x" || ad == "CH340") ortam.Sistem.KuruluSuruculer.Add(ad);
        };
        var canli = new CanliGunluk(Manifest.Oku());
        var oturum = new Oturum(ortam, canli.Ekle);
        oturum.Tara(ozetle: false);
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, etkilesimli: false, CancellationToken.None);

        Assert.False(sonuc.HataVar);
        Assert.Equal(new[] { "CP210x", "CH340" }, ortam.Sistem.Calisan);
        var ozet = canli.YeniOzet();
        Assert.Contains("– COM portu atlandı: kart takılı değil", ozet);
        Assert.Single(ozet.Split('\n'), s => s.Contains("COM portu atlandı"));
        Assert.DoesNotContain("✕ COM portu", ozet);
        Assert.DoesNotContain("✕ CH340", ozet);
        Assert.Contains("✓ CP210x hazır", ozet);
        Assert.Contains("✓ CH340 hazır", ozet);
        // Ara yeniden teşhis ham logda tam olarak korunur.
        Assert.Contains("CH340 | Hata | Sürücü bulunamadı.", canli.ToString());
    }

    [Theory]
    [InlineData(true, 2, 3)]
    [InlineData(false, 3, 2)]
    public void AraTeshisKalanOnarimSayisiniGunceller(bool yeniHata, int ilk, int son)
    {
        using var ortam = new SahteOrtam();
        var sistem = ortam.Sistem;
        sistem.KuruluPaketler.Add("deneyap:esp32");
        if (yeniHata) sistem.KuruluPaketler.Add("arduino:avr");
        sistem.OnarimSonrasi = ad =>
        {
            if (ad != "CP210x") return;
            if (yeniHata) sistem.KuruluPaketler.Remove("arduino:avr");
            else sistem.KuruluPaketler.Add("arduino:avr");
        };
        var oturum = new Oturum(ortam);
        var adimlar = new List<OnarimAdimi>();
        var olaylar = new List<string>();
        oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None,
            mesaj: satir =>
            {
                if (satir == GunlukSatiri.Bilgi(PortKontrol.KartYok)) olaylar.Add("port");
            },
            baslayanKontrol: adim =>
            {
                adimlar.Add(adim);
                olaylar.Add(adim.KonsolSatiri);
            });

        Assert.Equal(yeniHata
            ? new[] { "[1/2] CP210x", "[2/3] CH340", "port", "[3/3] arduino:avr" }
            : new[] { "[1/3] CP210x", "[2/2] CH340", "port" }, olaylar);
        Assert.Equal(son, sistem.Calisan.Count);
        Assert.Single(sistem.Calisan, ad => ad == "CP210x");

        Assert.Equal(son, adimlar.Count);
        Assert.Equal($"Adım 1/{ilk} · CP210x", adimlar[0].Baslik);
        Assert.Equal($"[2/{son}] CH340", adimlar[1].KonsolSatiri);
        if (yeniHata) Assert.Equal("[3/3] arduino:avr", adimlar[2].KonsolSatiri);
        Assert.DoesNotContain("[2/", oturum.LogMetni);
    }

    [Fact]
    public void TopluOnarimHatadanSonraKartaGecerVeTekliHedefEskiSurucuyuOnarir()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.Add("CP210x");
        ortam.Sistem.SurucuEski = new[] { "CH340" };
        ortam.Sistem.Kurulumlar = [];
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.HataAt = ad => ad == "arduino-ide";
        ortam.Sistem.OnarimSonrasi = ad =>
        {
            if (ad == "arduino:avr") ortam.Sistem.KuruluPaketler.Add(ad);
            if (ad == "CH340") ortam.Sistem.KuruluSuruculer.Add(ad);
        };

        var oturum = new Oturum(ortam);
        oturum.Tara();
        var toplu = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(toplu.HataVar);
        Assert.Equal(new[] { "arduino-ide", "arduino:avr" }, ortam.Sistem.Calisan);

        ortam.Sistem.Calisan.Clear();
        var basliklar = new List<string>();
        var tekli = oturum.Onar(OnarimHedefi.Tek("CH340"), _ => true, false, CancellationToken.None,
            baslayanKontrol: adim => basliklar.Add(adim.Baslik));
        Assert.Equal("Adım 1/1 · CH340", Assert.Single(basliklar));
        Assert.False(tekli.HataVar);
        Assert.Equal(new[] { "CH340" }, ortam.Sistem.Calisan);
    }

    private static Port MesgulPort() =>
        new Port { Kimlik = @"USB\VID_2341&PID_0043", Kod = 0, Ad = "COM4", Sahip = "terminal (42)" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TopluOnarimPortVeIdeHatasindanSonraKartaGecer(bool yok)
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.UnionWith(new[] { "CP210x", "CH340" });
        if (!yok) ortam.Sistem.Aygitlar = new[] { MesgulPort() };
        ortam.Sistem.Kurulumlar = [];
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Sistem.HataAt = ad => ad == "port" || ad == "arduino-ide";
        var oturum = new Oturum(ortam);
        oturum.Tara();
        int yenileme = 0;
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None,
            teshisGuncellendi: _ => yenileme++);
        Assert.True(sonuc.HataVar);
        Assert.Equal(yok ? 1 : 2, sonuc.Bildirimler.Count);
        Assert.Equal(yok ? new[] { "arduino-ide", "deneyap:esp32" }
            : new[] { "port", "arduino-ide", "deneyap:esp32" }, ortam.Sistem.Calisan);
        Assert.Equal(yok ? 2 : 3, yenileme);
    }

    [Theory]
    [InlineData("port")]
    [InlineData("arduino-ide")]
    public void TekliHedefGorunenAdYerineKimlikleSecilir(string hedef)
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.Aygitlar = [MesgulPort()];
        new Oturum(ortam).Onar(OnarimHedefi.Tek(hedef), _ => true, false, CancellationToken.None);
        Assert.Equal(hedef, Assert.Single(ortam.Sistem.Calisan));
    }

    [Fact]
    public void SurucudenSonraHatayaDusenPortBirKezOnarilir()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluSuruculer.Add("CH340");
        ortam.Sistem.KuruluPaketler.UnionWith(new[] { "deneyap:esp32", "arduino:avr" });
        ortam.Sistem.OnarimSonrasi = _ => ortam.Sistem.Aygitlar = new[] { MesgulPort() };
        var oturum = new Oturum(ortam);
        oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.Equal(new[] { "CP210x", "port" }, ortam.Sistem.Calisan);
        Assert.DoesNotContain("Port onarımı atlandı", oturum.LogMetni);
    }

    [Fact]
    public void AdimArasindaIptalSonTeshisiHamLoguCogaltmadanOzetler()
    {
        using var iptal = new CancellationTokenSource();
        using var ortam = new SahteOrtam();
        ortam.Sistem.OnarimSonrasi = ad => ortam.Sistem.KuruluSuruculer.Add(ad);
        var gunluk = new CanliGunluk(ogrenci: true);
        var oturum = new Oturum(ortam, gunluk.Ekle);
        oturum.Tara(ozetle: false);
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, true, iptal.Token,
            teshisGuncellendi: _ =>
            {
                ortam.Zaman = ortam.Zaman.AddMinutes(1);
                iptal.Cancel();
            });
        Assert.True(sonuc.Durduruldu);
        Assert.Equal("CP210x", Assert.Single(ortam.Sistem.Calisan));
        var ozet = gunluk.YeniOzet();
        Assert.Contains("10:00  ✓ CP210x hazır", ozet);
        Assert.Contains("10:00  ◷ Kart algılanmadı. USB bağlantısı bekleniyor.", ozet);
        Assert.Equal(oturum.LogMetni, gunluk.ToString());
        Assert.Single(oturum.LogMetni.Split('\n'), s => s.Contains("CP210x | Tamam"));
    }

    [Fact]
    public void SidDegisimiVeYenidenBaslatmaDonguyuDurdurur()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        ortam.Sistem.OnarimSonrasi = ad =>
        {
            ortam.Sistem.KuruluSuruculer.Add(ad);
            ortam.Sistem.PnpKodu = 3010;
        };
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var r1 = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(r1.YenidenBaslat);
        Assert.Equal(new[] { "CP210x" }, ortam.Sistem.Calisan);
        Assert.Contains("Bilgisayarı yeniden başlatın.", r1.Bildirimler);

        // SID değişimi testi
        using var ortam2 = new SahteOrtam();
        ortam2.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam2.Sistem.KuruluPaketler.Add("arduino:avr");
        int profilCagrisi = 0;
        ortam2.ProfilSec = () => ++profilCagrisi == 1
            ? new Profil("ogrenci1", "S-1", "/p1")
            : new Profil("ogrenci2", "S-2", "/p2");
        var oturum2 = new Oturum(ortam2);
        oturum2.Tara();
        var r2 = oturum2.Onar(OnarimHedefi.Tumu(), _ => true, false, CancellationToken.None);
        Assert.True(r2.HataVar);
        Assert.Empty(ortam2.Sistem.Calisan);
        Assert.Contains(r2.Bildirimler, b => b.Contains("Konsol kullanıcısı değişti"));
    }

    [Theory]
    [InlineData(true, "Manifest okunamadı; onarım durduruldu.")]
    [InlineData(false, "Konsol kullanıcısı değişti.")]
    public void AdimSonrasiProfilVeyaManifestKaybiHataBildirir(bool manifest, string beklenen)
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.OnarimSonrasi = _ =>
        {
            if (manifest) ortam.ManifestHatasi = true;
            else ortam.Profil = new Profil("yeni", "S-2", "/yeni");
        };
        var mesajlar = new List<string>();
        var gunluk = new CanliGunluk();
        var sonuc = new Oturum(ortam, gunluk.Ekle).Onar(OnarimHedefi.Tumu(), _ => true, false,
            CancellationToken.None, mesaj: mesajlar.Add);
        Assert.True(sonuc.HataVar);
        Assert.Equal("CP210x", Assert.Single(ortam.Sistem.Calisan));
        Assert.Equal(beklenen, Assert.Single(sonuc.Bildirimler));
        Assert.Contains(beklenen, mesajlar);
        Assert.Contains("✕ " + beklenen, gunluk.YeniOzet());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void KonsolIptaldeYalnizHataDondurur(bool json, bool sid)
    {
        using var ortam = new SahteOrtam();
        var oturum = new Oturum(ortam);
        oturum.Tara();
        if (sid) ortam.Profil = new Profil("yeni", "S-2", "/yeni");
        else ortam.Sistem.OnarimSonrasi = _ => throw new OperationCanceledException("İptal edildi.");
        var secim = Secenekler.Oku(json ? ["--onar", "CP210x", "--json"] : ["--onar", "CP210x"]);
        var cikti = new List<string>();
        Assert.Equal(1, Konsol.TeshisSonucunuYaz(secim, oturum, cikti.Add));
        var mesaj = sid ? "Hedef profil değişti." : "İptal edildi.";
        Assert.DoesNotContain(cikti, s => s.Contains(" | "));
        if (sid) Assert.Empty(ortam.Sistem.Calisan);
        if (json)
        {
            using var belge = System.Text.Json.JsonDocument.Parse(cikti.Last());
            Assert.Equal("sonuc", belge.RootElement.GetProperty("tur").GetString());
            var hata = Assert.Single(belge.RootElement.GetProperty("satirlar").EnumerateArray());
            Assert.Equal("hata", hata.GetProperty("id").GetString());
            Assert.Equal(mesaj, hata.GetProperty("mesaj").GetString());
        }
        else Assert.Equal("Hata: " + mesaj, cikti.Last());
    }

    [Fact]
    public void KonsolYenidenBaslatmaUyarisiVerir()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.PnpKodu = 3010;
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var cikti = new List<string>();
        Assert.Equal(1, Konsol.TeshisSonucunuYaz(Secenekler.Oku(new[] { "--onar", "hepsi" }), oturum, cikti.Add));
        Assert.Contains("Yeniden başlatma gerekli.", cikti);
    }

    [Fact]
    public void IptalDurumundaOnarimDurdurulur()
    {
        using var ortam = new SahteOrtam();
        ortam.Sistem.KuruluPaketler.Add("deneyap:esp32");
        ortam.Sistem.KuruluPaketler.Add("arduino:avr");
        using var cts = new CancellationTokenSource();
        ortam.Sistem.OnarimSonrasi = _ => cts.Cancel();
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var sonuc = oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, cts.Token);
        Assert.True(sonuc.Durduruldu);
        Assert.Equal(new[] { "CP210x" }, ortam.Sistem.Calisan);
        Assert.Contains("Onarım durduruldu.", sonuc.Bildirimler);
    }

    [Theory]
    [InlineData("--teshis", true, false)]
    [InlineData("--teshis --json", true, false)]
    [InlineData("--onar arduino:avr --zorla", true, true)]
    [InlineData("--onar CH340", true, true)]
    [InlineData("--onar hepsi --zorla", true, true)]
    [InlineData("--onar hepsi", true, true)]
    [InlineData("--onar port", true, true)]
    [InlineData("--uzak-destek ac", true, true)]
    [InlineData("--uzak-destek kapat", true, false)]
    [InlineData("--uzak-destek durum", true, false)]
    [InlineData("--logu-gonder", true, false)]
    [InlineData("--logu-gonder --json", false, false)]
    [InlineData("--bildir", true, false)]
    [InlineData("--bildir --json", false, false)]
    [InlineData("--uzak-destek", false, false)]
    [InlineData("--uzak-destek ac --zorla", false, false)]
    [InlineData("--teshis --zorla", false, false)]
    [InlineData("--onar foo", false, false)]
    [InlineData("--onar", false, false)]
    [InlineData("--onar hepsi --json", true, true)]
    [InlineData("--onar hepsi --json --zorla", true, true)]
    [InlineData("--onar hepsi --zorla --json", true, true)]
    [InlineData("--onar hepsi --json --json", false, false)]
    [InlineData("--onar hepsi --json yok", false, false)]
    public void SeceneklerKomutVeYazanPolitikasi(string arg, bool gecerli, bool yazan)
    {
        var secim = Secenekler.Oku(arg.Split(' '));
        Assert.Equal(gecerli, secim != null);
        Assert.Equal(gecerli ? 0 : 2, Secenekler.Cikis(secim, new[] { Durum.Tamam }));
        if (gecerli)
        {
            Assert.Equal(yazan, secim.Yazan);
            Assert.Equal(arg.Contains("--zorla"), secim.Zorla);
            Assert.Equal(arg.Contains("--json"), secim.Json);
            Assert.Equal(1, Secenekler.Cikis(secim, new[] { Durum.Tamam, Durum.Uyari }));
            Assert.Equal(1, Secenekler.Cikis(secim, new[] { Durum.Hata }));
            if (secim.Islem == "--onar")
            {
                var hedef = secim.HedefSec();
                Assert.Equal(secim.Hedef == "hepsi", hedef.Hepsi);
                if (!hedef.Hepsi) Assert.Equal(secim.Hedef, hedef.TekKimlik);
            }
        }
    }
}
