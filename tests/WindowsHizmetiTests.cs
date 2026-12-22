using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;
using static WindowsDestekTests;

// Her test kendi adıyla hizmet kurar; WindowsDestekTests ile aynı anda çalışabilir.
public class WindowsHizmetiTests
{
    [Fact]
    public void HizmetSorgusuEskiKomutlarlaAyniSonucuVerir()
    {
        if (!OperatingSystem.IsWindows()) return;
        var yok = new WindowsHizmeti("KartOnar-Test-Yok", TimeSpan.FromSeconds(10));
        Assert.Equal(1060, yok.SorguKodu());
        yok.Durdur();
        foreach (var islem in new Action[] { yok.Baslat, yok.ElleBaslatYapVeYenidenBaslat, () => yok.Yol() })
            Assert.Equal(1060, Assert.IsType<Win32Exception>(
                Assert.Throws<InvalidOperationException>(islem).InnerException).NativeErrorCode);

        var olay = new WindowsHizmeti("EventLog", TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { "0", olay.Yol() }, DestekTests.PowerShell(@"
& ""$env:SystemRoot\System32\sc.exe"" qc EventLog | Out-Null
$LASTEXITCODE
(Get-CimInstance Win32_Service -Filter 'Name=''EventLog''').PathName"));
        Assert.Equal(0, olay.SorguKodu());
    }

    [Fact]
    public void HizmetIslemleriBagimliHizmetVeBeklemeKurallariniKorur()
    {
        if (!AtilabilirWindows) return;
        var ek = Guid.NewGuid().ToString("N");
        string a = "KartOnarTestA" + ek, b = "KartOnarTestB" + ek;
        var exe = Path.Combine(Path.GetTempPath(), a + ".exe");
        string Durum() => string.Join(" ", DestekTests.PowerShell(
            $"Get-Service {a}, {b} | ForEach-Object {{ \"$($_.Status)-$($_.StartType)\" }}"));
        DestekTests.PowerShell($"$exe = '{exe}'\n" + HizmetKaynagi + $@"
New-Service {a} -BinaryPathName ('""' + $exe + '"" {a}') -StartupType Automatic | Out-Null
New-Service {b} -BinaryPathName ('""' + $exe + '"" {b}') -StartupType Manual -DependsOn {a} | Out-Null");
        var ana = new WindowsHizmeti(a, TimeSpan.FromMinutes(1));
        var bagimli = new WindowsHizmeti(b, TimeSpan.FromMinutes(1));
        try
        {
            Assert.Equal($"\"{exe}\" {a}", ana.Yol());
            ana.Durdur();
            // Bağımlı hizmeti başlatmak ana hizmeti de başlatır.
            bagimli.Baslat();
            ana.Baslat();
            Assert.Equal("Running-Automatic Running-Manual", Durum());

            var hata = Assert.Throws<InvalidOperationException>(ana.ElleBaslatYapVeYenidenBaslat);
            Assert.Contains(b, hata.Message);
            Assert.Equal("Running-Manual Running-Manual", Durum());

            ana.Durdur();
            Assert.Equal("Stopped-Manual Stopped-Manual", Durum());
            ana.ElleBaslatYapVeYenidenBaslat();
            Assert.Equal("Running-Manual Stopped-Manual", Durum());
            ana.ElleBaslatYapVeYenidenBaslat();
            Assert.Equal("Running-Manual Stopped-Manual", Durum());

            ana.Durdur();
            var kisa = Assert.Throws<TimeoutException>(new WindowsHizmeti(a, TimeSpan.FromSeconds(1)).Baslat);
            Assert.Contains("1 saniye içinde", kisa.Message);
            ana.Baslat();

            // Çalışan hizmet silinince "silinmek üzere" işaretlenir.
            var kod = DestekTests.PowerShell($@"
& ""$env:SystemRoot\System32\sc.exe"" delete {a} | Out-Null
& ""$env:SystemRoot\System32\sc.exe"" qc {a} | Out-Null
$LASTEXITCODE").Single();
            Assert.Equal(kod, ana.SorguKodu().ToString());
            hata = Assert.Throws<InvalidOperationException>(ana.ElleBaslatYapVeYenidenBaslat);
            Assert.Equal(UzakDestek.BekleyenKurulum, hata.Message);
        }
        finally
        {
            ana.Durdur();
            DestekTests.PowerShell($@"foreach ($ad in '{a}', '{b}') {{ & ""$env:SystemRoot\System32\sc.exe"" delete $ad | Out-Null }}
exit 0");
        }
    }
}
