using System;
using System.IO;
using System.Linq;
using System.Threading;
using DeneyapOnar;
using Xunit;

public class SistemKontrolTests
{
    [Fact]
    public void OkunamayanKayitSonrakiEslesmeyiGizlemez()
    {
        Func<string>[] kayitlar = [() => throw new System.Security.SecurityException(),
            () => throw new UnauthorizedAccessException(), () => throw new IOException(), () => "Arduino"];
        Assert.Equal(new string[] { null, null, null, "Arduino" }, kayitlar.Select(TeshisOkuma.Dene));
        Assert.Throws<ArgumentException>(() => TeshisOkuma.Dene<bool>(() => throw new ArgumentException()));
    }

    [Fact]
    public void SurecSorgusuBasarisizsaAjanUyarisiVerilmez()
    {
        Assert.False(TeshisOkuma.Surec(() => throw new InvalidOperationException()));
        Assert.False(TeshisOkuma.Surec(() => throw new System.ComponentModel.Win32Exception()));
        Assert.False(TeshisOkuma.Surec(() => throw new UnauthorizedAccessException()));
        Assert.True(TeshisOkuma.Surec(() => true));
    }

    [Theory]
    [InlineData(255, false, Durum.Hata)]
    [InlineData(256, false, Durum.Uyari)]
    [InlineData(999, false, Durum.Uyari)]
    [InlineData(1000, false, Durum.Tamam)]
    [InlineData(3999, true, Durum.Hata)]
    [InlineData(4000, true, Durum.Uyari)]
    [InlineData(5199, true, Durum.Uyari)]
    [InlineData(5200, true, Durum.Tamam)]
    public void DiskEsikleri(int mb, bool eksik, Durum durum)
    {
        var disk = new DiskBilgisi { Kok = "C:", Profil = true, Sistem = true, BosBayt = (long)mb << 20 };
        Assert.Equal(durum, new DiskKontrol([disk], eksik ? ["deneyap:esp32"] : []).Calistir().Durum);
    }

    [Theory]
    [InlineData(50, Durum.Hata)]
    [InlineData(256, Durum.Uyari)]
    [InlineData(1000, Durum.Tamam)]
    public void YalnizProfilPaketiEksikkenSistemDiskiDeDenetlenir(int mb, Durum beklenen)
    {
        using var ortam = new OturumTests.SahteOrtam();
        ortam.Sistem.Bilgi.Diskler = [
            new DiskBilgisi { Kok = "D:", Profil = true, BosBayt = 6000L << 20 },
            new DiskBilgisi { Kok = "C:", Sistem = true, BosBayt = (long)mb << 20 }];
        var oturum = new Oturum(ortam);
        var hedef = OnarimHedefi.Tek("deneyap:esp32");
        Assert.Equal(beklenen, oturum.Tara().DiskDurumu(hedef, ortam.Sistem.Bilgi).Durum);
        if (beklenen == Durum.Hata)
        {
            var sonuc = oturum.Onar(hedef, _ => true, false, CancellationToken.None, _ => Assert.Fail("Onarım başladı."));
            Assert.True(sonuc.HataVar);
            Assert.Contains("C: 50 MB", Assert.Single(sonuc.Bildirimler));
        }
    }

    [Fact]
    public void AyniSurucudePayBirKezEklenir()
    {
        string[] hedefler = ["CH340", "CP210x", "arduino-ide", "deneyap:esp32", "arduino:avr"];
        var profil = new DiskBilgisi { Kok = "D:", Profil = true, BosBayt = 6000L << 20 };
        var sistem = new DiskBilgisi { Kok = "C:", Sistem = true, BosBayt = 1439L << 20 };
        Assert.Equal(4250, DiskGereksinimi.Hesapla(profil, hedefler));
        Assert.Equal(1440, DiskGereksinimi.Hesapla(sistem, hedefler));
        Assert.Equal(Durum.Hata, new DiskKontrol([profil, sistem], hedefler).Calistir().Durum);
        profil.Sistem = true;
        Assert.Equal(5190, DiskGereksinimi.Hesapla(profil, hedefler));
    }

