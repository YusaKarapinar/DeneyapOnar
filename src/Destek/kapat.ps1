#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$hatalar = @()
try {
    if (Get-NetFirewallRule -Name DeneyapOnar-SSH -ErrorAction SilentlyContinue) {
        Disable-NetFirewallRule -Name DeneyapOnar-SSH | Out-Null
    }
} catch { $hatalar += $_.Exception.Message }
try {
    if (Get-Service -Name sshd -ErrorAction SilentlyContinue) {
        Set-Service -Name sshd -StartupType Manual
        Stop-Service -Name sshd -Force
    }
} catch { $hatalar += $_.Exception.Message }
if ($hatalar.Count) { throw ($hatalar -join ' / ') }
Get-NetFirewallRule -Name DeneyapOnar-SSH-Hazirlik -ErrorAction SilentlyContinue | Remove-NetFirewallRule
foreach ($ad in 'DeneyapOnar-SSH-Acilis','DeneyapOnar-SSH-Sure') {
    if (Get-ScheduledTask -TaskName $ad -TaskPath '\' -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskPath '\' -TaskName $ad -Confirm:$false
    }
}
