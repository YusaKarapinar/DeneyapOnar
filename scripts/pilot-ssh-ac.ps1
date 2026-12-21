# KartOnar - kisa SSH acma betigi (exe calismayan PC'ler icin ara cozum, bkz. issue #6).
# Calistirma (yonetici PowerShell):
#   irm https://yusakarapinar.github.io/KartOnar/ac.txt | iex
# Yaptiklari: resmi Win32-OpenSSH MSI'i indirir (SHA256 dogrulanir), yalniz egitmen anahtariyla
# girisi acar, firewall'u yalniz yerel aga acar, 2 saat sonra veya yeniden baslatmada SSH'yi
# kendiliginden kapatir. Hazirlik hatasinda SSH'yi kapatmayi dener.
# Istege bagli: .\pilot-ssh-ac.ps1 -Tunel -Protokol http2
# Hemen kapatma: Start-ScheduledTask -TaskName KartOnar-SSH-Sure
param([switch]$Tunel, [ValidateSet('auto','http2')][string]$Protokol = 'auto', [switch]$AdresDondur)

& {
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$MsiUrl = 'https://github.com/PowerShell/Win32-OpenSSH/releases/download/10.4.0.0p1-Preview/OpenSSH-Win64-v10.4.0.0.msi'
$MsiSha = '788d8643464a01eb63640a2fd746f9ed23d106b5a901a35f88dc8cd40e446ac9'
$AnahtarSatiri = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIJCxZjNDFnMZwXT8HB+R17YJj6X0Eis3o3vf0/3jeTy/ kartonar-egitmen'
$TunelUrl = 'https://github.com/cloudflare/cloudflared/releases/download/2026.12.2/cloudflared-windows-amd64.exe'
$TunelSha = '6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264'
# Pages, ac.txt icinde ortak betikleri metin olarak gomuyor.
$kapat = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\Destek\kapat.ps1'))
$tunelBetigi = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\Destek\tunel.ps1'))
$yerelBetigi = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\Destek\yerel.ps1'))
$Sure = New-TimeSpan -Hours 2
$Adm = New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'
$Sys = New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'
$Ps = Join-Path $PSHOME 'powershell.exe'
# Gorev adlari KartOnar.exe (M3) ile ayni; exe bu gorevleri gorur ve temizler.
$GorevSure = 'KartOnar-SSH-Sure'
$GorevAcilis = 'KartOnar-SSH-Acilis'
$Engel = 'KartOnar-SSH-Hazirlik'

function PaketIndir($Paket, $Hedef, $Url, $Sha) {
    if (& ([scriptblock]::Create($yerelBetigi)) -Paket $Paket -Hedef $Hedef -Sha $Sha) {
        Write-Host '      Yerel agdan alindi.'
        return
    }
    [IO.File]::Delete($Hedef)
    Write-Host '      GitHub indiriliyor...'
    Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $Hedef -TimeoutSec 600
    if ((Get-FileHash -LiteralPath $Hedef -Algorithm SHA256).Hash -ne $Sha) {
        [IO.File]::Delete($Hedef)
        throw "$Paket SHA256 tutmadi."
    }
}

function TunelDene($Exe, $Protokol, $AdresDondur) {
    $secenekler = @($Protokol)
    if ($AdresDondur -and $Protokol -eq 'auto') { $secenekler += 'http2' }
    foreach ($secenek in $secenekler) {
        Write-Host "Tunel aciliyor ($secenek)..."
        try {
            $sonuc = & ([scriptblock]::Create($tunelBetigi)) -Exe $Exe -Protokol $secenek
            if ($sonuc -is [string] -and $sonuc -cmatch '^https://((?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com)\z') { return $sonuc }
            throw 'Gecersiz tunel adresi.'
        } catch {
            if ($secenek -eq $secenekler[-1]) { throw }
            Write-Warning "Tunel acilamadi: $_"
            & ([scriptblock]::Create($kapat)) -YalnizTunel
        }
    }
}

function YeniSshAyari([string[]]$satirlar, [string]$grup) {
    if ($grup -cnotmatch '\A[\p{L}\p{M}\p{N} _-]+\z') { throw 'Gecersiz yonetici grubu.' }
    $izin = 'AllowGroups administrators'
    if ($grup -cne 'administrators') { $izin += ' "' + $grup + '"' }
    'PasswordAuthentication no'
    'PubkeyAuthentication yes'
    'AuthenticationMethods publickey'
    'AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys'
    $izin
    foreach ($satir in $satirlar) {
        $komut = ($satir.TrimStart() -split '[\s=]+', 2)[0].ToLowerInvariant()
        if ($komut -in 'listenaddress', 'include', 'authorizedkeyscommand', 'trustedusercakeys') {
            throw "Ozel SSH ayari degistirilemiyor: $komut"
        }
        if ($komut -eq 'allowgroups') {
            if (-not [string]::Equals($satir, $izin, [StringComparison]::Ordinal)) { throw 'Ozel SSH grup kisitlamasi bulundu.' }
            continue
        }
        if ($komut -eq 'port' -and $satir -notmatch '^\s*Port\s+22\s*(#.*)?$') { throw 'SSH portu 22 olmalidir.' }
        if ($komut -in 'passwordauthentication', 'pubkeyauthentication', 'authenticationmethods', 'authorizedkeysfile') { continue }
        $satir
    }
}

function Bag([string]$yol) {
    $i = Get-Item -LiteralPath $yol -Force -ErrorAction SilentlyContinue
    return ($i -and ($i.Attributes -band [IO.FileAttributes]::ReparsePoint))
}
function KorumaliYol([string]$yol, [switch]$Dosya) {
    if (Bag $yol) { throw "Baglantili dizin: $yol" }
    if (!(Test-Path -LiteralPath $yol)) {
        if ($Dosya) { throw "Dosya bulunamadi: $yol" }
        $izin = New-Object Security.AccessControl.DirectorySecurity
        $izin.SetOwner($Adm)
        $izin.SetAccessRuleProtection($true, $false)
        foreach ($sid in $Adm, $Sys) {
            $izin.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($sid, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow'))
        }
        [IO.Directory]::CreateDirectory($yol, $izin) | Out-Null
    }
    $izin = Get-Acl -LiteralPath $yol
    $tanim = [Security.AccessControl.RawSecurityDescriptor]::new($izin.GetSecurityDescriptorBinaryForm(), 0)
    if ($null -eq $tanim.DiscretionaryAcl) { throw "DACL yok: $yol" }
    $kimlik = [Security.Principal.WindowsIdentity]::GetCurrent()
    try { $ben = $kimlik.User } finally { $kimlik.Dispose() }
    if ($izin.GetOwner([Security.Principal.SecurityIdentifier]) -notin $Adm, $Sys, $ben) { throw "Guvenilmeyen sahip: $yol" }
    foreach ($k in $izin.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
        if ($k.AccessControlType -eq 'Allow' -and $k.IdentityReference -notin $Adm, $Sys -and ([int]$k.FileSystemRights -band 0x500D0156)) {
            throw "Guvenilmeyen yazma izni: $yol"
        }
    }
}

$p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'PowerShell YONETICI olarak acilmali.' }

# Ogrenci C:\ProgramData\ssh'yi onceden olusturup sahibi olmussa anahtar/ayar dosyalarini degistirebilir.
$sshDir = Join-Path $env:ProgramData 'ssh'
if (Bag $sshDir) { throw "$sshDir bir baglanti (junction/symlink); guvenli degil, durduruldu." }
if (Get-Item -LiteralPath $sshDir -Force -ErrorAction SilentlyContinue) {
    $dacl = Get-Acl -LiteralPath $sshDir
    $sahip = $dacl.GetOwner([Security.Principal.SecurityIdentifier])
    if ($sahip -ne $Adm -and $sahip -ne $Sys) { throw "$sshDir sahibi Administrators/SYSTEM degil ($sahip); guvenli degil, durduruldu." }
    $yaz = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
    foreach ($k in $dacl.Access) {
        $sid = $k.IdentityReference.Translate([Security.Principal.SecurityIdentifier])
        if ($k.AccessControlType -eq 'Allow' -and $sid -ne $Adm -and $sid -ne $Sys -and ($k.FileSystemRights -band $yaz)) {
            throw "$sshDir uzerinde $sid yazma/silme hakkina sahip; guvenli degil, durduruldu."
        }
    }
    foreach ($d in 'administrators_authorized_keys', 'sshd_config') {
        if (Bag (Join-Path $sshDir $d)) { throw "$d bir baglanti; guvenli degil, durduruldu." }
    }
}

# Takilan/bekleyen Windows OpenSSH kurulumu servisi 'silinmek uzere isaretli' (1072) birakabilir.
$cap = Get-WindowsCapability -Online -Name 'OpenSSH.Server*' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($cap -and $cap.State -in 'InstallPending', 'UninstallPending') {
    throw 'Windows bekleyen bir OpenSSH kurulumunu tamamlamak icin YENIDEN BASLATILMALI. Yeniden baslatip tekrar calistirin.'
}

# Onceki tunel, yerel guvenlik duvari engelini loopback uzerinden asmasin.
& ([scriptblock]::Create($kapat)) -YalnizTunel

# Hazirlik bitene kadar TCP 22 kapali: sshd varsayilan (parolali) ayarla dinlerken disaridan erisilemez.
Remove-NetFirewallRule -Name $Engel -ErrorAction SilentlyContinue
New-NetFirewallRule -Name $Engel -DisplayName 'KartOnar SSH hazirlik engeli' -Direction Inbound -Protocol TCP `
    -LocalPort 22 -Profile Any -Action Block | Out-Null
try {
    if (-not (Get-Service sshd -ErrorAction SilentlyContinue)) {
        Write-Host '[1/6] OpenSSH indiriliyor (6,9 MB)...'
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $msi = Join-Path $env:TEMP "kartonar-$([guid]::NewGuid()).msi"
        PaketIndir msi $msi $MsiUrl $MsiSha
        Write-Host '      Kuruluyor...'
        $r = Start-Process msiexec.exe -ArgumentList "/i `"$msi`" /qn /norestart" -Wait -PassThru
        if ($r.ExitCode -eq 1618) { Remove-Item $msi -Force -ErrorAction SilentlyContinue; throw 'Windows baska bir kurulum yapiyor. Bilgisayari yeniden baslatip tekrar deneyin.' }
        if ($r.ExitCode -notin 0, 3010) { Remove-Item $msi -Force -ErrorAction SilentlyContinue; throw "msiexec cikis kodu: $($r.ExitCode)" }
        if (-not (Get-Service sshd -ErrorAction SilentlyContinue)) {
            Write-Host '      sshd hizmeti eksik, MSI yeniden kuruluyor...'
            $r2 = Start-Process msiexec.exe -ArgumentList "/fa `"$msi`" /qn /norestart" -Wait -PassThru
            if (-not (Get-Service sshd -ErrorAction SilentlyContinue)) {
                Start-Process msiexec.exe -ArgumentList "/x `"$msi`" /qn /norestart" -Wait | Out-Null
                $r2 = Start-Process msiexec.exe -ArgumentList "/i `"$msi`" /qn /norestart" -Wait -PassThru
            }
            if ($r2.ExitCode -notin 0, 3010) { Remove-Item $msi -Force -ErrorAction SilentlyContinue; throw "msiexec onarim cikis kodu: $($r2.ExitCode)" }
        }
        Remove-Item $msi -Force -ErrorAction SilentlyContinue
    } else {
        Write-Host '[1/6] sshd zaten kurulu.'
    }

    Write-Host '[2/6] Servis hazirlaniyor...'
    $svc = Get-CimInstance Win32_Service -Filter "Name='sshd'"
    if (-not $svc -or -not $svc.PathName) { throw 'sshd hizmeti kurulumdan sonra da bulunamadi. Bilgisayari yeniden baslatip tekrar deneyin.' }
    $sshdExe = ($svc.PathName -replace '^"?([^"]+?\.exe)"?.*$', '$1')
    $c = Join-Path $sshDir 'sshd_config'
    if (-not (Test-Path -LiteralPath $c)) {
        if ((Get-Service sshd).Status -ne 'Running') { Start-Service sshd }   # ilk baslatma sshd_config'i uretir
        Start-Sleep -Seconds 2
        if (-not (Test-Path -LiteralPath $c)) { throw 'sshd_config olusmadi.' }
    }
    Write-Host "      Servis: $sshdExe"

    $grup = $Adm.Translate([Security.Principal.NTAccount]).Value.Split('\')[-1].ToLowerInvariant()
    $yeni = YeniSshAyari ([IO.File]::ReadAllLines($c)) $grup

    Write-Host '[3/6] Egitmen anahtari yaziliyor...'
    $f = Join-Path $sshDir 'administrators_authorized_keys'
    Set-Content -LiteralPath $f -Encoding ascii -Value $AnahtarSatiri
    $acl = New-Object Security.AccessControl.FileSecurity
    $acl.SetOwner($Adm)
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($s in $Adm, $Sys) { $acl.AddAccessRule((New-Object Security.AccessControl.FileSystemAccessRule($s, 'FullControl', 'Allow'))) }
    Set-Acl -LiteralPath $f -AclObject $acl

    Write-Host '[4/6] Yalniz anahtarla giris ayarlaniyor...'
    $aday = "$c.kartonar-aday"
    [IO.File]::WriteAllLines($aday, [string[]]$yeni, (New-Object Text.UTF8Encoding $false))
    try {
        # PS 5.1: 'Stop' altinda yerel exe'nin stderr'i sonlandirici hataya donusur; karari cikis kodu verir.
        $ErrorActionPreference = 'Continue'
        $t = & $sshdExe -t -f $aday 2>&1
        $kod = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        if ($kod -ne 0) { throw "sshd_config dogrulanamadi: $t" }
        Copy-Item -LiteralPath $c -Destination "$c.kartonar-yedek" -Force
        Move-Item -LiteralPath $aday -Destination $c -Force
    } finally {
        $ErrorActionPreference = 'Stop'
        Remove-Item -LiteralPath $aday -Force -ErrorAction SilentlyContinue
    }

    Write-Host '[5/6] Firewall yalniz yerel aga aciliyor...'
    # Eski adli (DeneyapOnar) kurallar ve gorevler artik kullanilmaz.
    foreach ($ad in 'DeneyapOnar-SSH', 'DeneyapOnar-SSH-Hazirlik') { Remove-NetFirewallRule -Name $ad -ErrorAction SilentlyContinue }
    foreach ($ad in 'DeneyapOnar-SSH-Sure', 'DeneyapOnar-SSH-Acilis') { Unregister-ScheduledTask -TaskName $ad -Confirm:$false -ErrorAction SilentlyContinue }
    Get-NetFirewallPortFilter -Protocol TCP | Where-Object { $_.LocalPort -eq '22' } | Get-NetFirewallRule |
        Where-Object { $_.Direction -eq 'Inbound' -and $_.Action -eq 'Allow' -and $_.Name -ne 'KartOnar-SSH' } | Disable-NetFirewallRule
    Remove-NetFirewallRule -Name 'KartOnar-SSH' -ErrorAction SilentlyContinue
    New-NetFirewallRule -Name 'KartOnar-SSH' -DisplayName 'KartOnar SSH' -Direction Inbound -Protocol TCP `
        -LocalPort 22 -RemoteAddress LocalSubnet -Profile Any -Action Allow | Out-Null

    Write-Host '[6/6] Otomatik kapanma kuruluyor (2 saat / yeniden baslatma)...'
    $enc = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($kapat))
    $eylem = New-ScheduledTaskAction -Execute $Ps -Argument "-NoProfile -NonInteractive -EncodedCommand $enc"
    $kim = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
    $ayar = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    $bitis = (Get-Date).Add($Sure)
    Register-ScheduledTask -TaskName $GorevSure -Action $eylem -Principal $kim -Settings $ayar `
        -Trigger (New-ScheduledTaskTrigger -Once -At $bitis) -Force | Out-Null
    Register-ScheduledTask -TaskName $GorevAcilis -Action $eylem -Principal $kim -Settings $ayar `
        -Trigger (New-ScheduledTaskTrigger -AtStartup) -Force | Out-Null
    try {
        Set-Service sshd -StartupType Manual
        if ((Get-Service sshd).Status -eq 'Running') { Restart-Service sshd -Force } else { Start-Service sshd }
    } catch {
        if ("$_" -match '1072|silin|marked for delet') { throw 'sshd hizmeti silinmek uzere isaretli. Bilgisayari YENIDEN BASLATIP tekrar calistirin.' }
        throw
    }
    Remove-NetFirewallRule -Name $Engel -ErrorAction SilentlyContinue
} catch {
    $ilkHata = $_
    if (!$AdresDondur) {
        Write-Host ''
        Write-Host "HATA: $ilkHata" -ForegroundColor Red
    }
    try {
        & ([scriptblock]::Create($kapat))
        Write-Host 'SSH kapali birakildi.' -ForegroundColor Red
    } catch {
        Write-Warning "SSH kapatilamadi. Port 22 engeli yerinde birakildi. Hata: $_" -WarningAction Continue
    }
    if ($AdresDondur) { throw $ilkHata }
    return
}

