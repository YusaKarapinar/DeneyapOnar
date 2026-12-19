# DeneyapOnar — Tasarım

Karar tarihi: 2026-12-19. Bu belge, grilling oturumunda verilen kararların tek kaynağıdır.

## 1. Amaç

Deneyap Teknoloji Atölyesi'ndeki robotik kodlama modülünde 42 adet Windows 11 bilgisayar var. Çocukların bu bilgisayarlarda karşılaştığı kurulum ve bağlantı hatalarını tek tıkla onaran bir Windows exe'si yapılacak. Exe'nin çözemediği durumlarda eğitmen, yerinden kalkmadan SSH ile o bilgisayara bağlanır.

## 2. Kapsam

### 2.1 Otomatik onarılanlar

- USB-seri sürücüsü eksik: CP210x ve CH340.
- COM port görünmüyor veya meşgul.
- Arduino IDE 2.x kurulu değil ya da bozuk.
- Board paketi eksik veya bozuk: Deneyap ESP32 paketi ve `arduino:avr`.
- Upload hataları: port meşgul, yanlış port, boot modu.
- Bozuk IDE config ve cache klasörleri.

### 2.2 Desteklenen kartlar

- Deneyap Kart
- Deneyap Kart 1A
- Deneyap Kart 1A v2
- Arduino Uno (orijinal ve CH340'lı klon)

Her kartın hangi USB-seri çipini kullandığı uygulamada birincil kaynaktan doğrulanır ve `manifest.json` içine yazılır.

### 2.3 Kapsam dışı

- Ek Arduino kütüphanesi kurulmaz (dar kapsam). Yalnız board paketleri kurulur.
- Öğrencinin kendi kodundaki hatalar exe'nin işi değildir. Gerekirse eğitmen SSH ile bakar.

## 3. Teknoloji

- Dil ve arayüz: C# WinForms, hedef .NET Framework 4.8. Bu çatı Windows 11'de hazır gelir; exe yaklaşık 1 MB olur.
- Arayüz dili: Türkçe.
- Board paketi kurulumu: exe'ye gömülü `arduino-cli`. IDE 2.x ile aynı veri klasörünü (`%LOCALAPPDATA%\Arduino15`) kullanır.
- Onarım adımları: exe içine gömülü PowerShell betikleri.
- Yetki: exe yönetici olarak çalışır (manifest'te `requireAdministrator`). UAC parolasını eğitmen girer. Çocuk tek başına yönetici işlemi yapamaz.
- İmza: exe imzasızdır. SmartScreen uyarısında eğitmen "Ek bilgi → Yine de çalıştır" der.
- Derleme: yerelde Linux'ta `dotnet build` ile derlenir (`Microsoft.NETFramework.ReferenceAssemblies` paketiyle). Release'ler GitHub Actions `windows-latest` üzerinde üretilir.

## 4. Dağıtım

İki dağıtım vardır; ikisi de aynı exe'yi kullanır.

| Dağıtım | İçerik | Kaynak |
|---|---|---|
| `DeneyapOnar.exe` (küçük) | Yalnız exe | Her şeyi resmi kaynaklardan indirir |
| `DeneyapOnar-Tam.zip` (büyük, flaş) | Exe ve yanında `payload\` klasörü | Offline çalışır |

- Exe, yanında `payload\` klasörü bulursa offline kip kullanır. Bulamazsa internetten indirir.
- `manifest.json` tüm sürümleri kilitler: Arduino IDE, `arduino-cli`, board paketleri, sürücüler, Win32-OpenSSH.
- Her dosyanın SHA256 değeri manifest'tedir. Hash tutmazsa kurulum yapılmaz.
- İndirme kaynağı resmi sitelerdir (Arduino, Deneyap board index, sürücü üreticileri). Bu yol sürücü dağıtım lisansı sorununu önler.
- Büyük sürümü hazırlayan betik aynı manifest'i kullanır.
- Win32-OpenSSH MSI her iki dağıtımda da exe'ye gömülüdür, çünkü uzak destek internetsiz çalışmalıdır.
- Repo public'tir. `v*` tag'i atılınca GitHub Actions küçük exe'yi ve büyük zip'i Releases'a yükler.
- Exe kendini güncellemez. Açılışta GitHub Releases'ta yeni sürüm görürse yalnız uyarı gösterir.

## 5. Kullanıcı akışı

1. Exe açılınca otomatik teşhis yapar.
2. Ekranda yeşil/kırmızı bir liste görünür: sürücü, COM port, Arduino IDE, board paketleri.
3. "Hepsini onar" butonu tüm kırmızı satırları sırayla onarır. Her satırın kendi "Onar" butonu da vardır.
4. Onarımdan sonra teşhis yeniden çalışır.

### 5.1 IDE onarım sırası

1. Config ve cache klasörleri yedeklenip sıfırlanır (`%APPDATA%\arduino-ide`, `%LOCALAPPDATA%\Arduino15` içindeki cache).
2. Sorun sürerse IDE kaldırılır ve manifest'teki sürüm tüm kullanıcılar için (`C:\Program Files`) yeniden kurulur.

### 5.2 Veri güvenliği

- `Documents\Arduino` (öğrenci kodları) hiçbir koşulda silinmez veya değiştirilmez. Exe bu klasörü yalnız okuyabilir.
- Silinecek her klasör önce `C:\ProgramData\DeneyapOnar\yedek\<tarih>` altına taşınır.

### 5.3 Log

- Her teşhis ve onarım `C:\ProgramData\DeneyapOnar\logs\` altına yazılır.
- Ekranda "Logu kopyala" butonu vardır.
- SSH ile bağlanan eğitmen ilk olarak bu loga bakar.

### 5.4 Hedef kullanıcı profili

UAC sırasında eğitmenin hesabı kullanıldığında işlem ortamı yöneticiye aittir. Hedef, etkin fiziksel konsol oturumundaki kullanıcıdır. Uygulama oturumu WTSGetActiveConsoleSessionId ile, kullanıcı ve etki alanını WTSQuerySessionInformation ile bulur. Hesabı SID'ye çevirip HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\<SID> altındaki ProfileImagePath değerini okur.

Profil köküne göre AppData\Local\Arduino15, AppData\Roaming\arduino-ide ve AppData\Local\Programs\Arduino IDE yolları kullanılır. Konsol kullanıcısı veya profili bulunamazsa yükseltilmiş hesabın profiline geçilir. Bu durum ekranda ve logda uyarı olarak gösterilir. Log başlığında exe sürümü, hedef hesap ve profil yolu bulunur.

## 6. Uzak destek (SSH)

- "Uzak destek aç" butonu gömülü Win32-OpenSSH MSI'ı internetsiz kurar veya mevcut kurulumu açar.
- Eğitmenin tek public key'i exe'ye gömülüdür. Bu anahtar `C:\ProgramData\ssh\administrators_authorized_keys` dosyasına doğru ACL ile yazılır.
- Bağlantı atölyedeki ortak yerel yönetici hesabıyla yapılır.
- `sshd_config` ayarları: `PasswordAuthentication no`, yalnız anahtarla giriş.
- Windows Firewall kuralı yalnız yerel subnet'ten gelen 22 numaralı porta izin verir.
- Ekranda büyük harflerle PC adı, IP adresi ve Wi-Fi adı gösterilir. Çocuk bunu eğitmene söyler.
- SSH 2 saat sonra veya bilgisayar yeniden başlayınca otomatik kapanır (servis durur, firewall kuralı silinir).
- "Desteği kapat" butonu servisi hemen durdurur ve kuralı siler.
- Private key asla repoya girmez. Public key'in public repoda durması güvenlidir.

#### 5.4 Hedef kullanıcı profili

UAC sırasında eğitmenin hesabı kullanıldığında işlem ortamı yöneticiye aittir. Hedef, etkin fiziksel konsol oturumundaki kullanıcıdır. Uygulama oturumu WTSGetActiveConsoleSessionId ile, kullanıcı ve etki alanını WTSQuerySessionInformation ile bulur. Hesabı SID'ye çevirip HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\<SID> altındaki ProfileImagePath değerini okur.

Profil köküne göre AppData\Local\Arduino15, AppData\Roaming\arduino-ide ve AppData\Local\Programs\Arduino IDE yolları kullanılır. Konsol kullanıcısı veya profili bulunamazsa yükseltilmiş hesabın profiline geçilir. Bu durum ekranda ve logda uyarı olarak gösterilir. Log başlığında exe sürümü, hedef hesap ve profil yolu bulunur.

## 6.1 Ön koşul

Kod yazmadan önce eğitmen laptopundan, aynı Wi-Fi'daki bir atölye PC'sine `ping` atılmalıdır. Ping gitmiyorsa modemde AP isolation veya misafir ağı açıktır ve SSH planı değişir.

## 7. Sorun bildirme

- "Sorun bildir" butonu doldurulmuş bir GitHub issue linki üretir: `https://github.com/<sahip>/<repo>/issues/new?title=...&body=...`.
- Gövde: PC adı, exe sürümü, teşhis özeti, log kesiti. URL uzunluk sınırı için log kırpılır.
- Link tarayıcıda açılır ve ekranda QR kod olarak gösterilir. Eğitmen kendi telefonundan okutup gönderir.
- Exe'de token yoktur. Çocuk GitHub hesabı açmaz.

## 8. Test ve yayın

1. Bir Windows 11 sanal makinesi.
2. Atölyede 2 pilot bilgisayar.
3. Pilot başarılıysa 42 bilgisayara geçilir.

## 9. Sonraki sürümler

- UDP yayınıyla talepleri listeleyen eğitmen paneli.
- Aracı sunucu (ör. Cloudflare Worker) ile otomatik issue gönderimi.
- Birden çok eğitmen anahtarı.
- Exe ile öğrenci kod hatalarına yardım.
