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
foreach ($k in @(@('DeneyapOnar-SSH-Acilis', 'KartOnar-SSH-Acilis'), @('DeneyapOnar-SSH-Sure', 'KartOnar-SSH-Sure'))) {
    $gorev = Get-ScheduledTask -TaskPath '\' -TaskName $k[0] -ErrorAction SilentlyContinue
    if ($gorev) {
        Register-ScheduledTask -TaskName $k[1] -Trigger $gorev.Triggers -Principal $hesap -Action $eylem -Settings $ayar -Force | Out-Null
        Unregister-ScheduledTask -TaskPath '\' -TaskName $k[0] -Confirm:$false
    }
}
