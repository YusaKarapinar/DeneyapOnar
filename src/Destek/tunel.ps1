param([string]$Exe, [ValidateSet('auto','http2')][string]$Protokol = 'auto')
$ErrorActionPreference = 'Stop'
$kok = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
$log = Join-Path $kok 'logs\tunel.log'
$ad = 'KartOnar-SSH-Tunel'
$eylem = New-ScheduledTaskAction -Execute $Exe -Argument ('tunnel --no-autoupdate --url ssh://127.0.0.1:22 --logfile "' + $log + '" --protocol ' + $Protokol)
$kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$ayar = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Hours 6) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
if (Get-ScheduledTask -TaskPath '\' -TaskName $ad -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskPath '\' -TaskName $ad
    Unregister-ScheduledTask -TaskPath '\' -TaskName $ad -Confirm:$false
}
if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
$kayit = [Diagnostics.Stopwatch]::StartNew()
Register-ScheduledTask -TaskPath '\' -TaskName $ad -Action $eylem -Principal $kim -Settings $ayar | Out-Null
$kayit.Stop()
$son = (Get-ScheduledTaskInfo -TaskPath '\' -TaskName KartOnar-SSH-Sure).NextRunTime
if ($son -le (Get-Date) -or (Get-Service sshd).Status -ne 'Running') { throw 'SSH suresi doldu.' }
$baslatma = [Diagnostics.Stopwatch]::StartNew()
Start-ScheduledTask -TaskPath '\' -TaskName $ad
$baslatma.Stop()
$gorevSuresi = 'kayit {0:0.0} sn, baslatma {1:0.0} sn' -f $kayit.Elapsed.TotalSeconds, $baslatma.Elapsed.TotalSeconds
$saat = [Diagnostics.Stopwatch]::StartNew()
$program = $null
# Program bazen gec basliyor; 20 saniyelik sinir pilotta yetmedi. Neden henuz bilinmiyor.
while ($saat.Elapsed.TotalSeconds -lt 60) {
    Start-Sleep -Milliseconds 250
    if (!(Test-Path -LiteralPath $log)) { continue }
    if ($null -eq $program) { $program = $saat.Elapsed.TotalSeconds }
    try { $metin = Get-Content -LiteralPath $log -Raw }
    catch [IO.IOException] { continue }
    if ($metin -cmatch '(?<!\S)https://(?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com(?!\S)' -and
        (Get-ScheduledTask -TaskPath '\' -TaskName $ad).State -eq 'Running') {
        $adres = $Matches[0]
        Write-Host ('Tunel sureleri: {0}, gunluk {1:0.0} sn, adres {2:0.0} sn' -f $gorevSuresi, $program, $saat.Elapsed.TotalSeconds)
        return $adres
    }
}
# Gorev bu arada silinmis olabilir; ayrintilarin okunamamasi asil hatayi gizlemesin.
$gorevDurumu = 'bulunamadi'
$sonuc = 'yok'
try {
    $gorev = Get-ScheduledTask -TaskPath '\' -TaskName $ad -ErrorAction SilentlyContinue
    if ($gorev) {
        $gorevDurumu = $gorev.State
        $sonuc = ($gorev | Get-ScheduledTaskInfo -ErrorAction Stop).LastTaskResult
    }
} catch { $sonuc = 'okunamadi' }
$gunluk = if ($null -eq $program) { 'olusmadi' } else { '{0:0.0} sn' -f $program }
throw "60 saniyede tunel adresi alinamadi. Gorev: $gorevDurumu, sonuc: $sonuc, $gorevSuresi, gunluk: $gunluk"
