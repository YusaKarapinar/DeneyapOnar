using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;

public sealed class KartDenemesiTests : IDisposable
{
    private const string Cp210x = @"USB\VID_10C4&PID_EA60\1", Uno = @"USB\VID_2341&PID_0043\1",
        Kart1Av2 = @"USB\VID_303A&PID_8147&MI_00\1", Esp32S3 = @"USB\VID_303A&PID_1001&MI_00\1";

    private readonly OnarimOrtami ortam = new() { KuruluPaketler = { "deneyap:esp32", "arduino:avr" } };
    private readonly List<string> adimlar = new();
    private TimeSpan gecen;

    public void Dispose() => ortam.Dispose();

    private static Port Bagli(string ad, string kimlik) => new() { Ad = ad, Kimlik = kimlik, Kod = 0 };

    private string Calistir(KartDenemesi.SeriSoru sor, string port = null) =>
        new KartDenemesi(ortam.Hedef, ortam.Liste, ortam, ortam, ortam, sor, adimlar.Add, () => gecen, s => gecen += s)
            .Calistir(port, default);

    private static bool Yanitlar(string port, bool dtr, string soru, string yanit, TimeSpan sinir) => true;

    private static bool Sorulmamali(string port, bool dtr, string soru, string yanit, TimeSpan sinir) =>
        throw new Xunit.Sdk.XunitException("Karta soru sorulmamalıydı.");

    [Theory]
    [InlineData(Cp210x, "deneyap:esp32:deneyapkart")]
    [InlineData(Kart1Av2, "deneyap:esp32:deneyapkart1Av2")]
    [InlineData(Uno, "arduino:avr:uno")]
    [InlineData(@"USB\VID_1A86&PID_7523\1", "arduino:avr:uno")]
    public void KoduOgrenciOturumundaDerlerYuklerVeYanitiOkur(string kimlik, string fqbn)
    {
        ortam.Aygitlar = [Bagli("COM4", kimlik)];
        var dizin = Path.Combine(ortam.Hedef.Arduino15, KartDenemesi.Ad);
        var eskiz = Path.Combine(dizin, KartDenemesi.Ad + ".ino");
        // Yarıda kalmış önceki denemenin dosyası yenisini engellemez.
        Directory.CreateDirectory(dizin);
        File.WriteAllText(eskiz, "eski");
        ortam.Komutta = _ => Assert.Equal(KartDenemesi.Kod, File.ReadAllText(eskiz));
        (string Port, bool Dtr, string Soru, string Yanit) sorulan = default;

        var sonuc = Calistir((port, dtr, soru, yanit, _) => { sorulan = (port, dtr, soru, yanit); return true; });

        Assert.Contains("Kart çalışıyor", sonuc);
        Assert.Equal(new[] { $"compile -b {fqbn} \"{dizin}\"", $"upload -b {fqbn} -p COM4 \"{dizin}\"" },
            ortam.Komutlar.Select(k => k.Arguman.Split(".yaml\" ").Last()));
        Assert.All(ortam.Komutlar, k => Assert.True(k.KullaniciOturumu));
        Assert.Equal("COM4", sorulan.Port);
        // ESP32'de DTR çipi yükleme kipine alabilir.
        Assert.Equal(fqbn == "arduino:avr:uno", sorulan.Dtr);
        Assert.Equal("KartOnar " + sorulan.Soru, sorulan.Yanit);
        Assert.Empty(Directory.GetFiles(ortam.Hedef.Arduino15, "*", SearchOption.AllDirectories));
        Assert.Contains((dizin, ortam.Hedef.Sid), ortam.HazirlananDizinler);
        Assert.False(Directory.Exists(Yollar.Eskiz(ortam.Hedef)));
    }

    [Fact]
    public void DenemeKoduPinKullanmaz() =>
        Assert.DoesNotMatch("pinMode|digitalWrite|analogWrite|neopixel|rgbLed|LED_BUILTIN", KartDenemesi.Kod);

    [Fact]
    public void UygunOlmayanDurumdaHicbirKomutCalismaz()
    {
        void Reddeder(string beklenen, string port, params Port[] aygitlar)
        {
            ortam.Aygitlar = aygitlar;
            Assert.Contains(beklenen, Assert.Throws<InvalidOperationException>(() => Calistir(Sorulmamali, port)).Message);
            Assert.Empty(ortam.Komutlar);
        }
        Reddeder("takılı değil", null);
        Reddeder("takılı değil", null, new Port { Kimlik = Cp210x, Kod = 28 });
        Reddeder("COM4, COM5", null, Bagli("COM4", Uno), Bagli("COM5", Cp210x));
        Reddeder("COM9 portunda", "COM9", Bagli("COM4", Uno));
        var mesgul = Bagli("COM4", Uno);
        mesgul.Sahip = "Arduino IDE (42)";
        Reddeder("meşgul: Arduino IDE (42)", null, mesgul);
        var okunamayan = Bagli("COM4", Uno);
        okunamayan.SorguHatasi = "erişim yok";
        Reddeder("erişim yok", null, okunamayan);
        ortam.KuruluPaketler.Remove("arduino:avr");
        Reddeder("arduino:avr kurulu değil", null, Bagli("COM4", Uno));
        ortam.Hedef = new Profil("admin", "S-1-5-21-9", ortam.Hedef.Kok, yoneticiyeDonuldu: true);
        Reddeder("Hedef oturum", null, Bagli("COM5", Cp210x));
    }

