# Eski adli (DeneyapOnar) SSH kurallarini ve gorevlerini KartOnar adina tasir.
# UzakDestek.GecisBetigi bu metnin onune $eylem, $ayar ve $hesap tanimlarini ekler.
# Tekrar calistirilabilir: her adim eski ad hala varsa yapilir.
foreach ($k in @(@('DeneyapOnar-SSH', 'KartOnar-SSH', 'KartOnar SSH'), @('DeneyapOnar-SSH-Hazirlik', 'KartOnar-SSH-Hazirlik', 'KartOnar-SSH-Hazirlik'))) {
    if (Get-NetFirewallRule -Name $k[0] -ErrorAction SilentlyContinue) {
        if (Get-NetFirewallRule -Name $k[1] -ErrorAction SilentlyContinue) { Remove-NetFirewallRule -Name $k[0] }
        else {
            # Gorunen ad once degisir; ad degisiminden once kesilirse sonraki calistirma ikisini de yapar.
            Set-NetFirewallRule -Name $k[0] -NewDisplayName $k[2]
            Rename-NetFirewallRule -Name $k[0] -NewName $k[1]
        }
    }
}
# Gorevler yeni kapatma betigiyle ve ayni tetikleyiciyle (ornegin iki saatlik sure) yeniden kaydedilir.
# Yeni adli gorev varsa (sonradan destek yeniden acildi) o gorev guncel kabul edilir; eski gorev yalniz silinir.
foreach ($k in @(@('DeneyapOnar-SSH-Acilis', 'KartOnar-SSH-Acilis', $false), @('DeneyapOnar-SSH-Sure', 'KartOnar-SSH-Sure', $true))) {
    $gorev = Get-ScheduledTask -TaskPath '\' -TaskName $k[0] -ErrorAction SilentlyContinue
    if (-not $gorev) { continue }
    if (-not (Get-ScheduledTask -TaskPath '\' -TaskName $k[1] -ErrorAction SilentlyContinue)) {
        if ($k[2]) {
            # Gecmis tarihli tek seferlik tetikleyici yeni gorevde guvenilir calismaz (ornegin bilgisayar
            # uyurken kapanis kacti). Sure dolmussa hata verilir; cagiran destegi kapatir.
            $simdi = [DateTimeOffset]::Now
            $gelecek = @($gorev.Triggers | Where-Object {
                $_.StartBoundary -and [DateTimeOffset]::Parse($_.StartBoundary, [Globalization.CultureInfo]::InvariantCulture) -gt $simdi
            })
            if ($gelecek.Count -eq 0) { throw 'Eski destek suresi dolmus; destek kapatilacak.' }
        }
        Register-ScheduledTask -TaskName $k[1] -Trigger $gorev.Triggers -Principal $hesap -Action $eylem -Settings $ayar | Out-Null
    }
    Unregister-ScheduledTask -TaskPath '\' -TaskName $k[0] -Confirm:$false
}
# Son sorgu gorevi bulamazsa PowerShell 1 ile cikar. Gercek hatalar buraya ulasmaz.
exit 0
