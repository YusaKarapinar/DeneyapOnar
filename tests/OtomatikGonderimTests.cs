using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using KartOnar;
using Xunit;

public sealed class OtomatikGonderimTests : IDisposable, ILogAktarici
{
    private const string Sorunlu = "2026-12-22T10:00:00 ATOLYE-07 KartOnar 0.9.0\nHedef kullanıcı: ATOLYE-07\\ayse | Profil: C:\\Users\\ayse\n" +
        "Arduino IDE | Hata | C:\\Users\\ayse\\AppData bozuk\n";
    private const string Sorunsuz = "2026-12-22T10:00:00 ATOLYE-07 KartOnar 0.9.0\nArduino IDE | Tamam | Kurulu\nSistem | Bilgi | Windows\n";
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private readonly List<LogPaketi> gidenler = new();
    private readonly List<OtomatikGonderim> acik = new();
    private Func<string> yanit = () => "{\"kod\":\"K7M2QX\",\"url\":\"https://ornek.test/log/K7M2QX\",\"silinme\":\"2027-01-01T00:00:00Z\"}";
    private DateTime simdi = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
    private int sira;

    public OtomatikGonderimTests()
    {
        Directory.CreateDirectory(Path.Combine(kok, "logs"));
        Directory.CreateDirectory(Path.Combine(kok, "kuyruk"));
    }

    public void Dispose()
    {
        acik.ForEach(o => o.Dispose());
        Directory.Delete(kok, true);
    }

    public string KokAdres => "https://ornek.test";
    public string Gonder(byte[] json)
    {
        Assert.True(json.Length <= LogGonderimi.Sinir);
        gidenler.Add(LogGonderimi.Oku<LogPaketi>(json));
        return yanit();
    }

    private sealed class RedYaniti : WebResponse { }
    private static string Reddet() => throw new WebException("429", null, WebExceptionStatus.ProtocolError, new RedYaniti());
    private static string Cevrimdisi() => throw new WebException();

    private OtomatikGonderim Pencere(string surum = "0.9.0+abc", string url = "https://ornek.test", int? numara = 12)
    {
        var adlar = new GizlenecekAdlar();
        adlar.Bilgisayarlar.Add("ATOLYE-07");
        var o = new OtomatikGonderim(kok, surum, url, () => this, () => new AtolyeBilgisi(numara, new string('a', 32)),
            () => adlar, () => "11", () => simdi);
        acik.Add(o);
        return o;
    }

    private string Gunluk(string metin)
    {
        var yol = Path.Combine(kok, "logs", Oturum.LogAdi(new DateTime(2026, 12, 22).AddSeconds(sira++)));
        File.WriteAllText(yol, metin);
        return yol;
    }

    private string[] Isaretler => Directory.GetFiles(Path.Combine(kok, "kuyruk"), "*" + OtomatikGonderim.Uzanti);

    [Fact]
    public void PencereninBirdenCokGunluguKapanistaTekKayitOlurVeYinelenmez()
    {
        var o = Pencere();
        var ilk = Gunluk(Sorunlu);
        var bos = Gunluk(Sorunsuz);
        var son = Gunluk(Sorunlu.Replace("Hata", "Tamam") + "2026-12-22T10:01:00 Uzak destek açıldı.\n");
        foreach (var yol in new[] { ilk, ilk, bos, son, null }) o.OturumEkle(yol);
        Assert.Equal(OtomatikSonuc.Yok, o.Gonder()); // Açık pencerenin günlüğü bitmemiştir.
        o.Dispose();
        Assert.Equal(OtomatikSonuc.Gonderildi, o.Gonder());
        var p = Assert.Single(gidenler);
        Assert.Equal((12, new string('a', 32), "PC-12-otomatik", true), (p.numara, p.kimlik, p.bilgisayar, p.otomatik));
        Assert.Equal(new[] { ilk, son }.Select(y => "--- Oturum " + Path.GetFileName(y) + " ---"),
            p.log.Split('\n').Where(s => s.StartsWith("---")));
        Assert.Equal("Tamam", Assert.Single(p.teshis).durum);
        Assert.Empty(Isaretler);
        Assert.Equal(OtomatikSonuc.Yok, Pencere().Gonder());
        Assert.Single(gidenler);
    }

