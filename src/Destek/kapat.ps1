#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$hatalar = @()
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
