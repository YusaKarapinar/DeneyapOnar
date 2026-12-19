using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using DeneyapOnar;
using Xunit;

public class IlerlemeTests
{
    private static TimeSpan Sn(double sn) => TimeSpan.FromSeconds(sn);

    [Fact]
    public void EtaIsinmaVeKayanPencereIster()
    {
        var hesap = new IlerlemeHesabi();
        Assert.Null(hesap.Olc(Sn(1), 300000, 1000000).KalanSn);
        Assert.Null(new IlerlemeHesabi().Olc(Sn(2), 262143, 1000000).KalanSn);
        var durum = hesap.Olc(Sn(2), 400000, 1000000);
        Assert.Equal(3, durum.KalanSn);
        Assert.Contains("~3 sn kaldı", durum.Metin);
        Assert.Null(hesap.Olc(Sn(3), 500000, 0).KalanSn);
        Assert.Equal(20000, hesap.Olc(Sn(7), 500000, 1000000).Hiz);
        var duran = hesap.Olc(Sn(8), 500000, 1000000);
        Assert.Equal(0, duran.Hiz);
        Assert.Null(duran.KalanSn);
        Assert.Null(hesap.Olc(Sn(9), 500500, 1000000).KalanSn);
        Assert.EndsWith("1:42", IlerlemeHesabi.GecenMetni(Sn(102)));
    }

    [Fact]
    public void KonsoldaOnBasamakVeyaBesSaniyeVeSonOlcum()
    {
        var esik = new KonsolEsigi();
        Assert.Equal(10, Enumerable.Range(1, 1000).Count(i =>
            esik.Yaz(new IndirmeDurumu(i, 1000, Sn(i / 1000d), i == 1000))));
        Assert.False(esik.Yaz(new IndirmeDurumu(1, -1, Sn(4), false)));
        Assert.True(esik.Yaz(new IndirmeDurumu(2, -1, Sn(5), false)));
        Assert.False(esik.Yaz(new IndirmeDurumu(3, -1, Sn(6), false)));
        Assert.True(esik.Yaz(new IndirmeDurumu(4, -1, Sn(6), true)));
    }

    [Theory]
    [InlineData(1000, 200, 1)]
    [InlineData(1000, 200, 5)]
    [InlineData(-1, 200, 5)]
    public void YarimKalanIndirmeSonrakiAktarimiSusturmaz(long toplam, long alinan, int saniye)
    {
        var esik = new KonsolEsigi();
        Assert.True(esik.Yaz(new IndirmeDurumu(900, 1000, Sn(120), false)));
        Assert.True(esik.Yaz(new IndirmeDurumu(alinan, toplam, Sn(saniye), false)));
        Assert.False(esik.Yaz(new IndirmeDurumu(alinan + 1, toplam, Sn(saniye + 1), false)));
    }

    [Fact]
    public void AkimSonundaIptalBasariBildirmez()
    {
        using var kaynak = new MemoryStream();
        Assert.Throws<OperationCanceledException>(() => IndirmeDurumu.Kopyala(kaynak, Stream.Null, -1,
            new CancellationToken(true), _ => Assert.Fail("Son ölçüm yayımlandı.")));
    }

    [Fact]
    public void HedefListesiDisaridanDegistirilemez()
    {
        var liste = Assert.IsAssignableFrom<IList<string>>(Kontroller.HedefKimlikleri);
        Assert.Throws<NotSupportedException>(() => liste[0] = "yeni");
        Assert.Null(typeof(SurucuKontrol).GetProperty("Paket"));
        Assert.Null(typeof(PaketKontrol).GetProperty("Paket"));
    }