    [Fact]
    public void InternetYoksaSonrakiAcilisGonderir()
    {
        var eski = Pencere();
        eski.OturumEkle(Gunluk(Sorunlu));
        eski.Dispose();
        var asil = yanit;
        yanit = Cevrimdisi;
        Assert.Equal(OtomatikSonuc.Bekliyor, eski.Gonder());
        Assert.Single(Isaretler);
        yanit = asil;
        var yeni = Pencere();
        yeni.OturumEkle(Gunluk(Sorunlu));
        Assert.Equal(OtomatikSonuc.Gonderildi, yeni.Gonder());
        Assert.Single(gidenler[1].log.Split('\n'), s => s.StartsWith("---"));
        Assert.Single(Isaretler);
    }

    [Fact]
    public void KutuReddedinceOnDakikaDenenmez()
    {
        var o = Pencere();
        o.OturumEkle(Gunluk(Sorunlu));
        o.Dispose();
        var asil = yanit;
        yanit = Reddet;
        Assert.Equal(OtomatikSonuc.Bekliyor, o.Gonder());
        yanit = asil;
        simdi = simdi.AddMinutes(9);
        Assert.Equal(OtomatikSonuc.Ertelendi, Pencere().Gonder());
        Assert.Single(gidenler);
        simdi = simdi.AddMinutes(1);
        Assert.Equal(OtomatikSonuc.Gonderildi, Pencere().Gonder());
    }

    [Fact]
    public void GunlukSinirAsilincaErtesiGunTekKayittaGider()
    {
        for (int i = 0; i < OtomatikGonderim.GunlukSinir + 2; i++)
        {
            var o = Pencere();
            o.OturumEkle(Gunluk(Sorunlu));
            o.Dispose();
            Assert.Equal(i < OtomatikGonderim.GunlukSinir ? OtomatikSonuc.Gonderildi : OtomatikSonuc.Ertelendi, o.Gonder());
        }
        simdi = simdi.AddDays(1);
        Assert.Equal(OtomatikSonuc.Gonderildi, Pencere().Gonder());
        Assert.Equal(OtomatikGonderim.GunlukSinir + 1, gidenler.Count);
        Assert.Equal(2, gidenler.Last().log.Split('\n').Count(s => s.StartsWith("---")));
    }

    [Fact]
    public void ElleGonderilenVeSilinmisGunlukGonderilmez()
    {
        var o = Pencere();
        var elle = Gunluk(Sorunlu);
        var silinen = Gunluk(Sorunlu);
        o.OturumEkle(elle);
        o.OturumEkle(silinen);
        o.Dispose();
        File.Delete(silinen);
        Assert.Equal("K7M2QX", new LogKuyrugu(kok).Gonder(elle, LogGonderimi.Yaz(new LogPaketi { log = "" }), this).kod);
        Assert.Equal(OtomatikSonuc.Yok, o.Gonder());
        Assert.Single(gidenler);
        Assert.Empty(Isaretler);
    }

    [Fact]
    public void BekleyenIsaretElleGonderimiEtkilemez()
    {
        var o = Pencere();
        o.OturumEkle(Gunluk(Sorunlu));
        Assert.Equal(0, new LogKuyrugu(kok).Adet);
        yanit = () =>
        {
            // Arka plandaki istek sürerken elle paylaşım kilide takılmaz.
            var asil = yanit;
            yanit = Cevrimdisi;
            Assert.Null(new LogKuyrugu(kok).Gonder("elle.log", new byte[] { 123, 125 }, this));
            yanit = asil;
            return Cevrimdisi();
        };
        o.Dispose();
        Assert.Equal(OtomatikSonuc.Bekliyor, o.Gonder());
        Assert.Equal(2, gidenler.Count);
    }

