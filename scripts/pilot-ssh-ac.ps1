# DeneyapOnar - kisa SSH acma betigi (exe calismayan PC'ler icin ara cozum, bkz. issue #6).
# Calistirma (yonetici PowerShell):
#   irm yusakarapinar.github.io/DeneyapOnar/ac.txt | iex
# Yaptiklari: gomulu degil, resmi Win32-OpenSSH MSI'i indirir (SHA256 dogrulanir), yalniz egitmen
# anahtariyla girisi acar, firewall'u yalniz yerel aga acar, 2 saat sonra veya yeniden baslatmada
# SSH'yi kendiliginden kapatir.
# Hemen kapatma: Stop-Service sshd; Disable-NetFirewallRule -Name DeneyapOnar-SSH

$ErrorActionPreference = 'Stop'
$MsiUrl = 'https://github.com/PowerShell/Win32-OpenSSH/releases/download/10.4.0.0p1-Preview/OpenSSH-Win64-v10.4.0.0.msi'
$MsiSha = '788d8643464a01eb63640a2fd746f9ed23d106b5a901a35f88dc8cd40e446ac9'
$AnahtarSatiri = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIJCxZjNDFnMZwXT8HB+R17YJj6X0Eis3o3vf0/3jeTy/ deneyap-egitmen'
$Sure = New-TimeSpan -Hours 2
$Adm = New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'
$Sys = New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'

$p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'PowerShell YONETICI olarak acilmali.' }

# Ogrenci C:\ProgramData\ssh'yi onceden olusturup sahibi olmussa anahtar/ayar dosyalarini degistirebilir.
$sshDir = Join-Path $env:ProgramData 'ssh'
if (Test-Path $sshDir) {
    $i = Get-Item $sshDir -Force
    if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "$sshDir bir baglanti (junction/symlink); guvenli degil, durduruldu." }
    $sahip = (Get-Acl $sshDir).GetOwner([Security.Principal.SecurityIdentifier])
    if ($sahip -ne $Adm -and $sahip -ne $Sys) { throw "$sshDir sahibi Administrators/SYSTEM degil ($sahip); guvenli degil, durduruldu." }
}

# Takilan/bekleyen Windows OpenSSH kurulumu servisi 'silinmek uzere isaretli' (1072) birakabilir.
$cap = Get-WindowsCapability -Online -Name 'OpenSSH.Server*' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($cap -and $cap.State -in 'InstallPending', 'UninstallPending') {
    throw 'Windows bekleyen bir OpenSSH kurulumunu tamamlamak icin YENIDEN BASLATILMALI. Yeniden baslatip tekrar calistirin.'
}

