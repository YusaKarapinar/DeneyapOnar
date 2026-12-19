using System;
using System.IO;
using System.Linq;
using System.Threading;
using DeneyapOnar;
using Xunit;

public sealed class IdeOnarimTests
{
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
}
