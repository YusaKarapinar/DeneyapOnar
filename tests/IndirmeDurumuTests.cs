using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using DeneyapOnar;
using Xunit;

public class IndirmeDurumuTests
{
    [Fact]
    public void BuyukDosyadaYuzdeVeOrtalamaHiz()
    {
        var durum = new IndirmeDurumu(2400000000, 4800000000, TimeSpan.FromSeconds(500), false);
        Assert.Equal(50, durum.Yuzde);
        Assert.Equal(4800000d, durum.Hiz);
        Assert.Equal("İndirme • 2400 MB / 4800 MB · %50 · 4,8 MB/sn · ~9 dk kaldı", durum.Metin);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(800000)]
    public void BoyutBilinmiyorsaVeyaAsildiysaYuzdeYok(long toplam)
    {
        var durum = new IndirmeDurumu(1000000, toplam, TimeSpan.FromSeconds(2), false);
        Assert.Null(durum.Yuzde);
        Assert.Equal("İndirme • 1 MB · 0,5 MB/sn", durum.Metin);
    }

    [Fact]
    public void KisaAktarimdaHizVeErkenYuzdeYuzYok()
    {
        var durum = new IndirmeDurumu(99999, 100000, TimeSpan.Zero, false);
        Assert.Null(durum.Hiz);
        Assert.Equal(99, durum.Yuzde);
    }

    [Fact]
    public void KopyalamaSonOlcumuBirKezBildirir()
    {
        using var kaynak = new MemoryStream(new byte[200001]);
        using var hedef = new MemoryStream();
        var olaylar = new List<IndirmeDurumu>();
        IndirmeDurumu.Kopyala(kaynak, hedef, kaynak.Length, CancellationToken.None, olaylar.Add);
        Assert.Equal(kaynak.Length, hedef.Length);
        Assert.Single(olaylar, o => o.Son);
        Assert.True(olaylar[^1].Son);
        Assert.Equal(100, olaylar[^1].Yuzde);
    }

    [Fact]
    public void IptaldeVeriYazmazVeTamamlandiDemez()
    {
        using var kaynak = new MemoryStream([1, 2, 3]);
        using var hedef = new MemoryStream();
        var olaylar = new List<IndirmeDurumu>();
        Assert.Throws<OperationCanceledException>(() =>
            IndirmeDurumu.Kopyala(kaynak, hedef, -1, new CancellationToken(true), olaylar.Add));
        Assert.Empty(olaylar);
        Assert.Equal(0, hedef.Length);
    }

    [Fact]
    public void OturumIndirmeyiBirKezKaydederVeOnbellekteTekrarlamaz()
    {
        using var ortam = new OturumTests.SahteOrtam();
        var oturum = new Oturum(ortam);
        var olaylar = new List<IndirmeDurumu>();
        for (int i = 0; i < 2; i++)
            oturum.Onar(OnarimHedefi.Tek("CH340"), _ => true, false, CancellationToken.None,
                indirme: olaylar.Add);
        var durum = Assert.Single(olaylar);
        Assert.Equal(100, durum.Yuzde);
        Assert.Single(oturum.LogMetni.Split('\n'), s => s.Contains(durum.Metin));
    }
}
