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
}
