using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;

public sealed class DestekAkisiTests : IDisposable
{
    private readonly DestekTests.SahteSsh ssh = new();
    private readonly OturumTests.SahteOrtam ortam = new();
    private readonly Oturum oturum;
    private readonly List<string> asamalar = new();
    private int dogrulama;

    public DestekAkisiTests()
    {
        oturum = new Oturum(ortam);
        oturum.CalismaDiziniHazirla(yazan: true);
    }

    public void Dispose() => ortam.Dispose();

    // Dosyaya yazılan satırlar, damgasız.
    private string[] Dosya => ortam.Yazilanlar.Select(x => x.Satir.TrimEnd()[20..]).ToArray();

    private DestekAkisi Pencere() => new(_ => ssh, s => oturum.Kaydet(s), s => oturum.Kaydet(s),
        yazan => oturum.CalismaDiziniHazirla(yazan, yeniLogDosyasi: false), () => dogrulama++);

    private int Komut(string hedef, List<string> cikti)
    {
        void Yaz(string s) { cikti.Add(s); oturum.Kaydet(s); }
        var akis = new DestekAkisi(_ => ssh, Yaz, s => oturum.Kaydet(s), null, () => dogrulama++);
        return Konsol.DestekCalistir(Secenekler.Oku(["--uzak-destek", hedef]), akis, cikti.Add, Yaz);
    }

    private static string Hata(string mesaj) => GunlukSatiri.DestekBasarisiz + " " + mesaj;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PencereVeKomutSatiriAyniBasiVeSonuYazar(bool ac)
    {
        ortam.HazirlikSatirlari.Add("Dizin hazır");
        using (var pencere = new UzakDestekOturumu(_ => ssh, _ => { }, null, null, null, null, akis: Pencere()))
            pencere.Degistir(ac, asamalar.Add);
        // Başlangıç satırı hazırlıktan önce dosyadadır.
        Assert.Equal(new[] { GunlukSatiri.DestekBasladi(ac), "Dizin hazır" }, Dosya.Take(2));
        Assert.Equal(GunlukSatiri.DestekBitti(ac), Dosya[^1]);
        Assert.Equal(ac ? ["klasör", "yerel ağ", "tünel"] : ["klasör"], asamalar);
        Assert.Equal(0, dogrulama);
        if (ac) Assert.Contains("uzak destek açıldı", OturumGecmisi.Ozetle("a", oturum.LogMetni, default).AltBaslik);

        ortam.Yazilanlar.Clear();
        ssh.Anlik.TunelAdresi = null;
        ssh.Anlik.HizmetAcik = ac;
        ssh.Anlik.Bitis = DateTime.Now.AddHours(1);
        var cikti = new List<string>();
        Assert.Equal(0, Komut(ac ? "ac" : "kapat", cikti));
        Assert.Single(Dosya, s => s == GunlukSatiri.DestekBasladi(ac));
        Assert.Single(Dosya, s => s == GunlukSatiri.DestekBitti(ac));
        // Çıktı aynı kalır; bu iki satır yalnız günlüktedir.
        Assert.DoesNotContain(cikti, s => s == GunlukSatiri.DestekBasladi(ac) || s == GunlukSatiri.DestekBitti(ac));
        Assert.Equal(!ac, cikti[0] == "Uyarı: SSH kapatılıyor. Mevcut SSH bağlantınız kesilecek.");
        Assert.StartsWith(" • Wi-Fi ", cikti[^1]);
    }

    [Fact]
    public void AcmaHatasindaErisimKapanirIkiYolAyniHatayiYazar()
    {
        ssh.DuvarKapali = true;
        var hata = Assert.Throws<InvalidOperationException>(() => Pencere().Yurut(DestekIslemi.Ac));
        Assert.Equal("kapat", ssh.Sira[^1]);
        Assert.Equal(Hata(hata.Message), Dosya[^1]);
        Assert.DoesNotContain(GunlukSatiri.DestekBitti(true), Dosya);

        ortam.Yazilanlar.Clear();
        var cikti = new List<string>();
        Assert.Equal(1, Komut("ac", cikti));
        Assert.Equal(Hata(hata.Message), Dosya[^1]);
        Assert.Equal("Hata: " + hata.Message, cikti[^1]);
        Assert.DoesNotContain(cikti, s => s.StartsWith(GunlukSatiri.DestekBasarisiz));
        Assert.DoesNotContain(Dosya, s => s.StartsWith("Hata: "));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HazirlikHatasiAcmayiDurdururKapatmayiDurdurmaz(bool ac)
    {
        ortam.HazirlaEylem = () => throw new IOException("ACL");
        if (ac)
        {
            var hata = Assert.Throws<InvalidOperationException>(() => Pencere().Yurut(DestekIslemi.Ac));
            Assert.Contains("işlem yapılmadı", hata.Message);
            Assert.Empty(ssh.Sira);
            Assert.EndsWith(Hata(hata.Message), oturum.LogMetni.TrimEnd());
        }
        else
        {
            Pencere().Yurut(DestekIslemi.Kapat);
            Assert.Equal(new[] { "betik", "kapat" }, ssh.Sira);
            Assert.Contains(GunlukSatiri.DizinHatasi("ACL"), oturum.LogMetni);
            Assert.EndsWith(GunlukSatiri.DestekBitti(false), oturum.LogMetni.TrimEnd());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TunelDenemesiTamHazirlikYapmazDizinleriDogrular(bool guvenli)
    {
        ssh.Anlik.HizmetAcik = true;
        ssh.Anlik.TunelDenenmis = true;
        ssh.Anlik.Bitis = DateTime.Now.AddMinutes(30);
        ssh.Sira.Add("doğrula");
        ortam.HazirlaEylem = () => Assert.Fail("Tam hazırlık yapıldı.");
        void Kaydet(string s) => oturum.Kaydet(s);
        var akis = new DestekAkisi(_ => ssh, Kaydet, Kaydet, yazan => oturum.CalismaDiziniHazirla(yazan),
            () => { if (!guvenli) throw new UnauthorizedAccessException("izin"); });
        if (guvenli) Assert.False(akis.Yurut(DestekIslemi.TunelDene));
        else Assert.Throws<UnauthorizedAccessException>(() => akis.Yurut(DestekIslemi.TunelDene));
        Assert.Equal(guvenli ? "auto" : null, ssh.Protokol);
        Assert.Equal(GunlukSatiri.TunelDeneniyor, Dosya[0]);
        Assert.Equal(guvenli ? GunlukSatiri.TunelDenendi : Hata("izin"), Dosya[^1]);
    }

    [Fact]
    public void BilesenSorgusuHazirliktanOnceBiter()
    {
        var sorguBitti = false;
        var sorgu = new BilesenSorgusu(_ =>
        {
            System.Threading.Thread.Sleep(100);
            sorguBitti = true;
            return ssh;
        }, _ => { }, null);
        ortam.HazirlaEylem = () => Assert.True(sorguBitti);
        Pencere().Yurut(DestekIslemi.Ac, asama: asamalar.Add, bilesen: sorgu);
        Assert.Equal(new[] { "bileşen sorgusu", "klasör", "yerel ağ", "tünel" }, asamalar);
    }
}