    [Fact]
    public void SigmayanOturumSonrakiKayittaGider()
    {
        var o = Pencere();
        for (int i = 0; i < 2; i++) o.OturumEkle(Gunluk(Sorunlu + new string('x', 700000)));
        o.Dispose();
        Assert.Equal(OtomatikSonuc.Gonderildi, o.Gonder());
        Assert.Single(Isaretler);
        Assert.Equal(OtomatikSonuc.Gonderildi, o.Gonder());
        Assert.Empty(Isaretler);
        Assert.NotEqual(gidenler[0].log, gidenler[1].log);
        var dev = Pencere();
        dev.OturumEkle(Gunluk(Sorunlu + new string('y', 2000000) + "son"));
        dev.Dispose();
        Assert.Equal(OtomatikSonuc.Gonderildi, dev.Gonder());
        Assert.EndsWith("son\n", gidenler[2].log);
        Assert.True(gidenler[2].otomatik);
    }

    [Theory]
    [InlineData("0.0.0-yerel", "https://ornek.test")]
    [InlineData("0.0.0-yerel+abc", "https://ornek.test")]
    [InlineData("0.0.0", "https://ornek.test")]
    [InlineData(null, "https://ornek.test")]
    [InlineData("0.9.0", null)]
    [InlineData("0.9.0", "http://ornek.test")]
    public void YerelSurumVeTanimsizSunucuGondermez(string surum, string url)
    {
        var o = Pencere(surum, url);
        o.OturumEkle(Gunluk(Sorunlu));
        o.Dispose();
        Assert.Equal(OtomatikSonuc.Yok, o.Gonder());
        Assert.Empty(gidenler);
        Assert.Empty(Isaretler);
        Assert.DoesNotContain("otomatik gönderilir", o.Bilgi);
    }

    [Fact]
    public void EkrandaGonderimAciklanir()
    {
        Assert.StartsWith("Günlükler eğitmenine otomatik gönderilir", Pencere().Bilgi);
        Assert.True(OtomatikGonderim.SurumEtkin("v1.0.0-beta.1"));
    }

