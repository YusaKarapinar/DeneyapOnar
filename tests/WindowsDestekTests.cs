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
        var sureler = new System.Collections.Generic.List<string>();
        Assert.Equal("True", WindowsSshOrtami.Ps(komut, "[bool](Get-Module NetSecurity) -and [bool](Get-Module ScheduledTasks)",
            sureler.Add, "NetSecurity, ScheduledTasks"));
        Assert.Matches(@"^Süre • PowerShell • başlatma \d+ ms, modül \d+ ms, iş \d+ ms$", Assert.Single(sureler));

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

    private static byte[] Kaynak(string ad)
    {
        using var akim = typeof(WindowsDestekTests).Assembly.GetManifestResourceStream(ad);
        using var bellek = new MemoryStream();
        akim.CopyTo(bellek);
        return bellek.ToArray();
    }

    private static void Bekle(Func<bool> kosul, int saniye, Func<string> ayrinti)
    {
        var saat = Stopwatch.StartNew();
        while (!kosul())
        {
            Assert.True(saat.Elapsed.TotalSeconds < saniye, "Süre aşıldı. " + ayrinti());
            System.Threading.Thread.Sleep(200);
        }
    }

    private static string HizmetSureci(string ad) =>
        DestekTests.PowerShell($"(Get-CimInstance Win32_Service -Filter \"Name='{ad}'\").ProcessId").Single();

    // Süre hizmetinin gerçek programını ve verilen kapatma betiğini boş bir dizine koyar.
    private static (string Dizin, string Exe, string Betik) SureDosyalari(byte[] betik)
    {
        var dizin = Path.Combine(Path.GetTempPath(), "kartonar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dizin, "logs"));
        var exe = Path.Combine(dizin, "KartOnar-Destek.exe");
        File.WriteAllBytes(exe, Kaynak("KartOnar-Destek.exe"));
        var yol = Path.Combine(dizin, "kapat.ps1");
        File.WriteAllBytes(yol, betik);
        return (dizin, exe, yol);
    }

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
        var sure = new SureHizmeti(ad);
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
            Bekle(() => hizmet.CalisiyorMu() && HizmetSureci(ad) != surec, 60, Gunluk);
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

    // Tünel yerine, adresini günlüğe yazan sahte cloudflared hizmeti çalışır. Diğer her şey gerçektir.
    [Fact]
    public void SureDoluncaTunelVeSshHizmetleGorevBeklemedenKapanir()
    {
        if (!AtilabilirWindows) return;
        var (dizin, exe, betik) = SureDosyalari(Kaynak("kapat.ps1"));
        var kok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KartOnar");
        var cache = Path.Combine(kok, "cache", "test");
        var cloudflared = Path.Combine(cache, "cloudflared-windows-amd64.exe");
        var tunelGunlugu = Path.Combine(dizin, "tunel.log");
        var gunluk = Path.Combine(dizin, "logs", "destek-hizmeti.log");
        string Gunluk() => File.Exists(gunluk) ? File.ReadAllText(gunluk) : "günlük yok";
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(kok, "tunel.txt"), "https://ornek.trycloudflare.com");
        DestekTests.PowerShell($@"
$exe = '{Path.Combine(dizin, "sshd.exe")}'
" + HizmetKaynagi + $@"
if (!(Get-Service sshd -ErrorAction SilentlyContinue)) {{
    New-Service sshd -BinaryPathName ('""' + $exe + '"" sshd') -StartupType Automatic | Out-Null
}}
Start-Service sshd
$tunel = @'
using System.IO;
using System.ServiceProcess;
public class SahteTunel : ServiceBase {{
    static string[] arg;
    static void Main(string[] a) {{ arg = a; Run(new SahteTunel()); }}
    protected override void OnStart(string[] a) {{
        if (arg[0] == ""dur"") new System.Threading.Thread(() => {{ System.Threading.Thread.Sleep(500); System.Environment.Exit(1); }}).Start();
        else File.WriteAllText(arg[0], ""INF | https://bir-iki.trycloudflare.com |"");
    }}
}}
'@
Add-Type -TypeDefinition $tunel -ReferencedAssemblies System.ServiceProcess -OutputType ConsoleApplication -OutputAssembly '{cloudflared}'
foreach ($ad in 'KartOnar-SSH', 'KartOnar-SSH-Hazirlik') {{
    New-NetFirewallRule -Name $ad -DisplayName $ad -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow | Out-Null
}}
$kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$bos = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument '/c exit 0'
# Tunel gorevi eski surumden kalmistir. Hicbir gorev tetiklenmez.
foreach ($ad in 'KartOnar-SSH-Tunel', 'KartOnar-SSH-Acilis', 'KartOnar-SSH-Sure') {{
    Register-ScheduledTask -TaskName $ad -Action $bos -Principal $kim | Out-Null
}}");
        var sure = new SureHizmeti(UzakDestek.SureHizmetiAdi);
        var tunel = new TunelHizmeti(UzakDestek.TunelAdi);
        var komut = $"\"{cloudflared}\" \"{tunelGunlugu}\"";
        var log = new System.Collections.Generic.List<string>();
        string TunelAc(string satir, Action denetle) =>
            tunel.Baslat(satir, tunelGunlugu, TimeSpan.FromSeconds(30), denetle, log.Add);
        try
        {
            sure.Baslat(exe, betik, DateTimeOffset.Now.AddHours(2));
            // Süre dolmuşsa tünel hiç başlamaz.
            Assert.Equal("doldu", Assert.Throws<TimeoutException>(() =>
                TunelAc(komut, () => throw new TimeoutException("doldu"))).Message);
            Assert.False(tunel.CalisiyorMu());
            // Adres vermeden ölen program sınırın dolmasını bekletmez.
            Assert.Contains("adres almadan durdu", Assert.Throws<InvalidOperationException>(() =>
                TunelAc($"\"{cloudflared}\" dur", () => { })).Message);

            Assert.Equal("https://bir-iki.trycloudflare.com", TunelAc(komut, () => { }));
            Assert.StartsWith(GunlukSatiri.TunelSureleriBasi, Assert.Single(log));
            Assert.True(tunel.CalisiyorMu());

            // Tünel süreci ölünce yeniden başlamaz; süre hizmeti ve SSH çalışmayı sürdürür.
            DestekTests.PowerShell($"Stop-Process -Id {HizmetSureci(UzakDestek.TunelAdi)} -Force");
            Bekle(() => !tunel.CalisiyorMu(), 30, Gunluk);
            Assert.NotNull(sure.BitisOku());
            Assert.True(new WindowsHizmeti("sshd", TimeSpan.FromMinutes(1)).CalisiyorMu());

            TunelAc(komut, () => { });
            // Yalnız tünel kapatılınca süre hizmeti kalır.
            DestekTests.PowerShell($"& '{betik}' -YalnizTunel");
            Assert.Equal(1060, new WindowsHizmeti(UzakDestek.TunelAdi, TimeSpan.FromMinutes(1)).SorguKodu());
            Assert.NotNull(sure.BitisOku());

            TunelAc(komut, () => { });
            // Başka bir kapatma sürerken betik sırasını bekler.
            var sshd = new WindowsHizmeti("sshd", TimeSpan.FromMinutes(1));
            var kilit = Path.Combine(kok, KapatmaKilidi.Dosya);
            using (new FileStream(kilit, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                sure.Baslat(exe, betik, DateTimeOffset.Now);
                Bekle(() => Gunluk().Contains("Kapatma başladı"), 30, Gunluk);
                System.Threading.Thread.Sleep(5000);
                Assert.True(tunel.CalisiyorMu());
                Assert.True(sshd.CalisiyorMu());
            }
            // Betik kilidi süre hizmetini kaldırana kadar bırakmaz.
            Bekle(() => !sshd.CalisiyorMu(), 60, Gunluk);
            KapatmaKilidi.Bekle(kilit, TimeSpan.FromMinutes(1));
            Assert.Null(sure.BitisOku());
            Bekle(() => Gunluk().Contains("Kapatma bitti"), 120, Gunluk);
            Assert.Contains("çıkış 0", Gunluk());
            Assert.Contains("Kapatma sureleri: ", Gunluk());
            Assert.Equal(new[] { "kural KartOnar-SSH False", "sshd Stopped", "adres False" }, DestekTests.PowerShell($@"
Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -like 'KartOnar-SSH*' | ForEach-Object {{ ""gorev $($_.TaskName)"" }}
Get-Service | Where-Object Name -like 'KartOnar-SSH*' | ForEach-Object {{ ""hizmet $($_.Name)"" }}
Get-NetFirewallRule | Where-Object Name -like 'KartOnar-SSH*' | ForEach-Object {{ ""kural $($_.Name) $($_.Enabled)"" }}
""sshd $((Get-Service sshd).Status)""
'adres ' + (Test-Path '{Path.Combine(kok, "tunel.txt")}')
Remove-NetFirewallRule -Name KartOnar-SSH"));
        }
        finally
        {
            new WindowsHizmeti(UzakDestek.TunelAdi, TimeSpan.FromMinutes(1)).Kaldir();
            new WindowsHizmeti(UzakDestek.SureHizmetiAdi, TimeSpan.FromMinutes(1)).Kaldir();
        }
    }

    [Fact]
    public void SureGorevindenGercekBitisOkunur()
    {
        if (!OperatingSystem.IsWindows() || !AtilabilirWindows) return;
        var bitis = DateTimeOffset.Now.AddHours(1);
        dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
        zamanlayici.Connect();
        try
        {
            DestekTests.PowerShell(WindowsSshOrtami.KapanisGorevleriBetigi(@"C:\yok\kapat.ps1", bitis));
            Assert.Equal((DateTime?)bitis.LocalDateTime, (DateTime?)WindowsSshOrtami.GorevBitisi(zamanlayici));
        }
        finally
        {
            DestekTests.PowerShell("Get-ScheduledTask -TaskPath '\\' -TaskName KartOnar-SSH-Acilis, KartOnar-SSH-Sure -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false");
        }
        Assert.Null((DateTime?)WindowsSshOrtami.GorevBitisi(zamanlayici));
    }

    [Fact]
    public void EskiAdGecisiYokkenSifirSureDolmuskenSifirDisiCikar()
    {
        if (!AtilabilirWindows) return;
        const string temizle = @"
Get-NetFirewallRule | Where-Object Name -match '^(KartOnar|DeneyapOnar)-SSH' | Remove-NetFirewallRule
Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -match '^(KartOnar|DeneyapOnar)-SSH' | Unregister-ScheduledTask -Confirm:$false
exit 0";
        const string gorev = @"
$eylem = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument '/c exit 0'
$kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
";
        var betik = WindowsSshOrtami.GecisBetigi(@"C:\yok\kapat.ps1");
        var komut = new GercekKomut();
        DestekTests.PowerShell(temizle);
        try
        {
            Assert.False(WindowsSshOrtami.EskiAdBul());
            WindowsSshOrtami.Ps(komut, betik);
            Assert.Equal(0, komut.Son.Kod);
            // Açık çıkış kodu olmadan son sorgunun "bulunamadı" sonucu 1 döndürür (#110).
            Assert.Throws<InvalidOperationException>(() => WindowsSshOrtami.Ps(komut, betik.Substring(0, betik.LastIndexOf("exit 0", StringComparison.Ordinal))));
            Assert.Equal(1, komut.Son.Kod);

            // Yalnız kural, sonra yalnız görev: ikisi de ön denetimde bulunur ve yeni ada geçer.
            DestekTests.PowerShell("New-NetFirewallRule -Name DeneyapOnar-SSH -DisplayName eski -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow | Out-Null");
            Assert.True(WindowsSshOrtami.EskiAdBul());
            WindowsSshOrtami.Ps(komut, betik);
            Assert.False(WindowsSshOrtami.EskiAdBul());
            DestekTests.PowerShell(gorev + "Register-ScheduledTask -TaskName DeneyapOnar-SSH-Acilis -Trigger (New-ScheduledTaskTrigger -AtStartup) -Action $eylem -Principal $kim | Out-Null");
            Assert.True(WindowsSshOrtami.EskiAdBul());
            WindowsSshOrtami.Ps(komut, betik);
            Assert.False(WindowsSshOrtami.EskiAdBul());
            Assert.Equal(new[] { "KartOnar-SSH", "KartOnar-SSH-Acilis" }, DestekTests.PowerShell(@"
(Get-NetFirewallRule | Where-Object Name -match '^(KartOnar|DeneyapOnar)-SSH').Name
(Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -match '^(KartOnar|DeneyapOnar)-SSH').TaskName"));

            DestekTests.PowerShell(gorev + "Register-ScheduledTask -TaskName DeneyapOnar-SSH-Sure -Trigger (New-ScheduledTaskTrigger -Once -At (Get-Date).AddHours(-1)) -Action $eylem -Principal $kim | Out-Null");
            Assert.True(WindowsSshOrtami.EskiAdBul());
            var hata = Assert.Throws<InvalidOperationException>(() => WindowsSshOrtami.Ps(komut, betik));
            Assert.NotEqual(0, komut.Son.Kod);
            Assert.Contains("Eski destek suresi dolmus", hata.Message);
        }
        finally { DestekTests.PowerShell(temizle); }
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
            "kod 0 Kapatma sureleri: bekleme N sn, tunel N sn, kural N sn, sshd N sn, engel N sn, gorevler N sn, hizmet N sn",
            "kod 0 Kapatma sureleri: bekleme N sn, tunel N sn"
        }, satirlar);
    }
}
