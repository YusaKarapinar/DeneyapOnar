# Tarihsel araştırma · KartOnar · M2 (onarım) ve M3 (SSH) için Windows olguları

Tarih: 2026-12-19 · Rol: araştırmacı (salt okur) · Kaynak: birincil sayfalar, web-fetch ile okundu.

İşaretler:
- **DOĞRULANDI**: Birincil kaynakta yazılı olarak görüldü. Alıntı ya da kod satırı verildi.
- **KISMİ**: Kaynak bir kısmını söylüyor. Kalan kısım çıkarımdır ve öyle belirtildi.
- **DOĞRULANMADI**: Kaynak okunamadı (403/404/boş sayfa) ya da sayfa bu konuda bir şey söylemiyor. Bu maddeler genel bilgi olarak verildi. Kodlamadan önce VM'de denenmeli.

---

## 1. Arduino IDE 2.x kurucusu

| Konu | Durum | Bulgu |
|---|---|---|
| Kurucu türleri | DOĞRULANDI | `electron-app/package.json`: `"win": { "target": ["msi", "nsis", "zip"] }`, `"msi": { "runAfterFinish": false }`. Kaynak: https://raw.githubusercontent.com/arduino/arduino-ide/main/electron-app/package.json |
| NSIS modu | DOĞRULANDI | `"nsis": { "oneClick": false, "allowToChangeInstallationDirectory": true }`. `perMachine` anahtarı **yok**. Bu yüzden kurucu, kullanıcıya "yalnız ben / tüm kullanıcılar" seçimini sunan assisted kurucudur. |
| `/S`, `/D=`, `/allusers`, `/currentuser` | DOĞRULANMADI | electron-builder NSIS belgeleri okunamadı (electron.build boş sayfa döndü, GitHub md dosyaları 404). Genel bilgi: electron-builder NSIS `/S` (sessiz) ve `/D=<yol>` (son argüman, tırnaksız) kabul eder. `oneClick:false` olup `perMachine` tanımsızsa `/allusers` ve `/currentuser` anahtarları da çalışır. Önerilen komut: `"arduino-ide_<ver>_Windows_64bit.exe" /S /allusers`. |
| MSI ile kurulum | DOĞRULANMADI | MSI hedefi var (yukarıda). `msiexec /i arduino-ide_<ver>_Windows_64bit.msi /qn /norestart` beklenir. electron-builder MSI'ın per-user mı per-machine mi kurduğu doğrulanmadı. `ALLUSERS=1` davranışı VM'de denenmeli. |
| Varsayılan kurulum yolu | DOĞRULANMADI | electron-builder kuralına göre per-user kurulum `%LOCALAPPDATA%\Programs\Arduino IDE`, per-machine kurulum `%ProgramFiles%\Arduino IDE` yoluna gider. Teşhis iki yolu da kontrol etmeli. Uninstall kaydı (`HKLM`/`HKCU\...\Uninstall`) üzerinden gerçek yolu okumak daha sağlamdır. |
| Sessiz kaldırma | DOĞRULANMADI | NSIS: `"<kurulum>\Uninstall Arduino IDE.exe" /S` (dosya adı doğrulanmadı). Kesin yol, Uninstall kaydındaki `QuietUninstallString`/`UninstallString` değerinden okunmalı. Ek olarak `/allusers` gerekebilir. MSI: `msiexec /x {ProductCode} /qn`. |

### IDE klasörleri

