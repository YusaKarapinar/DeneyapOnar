using System;
using System.Collections.Generic;
using KartOnar;
using Xunit;

public class OnarimTahminiTests
{
    private static readonly DateTime Bas = new DateTime(2026, 12, 23, 15, 25, 0);
    private readonly OnarimTahmini tahmin = new OnarimTahmini();
    private DateTime simdi = Bas;

    private void Basla(string kimlik, params string[] kalanlar) =>
        tahmin.Basla(new OnarimAdimi(kimlik, 1, kimlik, kalanlar), simdi);

    private void Indir(long bayt, double sn)
    {
        for (double t = 1; t < sn; t++)
            tahmin.Indirme(new IndirmeDurumu((long)(bayt * t / sn), bayt, TimeSpan.FromSeconds(t), false), simdi.AddSeconds(t));
        simdi = simdi.AddSeconds(sn);
        tahmin.Indirme(new IndirmeDurumu(bayt, bayt, TimeSpan.FromSeconds(sn), true), simdi);
    }

    private double Kalan() => tahmin.Kalan(simdi).Value.TotalMinutes;

    [Fact]
    public void HizOlculmedenTahminVerilmez()
    {
        Basla("CP210x", "arduino-ide", "deneyap:esp32");
        Indir(200000, 3);
        Assert.Null(tahmin.Kalan(simdi));
        Assert.Equal("Kalan süre hesaplanıyor…", tahmin.Metin(simdi));
        Basla("deneyap:esp32");
        simdi = simdi.AddSeconds(25); // İndirme yok; yalnız kurulum kaldı.
        Assert.Equal("Tümünün bitmesine yaklaşık 2 dk", tahmin.Metin(simdi));
    }

    [Fact]
    public void OlculenOnarimdaTahminGercegeYakindir()
    {
        // Gerçek onarımın süreleri. esp32, atlanan araçlar çıkınca kalan boyutla orantılanmıştır.
        Basla("arduino-ide", "deneyap:esp32", "arduino:avr", "kutuphaneler");
        Indir(169000000, 27);
        simdi = simdi.AddSeconds(30);
        Basla("deneyap:esp32", "arduino:avr", "kutuphaneler");
        Indir(88000000, 22);
        simdi = simdi.AddSeconds(12);
        Indir(618000000, 209);
        Assert.Equal("", tahmin.AsamaEki(simdi));
        Assert.InRange(Kalan(), 2.2, 3); // 98 + 41 + 16 sn = 2,6 dk
        simdi = simdi.AddSeconds(50);
        Assert.Equal(" · dosyalar açılıyor", tahmin.AsamaEki(simdi));
        Assert.InRange(Kalan(), 1.4, 2.1); // 1,75 dk
        Basla("kutuphaneler");
        simdi = simdi.AddSeconds(10);
        Assert.Equal("Tümünün bitmesine 1 dakikadan az", tahmin.Metin(simdi));
    }

    [Fact]
    public void YavasKurulumSonrakiAdimlariUzatir()
    {
        Basla("arduino-ide", "kutuphaneler");
        Indir(169000000, 30);
        simdi = simdi.AddSeconds(60);
        Basla("kutuphaneler");
        Assert.InRange(Kalan() * 60, 31, 33);
    }

    [Fact]
    public void OnbellekteOlanPaketInecekSayilmaz()
    {
        Basla("arduino-ide", "deneyap:esp32");
        Indir(169000000, 60);
        simdi = simdi.AddSeconds(30);
        Basla("deneyap:esp32");
        Assert.InRange(Kalan(), 5.5, 6.5);
        simdi = simdi.AddSeconds(25);
        Assert.InRange(Kalan(), 1.2, 1.5);
        Assert.Equal("", tahmin.AsamaEki(simdi));
    }

    [Fact]
    public void DuranVeBastanBaslayanIndirmeBitmisSayilmaz()
    {
        Basla("deneyap:esp32");
        tahmin.Indirme(new IndirmeDurumu(100000000, 706000000, TimeSpan.FromSeconds(30), false), simdi.AddSeconds(30));
        simdi = simdi.AddSeconds(90);
        double durunca = Kalan();
        Assert.True(durunca > 3.5);
        tahmin.Indirme(new IndirmeDurumu(1000000, 706000000, TimeSpan.FromSeconds(1), false), simdi);
        Assert.True(Kalan() > durunca);
    }
}