    [Fact]
    public void BirdenCokKarttaIstenenPortDenenir()
    {
        ortam.Aygitlar = [Bagli("COM4", Uno), Bagli("COM5", Cp210x)];
        Calistir(Yanitlar, "com5");
        Assert.Contains("deneyapkart -p COM5 ", ortam.Komutlar[^1].Arguman);
    }

    [Theory]
    [InlineData("compile", "derlenemedi", 1)]
    [InlineData("upload", "yüklenemedi", 2)]
    public void HataAsamayiSoylerVeDosyalarSilinir(string komut, string beklenen, int komutSayisi)
    {
        ortam.Aygitlar = [Bagli("COM4", Uno)];
        ortam.Komutta = k => { if (k.Arguman.Contains(komut + " -b")) ortam.CikisKodlari[KomutAraci.ArduinoCli] = 1; };
        Assert.Contains(beklenen, Assert.Throws<InvalidOperationException>(() => Calistir(Sorulmamali)).Message);
        Assert.Equal(komutSayisi, ortam.Komutlar.Count);
        Assert.Empty(Directory.GetFiles(ortam.Hedef.Arduino15, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void YuklemedenSonraDegisenPortIzlenir()
    {
        ortam.Aygitlar = [Bagli("COM4", Kart1Av2)];
        var sorulan = new List<string>();
        var sonuc = Calistir((port, _, _, _, _) =>
        {
            sorulan.Add(port);
            if (port == "COM7") return true;
            ortam.Aygitlar = [Bagli("COM3", Uno), Bagli("COM7", Esp32S3)];
            throw new IOException("port yok");
        });
        Assert.Equal(new[] { "COM4", "COM7" }, sorulan);
        Assert.Contains("COM7", sonuc);
    }

    [Fact]
    public void OncedenTakiliEsKartaSorulmazVeIlkPortaDonulur()
    {
        ortam.Aygitlar = [Bagli("COM4", Cp210x), Bagli("COM5", Cp210x)];
        var sorulan = new List<string>();
        Calistir((port, _, _, _, _) =>
        {
            sorulan.Add(port);
            if (sorulan.Count == 1) ortam.Aygitlar = [Bagli("COM5", Cp210x)];
            else if (sorulan.Count == 2) ortam.Aygitlar = [Bagli("COM5", Cp210x), Bagli("COM6", Cp210x)];
            else if (sorulan.Count == 3) ortam.Aygitlar = [Bagli("COM4", Cp210x), Bagli("COM6", Cp210x)];
            else return true;
            throw new IOException("port yok");
        }, "COM4");
        Assert.Equal(new[] { "COM4", "COM4", "COM6", "COM4" }, sorulan);
    }

    [Fact]
    public void DenemeKlasorundeBaskaDosyaVarsaDurur()
    {
        ortam.Aygitlar = [Bagli("COM4", Uno)];
        var dizin = Path.Combine(ortam.Hedef.Arduino15, KartDenemesi.Ad);
        Directory.CreateDirectory(dizin);
        File.WriteAllText(Path.Combine(dizin, "ek.cpp"), "");
        Assert.Contains("ek.cpp", Assert.Throws<InvalidOperationException>(() => Calistir(Sorulmamali)).Message);
        Assert.Empty(ortam.Komutlar);
        Assert.True(File.Exists(Path.Combine(dizin, "ek.cpp")));
    }

    [Fact]
    public void AyniKimligiTasiyanButunKartlarYazilir()
    {
        ortam.Aygitlar = [Bagli("COM4", Esp32S3)];
        Calistir(Yanitlar);
        Assert.Contains(adimlar, a => a.Contains("Deneyap Kart 1A v2") && a.Contains("Diğer ESP32 kartları"));
    }

    [Fact]
    public void YanitGelmezseSureDoluncaBasarisizOlur()
    {
        ortam.Aygitlar = [Bagli("COM4", Uno)];
        var hata = Assert.Throws<InvalidOperationException>(() => Calistir((_, _, _, _, sinir) => { gecen += sinir; return false; }));
        Assert.Contains("yanıt gelmedi", hata.Message);
        Assert.Equal(KartDenemesi.YanitSiniri, gecen);
    }

    [Theory]
    [InlineData(true, "--kart-dene")]
    [InlineData(true, "--kart-dene", "COM12")]
    [InlineData(false, "--kart-dene", "COM0")]
    [InlineData(false, "--kart-dene", "COM4 --verbose")]
    [InlineData(false, "--kart-dene", "COM4", "COM5")]
    public void KomutSatiriYalnizPortAdiAlir(bool gecerli, params string[] args) =>
        Assert.Equal(gecerli, Secenekler.Oku(args)?.Yazan == true);
}