    [Fact]
    public void KartBoyutuWindowsOnceliginiVeOnbellegiDikkateAlir()
    {
        var paket = Manifest.Oku().Bul("arduino:avr");
        var json = """
            {"packages":[{"name":"arduino","platforms":[{"architecture":"avr","version":"1.8.8",
            "archiveFileName":"avr-1.8.8.tar.bz2","checksum":"SHA-256:HASH","toolsDependencies":[
            {"packager":"a","name":"gcc","version":"1"},{"packager":"a","name":"gdb","version":"1"}]}]}]}
            """;
        var araclar = """
            {"packages":[{"name":"a","tools":[{"name":"gcc","version":"1","systems":[
            {"host":"x86_64-linux","size":"123"},{"host":"i686-mingw32","size":"222","archiveFileName":"32"},
            {"host":"x86_64-w64-mingw32","size":"333","archiveFileName":"64"}]},
            {"name":"gdb","version":"1","systems":[{"host":"i686-mingw32","size":"444","archiveFileName":"gdb"}]}]}]}
            """;
        using var ana = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace("HASH", paket.sha256)));
        using var ek = new MemoryStream(Encoding.UTF8.GetBytes(araclar));
        var kart = KartDizini.Dogrula(ana, paket);
        var mevcut = new Dictionary<string, long>();
        Assert.Null(kart.BeklenenBoyut(mevcut));
        var ikinci = KartDizini.Oku(ek);
        Assert.Equal(777, kart.BeklenenBoyut(mevcut, ikinci));
        mevcut["64"] = 333;
        Assert.Equal(444, kart.BeklenenBoyut(mevcut, ikinci));
    }

    [Fact]
    public void StagingKisaDuraklamadaIndirmeFaziniKorur()
    {
        using var ortam = new OnarimOrtami();
        var dizin = Directory.CreateDirectory(Path.Combine(ortam.KorumaliKok, "staging"));
        var yol = Path.Combine(dizin.FullName, "arac");
        File.WriteAllBytes(yol, [1, 2]);
        var olcum = new KartIlerlemesiOlcumu(KartIlerlemesiOlcumu.Dosyalar(dizin.FullName), 4);
        Assert.Null(olcum.Olc(dizin.FullName, Sn(1)));
        File.WriteAllBytes(yol, [1, 2, 3, 4]);
        Assert.Equal(50, olcum.Olc(dizin.FullName, Sn(2))?.Yuzde);
        Assert.Equal(50, olcum.Olc(dizin.FullName, Sn(3))?.Yuzde);
        File.WriteAllBytes(yol, [1, 2, 3, 4, 5, 6]);
        Assert.True(olcum.Olc(dizin.FullName, Sn(4))?.Son);
        Assert.Null(olcum.Olc(dizin.FullName, Sn(4.5)));
        dizin.Delete(true);
        Assert.Null(olcum.Olc(dizin.FullName, Sn(5)));
    }

    [Theory]
    [InlineData(Durum.Tamam)]
    [InlineData(Durum.Uyari)]
    public void TopluAtlamaBilgisiYalnizHataIcinYazilir(Durum durum)
    {
        using var ortam = new OturumTests.SahteOrtam();
        var oturum = new Oturum(ortam);
        var satirlar = Assert.IsAssignableFrom<IList<TeshisSatiri>>(oturum.Tara().Satirlar);
        var kontrol = satirlar[0].Kontrol;
        satirlar.Clear();
        satirlar.Add(new TeshisSatiri(kontrol.Ad, new Sonuc(durum, "bilgi", "atlama nedeni"), kontrol));
        oturum.Onar(OnarimHedefi.Tumu(), _ => true, false, default);
        Assert.DoesNotContain("atlama nedeni", oturum.LogMetni);
    }

    [Fact]
    public void KartKomutuBuyumedenSonraGecenSureyeDoner()
    {
        using var ortam = new OturumTests.SahteOrtam();
        ortam.Sistem.Komutta = k =>
        {
            if (!k.Arguman.Contains("core install")) return;
            var yol = Path.Combine(ortam.Profil.Arduino15, "staging", "packages", "arac.part");
            File.WriteAllBytes(yol, new byte[12345]);
            k.KalpAtisi(Sn(1));
            k.KalpAtisi(Sn(2));
            k.KalpAtisi(Sn(4));
            k.KalpAtisi(Sn(5));
        };
        var olaylar = new List<IndirmeDurumu>();
        var sureler = new List<TimeSpan>();
        var sonuc = new Oturum(ortam).Onar(OnarimHedefi.Tek("deneyap:esp32"), _ => true, false,
            default, indirme: olaylar.Add, kalpAtisi: sureler.Add);
        Assert.False(sonuc.HataVar);
        var staging = olaylar.Where(o => o.Alinan == 12345).ToArray();
        Assert.Equal(new[] { Sn(1), Sn(2), Sn(4) }, staging.Select(o => o.Gecen));
        Assert.All(staging, o => Assert.Null(o.Yuzde));
        Assert.Equal(Sn(5), Assert.Single(sureler));
    }

    [Fact]
    public void OnarJsonYalnizOlayVeTekSonucYazar()
    {
        using var ortam = new OturumTests.SahteOrtam();
        ortam.Sistem.Komutta = k => k.KalpAtisi(Sn(102));
        var oturum = new Oturum(ortam);
        oturum.Tara();
        var satirlar = new List<JsonElement>();
        Konsol.TeshisSonucunuYaz(Secenekler.Oku(["--onar", "CH340", "--json"]), oturum,
            satir => satirlar.Add(JsonSerializer.Deserialize<JsonElement>(satir)));
        Assert.Equal("sonuc", satirlar.Last().GetProperty("tur").GetString());
        Assert.NotEmpty(satirlar.Last().GetProperty("satirlar").EnumerateArray());
        var olaylar = satirlar.SkipLast(1).ToArray();
        Assert.All(olaylar, o =>
        {
            Assert.Equal("ilerleme", o.GetProperty("tur").GetString());
            Assert.Equal(1, o.GetProperty("adim").GetInt32());
            Assert.Equal("CH340", o.GetProperty("hedef").GetString());
        });
        Assert.Contains(olaylar, o => o.GetProperty("yuzde").ToString() == "100");
        Assert.Equal(2, olaylar.Count(o => o.GetProperty("gecenSn").ToString() == "102"));
    }
}
