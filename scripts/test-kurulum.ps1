# Yalniz temiz bir Windows ortaminda, yonetici olarak calistirin.
[CmdletBinding()]
param([string]$Paketler = (Join-Path $PSScriptRoot '..\dist\windows'))

$ErrorActionPreference = 'Stop'
$hedef = Join-Path $env:ProgramW6432 'KartOnar'
$exe = Join-Path $hedef 'KartOnar.exe'
$kaldir = Join-Path $hedef 'Kaldir.exe'
$kayit = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\KartOnar'
$masa = Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'KartOnar.lnk'
$menu = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'KartOnar.lnk'
$kur = Join-Path $Paketler 'KartOnar-Setup.exe'
$tas = Join-Path $Paketler 'KartOnar-Portable.exe'
if (![Environment]::Is64BitProcess) { throw '64 bit PowerShell gerekli.' }
foreach ($yol in @($hedef, $kayit, $masa, $menu)) {
    if (Test-Path -LiteralPath $yol) { throw "Var olan kuruluma dokunulmadi: $yol" }
}
$sha = (Get-FileHash $tas).Hash
if ($sha -ne (Get-FileHash (Join-Path $Paketler 'KartOnar.exe')).Hash) { throw 'Guncelleme kopyasi farkli.' }
# Penceresi kapanmis ama sureci suren uygulama gibi exe'yi birkac saniye tutar.
function Hold-Exe {
    $komut = "`$f=[IO.File]::Open('$exe','Open','Read','Read'); Start-Sleep 4; `$f.Dispose()"
    $null = Start-Process powershell.exe -ArgumentList '-NoProfile', '-Command', $komut -PassThru
    foreach ($i in 1..100) {
        try { [IO.File]::Open($exe, 'Open', 'ReadWrite', 'Read').Dispose() } catch { return }
        Start-Sleep -Milliseconds 100
    }
    throw 'Exe kilitlenemedi.'
}
$kabuk = New-Object -ComObject WScript.Shell
foreach ($tur in 1, 2) {
    if ($tur -eq 2) { Hold-Exe }
    $p = Start-Process $kur -ArgumentList '/S' -Wait -PassThru
    if ($p.ExitCode -ne 0 -or (Get-FileHash $exe).Hash -ne $sha) { throw "Kurulum $tur basarisiz." }
    foreach ($yol in @($menu, $masa)) {
        if ($kabuk.CreateShortcut($yol).TargetPath -ne $exe) { throw "Kisayol hatali: $yol" }
    }
    if ((Get-ItemProperty $kayit).UninstallString -ne ('"' + $kaldir + '"')) { throw 'Kaldirma kaydi hatali.' }
    Write-Output "Kurulum $tur OK"
}
$koru = Join-Path $hedef 'kullanici-dosyasi.txt'
New-Item -ItemType File -Path $koru | Out-Null
Hold-Exe
$p = Start-Process $kaldir -ArgumentList '/S' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw 'Kaldirma basarisiz.' }
foreach ($yol in @($exe, $kaldir, $kayit, $masa, $menu)) {
    if (Test-Path -LiteralPath $yol) { throw "Kaldirilmadi: $yol" }
}
if (!(Test-Path -LiteralPath $koru) -or (Get-FileHash $tas).Hash -ne $sha) { throw 'Harici dosya kaybi.' }
Remove-Item -LiteralPath $koru
[IO.Directory]::Delete($hedef)
Write-Output 'Kaldirma ve veri koruma OK'
