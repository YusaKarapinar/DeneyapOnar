using System;
using System.Collections.Generic;
using System.IO;
using KartOnar;
using Xunit;

// Süre kararları bellek içi ortam ve sahte saatle denenir. Gerçek hizmet ve görevler Windows testlerindedir.
public class DestekSuresiTests
{
    private const string Program = "destek.exe", Betik = "kapat.ps1";
    private static readonly DateTime Acilis = new(2026, 12, 23, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset IkiSaat = new(Acilis.AddHours(2));

    private sealed class SahteOrtam : ISureOrtami
    {
        public readonly List<string> Sira = new();
        public readonly Dictionary<string, object> Kayit = new();
        public DateTime UtcSimdi { get; set; } = Acilis;
        public long Tik { get; set; } = 1_000_000;
        public bool Calisiyor, Kurulu;
        public string Komut;
        public SureGorevi Gorev;
        public Exception OkumaHatasi, KurmaHatasi, BaslatmaHatasi, KaldirmaHatasi, TemizlikHatasi, GorevHatasi, KilitHatasi;
        // Kilit beklenirken biten kapatmanın yaptıkları.
        public Action KilitBeklenirken = () => { };

        public void Ilerlet(TimeSpan sure)
        {
            UtcSimdi += sure;
            Tik += (long)sure.TotalMilliseconds;
        }

        // kapat.ps1 hizmeti kaydıyla birlikte siler.
        public void KapatmaBitti()
        {
            Calisiyor = Kurulu = false;
            Kayit.Clear();
            Gorev = null;
        }

        private static void Hata(Exception hata)
        {
            if (hata != null) throw hata;
        }

        public bool HizmetCalisiyorMu() => Calisiyor;

        public bool HizmetAyniMi(string program, string betik)
        {
            Assert.True(Kurulu);
            return Komut == program + " " + betik;
        }

        public void HizmetiKaldir(bool sureciBekle)
        {
            Sira.Add(sureciBekle ? "kaldır+bekle" : "kaldır");
            Hata(sureciBekle ? KaldirmaHatasi : TemizlikHatasi);
            Calisiyor = Kurulu = false;
            Kayit.Clear();
        }

        public void HizmetiKur(string program, string betik)
        {
            Sira.Add("kur");
            Hata(KurmaHatasi);
            Kurulu = true;
            Komut = program + " " + betik;
        }

        public void HizmetiBaslat()
        {
            Sira.Add("başlat");
            Hata(BaslatmaHatasi);
            Calisiyor = true;
        }

        public BitisKaydi KayitOku()
        {
            Hata(OkumaHatasi);
            return BitisKaydi.Oku(ad => Kayit.TryGetValue(ad, out var deger) ? deger : null);
        }

        public void KayitYaz(BitisKaydi kayit)
        {
            Sira.Add("yaz");
            Assert.True(Kurulu);
            kayit.Yaz((ad, deger) => Kayit[ad] = deger);
        }

        public SureGorevi GorevOku()
        {
            Sira.Add("görev oku");
            return Gorev;
        }

        public void GorevleriKaydet(string betik, DateTimeOffset bitis)
        {
            Sira.Add("görev");
            Hata(GorevHatasi);
            Gorev = new SureGorevi(SureGorevi.Aciklama(bitis), bitis.LocalDateTime.AddMinutes(SureGorevi.YedekPayiDakika));
        }

        public void KapatmayiBekle(TimeSpan sinir)
        {
            Assert.Equal(TimeSpan.FromMinutes(2), sinir);
            Sira.Add("kilit");
            Hata(KilitHatasi);
            KilitBeklenirken();
        }

        public bool HizmetKapatir() => BitisKaydi.Kapatilmali(KayitOku, () => UtcSimdi, () => Tik);
    }

    private static (SahteOrtam Ortam, DestekSuresi Sure) Acik()
    {
        var ortam = new SahteOrtam();
        var sure = new DestekSuresi(ortam);
        sure.Kaydet(Program, Betik, IkiSaat);
        ortam.Sira.Clear();
        return (ortam, sure);
    }

    [Theory]
    [InlineData(-1, -1, false)]
    [InlineData(0, -1, true)]
    [InlineData(-1, 0, true)]
    [InlineData(0, 0, true)]
    [InlineData(1, -1, true)]
    [InlineData(-1, 1, true)]
    public void SinirAnindaOnceDolanKapatir(int saatFarki, int tikFarki, bool beklenen)
    {
        var kayit = new BitisKaydi(Acilis.Ticks, 5000);
        Assert.Equal(beklenen, BitisKaydi.Kapatilmali(() => kayit, () => Acilis.AddTicks(saatFarki), () => 5000 + tikFarki));
    }

    // Eski sürümle uyum: adlar, türler ve yol değişmez.
    [Fact]
    public void KayitBicimiAyniKalir()
    {
        var degerler = new List<(string, long)>();
        new BitisKaydi(11, 22).Yaz((ad, deger) => degerler.Add((ad, deger)));
        Assert.Equal(new[] { ("BitisTik", 22L), ("Bitis", 11L) }, degerler);
        Assert.Equal(@"SYSTEM\CurrentControlSet\Services\KartOnar-SSH-Destek\Sure", BitisKaydi.AnahtarYolu(UzakDestek.SureHizmetiAdi));
        var okunan = BitisKaydi.Oku(ad => ad == "Bitis" ? 11L : ad == "BitisTik" ? 22L : null);
        Assert.Equal((11L, 22L), (okunan.UtcTicks, okunan.Tik));
    }

    [Theory]
    [InlineData("Bitis", null)]
    [InlineData("BitisTik", null)]
    [InlineData("Bitis", 1)]
    [InlineData("BitisTik", 1)]
    [InlineData("Bitis", "639000000000000000")]
    [InlineData("BitisTik", "9000000")]
    public void EksikVeyaBozukKayitHemenKapatirVeIzleniyorSayilmaz(string ad, object deger)
    {
        var (ortam, sure) = Acik();
        Assert.False(ortam.HizmetKapatir());
        ortam.Kayit[ad] = deger;
        Assert.True(ortam.HizmetKapatir());
        Assert.Null(sure.BitisOku());
        Assert.Throws<InvalidOperationException>(sure.IzleniyorDogrula);
    }

    [Fact]
    public void OkunamayanKayitHemenKapatir()
    {
        var (ortam, sure) = Acik();
        ortam.Kayit.Clear();
        Assert.True(ortam.HizmetKapatir());
        ortam.OkumaHatasi = new UnauthorizedAccessException();
        Assert.True(ortam.HizmetKapatir());
        Assert.Throws<UnauthorizedAccessException>(sure.IzleniyorDogrula);
        var kayit = new BitisKaydi(long.MaxValue, long.MaxValue);
        Assert.True(BitisKaydi.Kapatilmali(() => kayit, () => throw new InvalidOperationException(), () => 0));
        Assert.True(BitisKaydi.Kapatilmali(() => kayit, () => Acilis, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void SaatGeriAlinsaDaDestekIkiSaatteBiter()
    {
        var (ortam, sure) = Acik();
        ortam.UtcSimdi = Acilis.AddHours(-5);
        Assert.Equal(Acilis.AddHours(-3).ToLocalTime(), sure.BitisOku());
        ortam.Ilerlet(TimeSpan.FromHours(2) - TimeSpan.FromMilliseconds(1));
        Assert.False(ortam.HizmetKapatir());
        sure.IzleniyorDogrula();
        ortam.Ilerlet(TimeSpan.FromMilliseconds(1));
        Assert.True(ortam.HizmetKapatir());
        Assert.Throws<InvalidOperationException>(sure.IzleniyorDogrula);
    }

    [Theory]
    [InlineData(5000, 0)]
    [InlineData(5001, -5001)]
    public void BesSaniyelikPayYalnizGosterimdedir(int fark, int beklenen)
    {
        var bitis = Acilis.AddHours(1);
        var kayit = new BitisKaydi(bitis.Ticks, 3_600_000 - fark);
        Assert.Equal(bitis.AddMilliseconds(beklenen).ToLocalTime(), DestekSuresi.YerelBitis(kayit, Acilis, 0));
        // Hizmet payı tanımaz: sayaç dolduğu anda kapatır.
        Assert.True(kayit.Doldu(bitis.AddMilliseconds(-fark), 3_600_000 - fark));
        Assert.False(kayit.Doldu(bitis.AddMilliseconds(-fark - 1), 3_600_000 - fark - 1));
    }

    [Fact]
    public void IlkAcilistaOnceHizmetSonraYedekGorevlerKurulur()
    {
        var ortam = new SahteOrtam();
        var sure = new DestekSuresi(ortam);
        Assert.Null(sure.BitisOku());
        sure.Kaydet(Program, Betik, IkiSaat);
        Assert.Equal("kaldır+bekle kur yaz başlat görev", string.Join(" ", ortam.Sira));
        Assert.Equal(IkiSaat.LocalDateTime, sure.BitisOku());
        Assert.Equal(IkiSaat.UtcTicks, ortam.Kayit["Bitis"]);
        Assert.Equal(1_000_000L + 7_200_000, ortam.Kayit["BitisTik"]);
        Assert.Equal(IkiSaat.LocalDateTime, ortam.Gorev.Bitis);
    }

    [Theory]
    [InlineData(Program, 11, "yaz görev")]
    [InlineData(Program, 10, "kaldır+bekle kur yaz başlat görev")]
    [InlineData(Program, -1, "kaldır+bekle kur yaz başlat görev")]
    [InlineData("yeni.exe", 3600, "kaldır+bekle kur yaz başlat görev")]
    public void CalisanHizmetYalnizAyniProgramVeYeterliSureyleYenilenir(string program, int kalanSaniye, string beklenen)
    {
        var (ortam, sure) = Acik();
        ortam.Ilerlet(TimeSpan.FromHours(2) - TimeSpan.FromSeconds(kalanSaniye));
        var yeni = new DateTimeOffset(ortam.UtcSimdi.AddHours(2));
        sure.Kaydet(program, Betik, yeni);
        Assert.Equal(beklenen, string.Join(" ", ortam.Sira));
        Assert.Equal(yeni.LocalDateTime, sure.BitisOku());
        Assert.Equal(yeni.LocalDateTime, ortam.Gorev.Bitis);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void HizmetBaslamazsaGorevSuresiUzatilmazVeYarimKayitKaldirilir(bool kurulamadi, bool kaldirmaDaHatali)
    {
        var (ortam, sure) = Acik();
        var hata = new InvalidOperationException("hizmet");
        if (kurulamadi) ortam.KurmaHatasi = hata;
        else ortam.BaslatmaHatasi = hata;
        ortam.Calisiyor = false;
        var eski = ortam.Gorev;
        if (kaldirmaDaHatali) ortam.TemizlikHatasi = new IOException("temizlik");
        Assert.Same(hata, Assert.Throws<InvalidOperationException>(() =>
            sure.Kaydet(Program, Betik, IkiSaat.AddHours(1))));
        Assert.Equal(kurulamadi ? "kaldır+bekle kur kaldır" : "kaldır+bekle kur yaz başlat kaldır", string.Join(" ", ortam.Sira));
        Assert.Same(eski, ortam.Gorev);
        Assert.Null(sure.BitisOku());
    }

    [Fact]
    public void EskiHizmetKaldirilamazsaYenisiKurulmaz()
    {
        var (ortam, sure) = Acik();
        ortam.Ilerlet(TimeSpan.FromHours(2));
        ortam.KaldirmaHatasi = new TimeoutException();
        Assert.Throws<TimeoutException>(() => sure.Kaydet(Program, Betik, IkiSaat.AddHours(2)));
        Assert.Equal("kaldır+bekle", Assert.Single(ortam.Sira));
        Assert.True(ortam.HizmetKapatir());
    }

    [Fact]
    public void GorevKaydiHatasiGizlenmez()
    {
        var ortam = new SahteOrtam { GorevHatasi = new IOException() };
        Assert.Throws<IOException>(() => new DestekSuresi(ortam).Kaydet(Program, Betik, IkiSaat));
    }

    [Fact]
    public void EngelKaldirilmadanOnceVeSonraSureDenetlenir()
    {
        var (ortam, sure) = Acik();
        sure.EngeliKaldir(() => ortam.Sira.Add("engel kalktı"));
        Assert.Equal("kilit engel kalktı kilit", string.Join(" ", ortam.Sira));
    }

    [Fact]
    public void EngeldenOnceBitenKapatmaEngeliKaldirtmaz()
    {
        var (ortam, sure) = Acik();
        ortam.KilitBeklenirken = ortam.KapatmaBitti;
        Assert.Throws<InvalidOperationException>(() => sure.EngeliKaldir(() => ortam.Sira.Add("engel kalktı")));
        Assert.Equal("kilit", Assert.Single(ortam.Sira));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EngelKalkarkenBaslayanKapatmaHataVerir(bool kapatmaBitmiyor)
    {
        var (ortam, sure) = Acik();
        void Kaldir()
        {
            ortam.Sira.Add("engel kalktı");
            // Kapatma sürüyor: hizmet hâlâ çalışır görünür, sonuç ancak kilit beklenince belli olur.
            if (kapatmaBitmiyor) ortam.KilitHatasi = new TimeoutException();
            else ortam.KilitBeklenirken = ortam.KapatmaBitti;
        }
        var hata = Record.Exception(() => sure.EngeliKaldir(Kaldir));
        Assert.IsType(kapatmaBitmiyor ? typeof(TimeoutException) : typeof(InvalidOperationException), hata);
        Assert.Equal("kilit engel kalktı kilit", string.Join(" ", ortam.Sira));
    }

    [Fact]
    public void EngelBetigininHatasiIletilir()
    {
        var (ortam, sure) = Acik();
        Assert.Throws<IOException>(() => sure.EngeliKaldir(() => throw new IOException()));
        Assert.Equal("kilit", Assert.Single(ortam.Sira));
    }

    [Theory]
    [InlineData(true)] // Açıklamadaki gerçek bitiş, tetikten önce gelir.
    [InlineData(false)] // Eski sürüm: tetik anı bitiştir.
    public void EskiSurumunDestegiKalanSureyleDevralinir(bool aciklamali)
    {
        var ortam = new SahteOrtam();
        var bitis = new DateTimeOffset(Acilis.AddMinutes(25));
        ortam.Gorev = aciklamali
            ? new SureGorevi(SureGorevi.Aciklama(bitis), bitis.LocalDateTime.AddMinutes(2))
            : new SureGorevi(null, DateTime.SpecifyKind(bitis.LocalDateTime, DateTimeKind.Unspecified));
        var sure = new DestekSuresi(ortam);
        sure.Devral(() => { ortam.Sira.Add("betik"); return Betik; }, () => { ortam.Sira.Add("program"); return Program; },
            () => ortam.Sira.Add("tünel dur"));
        Assert.Equal("görev oku betik program kaldır+bekle kur yaz başlat görev tünel dur", string.Join(" ", ortam.Sira));
        Assert.Equal(Program + " " + Betik, ortam.Komut);
        Assert.Equal(bitis.LocalDateTime, sure.BitisOku());
        Assert.Equal(bitis.LocalDateTime, ortam.Gorev.Bitis);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public void SuresiDolmusVeyaGorevsizDestekDevralinmaz(int? kalanSaniye)
    {
        var ortam = new SahteOrtam();
        // Yedek payı süreye sayılmaz: tetik gelecekte olsa da gerçek bitiş geçmiştir.
        if (kalanSaniye is int kalan)
        {
            var bitis = new DateTimeOffset(Acilis.AddSeconds(kalan));
            ortam.Gorev = new SureGorevi(SureGorevi.Aciklama(bitis), bitis.LocalDateTime.AddMinutes(2));
        }
        var hata = Assert.Throws<InvalidOperationException>(() => new DestekSuresi(ortam).Devral(
            () => throw new NotSupportedException(), () => throw new NotSupportedException(), () => throw new NotSupportedException()));
        Assert.Equal("SSH süresi doldu.", hata.Message);
        Assert.Equal("görev oku", Assert.Single(ortam.Sira));
    }

    [Fact]
    public void HizmetIzliyorsaTunelDenemesiSureyeDokunmaz()
    {
        var (ortam, sure) = Acik();
        ortam.Ilerlet(TimeSpan.FromMinutes(30));
        sure.Devral(() => throw new NotSupportedException(), () => throw new NotSupportedException(), () => throw new NotSupportedException());
        Assert.Empty(ortam.Sira);
        Assert.Equal(IkiSaat.LocalDateTime, sure.BitisOku());
    }

    [Fact]
    public void DurumOnceHizmettenOkunurOkunamazsaGorevdenGelir()
    {
        var log = new List<string>();
        var ortam = new SahteOrtam();
        var sure = new DestekSuresi(ortam, log.Add);
        Assert.Null(sure.DurumBitisiOku());
        sure.Kaydet(Program, Betik, IkiSaat);
        ortam.Gorev = new SureGorevi(null, Acilis.AddMinutes(5).ToLocalTime());
        ortam.Sira.Clear();
        Assert.Equal(IkiSaat.LocalDateTime, sure.DurumBitisiOku());
        Assert.Empty(ortam.Sira);
        Assert.Empty(log);

        ortam.OkumaHatasi = new IOException("bozuk");
        Assert.Equal(ortam.Gorev.Bitis, sure.DurumBitisiOku());
        Assert.Equal("Destek süresi okunamadı. bozuk", Assert.Single(log));

        ortam.OkumaHatasi = null;
        ortam.Calisiyor = false;
        Assert.Equal(ortam.Gorev.Bitis, sure.DurumBitisiOku());
        Assert.Single(log);
    }

    [Theory]
    [InlineData(0, true, true, false)]
    [InlineData(1, true, false, true)]
    [InlineData(100, false, true, true)]
    [InlineData(101, true, true, false)]
    [InlineData(50, false, false, false)]
    public void KayitliTunelAdresiYalnizTunelCalisirkenOkunur(long boyut, bool hizmet, bool eskiGorev, bool beklenen)
    {
        var okundu = false;
        var adres = Tunel.KayitliAdres(boyut, () => hizmet, () =>
        {
            Assert.False(hizmet);
            return eskiGorev;
        }, () =>
        {
            okundu = true;
            return "adres";
        });
        Assert.Equal(beklenen ? "adres" : null, adres);
        Assert.Equal(beklenen, okundu);
    }
}
