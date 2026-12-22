using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KartOnar;
using Xunit;

public class TeshisTests
{
    private readonly Manifest m = Manifest.Oku();

    [Fact]
    public void IdeEsdegerSurumuBirKezGosterir()
    {
        var sonuc = IdeKontrol.Degerlendir(new[] { "2.3.11.0", "2.3.11", "2.3.11.1" }, "2.3.11");
        Assert.Equal("Kurulu: 2.3.11, 2.3.11.1 • Hedef: 2.3.11", sonuc.Mesaj);
    }

    [Fact]
    public void SuruculerAyniInfDosyasiniBirKezOkur()
    {
        int okuma = 0;
        IEnumerable<string> Satirlar()
        {
            okuma++;
            yield return @"USB\VID_10C4&PID_EA60";
            yield return "DriverVer=01/01/2025,1.2.3.4";
            yield return @"USB\VID_1A86&PID_7523";
        }
        var sonuc = Surucu.Tara(m, new[] { Satirlar(), new[] { @"; USB\VID_10C4&PID_EA60", @"USB\VID_1A86&PID_7523" } });
        Assert.Equal(1, okuma);
        Assert.Equal(new[] { "1.2.3.4" }, sonuc["CP210x"]);
        Assert.Equal(new[] { "1.2.3.4", "Bilinmiyor" }, sonuc["CH340"]);
    }

