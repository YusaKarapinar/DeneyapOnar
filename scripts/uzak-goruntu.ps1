# uzak-goruntu.py bu betigi uzak bilgisayara kopyalar. -Cek, masaustu oturumunda calisir.
[CmdletBinding()]
param([switch]$Cek)

$ErrorActionPreference = 'Stop'
$png = Join-Path $PSScriptRoot 'goruntu.png'
$hataYolu = Join-Path $PSScriptRoot 'hata.txt'

if ($Cek) {
    try {
        Add-Type -AssemblyName System.Drawing
        Add-Type -Namespace KartOnar -Name Pencere -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct Kutu { public int Sol, Ust, Sag, Alt; }
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
[DllImport("user32.dll")] public static extern IntPtr GetLastActivePopup(IntPtr h);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out Kutu k, int n);
'@
        $null = [KartOnar.Pencere]::SetProcessDPIAware()
        $surec = @(Get-Process KartOnar* | Where-Object { $_.MainWindowHandle -ne 0 })
        if ($surec.Count -ne 1) { throw "Acik KartOnar penceresi sayisi: $($surec.Count)" }
        $ana = $surec[0].MainWindowHandle
        if ([KartOnar.Pencere]::IsIconic($ana)) { $null = [KartOnar.Pencere]::ShowWindow($ana, 9) }
        $on = [KartOnar.Pencere]::GetLastActivePopup($ana)
        $null = [KartOnar.Pencere]::SetForegroundWindow($on)
        Start-Sleep -Milliseconds 700
        # Baska bir uygulamanin ekrani goruntuye girmesin.
        if ([KartOnar.Pencere]::GetForegroundWindow() -ne $on) { throw 'KartOnar one getirilemedi.' }
        $k = New-Object KartOnar.Pencere+Kutu
        if ([KartOnar.Pencere]::DwmGetWindowAttribute($ana, 9, [ref]$k, 16) -ne 0) { throw 'Pencere siniri okunamadi.' }
        $resim = New-Object Drawing.Bitmap ($k.Sag - $k.Sol), ($k.Alt - $k.Ust)
        $cizim = [Drawing.Graphics]::FromImage($resim)
        $cizim.CopyFromScreen($k.Sol, $k.Ust, 0, 0, $resim.Size)
        $resim.Save("$png.yeni", [Drawing.Imaging.ImageFormat]::Png)
        $cizim.Dispose()
        $resim.Dispose()
        Move-Item -LiteralPath "$png.yeni" -Destination $png
    } catch {
        Set-Content -LiteralPath $hataYolu -Value "$_" -Encoding UTF8
    }
    return
}

$kullanici = (Get-CimInstance Win32_ComputerSystem).UserName
if (!$kullanici) { throw 'Masaustunde oturum acan kullanici yok.' }
$gorev = 'KartOnar-Goruntu-' + [Guid]::NewGuid().ToString('N')
$eylem = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument (
    '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}" -Cek' -f $PSCommandPath)
$kimlik = New-ScheduledTaskPrincipal -UserId $kullanici -LogonType Interactive -RunLevel Highest
$ayar = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
$null = Register-ScheduledTask -TaskName $gorev -Action $eylem -Principal $kimlik -Settings $ayar
try {
    Start-ScheduledTask -TaskName $gorev
    $son = (Get-Date).AddSeconds(30)
    while (!(Test-Path -LiteralPath $png) -and !(Test-Path -LiteralPath $hataYolu)) {
        if ((Get-Date) -gt $son) { throw 'Goruntu 30 saniyede alinamadi.' }
        Start-Sleep -Milliseconds 250
    }
    if (Test-Path -LiteralPath $hataYolu) { throw (Get-Content -LiteralPath $hataYolu -Raw -Encoding UTF8) }
} finally {
    Unregister-ScheduledTask -TaskName $gorev -Confirm:$false
}
