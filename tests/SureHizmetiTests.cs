using System;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;
using static WindowsDestekTests;

// Her test kendi adıyla hizmet kurar; WindowsDestekTests ile aynı anda çalışabilir.
public class SureHizmetiTests
{
    [Fact]
    public void SureHizmetiYenilenirCokunceDonerVeBitisKaydiYoksaHemenKapatir()
    {
        if (!AtilabilirWindows) return;
        var ad = "KartOnarTestSure" + Guid.NewGuid().ToString("N");
        // Betik kendisini başlatan hizmeti durdurup siler, sonra çalışmayı sürdürür.
        var (dizin, exe, betik) = SureDosyalari(System.Text.Encoding.ASCII.GetBytes($@"
$ErrorActionPreference = 'Stop'
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'basladi.txt'), 'tamam')
Start-Sleep -Seconds 2
Stop-Service -Name {ad} -ErrorAction SilentlyContinue
& sc.exe delete {ad} | Out-Null
Start-Sleep -Seconds 3
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'bitti.txt'), 'tamam')"));
        var bitti = Path.Combine(dizin, "bitti.txt");
        var basladi = Path.Combine(dizin, "basladi.txt");
        var gunluk = Path.Combine(dizin, "logs", "destek-hizmeti.log");
        string Gunluk() => File.Exists(gunluk) ? File.ReadAllText(gunluk) : "günlük yok";
        var sure = GercekSure(ad, dizin);
        var hizmet = new WindowsHizmeti(ad, TimeSpan.FromMinutes(1));
        try
        {
            Assert.Null(sure.BitisOku());
            var ilk = DateTimeOffset.Now.AddHours(1);
            sure.Baslat(exe, betik, ilk);
            Assert.Equal(ilk.LocalDateTime, sure.BitisOku());
            Assert.Equal("Auto LocalSystem", DestekTests.PowerShell(
                $"Get-CimInstance Win32_Service -Filter \"Name='{ad}'\" | ForEach-Object {{ \"$($_.StartMode) $($_.StartName)\" }}").Single());

            // Yenileme çalışan süreci değiştirmez.
            var surec = HizmetSureci(ad);
            var yeni = ilk.AddHours(1);
            sure.Baslat(exe, betik, yeni);
            Assert.Equal(yeni.LocalDateTime, sure.BitisOku());
            Assert.Equal(surec, HizmetSureci(ad));

            // Süreç ölürse hizmet yöneticisi yeniden başlatır; süre korunur ve destek erken kapanmaz.
            DestekTests.PowerShell($"Stop-Process -Id {surec} -Force");
            // Duran hizmetin süreç numarası 0'dır; yeni süreç sayılmaz. Durum, yeni süreç görüldükten sonra okunur.
            Bekle(() => HizmetSureci(ad) is var yeniSurec && yeniSurec != "0" && yeniSurec != surec && hizmet.CalisiyorMu(), 60, Gunluk);
            Assert.Equal(yeni.LocalDateTime, sure.BitisOku());
            System.Threading.Thread.Sleep(3000);
            Assert.False(File.Exists(gunluk));

            // Yeniden başlatma: geçici kayıt kaybolur ve hizmet kendiliğinden başlar.
            hizmet.Durdur();
            DestekTests.PowerShell($@"Remove-Item 'HKLM:\SYSTEM\CurrentControlSet\Services\{ad}\Sure'");
            hizmet.Baslat();
            Bekle(() => File.Exists(bitti), 60, Gunluk);
            Bekle(() => Gunluk().Contains("çıkış 0"), 10, Gunluk);
            Assert.Equal(1060, hizmet.SorguKodu());

            // Silinen hizmet aynı adla yeniden kurulabilir. Süresi geçmişse hemen kapatır.
            File.Delete(bitti);
            sure.Baslat(exe, betik, DateTimeOffset.Now.AddMinutes(-1));
            Bekle(() => File.Exists(bitti), 60, Gunluk);

            // Saat geri alınmış gibi: duvar saatine göre süre var, açılıştan beri geçen süreye göre doldu.
            File.Delete(bitti);
            sure.Baslat(exe, betik, yeni);
            DestekTests.PowerShell($@"Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\{ad}\Sure' BitisTik 1 -Type QWord");
            Bekle(() => File.Exists(bitti), 60, Gunluk);

            // Kapatma sürerken yeniden açılınca önce betiğin bitmesi beklenir; betik yeni hizmeti kaldıramaz.
            File.Delete(bitti);
            File.Delete(basladi);
            sure.Baslat(exe, betik, DateTimeOffset.Now.AddMinutes(-1));
            Bekle(() => File.Exists(basladi), 60, Gunluk);
            sure.Baslat(exe, betik, yeni);
            Assert.True(File.Exists(bitti));
            Assert.Equal(yeni.LocalDateTime, sure.BitisOku());
        }
        finally { hizmet.Kaldir(); }
    }
}