    [Fact]
    public void PaketinButunMetinAlanlariEskiAdlariGizler()
    {
        // Günlük kuyruktayken bilgisayarın adı değişmiş, hesap silinmiş; güncel ad listesinde ikisi de yok.
        var o = Pencere();
        o.OturumEkle(Gunluk("2026-12-22T10:00:00 ESKIPC KartOnar 0.9.0\nHedef kullanıcı: ESKIPC\\fatma | Profil: D:\\Ev\\fatos\n" +
            "Profil | Uyari | Yönetici profili kullanılıyor: ESKIPC\\fatma • D:\\Ev\\fatos\nfatma | Hata | fatos ESKIPC\n"));
        o.OturumEkle(Gunluk("Arduino IDE | Hata | fatma ESKIPC\n"));
        o.Dispose();
        Assert.Equal(OtomatikSonuc.Gonderildi, o.Gonder());
        var p = Assert.Single(gidenler);
        Assert.Equal("Hata", Assert.Single(p.teshis).durum);
        var alanlar = typeof(LogPaketi).GetFields().Where(a => a.FieldType == typeof(string)).Select(a => (string)a.GetValue(p))
            .Concat(p.teshis.SelectMany(s => new[] { s.ad, s.durum, s.mesaj })).ToArray();
        Assert.Equal(6 + 3, alanlar.Length);
        // Yeni eklenen alan türü ne olursa olsun JSON'un tamamı da aranır.
        foreach (var alan in alanlar.Append(Encoding.UTF8.GetString(LogGonderimi.Yaz(p))))
            foreach (var ad in new[] { "fatma", "fatos", "ESKIPC", "ATOLYE-07" })
                Assert.DoesNotContain(ad, alan ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AdlarOkunamazsaGonderilmezVeGunlukBekler()
    {
        var o = new OtomatikGonderim(kok, "0.9.0", KokAdres, () => this, () => AtolyeBilgisi.Bos,
            () => throw new InvalidOperationException(), () => "11", () => simdi);
        acik.Add(o);
        o.OturumEkle(Gunluk(Sorunlu));
        o.Dispose();
        Assert.Throws<InvalidOperationException>(() => o.Gonder());
        Assert.Empty(gidenler);
        Assert.Single(Isaretler);
    }

    [Fact]
    public void DenetimSirasindaSilinenOgeAtlanirDigerleriReddedilir()
    {
        var kuyruk = Path.Combine(kok, "kuyruk");
        var alt = Directory.CreateDirectory(Path.Combine(kuyruk, "alt")).FullName;
        string giden = Path.Combine(kuyruk, "a"), kalan = Path.Combine(alt, "b");
        void Kur() { Directory.CreateDirectory(alt); File.WriteAllText(giden, ""); File.WriteAllText(kalan, ""); }
        bool Denetle(Func<string, bool, bool> oge) { Kur(); return AgacDenetimi.Guvenilir(kuyruk, oge); }
        bool Sil(string yol, string hedef)
        {
            if (yol != hedef) return true;
            if (Directory.Exists(yol)) Directory.Delete(yol, true); else File.Delete(yol);
            throw new FileNotFoundException();
        }
        Assert.True(Denetle((yol, _) => Sil(yol, giden)));
        Assert.True(Denetle((yol, _) => Sil(yol, alt)));
        Assert.False(Denetle((yol, _) => yol != kalan));
        Assert.False(Denetle((yol, _) => yol != alt));
        Assert.False(Denetle((yol, _) => yol != kuyruk));
        Assert.False(Denetle((yol, _) => yol == giden ? throw new FileNotFoundException() : true));
        Assert.False(Denetle((yol, _) => yol == giden ? throw new UnauthorizedAccessException() : true));
        // Silinip yerine bağlantı konan dosya, hedefi olmasa da kaybolmuş sayılmaz.
        if (!OperatingSystem.IsWindows())
            Assert.False(Denetle((yol, _) =>
            {
                if (yol != giden) return true;
                File.Delete(yol);
                File.CreateSymbolicLink(yol, Path.Combine(kok, "yok"));
                throw new FileNotFoundException();
            }));
    }

    [Theory]
    [InlineData("\\\\ALI-PC\\Users\\mehmet\\x", "mehmet")]
    [InlineData("\\\\BASKA\\Users\\mehmet\\x", "mehmet")]
    [InlineData("C:\\KULLANICILAR\\mehmet\\x", "mehmet")]
    [InlineData("C:\\Users\\ali\\OneDrive - Örnek Okulu\\x", "Örnek")]
    [InlineData("fe80::1c2:3%12 2001:db8:0:0:1:2:3:4, [2001:db8::7]:22 ::ffff:8.8.4.4", ":")]
    [InlineData("Bağlanılamadı 8.8.4.4:443", "8.8.4")]
    [InlineData("https://93.184.216.34/x", "93.184")]
    public void YolVeAdresBosluklariKapali(string metin, string gizli)
    {
        if (gizli == ":") metin = metin.Replace(":22", "");
        Assert.DoesNotContain(gizli, Gizle(metin).Replace("C:", ""));
    }

    [Theory]
    [InlineData("ibrahim ışık", "İBRAHİM IŞIK")]
    [InlineData("İbrahim Işık", "ibrahim ışık")]
    [InlineData("IRMAK", "ırmak")]
    [InlineData("irmak", "IRMAK")]
    public void TurkceBuyukKucukHarfEslesir(string hesap, string metin) =>
        Assert.Equal("(<kullanici>)", Gizle("(" + metin + ")", "LAB", "LAB\\" + hesap, "C:\\Users\\x1"));

    [Theory]
    [InlineData("CP210x sürücüsü 11.3.0.176 kuruldu.")]
    [InlineData("Sürücü Sürümü: 11/27/2023 11.3.0.176")]
    [InlineData("Süre 10:15:30, 00:01:02 [Convert]::Add(1)")]
    [InlineData("proxy http://127.0.0.1:1 deneyap:esp32 2.1.1")]
    public void SurumVeSaatGizlenmez(string metin) => Assert.Equal(metin, Gizle(metin));

    [Fact]
    public void NumarasizBilgisayarKimlikleGider()
    {
        var o = Pencere(numara: null);
        o.OturumEkle(Gunluk(Sorunlu));
        o.Dispose();
        o.Gonder();
        Assert.Equal("Numarasiz-otomatik", Assert.Single(gidenler).bilgisayar);
        Assert.DoesNotContain("ayse", Encoding.UTF8.GetString(LogGonderimi.Yaz(gidenler[0])));
        Assert.DoesNotContain("ATOLYE", Encoding.UTF8.GetString(LogGonderimi.Yaz(gidenler[0])));
    }

    [Theory]
    [InlineData("2026-12-22T10:00:00 KartOnar 0.9.0 PC PC\\a C:\\Users\\a", true)]
    [InlineData("2026-12-22T10:00:00 Eğitmen bağlandı", true)]
    [InlineData("CH340 | Uyari | eski", true)]
    [InlineData("2026-12-22T10:00:00 sshd açılıyor başarısız • 5 ms • hata", true)]
    [InlineData("2026-12-22T10:00:00 Güncelleme denetlenemedi. Ağ yok", false)]
    [InlineData("COM portu | Bilgi | Kart takılı değil", false)]
    [InlineData("", false)]
    public void YalnizKaydaDegerOturumSecilir(string metin, bool degerli) =>
        Assert.Equal(degerli, OtomatikGonderim.Degerli(metin));

    private static string Gizle(string metin, string pc = "ALI-PC", string hesap = "ALI-PC\\ali", string profil = "C:\\Users\\ali.ALI-PC")
    {
        var adlar = new GizlenecekAdlar();
        adlar.Bilgisayarlar.Add(pc);
        adlar.Hesaplar.Add(hesap);
        adlar.Profiller.Add(profil);
        return OtomatikGizleme.Gizle(metin, adlar);
    }

    [Theory]
    [InlineData("ALI-PC KartOnar 0.9.0")]
    [InlineData("KartOnar 0.9.0 ALI-PC ALI-PC\\ali C:\\Users\\ali.ALI-PC")]
    [InlineData("Dosya: C:\\Users\\ali.ALI-PC\\x.txt")]
    [InlineData("file:///C:/Users/ali/x \\\\ALI-PC\\Users\\ali\\x")]
    [InlineData("Access denied for user ali, ALI-PC\\Ali")]
    [InlineData("ali_yedek ALI'nin (ali) \"ali\"")]
    [InlineData("C:\\\\Users\\\\ali\\\\AppData")]
    public void AdlarHerYerdeGizlenir(string metin) =>
        Assert.DoesNotContain("ali", Gizle(metin), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void BaskaHesabinBekleyenGunluguKendiSatirindanGizlenir()
    {
        var sonuc = Gizle("2026-12-22T10:00:00 ESKI-AD KartOnar 0.9.0\nHedef kullanıcı: ESKI-AD\\Zeynep Su | Profil: D:\\Ev\\zey\n" +
            "D:\\Ev\\zey\\x ESKI-AD\\Zeynep Su zeynep su \\\\ESKI-AD\\c$");
        foreach (var ad in new[] { "ESKI-AD", "zey", " su" })
            Assert.DoesNotContain(ad, sonuc, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Hedef kullanıcı: <kullanici> | Profil: <profil>", sonuc);
    }

    [Fact]
    public void AgBilgisiVeKimliklerGizlenirSurumlerKalir()
    {
        var sonuc = Gizle("X • Wi-Fi Okul Ağı\r\nIPv4 192.168.1.20, 10.4.5.6\r\nveli@okul.k12.tr S-1-5-21-1-2-3-1001\r\n" +
            "Log gönderildi: ABC234\nhttps://a-b.trycloudflare.com\nCP210x | Tamam | Kurulu: 11.3.0.176 • 10.0.26100.1 • 2.3.11");
        foreach (var gizli in new[] { "Okul", "192.168", "10.4.5.6", "veli", "S-1-5", "ABC234", "trycloudflare" })
            Assert.DoesNotContain(gizli, sonuc);
        Assert.Contains("11.3.0.176 • 10.0.26100.1 • 2.3.11", sonuc);
    }

    [Fact]
    public void UrunAdiyleAyniHesapPaketAdindanAnlasilmaz()
    {
        var sonuc = Gizle("deneyap:esp32 | Tamam | C:\\Users\\deneyap\\AppData\\Local\\Arduino15\\packages\\deneyap\\hardware\nLAB\\deneyap",
            "LAB", "LAB\\deneyap", "C:\\Users\\deneyap");
        Assert.StartsWith("deneyap:esp32 | Tamam | C:\\Users\\<kullanici>\\AppData\\Local\\Arduino15\\packages\\deneyap\\hardware", sonuc);
        Assert.EndsWith("\n<kullanici>", sonuc);
    }
}
