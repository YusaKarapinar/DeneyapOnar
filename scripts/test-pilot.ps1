# Yalniz saf ayar islevini yukle. Hizmet, dosya ve ag ayarlarina dokunma.
$ErrorActionPreference = 'Stop'
$dosya = Join-Path $PSScriptRoot 'pilot-ssh-ac.ps1'
$hatalar = $null
$agac = [Management.Automation.Language.Parser]::ParseFile($dosya, [ref]$null, [ref]$hatalar)
if ($hatalar) { throw $hatalar[0] }
$islev = $agac.Find({
    param($dugum)
    $dugum -is [Management.Automation.Language.FunctionDefinitionAst] -and $dugum.Name -eq 'YeniSshAyari'
}, $true)
. ([scriptblock]::Create($islev.Extent.Text))

$girdi = @('Port 22', 'Match User test', ' PasswordAuthentication yes', 'AuthorizedKeysFile .ssh/keys')
$beklenen = @('PasswordAuthentication no', 'PubkeyAuthentication yes', 'AuthenticationMethods publickey',
    'AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys',
    'AllowGroups administrators "yerel grup"', 'Port 22', 'Match User test')
$sonuc = YeniSshAyari $girdi 'yerel grup'
if (($sonuc -join "`n") -cne ($beklenen -join "`n")) { throw 'SSH ayarlari uyusmuyor.' }
if (((YeniSshAyari $sonuc 'yerel grup') -join "`n") -cne ($beklenen -join "`n")) { throw 'Ikinci uygulama ayarlari degistirdi.' }
foreach ($satir in 'Include x', 'LISTENADDRESS=::', 'AuthorizedKeysCommand x', 'TrustedUserCAKeys x', 'Port 2222', 'AllowGroups x') {
    $reddedildi = $false
    try { $null = YeniSshAyari @($satir) 'administrators' } catch { $reddedildi = $true }
    if (-not $reddedildi) { throw "Ozel ayar reddedilmedi: $satir" }
}

# Pages'te irm | iex ile calisacak tek dosyayi da PS 5.1 ile ayristir.
$paket = python (Join-Path $PSScriptRoot 'pilot-paketle.py')
if ($LASTEXITCODE -ne 0) { throw 'Pilot paketi olusturulamadi.' }
$null = [Management.Automation.Language.Parser]::ParseInput(($paket -join [Environment]::NewLine), [ref]$null, [ref]$hatalar)
if ($hatalar) { throw $hatalar[0] }

# Gorev durunca islem cikabilir. Gercek gorevlere, dosyalara ve hizmetlere dokunma.
& {
    $betik = [scriptblock]::Create([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/Destek/kapat.ps1')))
    $kayit = [Collections.Generic.List[string]]::new()
    $kokYolu = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
    $sahte = [pscustomobject]@{ Path = (Join-Path $kokYolu 'cache') + '\abc\cloudflared-windows-amd64.exe'; HasExited = $true }
    function Get-ScheduledTask { param($TaskName) $TaskName }
    function Stop-ScheduledTask { param($TaskName) $kayit.Add("dur $TaskName") }
    function Unregister-ScheduledTask { param($TaskName) $kayit.Add("sil $TaskName") }
    function Get-Process { $sahte }
    function Stop-Process { param($InputObject) $kayit.Add('surec'); throw 'Surec durdurulamadi' }
    function Test-Path { $false }
    function Get-Service { }
    function Get-NetFirewallRule { param($Name) $Name }
    function Disable-NetFirewallRule { }
    function Remove-NetFirewallRule { process { $kayit.Add("kural $_") } }

    & $betik
    foreach ($beklenenKayit in 'dur KartOnar-SSH-Tunel', 'surec', 'kural KartOnar-SSH-Hazirlik',
        'sil KartOnar-SSH-Acilis', 'sil KartOnar-SSH-Sure') {
        if (!$kayit.Contains($beklenenKayit)) { throw "Kapanis eksik: $beklenenKayit" }
    }
    & $betik -YalnizTunel
    $sahte.HasExited = $false
    try { & $betik -YalnizTunel; throw 'Calisan surecin hatasi gizlendi.' }
    catch { if ($_.Exception.Message -ne 'Surec durdurulamadi') { throw } }
}

# Ilk okuma kilitli, ikinci okuma yalniz API adresi, son okuma gercek tunel.
& {
    $betik = [scriptblock]::Create([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/Destek/tunel.ps1')))
    $durum = @{ Basladi = $false; Okuma = 0 }
    function New-ScheduledTaskAction { }
    function New-ScheduledTaskPrincipal { }
    function New-ScheduledTaskSettingsSet { }
    function Register-ScheduledTask { }
    function Get-ScheduledTaskInfo { @{ NextRunTime = (Get-Date).AddHours(2) } }
    function Get-Service { @{ Status = 'Running' } }
    function Start-ScheduledTask { $durum.Basladi = $true }
    function Get-ScheduledTask { if ($durum.Basladi) { @{ State = 'Running' } } }
    function Test-Path { $durum.Basladi }
    function Get-Content {
        $durum.Okuma++
        if ($durum.Okuma -eq 1) { throw [IO.IOException]::new('Kilitli') }
        if ($durum.Okuma -eq 2) { return 'INF https://api.trycloudflare.com ' }
        return 'INF | https://ornek.trycloudflare.com |'
    }
    $adres = & $betik -Exe 'sahte.exe'
    if ($adres -ne 'https://ornek.trycloudflare.com' -or $durum.Okuma -ne 3) { throw "Hatali tunel adresi: $adres" }
}
