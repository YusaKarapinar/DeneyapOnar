using System;
using System.Collections.Generic;
using System.Linq;
using KartOnar;
using Xunit;

public class SurelerTests
{
    [Fact]
    public void AsamaninIlkIsaretiGecerlidir()
    {
        var gecen = TimeSpan.FromSeconds(1.24);
        var sure = new SureKaydi("Açılış", () => gecen);
        sure.Isaretle("pencere");
        gecen = TimeSpan.FromSeconds(9);
        sure.Isaretle("pencere");
        sure.Isaretle("tarama");
        Assert.Equal("Süre • Açılış • pencere 1,2 sn, tarama 9,0 sn", sure.ToString());
    }

    [Fact]
    public void YalnizSiniriAsanTakilmalarYazilirVeSayacSifirlanir()
    {
        var olcum = new TakilmaOlcumu();
        var simdi = TimeSpan.FromHours(1);
        void Vurus(int ms, string islem) => olcum.Vurus(simdi += TimeSpan.FromMilliseconds(ms), 75, islem);
        Vurus(5000, "ilk");
        Vurus(275, "sınırda");
        Assert.Null(olcum.Al());
        Vurus(375, "a");
        Vurus(1075, "b");
        Assert.Equal("Süre • Arayüz • 2 takılma, toplam 1300 ms, 1000 ms (b), 300 ms (a)", olcum.Al());
        Assert.Null(olcum.Al());
        for (int i = 0; i < 9; i++) Vurus(1000 + i, "c" + i);
        var satir = olcum.Al();
        Assert.StartsWith("Süre • Arayüz • 9 takılma", satir);
        Assert.Equal(5, satir.Split("(c").Length - 1);
    }

    [Fact]
    public void PowerShellSureSatiriCiktidanAyrilir()
    {
        var log = new List<string>();
        Assert.Equal("Installed", WindowsSshOrtami.SureyiAyir("PowerShell sureleri: 900 2100\r\nInstalled", 7500, log.Add));
        Assert.Equal("Süre • PowerShell • başlatma 900 ms, modül 2100 ms, iş 4500 ms", Assert.Single(log));
        Assert.Equal("", WindowsSshOrtami.SureyiAyir("PowerShell sureleri: 1 2", 3, null));
        Assert.Equal("Installed", WindowsSshOrtami.SureyiAyir("Installed", 1, log.Add));
        Assert.Single(log);
    }

    [Fact]
    public void SureSatiriOzeteVeHatayaKarismaz()
    {
        var satir = "2026-12-22T10:00:00 " + GunlukSatiri.Sure("Arayüz", "640 ms (Uzak destek işlemi başarısız.)");
        var gunluk = new CanliGunluk();
        gunluk.Ekle(satir);
        Assert.Null(gunluk.YeniOzet());
        Assert.Equal(AdimDurumu.Tamam, Assert.Single(TeknikGunluk.Ayristir(satir)).Durum);
    }

    [Fact]
    public void TaramaHerKontrolunSuresiniYazar()
    {
        using var ortam = new OturumTests.SahteOrtam();
        ortam.Sistem.KutuphaneJson = "{\"installed_libraries\":[]}";
        var oturum = new Oturum(ortam);
        var teshis = oturum.Tara();
        var satir = Assert.Single(oturum.LogMetni.Split('\n'), s => s.StartsWith(GunlukSatiri.SureBasi + "Tarama"));
        Assert.All(teshis.Satirlar, s => Assert.Matches(System.Text.RegularExpressions.Regex.Escape(s.Ad) + @" \d+ ms", satir));
        Assert.Matches(@"toplam \d+ ms\s*$", satir);
    }
}