| Klasör | Durum | Kaynak / not |
|---|---|---|
| `%USERPROFILE%\.arduinoIDE\` (içinde `arduino-cli.yaml`) | KISMİ | `package.json`: `"configDirName": ".arduinoIDE"`. `cli-config.ts`: `export const CLI_CONFIG = 'arduino-cli.yaml';`. `arduino-daemon-impl.ts`: `join(FileUri.fsPath(configDirUri), CLI_CONFIG)` ve `'--config-file', cliConfigPath`. Theia `env-variables-server.ts`: `THEIA_CONFIG_DIR` yoksa `join(homedir(), ...configurationFolder)`. Sonuç: yol `~\.arduinoIDE\arduino-cli.yaml` olmalıdır. Bu, kaynak kodundan güçlü bir çıkarımdır. Üç dosyanın da tek bir zincirde birleştiği görülmedi. |
| `%LOCALAPPDATA%\Arduino15` (`directories.data`) | DOĞRULANDI | arduino-cli belgeleri, Windows varsayılanı: `{HOME}/AppData/Local/Arduino15`. https://arduino.github.io/arduino-cli/1.6/configuration/ |
| `{directories.data}/staging` (`directories.downloads`) | DOĞRULANDI | "directory used to stage downloaded archives during Boards/Library Manager installations". Varsayılan: `{directories.data}/staging`. |
| `Documents\Arduino` (`directories.user`, sketchbook) | DOĞRULANDI | Varsayılan `{DOCUMENTS}/Arduino`. Tasarıma göre bu klasöre **asla** dokunulmaz. |
| `%LOCALAPPDATA%\arduino` (derleme cache) | DOĞRULANDI | `build_cache` varsayılanı `{HOME}/AppData/Local/arduino`. Güvenle silinebilir, çünkü cache'tir. |
| `%APPDATA%\arduino-ide` (Electron userData) | DOĞRULANMADI | support.arduino.cc 403 döndü. Electron'un `userData` klasörü olduğu düşünülüyor (pencere durumu, cache). Yedeklenip silinmesi IDE açılış sorunları için standart topluluk önerisidir. Birincil kaynakla doğrulanmadı. |
| Hangi klasörler güvenle silinebilir | DOĞRULANMADI | Resmi uninstall sayfası 404 döndü. Öneri: `%APPDATA%\arduino-ide` ve `%USERPROFILE%\.arduinoIDE` yedekle-sil (IDE ilk açılışta yeniden oluşturur). `Arduino15` klasörünü bütün olarak silme. Yalnız `staging` ve `packages\<bozuk core>` hedefli silinsin. `.arduinoIDE\arduino-cli.yaml` silinirse ek board URL'leri kaybolur. Onarım sonrası URL yeniden yazılmalı. |

---

## 2. `arduino-cli` (gömülü)

| Konu | Durum | Bulgu |
|---|---|---|
| Config dosyası seçimi | DOĞRULANDI | Arama sırası: `--config-file` bayrağı, sonra `ARDUINO_CONFIG_FILE` env, sonra `ARDUINO_DIRECTORIES_DATA` env. https://arduino.github.io/arduino-cli/1.6/configuration/ |
| `--config-dir` | DOĞRULANDI | "Sets the default data directory (Arduino CLI will look for configuration file in this directory)". `core update-index` inherited flags. |
| Anahtarlar | DOĞRULANDI | `directories.data`, `directories.downloads`, `directories.user`, `board_manager.additional_urls`. Env adı kuralı: `ARDUINO_` + anahtar (`ARDUINO_BOARD_MANAGER_ADDITIONAL_URLS` boşlukla ayrılmış liste kabul eder). |
| IDE ile aynı veriyi paylaşma | KISMİ | En sağlam yol: IDE'nin kendi dosyasını kullan: `arduino-cli --config-file "%USERPROFILE%\.arduinoIDE\arduino-cli.yaml" ...`. Böylece `directories.data`, `directories.user` ve `additional_urls` IDE ile birebir aynı olur. Dosya yoksa `--config-file` vermeden varsayılanlar zaten `%LOCALAPPDATA%\Arduino15` olur. **Tuzak:** exe yönetici olarak, başka bir hesapla (UAC'de farklı admin) çalışırsa `%LOCALAPPDATA%` ve `%USERPROFILE%` o hesaba çözülür. Öğrenci profilinin yolu açıkça hesaplanıp verilmeli. |
| Ek URL ile core kurma | DOĞRULANDI | `--additional-urls` "Comma-separated list of additional URLs for the Boards Manager." (inherited flag, `core install` ve `core update-index`). Akış: `arduino-cli core update-index --additional-urls <deneyap_index_url>`, sonra `arduino-cli core install deneyap:esp32 --additional-urls <url>` (paket adı `deneyap:esp32` paket dizininden doğrulanmalı). Getting-started: kurulumdan önce "update the local cache of available platforms" denir, yani `update-index` önce çalışmalı. |
| Yerel index | DOĞRULANDI | `additional_urls` girdisi `file:///absolute/path/to/package_xxx_index.json` olabilir (getting-started). Offline için `deneyap:esp32` paket dizini JSON'u `payload\` içinden `file:///` ile verilebilir. |
| Offline core kurulumu (staging) | KISMİ | Kaynak kod: `internal/arduino/resources/download.go` → arşiv `downloadDir` içinde varsa `r.TestLocalArchiveIntegrity(downloadDir)` çağrılır. Geçerse `"%s already downloaded"` ile indirme atlanır, geçmezse dosya silinip yeniden indirilir. `install.go` → kurulumdan önce aynı bütünlük kontrolü yapılır. Sonuç: arşivleri `directories.downloads` (varsayılan `Arduino15\staging\packages\`) altına, index'teki dosya adı ve checksum'la birebir koyunca core install internetsiz çalışmalıdır. `staging` alt klasör düzeni ve `update-index`'in de offline geçmesi (index'ler `file:///` olmalı, `package_index.json` önceden `Arduino15` içinde olmalı) VM'de doğrulanmalı. Resmi belgede offline kurulum anlatımı **yok**. |
| `core download` | DOĞRULANDI | "Downloads one or more cores and corresponding tool dependencies." Hazırlık makinesinde `--config-file` ile geçici bir data dizinine `core download` çalıştırılıp çıkan `staging` klasörü payload'a kopyalanabilir. Bu bir öneridir. |

---

## 3. Sürücüler (CP210x, CH340)

| Konu | Durum | Bulgu |
|---|---|---|
| `pnputil /add-driver` | DOĞRULANDI | `PNPUTIL /add-driver <filename.inf \| *.inf> [/subdirs] [/install] [/reboot]`. Windows 10 1607'den beri var. https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax. Örnek: `pnputil /add-driver "C:\...\payload\cp210x\*.inf" /subdirs /install` |
| Çıkış kodları | DOĞRULANDI | `0` başarı. `259` (ERROR_NO_MORE_ITEMS): "No devices match the supplied driver or the target device is already using a better or newer driver". `3010` reboot gerekli. `1641` reboot başlatıldı (`/reboot` ile). https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-return-values. **Tuzak:** cihaz takılı değilken ya da zaten daha yeni bir sürücü varken `259` gelir. Bu bir hata **değildir**, başarı sayılmalı. Sorun izi için `%windir%\inf\setupapi.dev.log` okunur. |
| `pnputil /enum-drivers` | DOĞRULANDI | `[/class <name\|GUID>]` Win11 21H2+, `[/files]` Win11 22H2+. Çıktı yerelleştirilmiştir (Türkçe UI). Parse etmek yerine WMI tercih edilmeli. |
| `pnputil /enum-devices` | DOĞRULANDI | `/connected` ve `/class` 1903+, `/drivers` 2004+, `/deviceids` Win11 21H2+. `/ids` diye bir bayrak **yok**. |
| `Win32_PnPSignedDriver` | DOĞRULANDI | `DeviceID`, `HardWareID`, `InfName`, `DriverVersion`, `DriverProviderName`, `DeviceClass` alanları var. https://learn.microsoft.com/en-us/previous-versions/windows/desktop/legacy/aa394354(v=vs.85). Örnek sorgu: `SELECT * FROM Win32_PnPSignedDriver WHERE HardWareID LIKE 'USB\\VID_10C4&PID_EA60%'` |
| `Win32_PnPEntity` | KISMİ | `ConfigManagerErrorCode = 28`: "The drivers for this device are not installed." (DOĞRULANDI). **Tuzak:** belgeye göre `PNPClass` "despite being listed in the MOF file, does not actually exist in the class". Bu yüzden `PNPClass='Ports'` filtresine güvenme. `ClassGuid` kullan. Ports sınıf GUID'i `{4d36e978-e325-11ce-bfc1-08002be10318}` belgede yok (DOĞRULANMADI, genel bilgi). `DeviceID` içindeki `USB\VID_xxxx&PID_xxxx\...` biçimi ve `Name` içindeki `(COMx)` belgede yazmıyor (DOĞRULANMADI). COM numarası için daha sağlam yol: cihazın `HKLM\SYSTEM\CurrentControlSet\Enum\<DeviceID>\Device Parameters\PortName` değeri (DOĞRULANMADI). |
| VID/PID | DOĞRULANDI (Linux kernel kaynağı) | CP210x: `USB_DEVICE(0x10C4, 0xEA60) /* Silicon Labs factory default */`. Ek olarak `0xEA63` (CP2102N) ve `0xEA7A` (CP2105) var. CH340/CH341: `1a86:7523`, `1a86:5523`, `1a86:7522`. https://raw.githubusercontent.com/torvalds/linux/master/drivers/usb/serial/cp210x.c, .../ch341.c. Desteklenen kartların gerçek VID/PID'i sahada `pnputil /enum-devices /connected /deviceids` ile teyit edilmeli. |
| CP210x INF paketi | DOĞRULANMADI | silabs.com 403 döndü. Genel bilgi: "CP210x Universal Windows Driver" zip'i INF tabanlıdır (`silabser.inf`) ve `pnputil` ile kurulur. Manifest'e zip URL'si ve SHA256 kilitlenmeli. |
| CH340 INF paketi | DOĞRULANMADI | wch-ic.com sayfaları yalnız iskelet döndürdü. Genel bilgi: `CH341SER.ZIP` içinde `CH341SER.INF` bulunur. `CH341SER.EXE` sessiz bayrağı belirsiz. INF + `pnputil` yolu tercih edilmeli. |
| Portu kilitleyen süreç | KISMİ | Sysinternals Handle: `handle [-a] [-p <proc>] [name]`. "You must have administrative privilege". İsim parçası eşleşmesi yapılabilir: `handle -a -nobanner \Device\Silabser` veya `\Device\Serial` (aygıt adları DOĞRULANMADI). https://learn.microsoft.com/en-us/sysinternals/downloads/handle. **Tuzak:** handle.exe'yi gömmek Sysinternals lisansı sorunu doğurur. Basit alternatif: COM portu `CreateFile` ile açmayı dene. `ERROR_ACCESS_DENIED (5)` dönerse port meşguldür. Ardından bilinen süreçleri (`arduino-ide`, `serial-monitor`, `arduino-cli`, Cura, PuTTY) listele. Bu öneri sezgiseldir ve doğrulanmadı. |

---

## 4. Win32-OpenSSH MSI

| Konu | Durum | Bulgu |
|---|---|---|
| Kurulum | DOĞRULANDI | `msiexec /i <openssh.msi>`, yalnız sunucu: `ADDLOCAL=Server`. Kaldırma: `msiexec /x <msi>` veya `REMOVE=Server`. Hedef: `ProgramFiles\OpenSSH`. "it does not yet have a UI". https://github.com/PowerShell/Win32-OpenSSH/wiki/Install-Win32-OpenSSH-Using-MSI |
| `/qn` | DOĞRULANMADI (wiki'de yok) | Standart msiexec bayrağıdır: `msiexec /i OpenSSH-Win64-vX.msi ADDLOCAL=Server /qn /norestart /l*v "C:\ProgramData\KartOnar\logs\openssh-msi.log"`. |
| MSI firewall kuralı | KISMİ | Release notu v9.2.2.0p1-Beta: "MSI: change inbound firewall rule that opens port 22 to apply to Private networks only". Yani MSI kendi kuralını **oluşturur** (yalnız Private profil). Kural adı doğrulanmadı. **Tuzak:** bu kural LocalSubnet kısıtlı değildir. Kural adı kurulumdan sonra `Get-NetFirewallRule \| ? {$_.LocalPort...}` ile bulunup devre dışı bırakılmalı ya da silinmeli. Atölye Wi-Fi'ı "Public" profildeyse MSI kuralı zaten işlemez. |
| Servis başlangıç türü | DOĞRULANMADI | MSI belgesi söylemiyor. Yerleşik OpenSSH için: "By default, you need to start `sshd` manually." (openssh_keymanagement). Kurulumdan sonra açıkça `Set-Service sshd -StartupType Manual` ya da `sc.exe config sshd start= demand` çalıştırılmalı (`=`'den sonra boşluk zorunlu, DOĞRULANDI: sc-config sayfası). |
| PATH | DOĞRULANDI | MSI PATH'e eklemez. Wiki'de "Update SYSTEM PATH (Required for SCP and SFTP)" adımı elle yapılır. Eğitmen yalnız ssh shell kullanacaksa gerekmez. |
| Sürüm durumu | DOĞRULANDI | Son sürüm `10.4.0.0p1-Preview` (`OpenSSH-Win64-v10.4.0.0.msi`). Releases sayfası: "preview-release (non-production ready)". Manifest'e sürüm ve SHA256 kilitlenmeli. |
| Yerleşik capability ile çakışma | DOĞRULANMADI | Wiki'de bu konuda bir şey yok. Yerleşik kurulum `Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0` ile yapılır, dosyalar `%systemdrive%\Windows\System32\openssh` altındadır ve `OpenSSH-Server-In-TCP` adlı kural oluşur (DOĞRULANDI). İkisi de `sshd` servis adını kullanır (genel bilgi, DOĞRULANMADI). Öneri: `Get-WindowsCapability -Online -Name OpenSSH.Server*` `Installed` ise MSI kurma, yerleşik sshd'yi kullan. Ya da önce `Remove-WindowsCapability` çalıştır. Aynı servis adına iki kurulum bırakma. `Get-CimInstance Win32_Service -Filter "Name='sshd'"` → `PathName` hangi ikilinin kayıtlı olduğunu gösterir. |
| `administrators_authorized_keys` ACL | DOĞRULANDI | `icacls.exe "C:\ProgramData\ssh\administrators_authorized_keys" /inheritance:r /grant "Administrators:F" /grant "SYSTEM:F"`. Yalnız `NT Authority\SYSTEM` ve `BUILTIN\Administrators` girdisi olmalı. https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh_server_configuration. **Türkçe Windows için** SID biçimi: `/grant "*S-1-5-32-544:F"`, "must be preceded by an asterisk" (openssh_keymanagement). `SYSTEM` adı tüm dillerde çalışır mı belgede yok. Güvenli tercih `*S-1-5-18:F` (DOĞRULANMADI, standart SID). C# içinde `FileSecurity` + `SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid/LocalSystemSid)` + `SetAccessRuleProtection(true,false)` yerelleştirmeden bağımsızdır. |
| Varsayılan `sshd_config` | DOĞRULANDI | `Match Group administrators` / `AuthorizedKeysFile __PROGRAMDATA__/ssh/administrators_authorized_keys`. `#PasswordAuthentication yes` yorum satırıdır, yani varsayılan **yes**. https://raw.githubusercontent.com/PowerShell/openssh-portable/latestw_all/contrib/win32/openssh/sshd_config |
| `PasswordAuthentication no` | DOĞRULANDI (kısmen) | Yol: `%programdata%\ssh\sshd_config`. "Any changes to the configuration file require the service to be restarted." **Tuzak:** satır `Match` bloğunun **üstüne** yazılmalı, çünkü Match'ten sonraki satırlar o bloğa ait olur. `sshd -t` ile test belgede yok (DOĞRULANMADI, OpenSSH standardı). `sshd_config` dosyası ilk servis başlatmada oluşur (DOĞRULANMADI), bu yüzden yoksa bir kez başlat-durdur ya da şablonu exe'den yaz. Dosya kodlaması (UTF-8 BOM) DOĞRULANMADI. BOM'suz yazmak güvenli seçimdir. |
| Firewall LocalSubnet | DOĞRULANDI | `-RemoteAddress` anahtar kelimeleri: "Any, LocalSubnet, DNS, DHCP, WINS, DefaultGateway…". Örnek açıklaması: "only from computers on the same subnet as the local computer". https://learn.microsoft.com/en-us/powershell/module/netsecurity/new-netfirewallrule. Komut: `New-NetFirewallRule -Name KartOnar-SSH -DisplayName "KartOnar SSH" -Direction Inbound -Protocol TCP -LocalPort 22 -RemoteAddress LocalSubnet -Action Allow -Profile Any`. **Tuzak:** `-Profile` verilmezse varsayılan profil kapsamı belgeden doğrulanmadı. Okul Wi-Fi'ı Public olacağı için `-Profile Any` açıkça verilmeli. |
| DefaultShell | DOĞRULANDI | `HKLM:\SOFTWARE\OpenSSH`, `DefaultShell` (String), örnek değer `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe`. |

---

## 5. 2 saat sonra / reboot'ta otomatik kapanma

| Konu | Durum | Bulgu |
|---|---|---|
| Servis Manual ise reboot'ta kalkmaz | KISMİ | `sc config ... start= demand`: "a service that must be started manually" (DOĞRULANDI). Reboot sonrası sshd başlamaz. **Ama** firewall kuralı ve authorized_keys dosyası kalıcıdır. Tasarım "firewall kuralı silinir" diyor, bu yüzden Manual tek başına **yetmez**. Ayrıca biri servisi Automatic yaparsa koruma kalkar. Açılışta temizleyen bir görev gerekir. |
| ONSTART görevi | DOĞRULANDI | `schtasks /create /tn "KartOnar\SSH-Kapat-Acilis" /sc ONSTART /ru SYSTEM /rl HIGHEST /f /tr "<kapatma komutu>"`. `/sc ONSTART`: "runs every time the system starts". https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/schtasks-create |
| 2 saatlik tek seferlik görev | DOĞRULANDI + tuzak | `schtasks /sc ONCE /st HH:mm` kullanılabilir. **Tuzak:** `/sd` biçimi "varies with the locale" (Türkçe `gg.aa.yyyy`). Ayrıca "won't let you schedule a task to run once if the date and time … are in the past". Gece yarısını geçen +2 saatte tarih de gerekir. **Öneri:** PowerShell `Register-ScheduledTask` + `New-ScheduledTaskTrigger -Once -At (Get-Date).AddHours(2)` kullan (yerelleştirmeden bağımsız `DateTime`). Ya da C#'tan Task Scheduler COM/XML (ISO 8601 `StartBoundary`) kullan. |
| Principal | KISMİ | `New-ScheduledTaskPrincipal -UserId ... -LogonType ServiceAccount -RunLevel Highest`. Belgede örnek `LOCALSERVICE`. `-UserId "SYSTEM"` belgede örnek olarak yok (DOĞRULANMADI, yaygın kullanım). |
| Ayarlar | DOĞRULANDI | `New-ScheduledTaskSettingsSet -StartWhenAvailable` ("can start the task at any time after its scheduled time has passed"). Bu, PC uykudan uyanınca kaçırılan kapatmayı çalıştırır. `-ExecutionTimeLimit` varsayılanı 3 gündür. `-DeleteExpiredTaskAfter` var. EndBoundary gerektirdiği belgede yazmıyor (DOĞRULANMADI). `/z` için de bitiş zamanı şartı belgede yok. |
| Önerilen tasarım | Öneri | "Uzak destek aç" adımları: (1) sshd'yi Manual yap ve başlat, (2) kuralı ekle, (3) iki görev kaydet: `+2s Once` ve `AtStartup`. İki görev de aynı `ssh-kapat` eylemini çalıştırır: `Stop-Service sshd`, `Set-Service sshd -StartupType Disabled\|Manual`, `Remove-NetFirewallRule -Name KartOnar-SSH`, ardından iki görevi de siler. Eylem idempotent olmalı. Exe'nin kendisi `KartOnar.exe --ssh-kapat` gibi bir argümanla çağrılırsa exe yolunun kalıcı olması gerekir. Flaş bellekten çalışıyorsa exe `C:\ProgramData\KartOnar\` altına kopyalanmalı ya da eylem saf PowerShell olmalı. |

---

## 6. Wi-Fi SSID ve yerel IPv4

| Konu | Durum | Bulgu |
|---|---|---|
| `netsh wlan show interfaces` | DOĞRULANMADI | Microsoft'un netsh-wlan sayfası 404 döndü. netsh-contexts sayfası "use Windows PowerShell … rather than netsh" der. **Tuzak:** çıktı yerelleştirilmiştir (Türkçe etiketler). "SSID" satırı genelde İngilizce kalır ama `BSSID` satırıyla karışır. Regex `^\s*SSID\s*:` biçiminde olmalı. |
| Konum izni (Win11 24H2+) | KISMİ | https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes: `WlanQueryInterface(wlan_intf_opcode_current_connection)` konum onayı yoksa `ERROR_ACCESS_DENIED` döndürür. Onay ayarı: "Settings > Privacy & security > Location". Onay istemi yalnız "within the user's context and outside of the `C:\Windows\System32` folder" görünür. SSID için önerilen API: `WlanConnectionProfileDetails.GetConnectedSsid` (WinRT). netsh'in de aynı kısıtlamadan etkilendiği bu sayfada yazmıyor (DOĞRULANMADI, sahada bildirilen bir sorun). **Tuzak:** atölye PC'lerinde konum kapalıysa SSID okunamaz. Bu yüzden UI SSID'yi "bilinmiyor" diye gösterebilmeli, hata vermemeli. |
| `WlanQueryInterface` | DOĞRULANDI | `wlan_intf_opcode_current_connection` → `WLAN_CONNECTION_ATTRIBUTES`. SSID: `wlanAssociationAttributes.dot11Ssid.ucSSID` (+`uSSIDLength`). .NET 4.8'den P/Invoke ile çağrılır. |
| Konumsuz yedek | KISMİ | `Get-NetConnectionProfile`: `Name` "names of networks with which the connection is currently established". Wi-Fi'da bu genelde SSID'dir, ama belgede "SSID" diye yazmıyor (DOĞRULANMADI) ve kullanıcı ağı yeniden adlandırmışsa farklı olabilir. `NetworkCategory`: Public/Private/DomainAuthenticated. Bu alan firewall profili kararında da işe yarar. |
| Yerel IPv4 | DOĞRULANDI | `Get-NetIPAddress -AddressFamily IPv4` (`-InterfaceAlias`/`-InterfaceIndex` filtreleri var). Öneri: varsayılan rotası olan arayüzü seç: `Get-NetRoute -DestinationPrefix 0.0.0.0/0 \| sort RouteMetric` → `InterfaceIndex` → `Get-NetIPAddress -InterfaceIndex <i> -AddressFamily IPv4`. `169.254.*` ve `127.*` adreslerini ele. C# alternatifi: `NetworkInterface.GetAllNetworkInterfaces()` ile `OperationalStatus.Up`, `NetworkInterfaceType.Wireless80211`, `GatewayAddresses` boş olmayan arayüz. Bu alternatif DOĞRULANMADI, genel .NET bilgisidir. |

---

## En önemli 5 tuzak

1. **Varsayılan `sshd_config`'te `PasswordAuthentication` yorum satırıdır, yani varsayılan `yes`.** Ayrıca `Match Group administrators` bloğu dosyanın sonundadır. `PasswordAuthentication no` satırı Match'in **üstüne** eklenmeli, yoksa yalnız o bloğa uygulanır. Değişiklikten sonra servis yeniden başlatılmalı.
2. **Türkçe Windows'ta `icacls /grant "Administrators:F"` çalışmayabilir** (Microsoft da yerelleştirme uyarısı veriyor). SID kullan: `*S-1-5-32-544` ve `*S-1-5-18`. Daha iyisi, C# içinde `SecurityIdentifier` + `SetAccessRuleProtection(true,false)` kullan.
3. **MSI kendi firewall kuralını açar (Private profil, LocalSubnet değil)**, ayrıca yerleşik OpenSSH capability'si de `sshd` adını ve `OpenSSH-Server-In-TCP` kuralını kullanır. Kurulumdan önce capability'yi tespit et, kurulumdan sonra yabancı kuralları kapat, yalnız kendi `-RemoteAddress LocalSubnet -Profile Any` kuralını bırak.
4. **Servisi Manual bırakmak reboot'ta firewall kuralını ve anahtarı kaldırmaz.** `AtStartup` + `Once(+2s)` iki SYSTEM görevi ve idempotent bir kapatma eylemi gerekir. `schtasks /sd` yerelleştirmeye bağlı olduğundan PowerShell/COM `DateTime` kullanılmalı. Kapatma eylemi flaş bellekteki exe yoluna bağlı olmamalı.
5. **`pnputil` çıkış kodu `259` hata değildir** (cihaz takılı değil veya daha yeni sürücü var), `3010` ise reboot gerekli demektir. `Win32_PnPEntity.PNPClass` belgeye göre gerçekte yoktur. Port tespitinde VID/PID (`10C4:EA60`, `1A86:7523`/`5523`/`7522`) + `ClassGuid` + `PortName` kullanılmalı. Ek olarak: Win11 24H2+ konum izni yoksa SSID okuma `ACCESS_DENIED` döndürebilir.

## Doğrulanamayanlar (VM/sahada denenmeli)
- Arduino IDE NSIS `/S /allusers` ve MSI `/qn` gerçek davranışı, kurulum yolu, uninstaller adı.
- `%APPDATA%\arduino-ide` içeriği ve silinmesinin etkisi.
- arduino-cli tam offline akışı (`staging` düzeni + `file:///` index + `update-index`).
- CP210x/CH340 INF dosya adları ve sürücü zip içeriği (silabs.com 403, wch boş sayfa).
- Win32-OpenSSH MSI'ın servis başlangıç türü ve oluşturduğu kuralın adı.
- netsh'in konum iznine tabi olup olmadığı.

## Ne işe yaradı / skill adayı
- Kaynak koddan doğrulama (arduino-ide `cli-config.ts`, arduino-cli `download.go`, openssh-portable `sshd_config`), 403/404 dönen belgelerin yerini tuttu.
- Linux kernel `usb/serial/*.c`, VID/PID için güvenilir bir birincil kaynak.
- Skill adayı: "Windows yerelleştirme tuzakları" kontrol listesi (icacls grup adları, schtasks tarih biçimi, netsh/pnputil çıktısının parse edilmesi).
