using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

#pragma warning disable CA1416 // Yalnız Windows'ta çalışan kod; net10 test projesi de derlediği için uyarı çıkar.

namespace KartOnar
{
    internal sealed partial class WindowsSshOrtami
    {
        private static readonly string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        private static readonly TimeSpan SureSiniri = TimeSpan.FromMinutes(10);

        private const string sureBasi = "PowerShell sureleri: ";

        /// <param name="log">Verilirse süreç başlatma, modül yükleme ve iş süresi yazılır.</param>
        /// <param name="modul">Betiğin kullandığı modüller. Zaten yüklenecektir; yükleme süresi ayrı ölçülür.</param>
        internal static string Ps(IKomut komut, string kod, Action<string> log = null, string modul = null)
        {
            var metin = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                // trap içinde yalın throw asıl hatayı "ScriptHalted" yapar; break onu korur.
                "trap { $e = $_.Exception; while ($e) { if ($e.NativeErrorCode -eq 1072) { exit 1072 }; $e = $e.InnerException }; break }; " +
                "$kartOnarBas = [long]([DateTime]::Now - [Diagnostics.Process]::GetCurrentProcess().StartTime).TotalMilliseconds; " +
                "$kartOnarSaat = [Diagnostics.Stopwatch]::StartNew(); " +
                // Yükleme hatasını burada değil, modülü kullanan komut bildirir.
                (modul == null ? "" : "Import-Module " + modul + " -ErrorAction SilentlyContinue; ") +
                "[Console]::WriteLine('" + sureBasi + "' + $kartOnarBas + ' ' + $kartOnarSaat.ElapsedMilliseconds); " + kod;
            var istek = new KomutIstegi(KomutAraci.PowerShell, ps,
                "-NoLogo -NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(metin)))
            {
                LogMetni = kod,
                SureSiniri = SureSiniri,
                CiktiyiLogla = false
            };
            var saat = Stopwatch.StartNew();
            var ham = komut.HamCalistir(istek);
            var cikti = SureyiAyir(ham.Cikti, saat.ElapsedMilliseconds, log);
            KomutPolitikasi.Uygula(istek, ham, log);
            return cikti;
        }

        /// <summary>İlk satırdaki süreleri günlüğe yazar ve betiğin kendi çıktısını döndürür.</summary>
        internal static string SureyiAyir(string cikti, long toplam, Action<string> log)
        {
            if (!cikti.StartsWith(sureBasi, StringComparison.Ordinal)) return cikti;
            var son = cikti.IndexOf('\n');
            var parcalar = (son < 0 ? cikti : cikti.Substring(0, son)).Substring(sureBasi.Length).Trim().Split(' ');
            if (parcalar.Length == 2 && long.TryParse(parcalar[0], out var baslatma) && long.TryParse(parcalar[1], out var modul))
                log?.Invoke(GunlukSatiri.Sure("PowerShell", $"başlatma {baslatma} ms", $"modül {modul} ms",
                    $"iş {Math.Max(0, toplam - baslatma - modul)} ms"));
            return son < 0 ? "" : cikti.Substring(son + 1).Trim();
        }

        internal static string GorevOrtak(string betik) =>
            @"$eylem = New-ScheduledTaskAction -Execute (Join-Path $PSHOME 'powershell.exe') -Argument '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File """ +
                betik.Replace("'", "''") + @"""'
$ayar = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$hesap = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
";

        // Yedek kapanış görevleri. kapat.ps1 aynı adları siler.
        internal const string AcilisGorevi = "KartOnar-SSH-Acilis", SureGoreviAdi = "KartOnar-SSH-Sure";

        private const string kapatArgumanlari = "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File ";

        /// <summary>Register-ScheduledTask'ın aynı ayarlarla ürettiği görev tanımı. Windows CI iki yolu karşılaştırır.</summary>
        /// <param name="bitis">Verilirse süre görevi, verilmezse açılış görevi.</param>
        internal static string KapanisGoreviXml(string betik, DateTimeOffset? bitis)
        {
            // Saat dilimi yazılır; tetikleme anı bilgisayarın diline ve biçimine bağlı değildir.
            var tetik = bitis == null ? "<BootTrigger />" : "<TimeTrigger><StartBoundary>" +
                bitis.Value.ToLocalTime().AddMinutes(SureGorevi.YedekPayiDakika)
                    .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) + "</StartBoundary></TimeTrigger>";
            var aciklama = bitis == null ? "" : "<RegistrationInfo><Description>" + SureGorevi.Aciklama(bitis.Value) +
                "</Description></RegistrationInfo>";
            return @"<Task version=""1.3"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">" + aciklama +
                "<Triggers>" + tetik + @"</Triggers>
<Principals><Principal id=""Author""><UserId>" + UzakDestek.Sistem + @"</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
<Settings>
<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
<StartWhenAvailable>true</StartWhenAvailable>
<IdleSettings><Duration>PT10M</Duration><WaitTimeout>PT1H</WaitTimeout><StopOnIdleEnd>true</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
<UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>
<RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure>
</Settings>
<Actions Context=""Author""><Exec><Command>" + SecurityElement.Escape(ps) + "</Command><Arguments>" +
                SecurityElement.Escape(kapatArgumanlari + "\"" + betik + "\"") + "</Arguments></Exec></Actions></Task>";
        }

        /// <summary>
        /// Desteğin kapatılması gereken bir tünel kalıntısı var mı? Yalnız kesin "yok" yanıtı false döndürür; diğer
        /// hatalar yukarı gider. Süren kapatma da hata verir, çünkü beklemeyi kapat.ps1 yapar.
        /// </summary>
        internal static bool TunelIziBul(string kok)
        {
            var kilit = Path.Combine(kok, KapatmaKilidi.Dosya);
            Yollar.BaglantiEngelle(kilit);
            KapatmaKilidi.Bekle(kilit, TimeSpan.Zero);
            var hizmetKodu = new WindowsHizmeti(UzakDestek.TunelAdi, TimeSpan.FromMinutes(1)).SorguKodu();
            if (hizmetKodu != 1060) return true;
            // Yola bakılmaz: başka klasördeki cloudflared yalnız betiği çalıştırır, betik yolu kendi denetler.
            var surecler = Process.GetProcessesByName("cloudflared-windows-amd64");
            foreach (var surec in surecler) surec.Dispose();
            if (surecler.Length > 0) return true;
            // File.Exists okuma hatasında da false döndürür.
            try
            {
                File.GetAttributes(Path.Combine(kok, "tunel.txt"));
                return true;
            }
            catch (FileNotFoundException) { }
            dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            zamanlayici.Connect();
            return GorevVar(zamanlayici.GetFolder(@"\"), UzakDestek.TunelAdi);
        }

        private static bool GorevVar(dynamic klasor, string ad)
        {
            try
            {
                klasor.GetTask(ad);
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (COMException hata) when (hata.ErrorCode == unchecked((int)0x80070002)) { return false; }
        }

        /// <summary>
        /// Eski adları PowerShell başlatmadan arar. Yalnız kesin "yok" yanıtı false döndürür; diğer hatalar yukarı gider.
        /// Yerel güvenlik duvarı kuralı kayıt defterinde kendi adıyla durur.
        /// </summary>
        internal static bool EskiAdBul()
        {
            using (var kurallar = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules"))
            {
                if (kurallar == null) throw new IOException("Güvenlik duvarı kuralları okunamadı.");
                foreach (var ad in new[] { "DeneyapOnar-SSH", "DeneyapOnar-SSH-Hazirlik" })
                    if (kurallar.GetValue(ad) != null) return true;
            }
            dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            zamanlayici.Connect();
            var kok = zamanlayici.GetFolder(@"\");
            foreach (var ad in new[] { "DeneyapOnar-SSH-Acilis", "DeneyapOnar-SSH-Sure" })
                if (GorevVar(kok, ad)) return true;
            return false;
        }

        internal static string GecisBetigi(string betik)
        {
            using (var akim = typeof(WindowsSshOrtami).Assembly.GetManifestResourceStream("ad-gecisi.ps1"))
            using (var okuyucu = new StreamReader(akim))
                return GorevOrtak(betik) + okuyucu.ReadToEnd();
        }

        private const string engel = "KartOnar-SSH-Hazirlik";

        internal const string HazirlikEngeliKoyBetigi = "Get-NetFirewallRule -Name " + engel + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule; " +
            "New-NetFirewallRule -Name " + engel + " -DisplayName " + engel +
            " -Action Block -Direction Inbound -Protocol TCP -LocalPort 22 -Profile Any | Out-Null";

        // Kural başına filtre sorgusu yavaştır. Filtreler tek sorguda alınır ve kurallarla
        // InstanceID üzerinden eşleşir. İki sorgu da varsayılan ilke deposunu okur.
        internal const string PortFiltreleriBetigi = @"
$filtreler = @{}
Get-NetFirewallPortFilter | ForEach-Object {
    # Yinelenen kimlikte hangi filtrenin kurala ait oldugu bilinmez; bos deger tekil sorguya dusurur.
    if ($filtreler.ContainsKey($_.InstanceID)) { $filtreler[$_.InstanceID] = $null }
    else { $filtreler[$_.InstanceID] = $_ }
}";

        internal const string YerelAgKuraliniAyarlaBetigi = PortFiltreleriBetigi + @"
Get-NetFirewallRule -Direction Inbound -Action Allow -Enabled True | Where-Object {
    $f = $filtreler[$_.InstanceID]
    if (!$f) { $f = $_ | Get-NetFirewallPortFilter }
    $f.Protocol -in 'TCP','6','Any' -and $f.LocalPort -contains '22'
} | Disable-NetFirewallRule | Out-Null
Get-NetFirewallRule -Name KartOnar-SSH -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -Name KartOnar-SSH -DisplayName 'KartOnar SSH' -Direction Inbound -Action Allow -Profile Any -Protocol TCP -LocalPort 22 -RemoteAddress LocalSubnet | Out-Null";

        internal const string YerelAgiDogrulaVeEngeliKaldirBetigi = @"
if ((Get-Service sshd).Status -ne 'Running') { throw 'sshd baslatilamadi' }
if (Get-NetFirewallProfile -PolicyStore ActiveStore | Where-Object Enabled -ne 'True') { throw 'Windows Guvenlik Duvari kapali' }
$kural = Get-NetFirewallRule -Name KartOnar-SSH -PolicyStore ActiveStore
if ($kural.Enabled -ne 'True' -or ($kural | Get-NetFirewallAddressFilter).RemoteAddress -notcontains 'LocalSubnet') {
    throw 'Yerel ag kurali dogrulanamadi'
}
Remove-NetFirewallRule -Name " + engel;
    }
}
