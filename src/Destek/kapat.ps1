#Requires -RunAsAdministrator
param([switch]$YalnizTunel)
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
# Sure satiri yalniz bilgidir; yazilamamasi kapatmayi bozmaz.
function Bitir($Hatalar) {
    try { Write-Host ('Kapatma sureleri: ' + ($sureler -join ', ')) } catch { }
    if ($Hatalar.Count) { throw ($Hatalar -join ' / ') }
}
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
Bitir $hatalar
