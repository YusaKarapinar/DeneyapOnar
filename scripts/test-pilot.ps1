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

# Log kutusu paketinin butun dillerdeki testlerle ortak ornekleri.
$ornekler = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../tests/Sozlesme/log-paketi.json')) | ConvertFrom-Json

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

# Pilotun gercek kurulum hata blogunu sahte SSH hatasiyla calistir.
$kurulum = $agac.Find({
    param($dugum)
    $dugum -is [Management.Automation.Language.CatchClauseAst] -and
        $dugum.Extent.Text.Contains('SSH kapali birakildi.')
}, $true)
if (!$kurulum) { throw 'SSH hata blogu bulunamadi.' }
$sahteKurulum = [scriptblock]::Create("try { throw 'SSH kurulum hatasi' } " + $kurulum.Extent.Text)

# Gorev durunca islem cikabilir. Gercek gorevlere, dosyalara ve hizmetlere dokunma.
& {
    $betik = [scriptblock]::Create([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/Destek/kapat.ps1')))
    $kayit = [Collections.Generic.List[string]]::new()
    $kokYolu = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
    $sahte = [pscustomobject]@{ Path = (Join-Path $kokYolu 'cache') + '\abc\cloudflared-windows-amd64.exe'; HasExited = $true }
    function Get-ScheduledTask {
        [CmdletBinding()] param($TaskPath, $TaskName)
        foreach ($ad in $TaskName) { [pscustomobject]@{ TaskName = $ad } }
    }
    function Stop-ScheduledTask {
        [CmdletBinding()] param([Parameter(ValueFromPipeline)]$InputObject)
        process { $kayit.Add("dur $($InputObject.TaskName)") }
    }
    function Unregister-ScheduledTask {
        [CmdletBinding()] param([Parameter(ValueFromPipeline)]$InputObject, $Confirm)
        process { $kayit.Add("sil $($InputObject.TaskName)") }
    }
    function Get-Process { $sahte }
    function Stop-Process { param($InputObject) $kayit.Add('surec'); throw 'Surec durdurulamadi' }
    function Test-Path { $false }
    function Get-Service {
        [pscustomobject]@{ Status = 'Running' } | Add-Member ScriptMethod WaitForStatus { } -PassThru
    }
    function sc.exe {
        $kayit.Add("sc $args")
        $global:LASTEXITCODE = $scKodu
    }
    $scKodu = 0
    function Set-Service {
        param($Name, $StartupType)
        $kayit.Add("$Name $StartupType")
        if ($turHatasi) { throw 'Tur hatasi' }
    }
    function Stop-Service {
        param($Name)
        $kayit.Add("dur $Name")
        if ($durmaHatasi) { throw 'Durdurma hatasi' }
    }
    function Get-NetFirewallRule {
        [CmdletBinding()] param($Name)
        foreach ($ad in $Name) {
            if ($ad -like 'DeneyapOnar*') { Write-Error "$ad yok" -Category ObjectNotFound }
            else { [pscustomobject]@{ Name = $ad } }
        }
        if ($sorguHatasi) { Write-Error 'Sorgu hatasi' -Category ConnectionError }
    }
    function Disable-NetFirewallRule {
        [CmdletBinding()] param([Parameter(ValueFromPipeline)]$InputObject)
        process {
            $kayit.Add("kapali $($InputObject.Name)")
            if ($kuralHatasi) { throw 'Kural hatasi' }
        }
    }
    function Remove-NetFirewallRule {
        [CmdletBinding()] param([Parameter(ValueFromPipeline)]$InputObject)
        process { $kayit.Add("kural $($InputObject.Name)") }
    }

    $Engel = 'KartOnar-SSH-Hazirlik'
    $kapat = $betik.ToString()
    foreach ($durmaHatasi in $true, $false) {
        $AdresDondur = $false
        $kayit.Clear()
        $ekran = (& $sahteKurulum 3>&1 6>&1) -join ' '
        if (!$ekran.Contains('SSH kurulum hatasi') -or !$kayit.Contains('sshd Manual') -or
            !$kayit.Contains('dur sshd')) { throw "Eksik kapatma: $ekran" }
        if ($durmaHatasi) {
            if ($kayit.Contains("kural $Engel") -or $ekran.Contains('SSH kapali birakildi.') -or
                !$ekran.Contains('SSH kapatilamadi. Port 22 engeli yerinde birakildi. Hata: Durdurma hatasi')) {
                throw "Kapatma hatasi yanlis islendi: $ekran"
            }
        } elseif (!$kayit.Contains("kural $Engel") -or !$ekran.Contains('SSH kapali birakildi.')) {
            throw "Kapanis bildirilmedi: $ekran"
        }
        $AdresDondur = $true
        $kayit.Clear()
        try { & $sahteKurulum 3>$null 6>$null; throw 'Ilk hata gizlendi.' }
        catch { if ($_.Exception.Message -ne 'SSH kurulum hatasi') { throw } }
        if (!$kayit.Contains('dur sshd') -or $kayit.Contains("kural $Engel") -eq $durmaHatasi) {
            throw 'AdresDondur kipinde kapatma hatali.'
        }
    }
    $durmaHatasi = $false
    $kayit.Clear()

    & $betik
    foreach ($beklenenKayit in 'dur KartOnar-SSH-Tunel', 'surec', 'kural KartOnar-SSH-Hazirlik',
        'sil KartOnar-SSH-Acilis', 'sil KartOnar-SSH-Sure', 'sc delete KartOnar-SSH-Tunel') {
        if (!$kayit.Contains($beklenenKayit)) { throw "Kapanis eksik: $beklenenKayit" }
    }
    $sira = @('dur KartOnar-SSH-Tunel', 'kapali KartOnar-SSH', 'dur sshd', "kural $Engel", 'sil KartOnar-SSH-Sure',
        'dur KartOnar-SSH-Destek', 'sc delete KartOnar-SSH-Destek' |
        ForEach-Object { $kayit.IndexOf($_) })
    if ($sira -contains -1 -or ($sira -join ',') -ne (($sira | Sort-Object) -join ',')) { throw "Kapanis sirasi bozuk: $kayit" }

    # Hangi bolum hata verirse versin sshd durdurulur; engel ve yeniden deneyecek gorevler kalir.
    foreach ($durum in @('sorguHatasi', 'Sorgu hatasi'), @('kuralHatasi', 'Kural hatasi'), @('turHatasi', 'Tur hatasi')) {
        $kayit.Clear()
        Set-Variable $durum[0] $true
        $mesaj = ''
        try { & $betik } catch { $mesaj = $_.Exception.Message }
        Set-Variable $durum[0] $false
        if ($mesaj -ne $durum[1] -or !$kayit.Contains('kapali KartOnar-SSH') -or !$kayit.Contains('dur sshd') -or
            $kayit.Contains("kural $Engel") -or $kayit.Contains('sil KartOnar-SSH-Sure') -or
            $kayit.Contains('dur KartOnar-SSH-Destek')) {
            throw "Kapatma hatasi yanlis islendi ($($durum[0])): $mesaj / $kayit"
        }
    }
    # Tunel hizmeti silinemezse engel, gorevler ve sure hizmeti kalir. Zaten silinen hizmet hata degildir.
    foreach ($scKodu in 5, 1060, 1072) {
        $kayit.Clear()
        $mesaj = ''
        try { & $betik } catch { $mesaj = $_.Exception.Message }
        if (($mesaj -like '*Kod 5') -ne ($scKodu -eq 5) -or
            $kayit.Contains('dur KartOnar-SSH-Destek') -eq ($scKodu -eq 5)) { throw "Hizmet silme hatasi yanlis islendi: $scKodu / $mesaj" }
    }
    $scKodu = 0
    $kayit.Clear()
    & $betik -YalnizTunel
    if ($kayit.Contains('dur KartOnar-SSH-Destek')) { throw 'YalnizTunel sure hizmetini durdurdu.' }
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
    $ekran = & $betik -Exe 'sahte.exe' 6>&1
    $adres = @($ekran | Where-Object { $_ -is [string] })[0]
    if ($adres -ne 'https://ornek.trycloudflare.com' -or $durum.Okuma -ne 3) { throw "Hatali tunel adresi: $adres" }
    $sureSatiri = '^Tunel sureleri: kayit \d+[.,]\d sn, baslatma \d+[.,]\d sn, gunluk \d+[.,]\d sn, adres \d+[.,]\d sn$'
    if (!($ekran | Where-Object { "$_" -match $sureSatiri })) { throw "Tunel sureleri eksik: $ekran" }

    # Ortak orneklerdeki gecersiz adres atlanir, sonraki okumadaki gecerli adres bulunur.
    $siradaki = [Collections.Generic.Queue[string]]::new()
    function Get-Content { 'INF | ' + $siradaki.Dequeue() + ' |' }
    foreach ($gecerli in $ornekler.tuneller.gecerli) {
        $durum.Basladi = $false
        $siradaki.Clear()
        $siradaki.Enqueue($gecerli)
        $adres = & $betik -Exe 'sahte.exe' 6>$null
        if ($adres -cne $gecerli) { throw "Gecerli tunel adresi bulunamadi: $gecerli" }
    }
    # Gunlukte satir sonu adresin parcasi degildir.
    $durum.Basladi = $false
    $siradaki.Clear()
    $gecersizler = @($ornekler.tuneller.gecersiz | Where-Object { $_ -notmatch '\s' })
    foreach ($gecersiz in $gecersizler) { $siradaki.Enqueue($gecersiz) }
    $siradaki.Enqueue($gecerli)
    $adres = & $betik -Exe 'sahte.exe' 6>$null
    if ($adres -cne $gecerli -or $siradaki.Count) { throw "Gecersiz tunel adresi kabul edildi: $adres" }

    # Gorev silinmisse de asil hata zaman asimidir. Yalniz bekleme siniri kisaltilir.
    $metin = $betik.ToString()
    if (!$metin.Contains('TotalSeconds -lt 60')) { throw 'Tunel bekleme siniri bulunamadi.' }
    $kisa = [scriptblock]::Create($metin.Replace('TotalSeconds -lt 60', 'TotalSeconds -lt 1'))
    function Get-ScheduledTask { }
    function Test-Path { $false }
    $mesaj = ''
    try { $null = & $kisa -Exe 'sahte.exe' } catch { $mesaj = $_.Exception.Message }
    if ($mesaj -notmatch '^60 saniyede tunel adresi alinamadi\. Gorev: bulunamadi, sonuc: yok, kayit .* gunluk: olusmadi$') {
        throw "Zaman asimi hatasi gizlendi: $mesaj"
    }
}

# Pages kisayolunu ag ve SSH olmadan calistir.
& {
    $betik = [scriptblock]::Create([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'tunel-kod.ps1')))
    $denemeIslevi = $agac.Find({
        param($dugum)
        $dugum -is [Management.Automation.Language.FunctionDefinitionAst] -and $dugum.Name -eq 'TunelDene'
    }, $true)
    . ([scriptblock]::Create($denemeIslevi.Extent.Text))
    $kapat = 'param([switch]$YalnizTunel)'
    $tunelBetigi = @'
param($Exe, $Protokol)
$denemeler.Add($Protokol)
if ($Protokol -eq 'auto') { return $durum.Ilk }
return 'https://ornek.trycloudflare.com'
'@
    $denemeler = [Collections.Generic.List[string]]::new()
    $durum = @{ Ilk = 'https://ornek.trycloudflare.com.evil'; Post = 0; Hata = $false; Kod = 'K7M2QX' }
    function whoami { 'pc\ogrenci' }
    function Invoke-RestMethod {
        param($Uri, $Method, $ContentType, $Body, $TimeoutSec)
        if ($Uri -eq 'https://yusakarapinar.github.io/KartOnar/ac.txt') {
            if ($durum.Dogrudan) { return '$durum.Ilk' }
            return @'
param([switch]$Tunel, $Protokol, [switch]$AdresDondur)
if (!$Tunel -or !$AdresDondur) { throw 'Eksik parametre' }
Write-Host 'Kuruluyor...'
if ($durum.SshHata) { $denemeler.Add($Protokol); & $sahteKurulum; return }
if ($durum.IndirmeHata) { $durum.Indirme++; return }
TunelDene 'sahte.exe' $Protokol $AdresDondur
'@
        }
        $durum.Post++
        $durum.Paket = [Text.Encoding]::UTF8.GetString($Body) | ConvertFrom-Json
        if ($durum.Hata) { throw 'Ag yok' }
        if ($Uri -ne 'https://kartonar-log.nisa5403.workers.dev/log' -or $Method -ne 'Post' -or
            $ContentType -ne 'application/json') { throw 'Hatali istek' }
        return @{ kod = $durum.Kod }
    }
    $ekran = (& $betik 6>&1) -join ' '
    if ($ekran -notmatch 'Kuruluyor' -or $ekran -notmatch 'K7M2QX' -or ($denemeler -join ',') -ne 'auto,http2' -or $durum.Post -ne 1 -or
        !$durum.Paket.log.Contains('"ogrenci@ornek.trycloudflare.com"') -or
        $durum.Paket.log -cnotlike "TUNEL https://ornek.trycloudflare.com`nSSH *`nKULLANICI pc\ogrenci") {
        throw "Kod veya tunel hatali: $ekran"
    }
    $durum.Ilk = 'https://ilk.trycloudflare.com'
    $durum.Hata = $true
    $ekran = (& $betik 3>&1 6>&1) -join ' '
    if ($denemeler.Count -ne 3 -or $ekran -notmatch 'Kod alinamadi' -or !$ekran.Contains($durum.Ilk)) {
        throw "Kod yokken adres gosterilmedi: $ekran"
    }
    $durum.Hata = $false
    foreach ($etiket in 'api', '-a', 'a-', ('a' * 64)) {
        $denemeler.Clear()
        $durum.Ilk = "https://$etiket.trycloudflare.com"
        & $betik 6>$null
        if (($denemeler -join ',') -ne 'auto,http2') { throw "Gecersiz adres kabul edildi: $etiket" }
    }
    # Adresi once pilot, sonra kisayol denetler. Ikisi de ortak orneklere uyar.
    foreach ($tur in 'gecerli', 'gecersiz') {
        foreach ($adres in $ornekler.tuneller.$tur) {
            $durum.Ilk = $adres
            $denemeler.Clear()
            & $betik 6>$null
            $beklenenDeneme = if ($tur -eq 'gecerli') { 'auto' } else { 'auto,http2' }
            if (($denemeler -join ',') -ne $beklenenDeneme) { throw "Pilot tunel adresini yanlis degerlendirdi: $adres" }
            $durum.Dogrudan = $true
            $kabul = $true
            try { & $betik 6>$null }
            catch {
                if ($_.Exception.Message -notlike 'Tunel acilamadi.*') { throw }
                $kabul = $false
            }
            $durum.Dogrudan = $false
            if ($kabul -ne ($tur -eq 'gecerli')) { throw "Kisayol tunel adresini yanlis degerlendirdi: $adres" }
        }
    }
    $durum.Ilk = $ornekler.tuneller.gecerli[0]
    foreach ($tur in 'gecerli', 'gecersiz', 'yalnizKutuDuzeltir') {
        foreach ($kod in $ornekler.kodlar.$tur) {
            $durum.Kod = $kod
            $ekran = (& $betik 3>&1 6>&1) -join ' '
            if ($ekran.Contains('Kod alinamadi') -eq ($tur -eq 'gecerli')) { throw "Destek kodu yanlis degerlendirildi: $kod" }
        }
    }
    $durum.Kod = 'K7M2QX'

    # Kisayolun gonderdigi paket ornekle ayni alanlari ve degerleri tasir.
    function Duzle($paket) {
        ($paket.PSObject.Properties | Sort-Object Name |
            ForEach-Object { $_.Name + '=' + (ConvertTo-Json $_.Value -Compress) }) -join "`n"
    }
    $uretilenler = @($ornekler.paketler | Where-Object { $_.uretici -eq 'tunel-kod.ps1' })
    if (!$uretilenler) { throw 'PowerShell paketi ornegi bulunamadi.' }
    $eskiAd = $env:COMPUTERNAME
    try {
        foreach ($ornek in $uretilenler) {
            function whoami { $ornek.girdi.hesap }
            $env:COMPUTERNAME = $ornek.paket.bilgisayar
            $durum.Ilk = $ornek.girdi.adres
            & $betik 6>$null
            if ((Duzle $durum.Paket) -cne (Duzle $ornek.paket)) { throw "Paket ornekten farkli: $(Duzle $durum.Paket)" }
        }
    } finally { $env:COMPUTERNAME = $eskiAd }

    $denemeler.Clear()
    $durum.IndirmeHata = $true
    $durum.Indirme = 0
    try { & $betik 6>$null; throw 'Indirme hatasi gizlendi.' }
    catch { if ($_.Exception.Message -notlike 'Tunel acilamadi.*') { throw } }
    if ($durum.Indirme -ne 1 -or $denemeler.Count) { throw 'Indirme tekrarlandi.' }
    $durum.IndirmeHata = $false
    $durum.SshHata = $true
    $once = $durum.Post
    try { & $betik 6>$null; throw 'SSH hatasi gizlendi.' }
    catch { if ($_.Exception.Message -ne 'SSH kurulum hatasi') { throw } }
    if (($denemeler -join ',') -ne 'auto' -or $durum.Post -ne $once) {
        throw 'SSH hatasindan sonra tekrar denendi veya kod istendi.'
    }
}

& {
    $yerel = Join-Path $PSScriptRoot '../src/Destek/yerel.ps1'
    $kok = [Management.Automation.Language.Parser]::ParseFile($yerel, [ref]$null, [ref]$hatalar)
    $kontrol = $kok.Find({
        param($dugum)
        $dugum -is [Management.Automation.Language.FunctionDefinitionAst] -and $dugum.Name -eq 'GecerliYanit'
    }, $true)
    . ([scriptblock]::Create($kontrol.Extent.Text))
    $veri = [Text.Encoding]::ASCII.GetBytes('KartOnar/1!')
    foreach ($ip in '10.1.2.3', '172.16.0.1', '172.31.0.1', '192.168.1.2') {
        $uc = [Net.IPEndPoint]::new([Net.IPAddress]::Parse($ip), 42842)
        if (!(GecerliYanit $uc $veri)) { throw "Ozel adres reddedildi: $ip" }
        if (GecerliYanit $uc ($veri + 0)) { throw 'Uzun yanit kabul edildi.' }
        $uc.Port = 80
        if (GecerliYanit $uc $veri) { throw 'Yanlis port kabul edildi.' }
    }
    foreach ($ip in '127.0.0.1', '169.254.169.254', '172.15.0.1', '172.32.0.1', '8.8.8.8', '::1') {
        $uc = [Net.IPEndPoint]::new([Net.IPAddress]::Parse($ip), 42842)
        if (GecerliYanit $uc $veri) { throw "Gecersiz adres kabul edildi: $ip" }
    }
}
