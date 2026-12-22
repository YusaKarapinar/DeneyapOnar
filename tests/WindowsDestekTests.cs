using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using KartOnar;
using Xunit;

// Bu testler gerçek Windows bileşenlerini kullanır ve başka sistemlerde erken döner.
public class WindowsDestekTests
{
    // Hizmet, kural ve görev oluşturan testler yalnız atılabilir GitHub Actions makinesinde çalışır.
    private static bool AtilabilirWindows =>
        OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

    private sealed class GercekKomut : IKomut
    {
        public KomutSonucu Son;

        public KomutSonucu HamCalistir(KomutIstegi istek)
        {
            using var surec = Process.Start(new ProcessStartInfo(istek.Exe, istek.Arguman)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            var hata = surec.StandardError.ReadToEndAsync();
            var cikti = surec.StandardOutput.ReadToEnd();
            surec.WaitForExit();
            return Son = new KomutSonucu(surec.ExitCode, cikti.Trim(), hata.Result.Trim());
        }

        public KomutSonucu Calistir(KomutIstegi istek) => KomutPolitikasi.Uygula(istek, HamCalistir(istek), null);
    }

    [Fact]
    public void PsSarmalayicisiAsilHatayiVe1072KodunuKorur()
    {
        if (!OperatingSystem.IsWindows()) return;
        var komut = new GercekKomut();
        Assert.Equal("tamam", WindowsSshOrtami.Ps(komut, "'tamam'"));

        var hata = Assert.Throws<InvalidOperationException>(() => WindowsSshOrtami.Ps(komut, "throw 'x'"));
        Assert.NotEqual(0, komut.Son.Kod);
        Assert.Equal("Çıkış " + komut.Son.Kod + " • x", hata.Message.Split('\r', '\n')[0]);

        foreach (var kod in new[]
        {
            "throw [ComponentModel.Win32Exception]::new(1072)",
            "throw [InvalidOperationException]::new('dis', [ComponentModel.Win32Exception]::new(1072))"
        })
        {
            hata = Assert.Throws<InvalidOperationException>(() => WindowsSshOrtami.Ps(komut, kod));
            Assert.Equal(1072, komut.Son.Kod);
            Assert.Equal(UzakDestek.BekleyenKurulum, hata.Message);
        }
    }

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

    private const string HizmetKaynagi = @"
$kaynak = @'
using System.ServiceProcess;
public class Sahte : ServiceBase {
    static void Main(string[] a) { Run(new Sahte { ServiceName = a[0] }); }
    // Iki saniyelik denetimin ara durumu hata saymadigini gosterir.
    protected override void OnStart(string[] a) { System.Threading.Thread.Sleep(3000); }
    protected override void OnStop() { System.Threading.Thread.Sleep(3000); }
}
'@
Add-Type -TypeDefinition $kaynak -ReferencedAssemblies System.ServiceProcess -OutputType ConsoleApplication -OutputAssembly $exe
";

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

    // Gerçek kurallar, görevler ve hizmetle, betiği pilottaki gibi SYSTEM görevinden çalıştırır.
    [Fact]
    public void KapatmaBetigiSystemGoreviyleErisimiKapatirVeYinelenebilir()
    {
        if (!AtilabilirWindows) return;
        using var akim = typeof(WindowsDestekTests).Assembly.GetManifestResourceStream("kapat.ps1");
        using var okuyucu = new StreamReader(akim);
        var yol = Path.Combine(Path.GetTempPath(), "kapat-" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(yol, okuyucu.ReadToEnd());
        var satirlar = DestekTests.PowerShell($@"
$betik = '{yol}'
$exe = [IO.Path]::ChangeExtension($betik, '.exe')
if (!(Get-Service sshd -ErrorAction SilentlyContinue)) {{
" + HizmetKaynagi + $@"
    New-Service sshd -BinaryPathName ('""' + $exe + '"" sshd') -StartupType Automatic | Out-Null
}}
Set-Service sshd -StartupType Automatic
Start-Service sshd
$kok = Join-Path $env:ProgramData 'KartOnar'
[IO.Directory]::CreateDirectory($kok) | Out-Null
[IO.File]::WriteAllText((Join-Path $kok 'tunel.txt'), 'https://ornek.trycloudflare.com')
# Eski adlardan yalniz biri var: bulunamayan adlar kapatmayi bozmamali.
foreach ($ad in 'KartOnar-SSH', 'DeneyapOnar-SSH', 'KartOnar-SSH-Hazirlik') {{
    New-NetFirewallRule -Name $ad -DisplayName $ad -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow | Out-Null
}}
$kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes([IO.File]::ReadAllText($betik)))
$kapat = New-ScheduledTaskAction -Execute (Join-Path $PSHOME 'powershell.exe') -Argument ""-NoProfile -NonInteractive -EncodedCommand $enc""
$bekle = New-ScheduledTaskAction -Execute 'ping.exe' -Argument '-t 127.0.0.1'
Register-ScheduledTask -TaskName KartOnar-SSH-Tunel -Action $bekle -Principal $kim | Out-Null
Register-ScheduledTask -TaskName KartOnar-SSH-Acilis -Action $kapat -Principal $kim | Out-Null
Register-ScheduledTask -TaskName KartOnar-SSH-Sure -Action $kapat -Principal $kim | Out-Null
Start-ScheduledTask -TaskName KartOnar-SSH-Tunel
Start-ScheduledTask -TaskName KartOnar-SSH-Sure
function Kalan {{ @(Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -like 'KartOnar-SSH*').TaskName }}
$saat = [Diagnostics.Stopwatch]::StartNew()
while ((Kalan) -and $saat.Elapsed.TotalSeconds -lt 120) {{ Start-Sleep -Milliseconds 500 }}
'gorev ' + ((Kalan) -join ',')
Get-NetFirewallRule | Where-Object Name -match '^(KartOnar|DeneyapOnar)-SSH' | ForEach-Object {{ ""kural $($_.Name) $($_.Enabled)"" }}
$h = Get-Service sshd
""sshd $($h.Status) $($h.StartType)""
'adres ' + (Test-Path (Join-Path $kok 'tunel.txt'))
# Kapali destek yeniden kapatilabilir; bulunamayan gorevler hata sayilmaz.
foreach ($ek in @(), @('-YalnizTunel')) {{
    $cikti = & (Join-Path $PSHOME 'powershell.exe') -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $betik @ek
    ""kod $LASTEXITCODE $($cikti -replace '\d+[.,]\d', 'N')""
}}
Remove-NetFirewallRule -Name KartOnar-SSH
Remove-Item -LiteralPath $betik");
        Assert.Equal(new[]
        {
            "gorev ", "kural KartOnar-SSH False", "sshd Stopped Manual", "adres False",
            "kod 0 Kapatma sureleri: tunel N sn, kural N sn, sshd N sn, engel N sn, gorevler N sn",
            "kod 0 Kapatma sureleri: tunel N sn"
        }, satirlar);
    }
}
