#Requires -RunAsAdministrator
# Pilot icin gecici SSH kurulumu. M3'teki "Uzak destek" ozelligi gelene kadar kullanilir.
# Calistirma (yonetici PowerShell):
#   irm https://raw.githubusercontent.com/YusaKarapinar/DeneyapOnar/<commit>/scripts/pilot-ssh-ac.ps1 | iex
# Kapatma:
#   Stop-Service sshd; Disable-NetFirewallRule -Name DeneyapOnar-SSH

$ErrorActionPreference = 'Stop'
$AnahtarSatiri = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIJCxZjNDFnMZwXT8HB+R17YJj6X0Eis3o3vf0/3jeTy/ deneyap-egitmen'

Write-Host '[1/6] OpenSSH Server kuruluyor (internet gerekir)...'
$cap = Get-WindowsCapability -Online -Name 'OpenSSH.Server*' | Select-Object -First 1
if ($cap.State -ne 'Installed') { Add-WindowsCapability -Online -Name $cap.Name | Out-Null }

Write-Host '[2/6] Servis ilk kez baslatiliyor (config dosyalari olussun)...'
Start-Service sshd

Write-Host '[3/6] Egitmen anahtari yaziliyor...'
$f = Join-Path $env:ProgramData 'ssh\administrators_authorized_keys'
Set-Content -Path $f -Encoding ascii -Value $AnahtarSatiri
# Turkce Windows'ta grup adlari yerellestirildigi icin SID kullanilir.
icacls $f /inheritance:r /grant '*S-1-5-32-544:F' /grant '*S-1-5-18:F' | Out-Null

Write-Host '[4/6] Parola ile giris kapatiliyor...'
$c = Join-Path $env:ProgramData 'ssh\sshd_config'
(Get-Content $c) -replace '^#?PasswordAuthentication .*', 'PasswordAuthentication no' | Set-Content $c -Encoding ascii

Write-Host '[5/6] Firewall yalniz yerel aga aciliyor...'
Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue | Disable-NetFirewallRule
if (-not (Get-NetFirewallRule -Name 'DeneyapOnar-SSH' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name 'DeneyapOnar-SSH' -DisplayName 'DeneyapOnar SSH' -Direction Inbound -Protocol TCP `
        -LocalPort 22 -RemoteAddress LocalSubnet -Profile Any -Action Allow | Out-Null
} else {
    Enable-NetFirewallRule -Name 'DeneyapOnar-SSH'
}

Write-Host '[6/6] Servis yeniden baslatiliyor (Manual: reboot sonrasi kendiliginden acilmaz)...'
Set-Service sshd -StartupType Manual
Restart-Service sshd

$ip = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.PrefixOrigin -eq 'Dhcp' -or $_.PrefixOrigin -eq 'Manual' } |
       Where-Object { $_.IPAddress -notlike '169.254*' -and $_.IPAddress -ne '127.0.0.1' } | Select-Object -First 1).IPAddress
$admin = [bool](whoami /groups | Select-String 'S-1-5-32-544')
Write-Host ''
Write-Host '===== EGITMENE SOYLE ====='
Write-Host ("Kullanici : {0}" -f (whoami))
Write-Host ("Yonetici  : {0}" -f $admin)
Write-Host ("IP        : {0}" -f $ip)
Write-Host ("sshd      : {0}" -f (Get-Service sshd).Status)
