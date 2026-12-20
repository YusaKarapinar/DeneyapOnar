param([ValidateSet('msi','tunel')][string]$Paket, [string]$Hedef, [string]$Sha)
$ErrorActionPreference = 'Stop'

function GecerliYanit([Net.IPEndPoint]$Uc, [byte[]]$Veri) {
    if ($Uc.Port -ne 42842 -or $Veri.Length -ne 11 -or
        [Text.Encoding]::ASCII.GetString($Veri) -cne 'KartOnar/1!') { return $false }
    $ip = $Uc.Address.GetAddressBytes()
    return $ip.Length -eq 4 -and ($ip[0] -eq 10 -or
        ($ip[0] -eq 172 -and $ip[1] -ge 16 -and $ip[1] -le 31) -or
        ($ip[0] -eq 192 -and $ip[1] -eq 168))
}

function DagiticiBul {
    $udp = [Net.Sockets.UdpClient]::new()
    try {
        $udp.EnableBroadcast = $true
        $soru = [Text.Encoding]::ASCII.GetBytes('KartOnar/1?')
        $null = $udp.Send($soru, $soru.Length, [Net.IPEndPoint]::new([Net.IPAddress]::Broadcast, 42842))
        $saat = [Diagnostics.Stopwatch]::StartNew()
        $uc = [Net.IPEndPoint]::new([Net.IPAddress]::Any, 0)
        while (($kalan = 2000 - $saat.ElapsedMilliseconds) -gt 0) {
            $udp.Client.ReceiveTimeout = [int]$kalan
            try {
                $veri = $udp.Receive([ref]$uc)
            } catch [Net.Sockets.SocketException] {
                if ($_.Exception.SocketErrorCode -eq [Net.Sockets.SocketError]::ConnectionReset) { continue }
                throw
            }
            if (GecerliYanit $uc $veri) { return $uc }
        }
    } finally { $udp.Dispose() }
}

function YereldenAl($Uc) {
    $istek = [Net.HttpWebRequest]::Create("http://$Uc/$Paket")
    $istek.Proxy = $null
    $istek.AllowAutoRedirect = $false
    $istek.Timeout = 4000
    $istek.ReadWriteTimeout = 5000
    $olusturuldu = $false
    try {
        $yanit = $istek.GetResponse()
        try {
            $sinir = if ($Paket -eq 'msi') { 12MB } else { 80MB }
            if ([int]$yanit.StatusCode -ne 200 -or $yanit.ContentLength -le 0 -or
                $yanit.ContentLength -gt $sinir) { throw 'Gecersiz paket.' }
            $kaynak = $yanit.GetResponseStream()
            $dosya = [IO.File]::Open($Hedef, 'CreateNew', 'Write')
            $olusturuldu = $true
            try {
                $blok = [byte[]]::new(65536)
                $saat = [Diagnostics.Stopwatch]::StartNew()
                while (($n = $kaynak.Read($blok, 0, $blok.Length)) -gt 0) {
                    if ($dosya.Length + $n -gt $yanit.ContentLength -or $saat.Elapsed.TotalSeconds -gt 120) {
                        throw 'Yerel indirme siniri asildi.'
                    }
                    $dosya.Write($blok, 0, $n)
                }
            } finally { $dosya.Dispose() }
        } finally { $yanit.Dispose() }
        if ((Get-FileHash -LiteralPath $Hedef -Algorithm SHA256).Hash -ne $Sha) { throw 'SHA256 tutmadi.' }
    } catch {
        if ($olusturuldu) { [IO.File]::Delete($Hedef) }
        throw
    }
}

try {
    $uc = DagiticiBul
    if (!$uc) { return $false }
    YereldenAl $uc
    return $true
} catch {
    return $false
}
