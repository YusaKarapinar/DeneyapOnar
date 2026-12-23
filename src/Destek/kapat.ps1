#Requires -RunAsAdministrator
param([switch]$YalnizTunel, [switch]$Dene)
$ErrorActionPreference = 'Stop'
$hatalar = @()
$sureler = [Collections.Generic.List[string]]::new()
$saat = [Diagnostics.Stopwatch]::StartNew()
$kok = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'KartOnar'
# Ad bulunamamasi hata degildir. Baska bir sorgu hatasi acik kalan erisimi gizleyebilir.
function Denetle($Sorgu) {
    foreach ($h in $Sorgu) { if ($h.CategoryInfo.Category -ne 'ObjectNotFound') { throw $h } }
}
function Olc($Ad) {
    $sureler.Add(('{0} {1:0.0} sn' -f $Ad, $saat.Elapsed.TotalSeconds))
    $saat.Restart()
}
# Betik SYSTEM olarak calisir; sc.exe PATH'teki baska bir klasorden alinmasin.
$env:Path = [Environment]::SystemDirectory + ';' + $env:Path
# 1060: hizmet yok, 1072: zaten siliniyor. PS 5.1'de Remove-Service yoktur.
function HizmetSil($Ad) {
    & sc.exe delete $Ad | Out-Null
    if ($LASTEXITCODE -notin 0, 1060, 1072) { throw "$Ad hizmeti silinemedi. Kod $LASTEXITCODE" }
}
# Sure satiri yalniz bilgidir; yazilamamasi kapatmayi bozmaz.
function Bitir($Hatalar) {
    if ($kilit) { $kilit.Dispose() }
    try { Write-Host ('Kapatma sureleri: ' + ($sureler -join ', ')) } catch { }
    if ($Hatalar.Count) { throw ($Hatalar -join ' / ') }
}
# Uygulama destegi acmadan once betigin bu bilgisayarda calisabildigini sinar. Buraya kadar hicbir sey degismez.
if ($Dene) { return }
# Hizmet, gorev ve uygulama ayni anda kapatabilir; betikler sirayla calisir. Uygulama da acilisin sonunda bu kilidi bekler.
# Kilit alinamazsa (dizin yok veya baglanti, bir dakika doldu) kapatma yine yapilir.
function BaglantiMi($Yol) {
    # GetAttributes baglantiyi izlemez.
    try { return [bool]([IO.File]::GetAttributes($Yol) -band [IO.FileAttributes]::ReparsePoint) } catch { return $false }
}
$kilit = $null
$kilitYolu = Join-Path $kok 'kapat.kilit'
while (!$kilit -and !(BaglantiMi $kok) -and !(BaglantiMi $kilitYolu)) {
    try { $kilit = [IO.File]::Open($kilitYolu, 'OpenOrCreate', 'ReadWrite', 'None') }
    catch {
        # 0x80070020: dosya baska bir surecte acik.
        if ($_.Exception.GetBaseException().HResult -ne -2147024864 -or $saat.Elapsed.TotalSeconds -ge 60) { break }
        Start-Sleep -Milliseconds 200
    }
}
Olc 'bekleme'
try {
    $sorgu = $null
    $gorev = Get-ScheduledTask -TaskPath '\' -TaskName KartOnar-SSH-Tunel -ErrorAction SilentlyContinue -ErrorVariable sorgu
    Denetle $sorgu
    if ($gorev) {
        $gorev | Stop-ScheduledTask -ErrorAction Stop
        $gorev | Unregister-ScheduledTask -Confirm:$false -ErrorAction Stop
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
    # Tunel hizmeti yukarida sureciyle birlikte durdu. Kibar durdurma acik baglantilari 30 saniye bekletirdi.
    $sorgu = $null
    $hizmet = Get-Service -Name KartOnar-SSH-Tunel -ErrorAction SilentlyContinue -ErrorVariable sorgu
    Denetle $sorgu
    if ($hizmet) {
        try { $hizmet.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(10)) }
        finally { HizmetSil 'KartOnar-SSH-Tunel' }
    }
} catch { $hatalar += $_.Exception.Message }
try {
    $adres = Join-Path $kok 'tunel.txt'
    if ((Test-Path -LiteralPath $adres) -and !((Get-Item -LiteralPath $kok -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        [IO.File]::Delete($adres)
    }
} catch { $hatalar += $_.Exception.Message }
Olc 'tunel'
if ($YalnizTunel) {
    Bitir $hatalar
    return
}
# Her ad sorgusu butun kurallari tarar. Dort ad tek sorguda alinir, islemler bulunan nesneyle yapilir.
$kurallar = @()
try {
    $sorgu = $null
    $kurallar = @(Get-NetFirewallRule -Name KartOnar-SSH, DeneyapOnar-SSH, KartOnar-SSH-Hazirlik, DeneyapOnar-SSH-Hazirlik `
        -ErrorAction SilentlyContinue -ErrorVariable sorgu)
    Denetle $sorgu
} catch { $hatalar += $_.Exception.Message }
foreach ($k in $kurallar) {
    try {
        if ($k.Name -eq 'KartOnar-SSH') { $k | Disable-NetFirewallRule -ErrorAction Stop | Out-Null }
        # Eski adli (DeneyapOnar) kural artik kullanilmaz; kapatmada kaldirilir.
        if ($k.Name -eq 'DeneyapOnar-SSH') { $k | Remove-NetFirewallRule -ErrorAction Stop }
    } catch { $hatalar += $_.Exception.Message }
}
Olc 'kural'
try {
    $sorgu = $null
    $hizmet = Get-Service -Name sshd -ErrorAction SilentlyContinue -ErrorVariable sorgu
    Denetle $sorgu
    if ($hizmet) {
        # Baslangic turu degismese de hizmet durdurulur.
        try { Set-Service -Name sshd -StartupType Manual } catch { $hatalar += $_.Exception.Message }
        Stop-Service -Name sshd -Force
    }
} catch { $hatalar += $_.Exception.Message }
Olc 'sshd'
# Kapanis tamamlanmadiysa TCP 22 engeli ve yeniden deneyecek gorevler yerinde kalir.
if ($hatalar.Count) { Bitir $hatalar }
foreach ($k in $kurallar) {
    try {
        if ($k.Name -in 'KartOnar-SSH-Hazirlik', 'DeneyapOnar-SSH-Hazirlik') { $k | Remove-NetFirewallRule -ErrorAction Stop }
    } catch { $hatalar += $_.Exception.Message }
}
Olc 'engel'
if ($hatalar.Count) { Bitir $hatalar }
$gorevler = @()
try {
    $sorgu = $null
    $gorevler = @(Get-ScheduledTask -TaskPath '\' -TaskName KartOnar-SSH-Acilis, KartOnar-SSH-Sure, DeneyapOnar-SSH-Acilis, DeneyapOnar-SSH-Sure `
        -ErrorAction SilentlyContinue -ErrorVariable sorgu)
    Denetle $sorgu
} catch { $hatalar += $_.Exception.Message }
foreach ($g in $gorevler) {
    try { $g | Unregister-ScheduledTask -Confirm:$false -ErrorAction Stop } catch { $hatalar += $_.Exception.Message }
}
Olc 'gorevler'
if ($hatalar.Count) { Bitir $hatalar }
# Sureyi izleyen hizmet en son kaldirilir; onceki bir hatada yeniden denemesi icin calisir kalir.
# Betigi bu hizmet baslatmis olabilir. Durdurulan hizmetin sureci betik bitene kadar yasar.
try {
    $sorgu = $null
    $hizmet = Get-Service -Name KartOnar-SSH-Destek -ErrorAction SilentlyContinue -ErrorVariable sorgu
    Denetle $sorgu
    if ($hizmet) {
        Stop-Service -Name KartOnar-SSH-Destek -Force
        HizmetSil 'KartOnar-SSH-Destek'
    }
} catch { $hatalar += $_.Exception.Message }
Olc 'hizmet'
Bitir $hatalar