    [Theory]
    [InlineData("hepsi", 800, false)]
    [InlineData("deneyap:esp32", 800, false)]
    [InlineData("CH340", 800, true)]
    [InlineData("CH340", 520, true)]
    [InlineData("port", 800, true)]
    public void OnarimdanOnceAlanYenidenOlculur(string id, int mb, bool baslar)
    {
        using var ortam = new OturumTests.SahteOrtam();
        var oturum = new Oturum(ortam);
        var teshis = oturum.Tara();
        Assert.All(teshis.Satirlar.Where(s => s.Bolum == KontrolBolumu.Sistem), s => Assert.False(s.TopluUygun));
        ortam.Sistem.Bilgi = new SistemBilgisi
        {
            Diskler = [new DiskBilgisi { Kok = "C:", Profil = true, Sistem = true, BosBayt = (long)mb << 20 }]
        };
        bool basladi = false;
        var sonuc = oturum.Onar(id == "hepsi" ? OnarimHedefi.Tumu() : OnarimHedefi.Tek(id),
            _ => true, false, CancellationToken.None, _ => basladi = true);
        Assert.Equal(baslar, basladi);
        if (!baslar)
        {
            Assert.True(sonuc.HataVar);
            Assert.Contains("Yetersiz disk", Assert.Single(sonuc.Bildirimler));
            Assert.Contains("Disk alanı • Yetersiz disk", oturum.LogMetni);
        }
        if (mb == 520) Assert.Contains("Uyarı: C:", oturum.LogMetni);
    }

    [Fact]
    public void BilgiVeSistemHedefleri()
    {
        Assert.Equal(0, Secenekler.Cikis(Secenekler.Oku(["--teshis"]), [Durum.Bilgi, Durum.Tamam]));
        foreach (var id in new[] { "disk", "cakisim", "sistem" })
            Assert.Null(Secenekler.Oku(["--onar", id]));
    }

    [Fact]
    public void CakisimlarVeYinelenenKayitlar()
    {
        using var s = new OnarimOrtami();
        var kontrol = new CakisimKontrol(s);
        var yol = Path.Combine(Path.GetTempPath(), "IDE");
        s.Kurulumlar = [new(yol, "2"), new(yol.ToLowerInvariant() + "/", "2"), new(yol + "2", null)];
        Assert.Equal(Durum.Tamam, kontrol.Calistir().Durum);
        s.Kurulumlar = [new(yol, "2"), new(yol + "2", "2")];
        Assert.Equal(Durum.Uyari, kontrol.Calistir().Durum);
        s.Kurulumlar = [];
        s.Cakisim.Ide1x = true;
        Assert.Equal(Durum.Uyari, kontrol.Calistir().Durum);
        s.Cakisim = new() { StoreIde = true };
        Assert.Equal(Durum.Uyari, kontrol.Calistir().Durum);
        s.Cakisim = new() { Ajanlar = ["mLink"] };
        Assert.Equal(Durum.Uyari, kontrol.Calistir().Durum);
        var surucu = SurucuKontrol.Degerlendir(["1.0", "2.0"], "2.0");
        Assert.Equal(Durum.Tamam, surucu.Durum);
        Assert.Contains("oem", surucu.Mesaj);
    }

    [Fact]
    public void UsbHatalariSeriNumarasiniGostermezVeKartsizOnarimiAtlar()
    {
        using var s = new OnarimOrtami();
        var kontrol = new PortKontrol(s, s.Liste);
        s.Aygitlar = [new Port { Kimlik = @"USB\VID_1A86&PID_7523\seri", Kod = 28 }];
        var mesaj = kontrol.Calistir().Mesaj;
        Assert.Contains("CH340 sürücüsü eksik (kod 28)", mesaj);
        Assert.Contains("VID_1A86&PID_7523", mesaj);
        Assert.DoesNotContain("seri", mesaj);
        s.Aygitlar = Enumerable.Range(0, 4).Select(i => new Port { Kimlik = $@"USB\VID_0000&PID_000{i}\seri", Kod = 43 }).ToArray();
        var sonuc = kontrol.Calistir();
        Assert.Equal(PortKontrol.KartYok, sonuc.TopluAtlamaNedeni);
        Assert.Contains("PID_0002, kod 43", sonuc.Mesaj);
        Assert.DoesNotContain("PID_0003", sonuc.Mesaj);
        Assert.DoesNotContain("seri", sonuc.Mesaj);
    }
}