    [Fact]
    public void GomuluManifest()
    {
        Assert.Equal(8, m.packages.Length);
        var tunel = m.Bul("cloudflared");
        Assert.Equal(56006800, tunel.size);
        Assert.Equal($"https://github.com/cloudflare/cloudflared/releases/download/{tunel.version}/cloudflared-windows-amd64.exe", tunel.url);
        Assert.Equal(5, m.boards.Length);
        foreach (var id in new[] { "arduino-ide", "arduino-cli", "cloudflared", "Win32-OpenSSH", "arduino:avr", "deneyap:esp32" })
            Assert.Equal(64, m.Bul(id).sha256.Length);
        Assert.StartsWith("https://", m.Bul("deneyap:esp32").index);
        foreach (var id in new[] { "CP210x", "CH340" })
        {
            Assert.Equal(64, m.Bul(id).sha256.Length);
            Assert.StartsWith("https://catalog.s.download.windowsupdate.com/", m.Bul(id).url);
            Assert.EndsWith(".cab", m.Bul(id).url);
        }
        Assert.Equal("11.3.0.176", m.Bul("CP210x").version);
        Assert.Equal("silabser.inf", m.Bul("CP210x").inf);
        Assert.Equal(204352, m.Bul("CP210x").size);
        Assert.Equal("3.9.2024.09", m.Bul("CH340").version);
        Assert.Equal("CH341SER.INF", m.Bul("CH340").inf);
        Assert.Contains("1A86:7523", m.Bul("CH340").usb);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"abcd\"")]
    public void AciklamasizVeyaBozukHashReddedilir(string hash)
    {
        using var kaynak = new StreamReader(typeof(Manifest).Assembly.GetManifestResourceStream("manifest.json"));
        var json = kaynak.ReadToEnd().Replace("\"" + m.packages[0].sha256 + "\"", hash);
        using var veri = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Throws<InvalidDataException>(() => Manifest.Ayristir(veri));
    }

    [Theory]
    [InlineData("2.3.11", true)]
    [InlineData("2.3.11.0", true)]
    [InlineData("2.3.11.1", false)]
    [InlineData("2.3.1", false)]
    [InlineData("2.3.11-beta", false)]
    [InlineData(null, false)]
    public void Surum(string v, bool beklenen) => Assert.Equal(beklenen, IdeKontrol.Uyumlu(v, "2.3.11"));

    [Theory]
    [InlineData(@"USB\VID_303A&PID_8147&MI_00\1", "Deneyap Kart 1A v2")]
    [InlineData(@"usb\vid_1a86&pid_7523\x", "Arduino Uno klon")]
    [InlineData(@"USB\VID_2341&PID_0043", "Arduino Uno R3")]
    [InlineData(@"USB\VID_2A03&PID_0043", "Arduino Uno R3")]
    [InlineData(@"USB\VID_2341&PID_0001", "Arduino Uno R3")]
    [InlineData(@"USB\VID_2341&PID_0243", "Arduino Uno R3")]
    [InlineData(@"USB\VID_2341&PID_006A", "Arduino Uno R3")]
    public void KartKimligi(string id, string ad) => Assert.Equal(ad, Assert.Single(m.Eslesmeler(id)).name);

    [Theory]
    [InlineData(@"USB\VID_2341&PID_00430")]
    [InlineData(@"USB\VID_2341&PID_7523")]
    [InlineData(@"PCI\VID_2341&PID_0043")]
    public void YanlisEslesmeYok(string id) => Assert.Empty(m.Eslesmeler(id));

    private sealed class Sahte : ISistem
    {
        public bool Kurulu;
        public SistemBilgisi SistemBilgisiOku() => new();
        public CakisimBilgisi CakisimlariOku() => new();
        public Profil Hedef => new Profil("test", "SID", Path.GetTempPath());
        public Port[] Aygitlar;
        public string[] Surumler;
        public IEnumerable<string> SurucuSurumleri(string ad) =>
            Kurulu && ad == "CP210x" ? new[] { "11.3.0.176" } : new string[0];
        public IEnumerable<string> PaketSurumleri(Paket paket) => Surumler ??
            (Kurulu && paket.id == "arduino:avr" ? new[] { "1.8.8" } : new string[0]);
        public IEnumerable<IdeKurulum> IdeKurulumlari() => Kurulu ? new[] { new IdeKurulum(null, "2.1.0") } : new IdeKurulum[0];
        public IEnumerable<Port> Portlar()
        {
            if (Aygitlar != null) foreach (var aygit in Aygitlar) yield return aygit;
            if (Kurulu) yield return new Port { Kod = 0, Ad = "COM8", Kimlik = @"USB\VID_10C4&PID_EA60\abc" };
        }
    }

    [Fact]
    public void OrtakKimlikModeliKesinlestirmez()
    {
        var sonuc = new PortKontrol(new Sahte { Kurulu = true }, m).Calistir();
        Assert.Equal(Durum.Tamam, sonuc.Durum);
        Assert.Contains("COM8", sonuc.Mesaj);
        Assert.Contains("Deneyap Kart / Deneyap Kart 1A", sonuc.Mesaj);
    }

    [Fact]
    public void KontrolKimlikleriBenzersizVeHedeflerleAyni()
    {
        var kimlikler = Kontroller.Olustur(new Sahte(), m, new KutuphaneKontrol(false, () => [])).Select(k => k.Kimlik).ToArray();
        Assert.Distinct(kimlikler);
        Assert.Equal(Kontroller.HedefKimlikleri.Order(), kimlikler.Order());
    }

    [Fact]
    public void OnarimHedefleriVeYardimMetni()
    {
        Assert.Equal("port|arduino-ide|deneyap:esp32|arduino:avr|CP210x|CH340|kutuphaneler|hepsi", Kontroller.HedefListesiMetni);
        foreach (var hedef in Kontroller.HedefListesiMetni.Split('|'))
            Assert.True(Kontroller.GecerliOnarimHedefi(hedef));
        Assert.False(Kontroller.GecerliOnarimHedefi("cp210x"));
        Assert.False(Kontroller.GecerliOnarimHedefi("arduino-cli"));
        Assert.False(Kontroller.GecerliOnarimHedefi(null));
    }

    [Fact]
    public void Eksikler()
    {
        var s = new Sahte();
        var port = new PortKontrol(s, m);
        var sonuc = port.Calistir();
        Assert.Equal(Durum.Hata, sonuc.Durum);
        Assert.Contains("takılı değil", sonuc.Mesaj);
        Assert.Equal("Kart takılı değil. Port onarımı atlandı.", sonuc.TopluAtlamaNedeni);
        Assert.False(sonuc.TopluOnarimIcinUygun);
        Assert.False(new TeshisSatiri(port.Ad, null, port).TopluUygun);
        Assert.Equal(Durum.Hata, new SurucuKontrol(s, m.Bul("CH340")).Calistir().Durum);
        Assert.Equal(Durum.Hata, new PaketKontrol(s, m.Bul("deneyap:esp32")).Calistir().Durum);
        var ide = new IdeKontrol(s, "2.3.11").Calistir();
        Assert.Equal(Durum.Hata, ide.Durum);
        Assert.True(ide.TopluOnarimIcinUygun);
    }

    [Fact]
    public void KuruluBilesenler()
    {
        var s = new Sahte { Kurulu = true };
        Assert.Equal(Durum.Tamam, new SurucuKontrol(s, m.Bul("CP210x")).Calistir().Durum);
        Assert.Equal(Durum.Tamam, new PaketKontrol(s, m.Bul("arduino:avr")).Calistir().Durum);
        var ide = new IdeKontrol(s, "2.3.11").Calistir();
        Assert.Equal(Durum.Uyari, ide.Durum);
        Assert.False(ide.TopluOnarimIcinUygun);
        Assert.Equal(Durum.Tamam, new IdeKontrol(s, "2.1.0").Calistir().Durum);
    }

    [Theory]
    [InlineData(null, null, "Kart bağlı değil", false)]
    [InlineData(0, "COM8", "COM8 · Bağlı", false)]
    [InlineData(28, null, "Sürücü gerekli", true)]
    [InlineData(10, null, "Bağlantı hatası", true)]
    public void KartGostergesiVeListe(int? kod, string ad, string metin, bool sorun)
    {
        var sistem = new Sahte();
        if (kod.HasValue) sistem.Aygitlar = new[] { new Port { Kimlik = @"USB\VID_10C4&PID_EA60", Kod = (uint)kod, Ad = ad } };
        var kontrol = new PortKontrol(sistem, m);
        var satir = new TeshisSatiri(kontrol.Ad, kontrol.Calistir(), kontrol);
        Assert.Equal(metin, TeshisGorunumu.Baglanti(satir));
        Assert.Equal(sorun, TeshisGorunumu.Listede("port", satir));
        var log = new CanliGunluk(ogrenci: true);
        log.EkranaEkle(new OturumLogu("", new[] { satir }));
        if (!kod.HasValue)
        {
            Assert.Null(log.YeniOzet());
            Assert.Contains("COM portu | Bilgi |", log.ToString());
        }
        if (sorun) Assert.Contains("✕ COM portu", log.YeniOzet());
    }

    [Fact]
    public void Esp32OrtakKimligi()
    {
        var kartlar = m.Eslesmeler(@"USB\VID_303A&PID_1001");
        Assert.True(kartlar.Length > 1);
        Assert.Contains(kartlar, k => k.name == "Deneyap Kart 1A v2");
    }

    [Theory]
    [InlineData("2341:0043", "2341:00430")]
    [InlineData("arduino-cli", "arduino-ide")]
    [InlineData("https://github.com/", "http://github.com/")]
    [InlineData("https://raw.githubusercontent.com/", "http://raw.githubusercontent.com/")]
    [InlineData("CH340", "CH341")]
    public void GecersizManifest(string eski, string yeni)
    {
        using var kaynak = new StreamReader(typeof(Manifest).Assembly.GetManifestResourceStream("manifest.json"));
        using var veri = new MemoryStream(Encoding.UTF8.GetBytes(kaynak.ReadToEnd().Replace(eski, yeni)));
        var hata = Assert.Throws<InvalidDataException>(() => Manifest.Ayristir(veri));
        if (yeni == "CH341") Assert.Contains("CH341", hata.Message);
    }

    [Fact]
    public void TurkceKulturdeUsb()
    {
        var eski = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Single(m.Eslesmeler(@"usb\vid_2341&pid_006a"));
            Assert.Empty(m.Eslesmeler(@"USB\VİD_2341&PıD_006A"));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = eski; }
    }

    [Fact]
    public void KimliklerManifesttenGelir()
    {
        Assert.Equal(6, m.SurucuKimlikleri("CP210x").Length);
        Assert.Contains(@"USB\VID_10C4&PID_EA63", m.SurucuKimlikleri("CP210x"));
        m.Bul("CP210x").usb = new[] { "1234:ABCD" };
        Assert.Equal(new[] { @"USB\VID_1234&PID_ABCD" }, m.SurucuKimlikleri("CP210x"));
        Assert.Throws<InvalidDataException>(() => m.SurucuKimlikleri("yok"));
        Assert.Throws<InvalidDataException>(() => m.SurucuKimlikleri("arduino-ide"));
    }

    [Fact]
    public void KonsolProfiliOncelikli()
    {
        var kok = Path.Combine(Path.GetTempPath(), "öğrenci");
        var konsol = new Profil("öğrenci", "S1", kok);
        var yonetici = new Profil("admin", "S2", Path.GetTempPath());
        var hedef = Profil.Sec(konsol, yonetici);
        Assert.Same(konsol, hedef);
        Assert.False(hedef.YoneticiyeDonuldu);
        Assert.Equal(Path.Combine(kok, "AppData", "Local", "Arduino15"), hedef.Arduino15);
        Assert.Equal(Path.Combine(kok, "AppData", "Roaming", "arduino-ide"), hedef.IdeAyar);
        Assert.Equal(Path.Combine(kok, "AppData", "Local", "Programs", "Arduino IDE"), hedef.IdeKurulum);
        foreach (var eksik in new[] { null, new Profil("öğrenci", "S1", ""), new Profil("öğrenci", null, kok) })
        {
            var geri = Profil.Sec(eksik, yonetici);
            Assert.True(geri.YoneticiyeDonuldu);
            Assert.Equal(yonetici.Kok, geri.Kok);
            Assert.Equal(yonetici.Sid, geri.Sid);
        }
    }

    [Theory]
    [InlineData(28, null)]
    [InlineData(10, "COM8")]
    [InlineData(0, null)]
    public void TakiliAmaPortYok(int kod, string ad)
    {
        var s = new Sahte
        {
            Aygitlar = new[] { new Port {
            Kimlik = @"USB\VID_2341&PID_0043", Kod = (uint)kod, Ad = ad } }
        };
        var sonuc = new PortKontrol(s, m).Calistir();
        Assert.Equal(Durum.Hata, sonuc.Durum);
        Assert.Contains("kod " + kod, sonuc.Mesaj);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("COM7")]
    public void BilinmeyenKodTaramayiKesmez(string ad)
    {
        var sistem = new Sahte
        {
            Aygitlar = new[] {
            new Port { Kimlik = @"USB\VID_2341&PID_0043", Kod = null, Ad = ad },
            new Port { Kimlik = @"USB\VID_10C4&PID_EA60", Kod = 0, Ad = "COM8" }
        }
        };
        var sonuc = new PortKontrol(sistem, m).Calistir();
        Assert.Equal(Durum.Hata, sonuc.Durum);
        Assert.Contains("hata kodu bilinmiyor", sonuc.Mesaj);
        Assert.Contains("COM8", sonuc.Mesaj);
    }

    [Fact]
    public void MesgulPortSahibiGorunur()
    {
        var sistem = new Sahte
        {
            Aygitlar = new[] {
            new Port { Kimlik = @"USB\VID_2341&PID_0043", Kod = 0, Ad = "COM4", Sahip = "terminal (42)" }
        }
        };
        var sonuc = new PortKontrol(sistem, m).Calistir();
        Assert.Equal(Durum.Hata, sonuc.Durum);
        Assert.Contains("terminal (42)", sonuc.Mesaj);
        Assert.Null(sonuc.TopluAtlamaNedeni);
        Assert.True(sonuc.TopluOnarimIcinUygun);
    }

    [Fact]
    public void BilesikAygit()
    {
        var s = new Sahte
        {
            Aygitlar = new[] {
            new Port { Kimlik = @"USB\VID_303A&PID_1001", Kod = 0, Kapsayici = "A" },
            new Port { Kimlik = @"USB\VID_303A&PID_1001&MI_00", Kod = 0, Kapsayici = "a", Ad = "COM5" }
        }
        };
        var kontrol = new PortKontrol(s, m);
        Assert.Equal(Durum.Tamam, kontrol.Calistir().Durum);
        s.Aygitlar[1].Ad = "";
        Assert.Equal(2, kontrol.Calistir().Mesaj.Split("kod 0").Length - 1);
        s.Aygitlar[1].Ad = "COM5";
        s.Aygitlar[0].Kapsayici = "B";
        Assert.Equal(Durum.Hata, kontrol.Calistir().Durum);
    }

    [Fact]
    public void TumPaketSurumleri()
    {
        var s = new Sahte { Surumler = new[] { "1.8.7", "1.8.6" } };
        var kontrol = new PaketKontrol(s, m.Bul("arduino:avr"));
        var sonuc = kontrol.Calistir();
        Assert.Equal(Durum.Uyari, sonuc.Durum);
        Assert.Contains("1.8.6, 1.8.7", sonuc.Mesaj);
        s.Surumler = new[] { "1.8.7", "1.8.8" };
        Assert.Equal(Durum.Tamam, kontrol.Calistir().Durum);
    }

    [Theory]
    [InlineData("\"silabser.inf\"", "\"..\\\\silabser.inf\"")]
    [InlineData("\"silabser.inf\"", "\"silabser.exe\"")]
    [InlineData("\"10C4:EA63\"", "\"10C4:EA6\"")]
    [InlineData("\"usb\": [\"10C4:EA60\", ", "\"usb\": [")]
    [InlineData("204352", "0")]
    public void GecersizSurucuGirdisi(string eski, string yeni)
    {
        using var kaynak = new StreamReader(typeof(Manifest).Assembly.GetManifestResourceStream("manifest.json"));
        var json = kaynak.ReadToEnd();
        Assert.Contains(eski, json);
        using var veri = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace(eski, yeni)));
        Assert.Throws<InvalidDataException>(() => Manifest.Ayristir(veri));
    }

    [Theory]
    [InlineData(new string[0], Durum.Hata)]
    [InlineData(new[] { "3.5.2019.1" }, Durum.Uyari)]
    [InlineData(new[] { "3.9.2024.09" }, Durum.Tamam)]
    [InlineData(new[] { "3.9.2024.9" }, Durum.Tamam)]
    [InlineData(new[] { "3.10.2025.1" }, Durum.Tamam)]
    [InlineData(new[] { "3.5.2019.1", "3.9.2024.09" }, Durum.Tamam)]
    [InlineData(new[] { "Bilinmiyor" }, Durum.Tamam)]
    public void SurucuSurumu(string[] kurulu, Durum beklenen)
    {
        var sonuc = SurucuKontrol.Degerlendir(kurulu, "3.9.2024.09");
        Assert.Equal(beklenen, sonuc.Durum);
        if (beklenen == Durum.Uyari) Assert.Contains("eski", sonuc.Mesaj);
    }

    [Fact]
    public void InfSurumuOkunur()
    {
        var ch = new[] { "[Version]", "Signature = \"$Chicago$\"", "DriverVer   = 09/16/2024, 3.9.2024.09",
            "[Mfg.NTamd64]", "%CH340SER.DeviceDesc% = CH341SER_Install, USB\\VID_1A86&PID_7523" };
        Assert.Equal("3.9.2024.09", Surucu.Surum(ch, m.SurucuKimlikleri("CH340"), out var eslesti));
        Assert.True(eslesti);
        Assert.Null(Surucu.Surum(ch, m.SurucuKimlikleri("CP210x"), out eslesti));
        Assert.False(eslesti);
        var yorum = new[] { "DriverVer=04/13/2023,11.3.0.176", "; USB\\VID_10C4&PID_EA60" };
        Assert.Null(Surucu.Surum(yorum, m.SurucuKimlikleri("CP210x"), out eslesti));
        var surumsuz = new[] { "x = y, usb\\vid_10c4&pid_ea60" };
        Assert.Equal("Bilinmiyor", Surucu.Surum(surumsuz, m.SurucuKimlikleri("CP210x"), out eslesti));
        Assert.Equal(Durum.Uyari, new SurucuKontrol(new Sabit("3.5.2019.1"), m.Bul("CH340")).Calistir().Durum);
    }

    private sealed class Sabit : ISistem
    {
        private readonly string surum;
        public Sabit(string surum) => this.surum = surum;
        public SistemBilgisi SistemBilgisiOku() => new();
        public CakisimBilgisi CakisimlariOku() => new();
        public Profil Hedef => null;
        public IEnumerable<string> SurucuSurumleri(string ad) => new[] { surum };
        public IEnumerable<Port> Portlar() => new Port[0];
        public IEnumerable<IdeKurulum> IdeKurulumlari() => new IdeKurulum[0];
        public IEnumerable<string> PaketSurumleri(Paket paket) => new string[0];
    }

    [Fact]
    public void TurkceKulturdeSurucu()
    {
        var eski = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            var t = Manifest.Oku();
            Assert.Equal("CH341SER.INF", t.Bul("CH340").inf);
            Assert.Equal(Path.Combine("d", "CH341SER.INF"), Surucu.InfYolu("d", t.Bul("CH340")));
            Assert.Equal(Path.Combine("d", "silabser.inf"), Surucu.InfYolu("d", t.Bul("CP210x")));
            var satirlar = new[] { "DRIVERVER = 09/16/2024, 3.9.2024.09", "x = USB\\VID_1A86&PID_7523" };
            Assert.Equal("3.9.2024.09", Surucu.Surum(satirlar, t.SurucuKimlikleri("CH340"), out var eslesti));
            Assert.True(eslesti);
            Assert.Equal("3.5.2019.1", Surucu.Surum(new[] { "driverver=01/01/2019,3.5.2019.1", "usb\\vid_1a86&pid_7523" },
                t.SurucuKimlikleri("CH340"), out _));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = eski; }
    }
}
