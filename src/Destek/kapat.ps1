#Requires -RunAsAdministrator
param([switch]$YalnizTunel)
$ErrorActionPreference = 'Stop'
$hatalar = @()
$kok = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
try {
    if (Get-ScheduledTask -TaskPath '\' -TaskName KartOnar-SSH-Tunel -ErrorAction SilentlyContinue) {
        Stop-ScheduledTask -TaskPath '\' -TaskName KartOnar-SSH-Tunel
        Unregister-ScheduledTask -TaskPath '\' -TaskName KartOnar-SSH-Tunel -Confirm:$false
    }
} catch { $hatalar += $_.Exception.Message }
try {
    $cache = (Join-Path $kok 'cache') + '\'
    Get-Process -Name cloudflared-windows-amd64 -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.Path -and $_.Path.StartsWith($cache, [StringComparison]::OrdinalIgnoreCase)) {
            # Stop-ScheduledTask sonrasinda surec iki komut arasinda cikabilir.
            $surec = $_
            try { Stop-Process -InputObject $surec -Force }
            catch { if (!$surec.HasExited) { throw } }
        }
    }
} catch { $hatalar += $_.Exception.Message }
try {
    $adres = Join-Path $kok 'tunel.txt'
    if ((Test-Path -LiteralPath $adres) -and !((Get-Item -LiteralPath $kok -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        [IO.File]::Delete($adres)
    }
} catch { $hatalar += $_.Exception.Message }
if ($YalnizTunel) {
    if ($hatalar.Count) { throw ($hatalar -join ' / ') }
    return
}
try {
    if (Get-NetFirewallRule -Name KartOnar-SSH -ErrorAction SilentlyContinue) {
        Disable-NetFirewallRule -Name KartOnar-SSH | Out-Null
    }
    # Eski adli (DeneyapOnar) kural artik kullanilmaz; kapatmada kaldirilir.
    Get-NetFirewallRule -Name DeneyapOnar-SSH -ErrorAction SilentlyContinue | Remove-NetFirewallRule
} catch { $hatalar += $_.Exception.Message }
try {
    if (Get-Service -Name sshd -ErrorAction SilentlyContinue) {
        Set-Service -Name sshd -StartupType Manual
        Stop-Service -Name sshd -Force
    }
} catch { $hatalar += $_.Exception.Message }
if ($hatalar.Count) { throw ($hatalar -join ' / ') }
foreach ($ad in 'KartOnar-SSH-Hazirlik','DeneyapOnar-SSH-Hazirlik') {
    Get-NetFirewallRule -Name $ad -ErrorAction SilentlyContinue | Remove-NetFirewallRule
}
foreach ($ad in 'KartOnar-SSH-Acilis','KartOnar-SSH-Sure','DeneyapOnar-SSH-Acilis','DeneyapOnar-SSH-Sure') {
    if (Get-ScheduledTask -TaskName $ad -TaskPath '\' -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskPath '\' -TaskName $ad -Confirm:$false
    }
}
