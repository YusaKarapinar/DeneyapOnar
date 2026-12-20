& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $pilot = [scriptblock]::Create((Invoke-RestMethod -Uri 'https://yusakarapinar.github.io/KartOnar/ac.txt'))
    $url = $null
    foreach ($protokol in 'auto', 'http2') {
        $sonuc = & $pilot -Tunel -Protokol $protokol -AdresDondur 3>$null 6>$null
        if ($sonuc -is [string] -and $sonuc -cmatch '^https://((?!api\.)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.trycloudflare\.com)\z') {
            $url = $sonuc
            $sunucu = $Matches[1]
            break
        }
    }
    if (!$url) { throw 'Tunel acilamadi. Yerel SSH acik kalmis olabilir.' }

    try {
        $kimlik = whoami
        $kullanici = $kimlik.Split('\')[-1]
        $ssh = 'ssh -o ProxyCommand="cloudflared access ssh --hostname {0}" "{1}@{0}"' -f $sunucu, $kullanici
        $json = @{
            bilgisayar = $env:COMPUTERNAME
            surum = 'tunel-kod'
            log = "TUNEL $url`nSSH $ssh`nKULLANICI $kimlik"
            teshis = @()
        } | ConvertTo-Json -Compress
        $yanit = Invoke-RestMethod -Uri 'https://kartonar-log.nisa5403.workers.dev/log' -Method Post `
            -ContentType 'application/json' -Body ([Text.Encoding]::UTF8.GetBytes($json)) -TimeoutSec 15
        if ($yanit.kod -isnot [string] -or $yanit.kod -cnotmatch '^[2-9A-HJKMNP-Z]{6}\z') {
            throw 'Gecersiz kod.'
        }
        Write-Host "`n    Egitmene bu kodu soyle: $($yanit.kod)`n" -ForegroundColor Yellow
    } catch {
        Write-Warning 'Kod alinamadi. Egitmene asagidaki adresi ilet.'
    }
    Write-Host "$env:COMPUTERNAME - 2 saat sonra kendiliginden kapanir"
    Write-Host $url
}
