using System;
using System.IO;
using KartOnar;
using Xunit;

public sealed class YedekIslemiTests : IDisposable
{
    private readonly string kok = Directory.CreateTempSubdirectory().FullName;
    private Profil Profil => new Profil("öğrenci", "S1", Path.Combine(kok, "profil"));
    private string Kaynak => Profil.Arduino15;
    private string Hedef => Path.Combine(kok, "yedek");
    private static string Dosya(string dizin) => Path.Combine(dizin, "alt", "veri");

    public YedekIslemiTests()
    {
        Directory.CreateDirectory(Path.Combine(Kaynak, "alt", "boş"));
        File.WriteAllText(Dosya(Kaynak), "veri");
        File.WriteAllText(Path.Combine(Kaynak, "ikinci"), "iki");
    }

    public void Dispose()
    {
        foreach (var dizin in new[] { Kaynak, Hedef })
            if (File.Exists(Dosya(dizin))) File.SetAttributes(Dosya(dizin), FileAttributes.Normal);
        Directory.Delete(kok, true);
    }

    private static void Tam(string dizin)
    {
        Assert.Equal("veri", File.ReadAllText(Dosya(dizin)));
        Assert.Equal("iki", File.ReadAllText(Path.Combine(dizin, "ikinci")));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(dizin, "alt", "boş")));
    }

    [Fact]
    public void SaltOkunurVeUzunYolTasinir()
    {
        File.SetAttributes(Dosya(Kaynak), FileAttributes.ReadOnly);
        var derin = Path.Combine(new string('a', 150), new string('b', 120));
        Directory.CreateDirectory(Path.Combine(Kaynak, derin));
        File.WriteAllText(Path.Combine(Kaynak, derin, "paket"), "kart");
        new YedekIslemi(Profil, s => Assert.DoesNotContain("temizlenemedi", s), true).Al(Kaynak, Hedef);
        Tam(Hedef);
        Assert.Equal("kart", File.ReadAllText(Path.Combine(Hedef, derin, "paket")));
        Assert.True(new FileInfo(Dosya(Hedef)).IsReadOnly);
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(Kaynak)));
    }

    [Fact]
    public void EylemHatasindaGeriYuklenir()
    {
        var islem = new YedekIslemi(Profil, _ => { }, true);
        Assert.Throws<InvalidOperationException>(() => islem.Calistir(() =>
        {
            islem.Al(Kaynak, Hedef);
            throw new InvalidOperationException();
        }));
        Tam(Kaynak);
        Assert.False(Directory.Exists(Hedef));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BaglantiIzlenmez(bool dizin)
    {
        if (OperatingSystem.IsWindows()) return;
        var bag = Path.Combine(Kaynak, "alt", "bağ");
        var dis = Directory.CreateDirectory(Path.Combine(kok, "dış")).FullName;
        var gizli = Path.Combine(dis, "gizli");
        File.WriteAllText(gizli, "özel");
        if (dizin) Directory.CreateSymbolicLink(bag, dis);
        else File.CreateSymbolicLink(bag, gizli);
        var islem = new YedekIslemi(Profil, _ => { }, true, (ad, yeni) =>
        {
            Assert.DoesNotContain("bağ", ad);
            File.Copy(ad, yeni);
        });
        Assert.Throws<InvalidDataException>(() => islem.Al(Kaynak, Hedef));
        Tam(Kaynak);
        Assert.Equal("özel", File.ReadAllText(gizli));
        Assert.False(Directory.Exists(Hedef));
        Assert.Empty(Directory.GetDirectories(kok, ".gecici-*"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void KopyaHatasindaKaynakKorunur(int hata)
    {
        int sayi = 0;
        var islem = new YedekIslemi(Profil, _ => { }, true, (ad, yeni) =>
        {
            if (++sayi == 1) File.Copy(ad, yeni);
            else if (hata == 0) throw new IOException();
            else if (hata == 1) File.WriteAllText(yeni, "");
        });
        if (hata == 0) Assert.Throws<IOException>(() => islem.Al(Kaynak, Hedef));
        else Assert.Throws<InvalidDataException>(() => islem.Al(Kaynak, Hedef));
        Assert.Equal(2, sayi);
        Tam(Kaynak);
        Assert.Single(Directory.GetFileSystemEntries(kok));
    }

    [Fact]
    public void AyniSurucudeKopyalamaYapilmaz()
    {
        new YedekIslemi(Profil, _ => { }, null, (_, _) => Assert.Fail()).Al(Kaynak, Hedef);
        Tam(Hedef);
        Assert.False(Directory.Exists(Kaynak));
    }

    [Fact]
    public void GeriYuklemeYenidenOlusanKaynagiAyirir()
    {
        var islem = new YedekIslemi(Profil, _ => { }, true);
        Assert.Throws<InvalidOperationException>(() => islem.Calistir(() =>
        {
            islem.Al(Kaynak, Hedef);
            Directory.CreateDirectory(Kaynak);
            File.WriteAllText(Path.Combine(Kaynak, "yeni"), "yarım");
            throw new InvalidOperationException();
        }));
        Tam(Kaynak);
        Assert.False(Directory.Exists(Hedef));
        var ayrilan = Assert.Single(Directory.GetDirectories(kok, "yedek.yarim-*"));
        Assert.Equal("yarım", File.ReadAllText(Path.Combine(ayrilan, "yeni")));
    }

    [Fact]
    public void SaltOkunurAltDizinTemizlenir()
    {
        var alt = Path.Combine(Kaynak, "alt");
        File.SetAttributes(alt, File.GetAttributes(alt) | FileAttributes.ReadOnly);
        new YedekIslemi(Profil, s => Assert.DoesNotContain("temizlenemedi", s), true).Al(Kaynak, Hedef);
        Tam(Hedef);
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(Kaynak)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DizinBaglantisiReddedilir(bool ata)
    {
        var dis = Directory.CreateDirectory(Path.Combine(kok, "dış")).FullName;
        var belge = Path.Combine(dis, "belge");
        File.WriteAllText(belge, "koru");
        var bag = Path.Combine(ata ? kok : Kaynak, "bağ");
        if (OperatingSystem.IsWindows())
        {
            using var komut = System.Diagnostics.Process.Start("cmd.exe", $"/d /c mklink /J \"{bag}\" \"{dis}\"");
            komut.WaitForExit();
            Assert.Equal(0, komut.ExitCode);
        }
        else Directory.CreateSymbolicLink(bag, dis);
        try
        {
            var hedef = ata ? Path.Combine(bag, "yedek") : Hedef;
            var islem = new YedekIslemi(Profil, _ => { }, true);
            Assert.Throws<InvalidDataException>(() => islem.Al(Kaynak, hedef));
            Tam(Kaynak);
            Assert.False(Directory.Exists(hedef));
            Assert.Single(Directory.GetFileSystemEntries(dis));
            Assert.Equal("koru", File.ReadAllText(belge));
        }
        // Windows'ta özyinelemeli silme junction'da hata verir; yalnız bağlantıyı kaldır.
        finally { Directory.Delete(bag); }
    }

    [Fact]
    public void WindowsKopyalamaSirasindaAtalarTasinamaz()
    {
        if (!OperatingSystem.IsWindows()) return;
        var hedefAta = Directory.CreateDirectory(Path.Combine(kok, "depo")).FullName;
        var hedef = Path.Combine(hedefAta, "yedek");
        int deneme = 0;
        var islem = new YedekIslemi(Profil, _ => { }, true, (ad, yeni) =>
        {
            foreach (var ata in new[] { Profil.Kok, hedefAta })
            {
                var hata = Record.Exception(() => Directory.Move(ata, ata + "-yeni"));
                Assert.True(hata is IOException or UnauthorizedAccessException);
                deneme++;
            }
            File.Copy(ad, yeni);
        });
        islem.Al(Kaynak, hedef);
        Assert.Equal(4, deneme);
        Tam(hedef);
        Directory.Move(hedefAta, hedefAta + "-yeni");
    }

    [Fact]
    public void SabitlenenDizinBaglantiyaCevrilemezVeIcineTasinir()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dis = Directory.CreateDirectory(Path.Combine(kok, "dış")).FullName;
        var hedefAta = Directory.CreateDirectory(Path.Combine(kok, "depo")).FullName;
        // Sabitlenmeyen boş dizin çevrilebilir; deneme gerçekten sınanan yolu kullanıyor.
        Assert.True(SinifSunucusuTests.Cevir(hedefAta, dis));
        Assert.True(SinifSunucusuTests.Cevir(hedefAta, null));
        using (HedefKilidi.Sabitle(hedefAta))
        {
            Assert.False(SinifSunucusuTests.Cevir(hedefAta, dis));
            Assert.NotNull(Record.Exception(() => Directory.Move(hedefAta, hedefAta + "-yeni")));
            Directory.Move(Kaynak, Path.Combine(hedefAta, "yedek"));
        }
        Tam(Path.Combine(hedefAta, "yedek"));
        Assert.Single(Directory.GetFileSystemEntries(hedefAta));
        Assert.Empty(Directory.GetFileSystemEntries(dis));
    }

    [Fact]
    public void KopyalananBosDizinBaglantiyaCevrilemez()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dis = Directory.CreateDirectory(Path.Combine(kok, "dış")).FullName;
        var tek = Directory.CreateDirectory(Path.Combine(Kaynak, "tek")).FullName;
        File.WriteAllText(Path.Combine(tek, "belge"), "tek");
        int deneme = 0;
        new YedekIslemi(Profil, s => Assert.DoesNotContain("temizlenemedi", s), true, (ad, yeni) =>
        {
            var dizin = Path.GetDirectoryName(yeni);
            if (Path.GetFileName(dizin) == "tek")
            {
                // İlk öğe daha yazılmadı; dizinin boş kalmasını yalnız tutucu dosya önler.
                Assert.StartsWith(".kilit-", Path.GetFileName(Assert.Single(Directory.GetFileSystemEntries(dizin))));
                Assert.False(SinifSunucusuTests.Cevir(dizin, dis));
                deneme++;
            }
            File.Copy(ad, yeni);
        }).Al(Kaynak, Hedef);
        Assert.Equal(1, deneme);
        Tam(Hedef);
        Assert.Equal("tek", File.ReadAllText(Path.Combine(Hedef, "tek", "belge")));
        Assert.Empty(Directory.GetFileSystemEntries(dis));
    }

    [Fact]
    public void BaskaSurecteAcikDosyaDizininSilinmesiniEngellemez()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dizin = Directory.CreateDirectory(Path.Combine(kok, "açık")).FullName;
        var dosya = Path.Combine(dizin, "belge");
        File.WriteAllText(dosya, "x");
        using var ust = HedefKilidi.Sabitle(kok);
        using (new FileStream(dosya, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            HedefKilidi.OgeSil(dizin, ust.GercekDizin, gercek => HedefKilidi.OgeSil(dosya, gercek, null));
        Assert.False(Directory.Exists(dizin));
    }

    [Fact]
    public void BaskaYerdekiOgeSilinmez()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dis = Directory.CreateDirectory(Path.Combine(kok, "dış")).FullName;
        var belge = Path.Combine(dis, "belge");
        File.WriteAllText(belge, "koru");
        var bag = Directory.CreateDirectory(Path.Combine(kok, "bağ")).FullName;
        string gercek;
        using (var kilit = HedefKilidi.Sabitle(bag)) gercek = kilit.GercekDizin;
        Assert.True(SinifSunucusuTests.Cevir(bag, dis));
        try
        {
            var yol = Path.Combine(bag, "belge");
            Assert.Throws<InvalidDataException>(() => HedefKilidi.OgeSil(yol, gercek, null));
            Assert.Throws<InvalidDataException>(() => HedefKilidi.DosyaSil(yol));
            Assert.Throws<InvalidDataException>(() => HedefKilidi.MetinOku(yol));
            Assert.Throws<InvalidDataException>(() => HedefKilidi.MetinYaz(Path.Combine(bag, "yeni"), "x"));
            Assert.Equal("koru", File.ReadAllText(belge));
            Assert.Single(Directory.GetFileSystemEntries(dis));
        }
        finally { Assert.True(SinifSunucusuTests.Cevir(bag, null)); }
    }

    [Fact]
    public void MetinBomsuzYazilirVarOlanEzilmezVeSilinir()
    {
        var yol = Path.Combine(kok, "ayar.yaml");
        HedefKilidi.MetinYaz(yol, "ö");
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("ö"), File.ReadAllBytes(yol));
        Assert.Throws<IOException>(() => HedefKilidi.MetinYaz(yol, "x"));
        Assert.Equal("ö", HedefKilidi.MetinOku(yol));
        // Windows PowerShell çıktısı BOM ile başlayabilir.
        File.WriteAllText(yol, "ğ", new System.Text.UTF8Encoding(true));
        Assert.Equal("ğ", HedefKilidi.MetinOku(yol));
        HedefKilidi.DosyaSil(yol);
        HedefKilidi.DosyaSil(yol);
        Assert.False(File.Exists(yol));
        Assert.Throws<FileNotFoundException>(() => HedefKilidi.MetinOku(yol));
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, EntryPoint = "CreateHardLinkW",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool CreateHardLink(string yeni, string varOlan, IntPtr guvenlik);

    [Fact]
    public void SabitBaglantiOkunmazTasinmazYalnizAdiSilinir()
    {
        if (!OperatingSystem.IsWindows()) return;
        var gizli = Path.Combine(kok, "gizli");
        File.WriteAllText(gizli, "koru");
        var bag = Path.Combine(kok, "bağ.err");
        var hedef = Path.Combine(kok, "hedef");
        Assert.True(CreateHardLink(bag, gizli, IntPtr.Zero));
        Assert.Throws<InvalidDataException>(() => HedefKilidi.MetinOku(bag));
        Assert.Throws<InvalidDataException>(() => HedefKilidi.Tasi(bag, hedef));
        Assert.False(File.Exists(hedef));
        HedefKilidi.DosyaSil(bag);
        Assert.False(File.Exists(bag));
        Assert.Equal("koru", HedefKilidi.MetinOku(gizli));
    }

    [Fact]
    public void DosyaBaglantisiOkunmaz()
    {
        var gizli = Path.Combine(kok, "gizli");
        File.WriteAllText(gizli, "koru");
        var bag = Path.Combine(kok, "bağ.out");
        File.CreateSymbolicLink(bag, gizli);
        Assert.Throws<InvalidDataException>(() => HedefKilidi.MetinOku(bag));
    }
}