if (-not (Get-Service sshd -ErrorAction SilentlyContinue)) {
    Write-Host '[1/6] OpenSSH indiriliyor (6,9 MB)...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $msi = Join-Path $env:TEMP 'deneyap-openssh.msi'
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing -Uri $MsiUrl -OutFile $msi
    if ((Get-FileHash $msi -Algorithm SHA256).Hash -ne $MsiSha) { Remove-Item $msi -Force; throw 'MSI SHA256 tutmadi, kurulum yapilmadi.' }
    Write-Host '      Kuruluyor...'
    $r = Start-Process msiexec.exe -ArgumentList "/i `"$msi`" /qn /norestart" -Wait -PassThru
    Remove-Item $msi -Force -ErrorAction SilentlyContinue
    if ($r.ExitCode -eq 1618) { throw 'Windows baska bir kurulum yapiyor. Bilgisayari yeniden baslatip tekrar deneyin.' }
    if ($r.ExitCode -notin 0, 3010) { throw "msiexec cikis kodu: $($r.ExitCode)" }
} else {
    Write-Host '[1/6] sshd zaten kurulu.'
}

Write-Host '[2/6] Servis baslatiliyor...'
if ((Get-Service sshd).Status -ne 'Running') { Start-Service sshd }

Write-Host '[3/6] Egitmen anahtari yaziliyor...'
$f = Join-Path $sshDir 'administrators_authorized_keys'
Set-Content -Path $f -Encoding ascii -Value $AnahtarSatiri
$acl = New-Object Security.AccessControl.FileSecurity
$acl.SetOwner($Adm)
$acl.SetAccessRuleProtection($true, $false)
foreach ($s in $Adm, $Sys) { $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule($s, 'FullControl', 'Allow'))) }
Set-Acl -Path $f -AclObject $acl

Write-Host '[4/6] Parola ile giris kapatiliyor...'
$c = Join-Path $sshDir 'sshd_config'
$satirlar = @(Get-Content $c)
if ($satirlar -match '^#?PasswordAuthentication ') {
    $satirlar = $satirlar -replace '^#?PasswordAuthentication .*', 'PasswordAuthentication no'
} else {
    $satirlar = @('PasswordAuthentication no') + $satirlar
}
Set-Content $c -Encoding ascii -Value $satirlar

Write-Host '[5/6] Firewall yalniz yerel aga aciliyor...'
Get-NetFirewallPortFilter -Protocol TCP | Where-Object { $_.LocalPort -eq '22' } | Get-NetFirewallRule |
    Where-Object { $_.Direction -eq 'Inbound' -and $_.Name -ne 'DeneyapOnar-SSH' } | Disable-NetFirewallRule
if (-not (Get-NetFirewallRule -Name 'DeneyapOnar-SSH' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name 'DeneyapOnar-SSH' -DisplayName 'DeneyapOnar SSH' -Direction Inbound -Protocol TCP `
        -LocalPort 22 -RemoteAddress LocalSubnet -Profile Any -Action Allow | Out-Null
} else {
    Set-NetFirewallRule -Name 'DeneyapOnar-SSH' -Enabled True -RemoteAddress LocalSubnet -Profile Any
}

Write-Host '[6/6] Otomatik kapanma kuruluyor (2 saat / yeniden baslatma)...'
$kapat = 'Stop-Service sshd -Force -ErrorAction SilentlyContinue; Disable-NetFirewallRule -Name DeneyapOnar-SSH -ErrorAction SilentlyContinue; ' +
         'Unregister-ScheduledTask -TaskName DeneyapOnar-SSH-Kapat-Sure -Confirm:$false -ErrorAction SilentlyContinue; ' +
         'Unregister-ScheduledTask -TaskName DeneyapOnar-SSH-Kapat-Acilis -Confirm:$false -ErrorAction SilentlyContinue'
$enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($kapat))
$eylem = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -NonInteractive -EncodedCommand $enc"
$kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
$ayar = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
$bitis = (Get-Date).Add($Sure)
Register-ScheduledTask -TaskName 'DeneyapOnar-SSH-Kapat-Sure' -Action $eylem -Principal $kim -Settings $ayar `
    -Trigger (New-ScheduledTaskTrigger -Once -At $bitis) -Force | Out-Null
Register-ScheduledTask -TaskName 'DeneyapOnar-SSH-Kapat-Acilis' -Action $eylem -Principal $kim -Settings $ayar `
    -Trigger (New-ScheduledTaskTrigger -AtStartup) -Force | Out-Null
try { Set-Service sshd -StartupType Manual; Restart-Service sshd }
catch {
    if ("$_" -match '1072|silin|marked for delet') { throw 'sshd hizmeti silinmek uzere isaretli. Bilgisayari YENIDEN BASLATIP tekrar calistirin.' }
    throw
}

$ipler = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '169.254*' -and $_.IPAddress -ne '127.0.0.1' }).IPAddress -join ', '
Write-Host ''
Write-Host '===== EGITMENE SOYLE ====='
Write-Host ("PC        : {0}" -f $env:COMPUTERNAME)
Write-Host ("Kullanici : {0}" -f (whoami))
Write-Host ("IP        : {0}" -f $ipler)
Write-Host ("SSH       : {0}, {1:HH:mm}'e kadar acik" -f (Get-Service sshd).Status, $bitis)
