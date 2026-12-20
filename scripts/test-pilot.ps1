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