if ($Tunel) {
    try {
        $kok = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
        $cache = Join-Path $kok 'cache'
        $dizin = Join-Path $cache $TunelSha
        $logs = Join-Path $kok 'logs'
        foreach ($yol in $kok, $cache, $dizin, $logs) { KorumaliYol $yol }
        $exe = Join-Path $dizin 'cloudflared-windows-amd64.exe'
        $adres = Join-Path $kok 'tunel.txt'
        foreach ($yol in $exe, $adres, (Join-Path $logs 'tunel.log')) {
            if (Bag $yol) { throw "Baglantili dosya: $yol" }
        }
        if (!(Test-Path -LiteralPath $exe)) {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            $gecici = "$exe.$([guid]::NewGuid()).part"
            try {
                Write-Host 'cloudflared indiriliyor (56 MB)...'
                PaketIndir tunel $gecici $TunelUrl $TunelSha
                [IO.File]::Move($gecici, $exe)
            } finally { [IO.File]::Delete($gecici) }
        }
        KorumaliYol $exe -Dosya
        if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $TunelSha) { throw 'Tunel SHA256 tutmadi.' }
        [IO.File]::Delete($adres)
        $url = TunelDene $exe $Protokol $AdresDondur
        [IO.File]::WriteAllText($adres, $url, [Text.Encoding]::ASCII)
        if ($AdresDondur) { return $url }
        Write-Host "Tunel     : $url"
    } catch {
        Write-Warning "Yerel ag SSH acik, tunel acilamadi: $_"
        try { & ([scriptblock]::Create($kapat)) -YalnizTunel }
        catch { Write-Warning "KartOnar-SSH-Tunel temizlenemedi: $_" }
    }
}

$ipler = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '169.254*' -and $_.IPAddress -ne '127.0.0.1' }).IPAddress -join ', '
Write-Host ''
Write-Host '===== EGITMENE SOYLE ====='
Write-Host ("PC        : {0}" -f $env:COMPUTERNAME)
Write-Host ("Kullanici : {0}" -f (whoami))
Write-Host ("IP        : {0}" -f $ipler)
Write-Host ("SSH       : {0}, {1:HH:mm}'e kadar acik" -f (Get-Service sshd).Status, $bitis)
}
