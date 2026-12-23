# KartOnar — Tasarım

Karar tarihi: 2026-12-19. Bu belge, grilling oturumunda verilen kararların tek kaynağıdır.

## 1. Amaç

Bir teknoloji atölyesinin robotik kodlama modülünde 42 adet Windows 11 bilgisayar var. Çocukların bu bilgisayarlarda karşılaştığı kurulum ve bağlantı hatalarını tek tıkla onaran bir Windows exe'si yapılacak. Exe'nin çözemediği durumlarda eğitmen, yerinden kalkmadan SSH ile o bilgisayara bağlanır.

## 2. Kapsam

### 2.1 Otomatik onarılanlar

- USB-seri sürücüsü eksik: CP210x ve CH340.
- COM port görünmüyor veya meşgul.
- Arduino IDE 2.x kurulu değil ya da bozuk.
- Board paketi eksik veya bozuk: `deneyap:esp32` ve `arduino:avr`.
- Upload hataları: port meşgul, yanlış port, boot modu.
- Bozuk IDE config ve cache klasörleri.

### 2.2 Desteklenen kartlar

- Deneyap Kart
- Deneyap Kart 1A
- Deneyap Kart 1A v2
- Arduino Uno (orijinal ve CH340'lı klon)

Deneyap Kart G atölyede kullanılmaz. Yalnız ona gereken derleyici ile hata ayıklama araçları (gdb, OpenOCD) kurulmaz, liste `manifest.json` içindeki `atlananAraclar` alanındadır. Böylece kart paketinin indirmesi 1,56 GB yerine 0,71 GB olur. arduino-cli dizini bulunan aracı kurulu saydığı için onarım bu araçlara boş dizin açar. Kart G gerekirse araç adları listeden çıkarılır, boş dizinler silinir ve kart paketi yeniden onarılır.

Her kartın hangi USB-seri çipini kullandığı uygulamada birincil kaynaktan doğrulanır ve `manifest.json` içine yazılır.

### 2.3 Kapsam dışı

- Çevrimiçi onarım yalnız manifestteki atölye kütüphanelerinin eksiklerini ve gereken bağımlılıkları kurar. Kurulu kütüphaneleri kaldırmak veya yükseltmek kapsam dışıdır.
- Tarama kütüphane adlarını önce `library.properties` dosyalarından okur. Hepsi bulunursa arduino-cli çalıştırılmaz, çünkü her listelemede bütün kataloğu okur. Eksik veya okunamayan varsa IDE ile gelen arduino-cli `lib list --json` için çalışır. Uygun IDE yoksa klasörden okunan sonuç geçerlidir. Tarama ağdan bir şey indirmez: arduino-cli açılışta eksik dizinleri kendisi indirdiği için taramada erişilemeyen bir proxy ile çalıştırılır. Onarım her zaman arduino-cli’ye sorar ve gerekirse onu indirir.
- Öğrencinin kendi kodundaki hatalar exe'nin işi değildir. Gerekirse eğitmen SSH ile bakar.

## 3. Teknoloji

- Dil ve arayüz: C# WinForms, hedef .NET Framework 4.8. Bu çatı Windows 11'de hazır gelir. Gömülü Win32-OpenSSH MSI ile exe yaklaşık 7 MB olur.
- Arayüz dili: Türkçe.
- Kart paketi kurulumu için önce IDE içindeki resources\app\lib\backend\resources\arduino-cli.exe aranır. Sürümü 2.3.3’ten eski olduğu bilinen IDE’ler lib list --json desteği olmadığı için atlanır. Uygun CLI bulunamazsa exe yanındaki payload klasörünün pinli CLI ZIP arşivi kullanılır. Çevrimiçi kipte manifestteki arşiv C:\ProgramData\KartOnar\cache altına indirilir ve SHA256 doğrulanır. CLI exe içine gömülmez. [Arduino ekibinin yol açıklaması](https://forum.arduino.cc/t/arudino-cli-exe-missing-from-2-3-2/1282627) IDE 2.3.2 içindir.
- CLI hedef oturumun sınırlı yetkileriyle çalışır. Geçici YAML, --config-file ile verilir. directories.data hedef profilin AppData\Local\Arduino15 yoludur. directories.user hedef profilin Documents\Arduino yoludur. Kartlar için core update-index ve core install, atölye için lib list --json, lib update-index ve lib install --no-overwrite kullanılır. [Kurulum betiklerini atlayan seçenekler](https://arduino.github.io/arduino-cli/1.6/commands/arduino-cli_core_install/) etkinleştirilir.
- M2 onarımlarını C# yürütür. Windows Installer, NSIS ve Arduino CLI doğrudan çağrılır.
- Yetki: exe yönetici olarak çalışır (manifest'te `requireAdministrator`). UAC parolasını eğitmen girer. Çocuk tek başına yönetici işlemi yapamaz.
- İmza: exe şimdilik imzasızdır (kod imzalama ertelendi, issue #6). Smart App Control (SAC) kapalı veya değerlendirme kipindeyken (0/2) tarayıcıdan indirilen exe SmartScreen uyarısında "Ek bilgi → Yine de çalıştır" ile açılır; PowerShell `irm ... | iex` yolu MOTW eklemez. SAC zorlamada (1) olan bilgisayarlarda imzasız exe engellenebilir; SAC kapatılmaz, bu ortamda geçici giriş `irm ... | iex` PowerShell akışıdır. Kod imzalama (SignPath Foundation / Azure Trusted Signing) gerekirse ileride yeniden değerlendirilir.
- Derleme: yerelde Linux'ta `dotnet build` ile derlenir (`Microsoft.NETFramework.ReferenceAssemblies` paketiyle). Release'ler GitHub Actions `windows-latest` üzerinde üretilir.

## 4. Dağıtım

İki dağıtım vardır; ikisi de aynı exe'yi kullanır.

| Dağıtım | İçerik | Kaynak |
|---|---|---|
| `KartOnar.exe` (küçük) | Yalnız exe | Her şeyi resmi kaynaklardan indirir |
| `KartOnar-Tam.zip` (büyük, flaş) | Exe ve yanında `payload\` klasörü | Offline çalışır |

- Exe, yanında `payload\` klasörü bulursa offline kip kullanır. Bulamazsa internetten indirir.
- `manifest.json` tüm sürümleri kilitler: Arduino IDE, `arduino-cli`, board paketleri, sürücüler, Win32-OpenSSH.
- Her dosyanın SHA256 değeri manifest'tedir. Hash tutmazsa kurulum yapılmaz.
- İndirme kaynağı resmi sitelerdir (Arduino, `deneyap:esp32` paket dizini, Microsoft Update Catalog). Bu yol sürücü dağıtım lisansı sorununu önler.
- CP210x ve CH340 sürücüleri Microsoft Update Catalog'daki WHQL imzalı CAB'lardan alınır. Üretici siteleri (Silicon Labs, WCH) otomatik istekleri engeller: biri 403 döndürür, diğeri JavaScript jetonu ister. Catalog URL'leri sabittir; dosya adındaki SHA1 Microsoft'un özetidir.
- Sürücü girdisi manifest'te `url`, `sha256`, `version`, `size`, `inf` ve kapsanan `usb` kimliklerini taşır. Onarım CAB'ı doğrular, `expand.exe -F:*` ile geçici dizine açar ve manifest'teki INF'i `pnputil /add-driver <INF> /install` ile kurar. INF yolu aranmaz, manifest'ten verilir. pnputil 259 (uygun aygıt yok veya daha yeni sürücü var) başarı sayılır, 3010 yeniden başlatma ister. Geçici dizin her durumda silinir.
- Büyük sürümü hazırlayan betik aynı manifest'i kullanır.
- Win32-OpenSSH MSI her iki dağıtımda da exe'ye gömülüdür, çünkü uzak destek internetsiz çalışmalıdır.
- Repo public'tir. `v*` tag'i atılınca GitHub Actions küçük exe’yi ve `KartOnar.exe.sha256` dosyasını Releases'a yükler. Büyük zip birincil olarak yerelde, flaş için üretilir. İş akışı elle çalıştırılıp `tam_paket` seçilirse ve zip 1.95 GiB altındaysa aynı sürüme eklenir. Aşarsa iş akışı açık hatayla durur. Böylece her etiket yaklaşık 2 GiB indirme yapmaz.
- Büyük paketi `scripts/payload-hazirla.py` hazırlar. Kart platformlarının Windows araç bağımlılıkları paket dizinlerinden çözülür ve `payload\Arduino15\staging\packages` altına konur.

Sınıfta ortak indirme (issue #87) aşağıdaki kurallara uyar.

- `scripts/dagit.py` dosyaları diskteki önbellekten `/sha/<özet>` yolunda sunar. İstek metni yalnız izin listesinin anahtarıdır. `/msi` ve `/tunel` yolları pilot betiği ve eski sürümler için kalır.
- “Önce sınıf sunucusu, olmazsa internet” kuralı `PaketKaynagi` içindedir. Onarım ve uzak destek aynı kodu kullanır. Sunucu henüz aranmadıysa 1 MB’a kadar olan paket önce en çok 10 saniye internetten denenir, çünkü arama 2 saniye sürer. Olmazsa sıra aynıdır. Pilot betiği exe içermediği için `yerel.ps1` dosyasını kullanmayı sürdürür.
- Sunucuya güvenilmez. İstemci yalnız özel IPv4 ve 42842 kaynaklı yanıtı kabul eder, yönlendirme ve sistem proxy’si kullanmaz, SHA256 uyuşmazsa internete döner. Art arda iki bozuk aktarımdan veya bir durgun ya da çok yavaş aktarımdan sonra o onarımda veya destek açılışında sunucu bırakılır. Teşhis iptal edilemediği için sunucuyu kullanmaz.
- Kart araçları `core update-index` sonrasında korumalı önbelleğe iner, sonra `Arduino15\staging\packages` altına kopyalanır. Kart dizini öğrencinin yazabildiği yerde olduğu için adlar, özetler ve boyutlar yalnız özeti `indexSha256` ile tutan dizinden, yerleşik araçlarınki manifestteki pinlerden alınır. Tutmazsa araçları `arduino-cli` internetten indirir. Kopya sırasında hedefin üst dizinleri kilitlenir, taşınamaz ve silinemez. Kilit, boş dizinin yerinde bağlantıya çevrilmesini önlemez. Bu yüzden oluşturulan dosyanın gerçek yeri, içerik yazılmadan önce tanıtıcısından alınıp kilitli dizinin gerçek yeriyle karşılaştırılır. Tutmazsa dosya tanıtıcısından silinir ve kopya durur. Yazma ve SHA256 denetimi aynı tanıtıcıyı kullanır. Özeti tutmayan eski dosya da yedeğe aynı denetimle taşınır ve geri yüklenir. `arduino-cli` bu dizinde özeti tutan arşivi yeniden indirmez, tutmayanı silip indirir ([1.6.1 kaynağı](https://github.com/arduino/arduino-cli/blob/v1.6.1/internal/arduino/resources/download.go)). Eksik araç bu yüzden kurulumu bozmaz.
- Sunucu, yayındaki kart dizini manifestteki özetten farklıysa HTTPS ile gelen güncel dizini yalnız araç listesi için kullanır. İstemci bu durumda o dizindeki araçları sunucudan istemez.

Çevrimiçi açılışta GitHub Releases üzerindeki son kararlı sürüm arka planda denetlenir. Ağ hatası yalnız günlüğe yazılır. Güncelle düğmesi kullanıcı onayı ister. Ön sürümler yalnız `--guncelle --on-surum` ile seçilebilir. Flaş kipinde açılış denetimi yapılmaz.

Yeni exe korumalı önbelleğe indirilir. Aynı yayındaki SHA256 dosyası aktarım bütünlüğünü denetler, yayımlayanın kimliğini kanıtlamaz. Yeni exe 10 saniye içinde `--surum` ile beklenen sürümü döndürmelidir. Ardından exe yanındaki `.yeni` kopyası da doğrulanır. Çalışan dosya `.old` adına taşınır. Yeni kopya yerine taşınamazsa veya arayüz yeniden başlatılamazsa eski dosya geri yüklenir. Sonraki arayüz açılışında eski kopya temizlenir.

### 4.1 Ad değişikliği (DeneyapOnar → KartOnar)

Karar tarihi 2026-12-20’dir (issue #37). Ad kullanım izni olmadığından uygulama, exe, veri dizini, görevler, kurallar ve depo KartOnar adını alır. Yalnız işlevsel teknik kimlikler kalır: `deneyap:esp32` paket kimliği, paket dizini URL’si ve kart model adları.

- `KorumaliDizin.Hazirla` önce güvenilmeyen yeni kökü ayırır, sonra `AdGecisi.VeriDizini` ile eski kökü tek bir `Directory.Move` çağrısıyla taşır. Taşıma atomiktir, bu nedenle yarım kalmış bir durum oluşmaz. Hata yeni kökü oluşturmadan yukarı iletilir ve sonraki açılışta yinelenir. Taşınan ağaç her açılıştaki sertleştirme denetiminden geçer. `CreateDirectory(Kok)` sonrasında kök yeniden denetlenir. Arada konan bağlantı veya standart kullanıcının oluşturduğu dizin sahiplenilmez, işlem durur ve sonraki açılış bu dizini ayırır.
- İki kök birden varsa birleştirilmez. Bu durum, taşıma başarısız olduktan sonra kapatma yolu yeni kökü oluşturduğunda ortaya çıkabilir. Yeni kök hazırlandıktan sonra `AdGecisi.EskiyiYedegeAl` eski kökü `yedek\DeneyapOnar-<GUID>` altına taşır ve kilitler. Bu adımın hatası yalnız günlüğe yazılır ve sonraki açılışta yinelenir.
- Eski kök bağlantıysa veya sahibi güvenilmiyorsa taşınmaz, `Ayir` ile ayrılır. Öğrenci eski adı önceden oluşturarak verisini yükseltilmiş köke sokamaz.
- SSH geçişi klasöre bağlı değildir, çünkü pilot betiği aynı adları klasör olmadan da oluşturur. Önce eski kurallar kayıt defterinden, eski görevler Görev Zamanlayıcı’dan aranır. Hiçbiri yoksa PowerShell başlatılmadan işaret yazılır. Bu denetim okunamazsa geçiş yine çalışır. Yeni `kapat.ps1` yazılır. Geçiş betiği `Destek/ad-gecisi.ps1` olarak gömülür; CI onu Windows PowerShell 5.1 ile ayrıştırır. Eski kurallar yeni ada taşınır. Eski görevler aynı tetikleyiciyle ve yeni betik yoluyla yeniden kaydedilir, ardından silinir. Süre görevinin gelecekte bir tetikleyicisi yoksa geçiş hata verir, çünkü geçmiş tarihli tek seferlik tetikleyici yeni görevde güvenilir çalışmaz. Yeni adlı görev varsa ezilmez. Hata olursa destek kapatılır. Geçiş veya kapatma tamamlanınca korumalı kökte `ad-gecisi-ssh.tamam` işareti yazılır. Bağlantı, dizin ya da sahibi veya ACL’i güvenilmeyen işaret geçerli sayılmaz; kaldırılır ve geçiş yeniden çalışır. İşaret yazılamazsa yalnız günlüğe yazılır.
- Güncelleyici çalışan dosyanın yolunu değiştirmez. `DeneyapOnar.exe` adıyla çalışan yeni sürüm `KartOnar.exe` varlığını indirip aynı dosyanın yerine koyar. Kısayollar bozulmaz.
- Sürümlerde `DeneyapOnar.exe` kopya varlığı yayımlanmaz. v0.3.0 ve öncesinde güncelleyici yoktur, bu nedenle bu adı arayan bir istemci yoktur.

## 5. Kullanıcı akışı

1. Exe açılınca otomatik teşhis yapar.
2. Ekranda yeşil/kırmızı bir liste görünür: sürücü, COM port, Arduino IDE, board paketleri.
3. "Hepsini onar" butonu tüm kırmızı satırları sırayla onarır. Her satırın kendi "Onar" butonu da vardır.
4. Onarımdan sonra teşhis yeniden çalışır.

### 5.1 IDE onarım sırası

1. Config ve cache klasörleri yedeklenip sıfırlanır (`%APPDATA%\arduino-ide`, `%LOCALAPPDATA%\Arduino15` içindeki cache).
   Ayrıca .arduinoIDE, Arduino15\staging ve AppData\Local\arduino taşınır. `deneyap:esp32` paket dizini URL’si yeniden yazılır. Diğer özel ayarlar yedekte kalır.
2. Hedef sürüm bulunamazsa veya eğitmen sorunun sürdüğünü onaylarsa kurucu doğrulanır, IDE kaldırılır ve manifest'teki sürüm tüm kullanıcılar için (`C:\Program Files`) yeniden kurulur.

### 5.2 Veri güvenliği

- `Documents\Arduino` (öğrenci kodları) hiçbir koşulda silinmez veya değiştirilmez. Exe bu klasörü yalnız okuyabilir.
- Silinecek her klasör önce `C:\ProgramData\KartOnar\yedek\<tarih>` altına taşınır.

### 5.3 Log

- Her teşhis ve onarım `C:\ProgramData\KartOnar\logs\` altına yazılır.
- `C:\ProgramData\KartOnar` her açılışta sertleştirilir: miras kapalı, yalnız Administrators ve SYSTEM yazar (Users kökü ve `cache`'i okur). Sahibi güvenilmeyen kök veya alt dizin (`surucu`, `cache`, `logs`, `yedek`) özyinelemesiz `takeown` ile alınır, kilitlenir ve `.bak` adıyla ayrılır. `surucu` ve `cache` ağacının tamamı, `logs` ve `yedek` yalnız dizin düzeyinde denetlenir.
- Satırın yazılışını ve okunuşunu yalnız `GunlukKaydi` bilir. Canlı özet, teknik detay, geçmiş ve otomatik gönderim onun kayıtlarını kullanır.
- Tarama tek kayıttır: yalnız ilk satırı damgalıdır. CLI'nin kimliklerle yinelediği damgalı teşhis satırları yeni tarama sayılmaz.
- Onarım hatası `Onarım hatası • ` ön ekiyle yazılır. Ön eki olmayan eski satırlar için tahmin yürütülmez.
- Ekranda "Logu kopyala" butonu vardır.
- SSH ile bağlanan eğitmen ilk olarak bu loga bakar.
- Log kutusu paketinin, destek kodunun ve tünel adresinin ortak örnekleri `tests/Sozlesme/log-paketi.json` dosyasındadır. C#, PowerShell, JavaScript ve Python testleri aynı dosyayı okur. Her dil kendi doğrulayıcısını taşır. Pakete alan eklenince önce bu dosya değişir.

Otomatik gönderim (issue #95) aşağıdaki kurallara uyar.

- Gönderim birimi pencerenin açılışından kapanışına kadar geçen süredir. Bu süredeki kayda değer günlükler tek kayıtta birleşir, böylece kart takıp çıkarmak kota harcamaz.
- `kuyruk\<günlük adı>.otomatik` işareti bekleyen günlüklerin adlarını tutar. Pencere açıkken kilitlidir. Süreç yarıda kesilirse kilit düşer ve sonraki açılış gönderir. Ham metin kopyalanmaz, adlar gönderim anında gizlenir.
- Elle paylaşımın kuyruğu ayrıdır. Maskesiz kayıtlar kendiliğinden, otomatik kayıtlar da `--logu-gonder` ile gitmez.
- İstek pencere kapandıktan sonra en çok 20 saniye sürer. Açılıştaki gönderim 10–90 saniye rastgele bekler. Güncelleme sonrasında günlüğü yeni sürüm gönderir. Kurucu ve kaldırıcı bu süreç için 25 saniyeye kadar bekler.
- Kutunun yanıtı kaybolursa sonraki deneme ikinci bir kayıt oluşturabilir. Oturum başlığı günlük dosyasının adını taşır ve `gecmis` aynı oturumu bir kez gösterir.
- Kutu, otomatik kayıtlara daha düşük sınır uygular (IP başına 10 dakikada 40, günde 350). Kalan haklar destek koduna ve elle paylaşıma ayrılır.
- Bir etki alanı hesabının adı çözülemezse gönderim yapılmaz ve günlük bekler. Yalın adlar da gizlenir. `deneyap` gibi ürün adıyla aynı olan hesaplar bunun dışındadır, çünkü `<kullanici>:esp32` metni hesabı açığa çıkarırdı.
- `scripts/gecmis.py` SSH bağlantısını ve bilgisayar seçimini `baglan.py` üzerinden yapar. Uzaktan gelen dosya adı biçimle denetlenir, yanıt boyutu ve süresi sınırlıdır, terminal kaçışları yazdırılmaz.
- `scripts/sinif.py` bilgisayarları `baglan.py` ile bulur, `gecmis.py`’nin sınırlı SSH çalıştırıcısıyla yalnız `--surum` ve `--teshis --json` çalıştırır. Sunucu anahtarını kendiliğinden kabul etmez. Tünel kayıtlarını kullanmaz, çünkü bunlar taklit edilebilir ve tek tek onay ister.
- `scripts/hiz.py` günlüklerdeki süre satırlarını aynı SSH yolundan salt okur. Satır biçimi `GunlukSatiri.Sure`’dedir, biri değişirse öteki de değişir. Kullanıcının onay penceresinde geçirdiği süre sayılmaz.
- `scripts/toplu.py` bilgisayar bulmayı, SSH çalıştırıcısını ve paralel çalıştırmayı `sinif.py` ile paylaşır. Uzakta yalnız sabit listedeki `--teshis --json`, `--onar <bileşen>` ve `--guncelle` çalışır. Onarım çıktısı metin olarak okunur, çünkü onarım hatası ve yeniden başlatma gereği JSON’da yoktur. Uzak betik iş bitene kadar bekler, çünkü betik biterse Windows SSH sunucusu altındaki süreçleri kapatabilir. Test bilgisayarında istemci aniden kesilince uzaktaki işlem sürdü. Yine de buna güvenilmez, onarımda bekleme sınırı uzak desteğin süresidir. Sonucu alınamayan işlem başarılı ya da başarısız sayılmaz. Önceki `--onar` veya `--guncelle` sürüyorsa yenisi başlamaz.
- Aynı numara uyarısı yalnız eğitmen araçlarındadır. Numara girilirken denetim yapılmaz, çünkü öğrenci bilgisayarı ağda yalnız uzak desteği açık olanları görebilir ve log kutusunun listesi yalnız eğitmene açıktır.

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
- SSH 2 saat sonra veya bilgisayar yeniden başlayınca otomatik kapanır (servis durur, firewall kuralı devre dışı bırakılır).
- "Desteği kapat" butonu servisi hemen durdurur ve kuralı devre dışı bırakır.
- Private key asla repoya girmez. Public key'in public repoda durması güvenlidir.

İlk kurulumda TCP 22 geçici olarak engellenir. Var olan sshd hizmeti yeniden kullanılır. Hizmet yoksa gömülü MSI doğrulanır ve sessiz kurulur. Windows Capability kullanılmaz. Kapatma eylemi C:\ProgramData\KartOnar\kapat.ps1 yolundadır. Betiğe yalnız Administrators ve SYSTEM yazabilir. Süre sonunda ve bilgisayar başladığında betiği `KartOnar-SSH-Destek` hizmeti çalıştırır. İki SYSTEM görevi yedektir. Biri bilgisayar başladığında, diğeri sürenin bitiminden iki dakika sonra aynı betiği çalıştırır. Her açılışta süre yenilenir. Kapatma, hizmeti ve görevleri de siler.

Açılışta cloudflared dosyası SSH adımlarıyla aynı anda hazırlanır. Tünel ancak yerel ağ kuralı doğrulanıp hazırlık engeli kalktıktan sonra başlar. SSH adımı başarısız olursa önce destek kapatılır, sonra indirme iptal edilir ve yarım dosya silinir. İndirme satırları tünel adımına kadar bekletilir, bu nedenle günlükteki saatleri indirmenin değil yazılmanın saatidir. Port filtreleri kural başına değil tek sorguda okunur. Yalnız yerel portlarında tam olarak 22 bulunan TCP izin kuralları devre dışı bırakılır; 20-25 gibi aralıklar kapsam dışıdır. `Get-WindowsCapability` denetimi yavaş olsa da atlanmaz, çünkü hizmet kaydı bekleyen bileşen işlemini göstermez. Sorgu tam bileşen adıyla yapılır, joker ad ölçümde daha yavaştı.

Açma, kapatma ve tüneli yeniden deneme sırasını `DestekAkisi` yürütür. Pencere ve komut satırı aynı akışı çağırır, akış başlangıç, bitiş ve hata satırlarını oturum günlüğüne yazar. Pencere yalnız onay alır ve sonucu gösterir. Komut satırı destek kodu istemez.

Açılış süresini kısaltan kurallar (issue #112) güvenlik sırasını değiştirmez.

- Bileşen sorgusu onay penceresi açılırken başlar, çünkü yalnız okur. Sonuç yalnız o onayın açılışında kullanılır, vazgeçilirse atılır. Sorgu bitmeden klasör hazırlığı dahil hiçbir şey değişmez. `sshd` hizmetinin durumu ve silinme işareti onaydan sonra okunur. Komut satırında onay olmadığı için sorgu açılışın içinde kalır.
- Eski tünelin hizmeti, görevi, süreci ve kaydı yoksa `kapat.ps1 -YalnizTunel` çalışmaz. Biri varsa, okunamazsa veya başka bir kapatma sürüyorsa çalışır ve sırasını bekler. Atlanınca betik `-Dene` ile, hiçbir şey değiştirmeden çalıştırılır. Kapanışın bütün yolları bu betiği kullandığı için betiğin engellendiği bilgisayarda destek açılmaz.
- Hazırlık engeli, yerel ağ kuralı ve doğrulama tek PowerShell sürecinde, ayrı betikler olarak sırayla çalışır (`PowerShellOturumu`). Uygulama her betiğin sonucunu bekler; süre hizmeti denetimi yine engelin kaldırılmasından hemen önce ve sonradır. Süreç kapanır veya yanıt vermezse adım başarısız sayılır, süreç öldürülür ve destek kapatılır. Kapatma betiği ayrı süreçtir.
- Yedek görevler Görev Zamanlayıcı'ya XML ile kaydedilir. Windows CI, sonucu `Register-ScheduledTask` ile oluşan görevle karşılaştırır.
- Güvenlik duvarı kuralları `HNetCfg` ile oluşturulmaz. `kapat.ps1` kuralı `-Name` ile arar, o yolla oluşan kuralı bulamaz.

Süre ve tünel Görev Zamanlayıcı'ya bağlı değildir (issue #88). Windows, enerji tasarrufunda yalnız kullanıcı oturumunda çalışan görevleri tetikler, [diğerlerini erteler](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/energy-saver). Test bilgisayarında SYSTEM hesabındaki tünel görevi 60 saniye kuyrukta kaldı. Nedenin enerji tasarrufu olduğu henüz kanıtlanmadı. Bunun yerine destek süresince iki geçici hizmet çalışır.

- `KartOnar-SSH-Destek` küçük bir hizmet programıdır (`hizmet/`). Exe'ye gömülüdür, `cache\<SHA256>` altına yazılır, özeti ve izinleri doğrulanır. Çalışan KartOnar.exe kopyalanmaz, çünkü diskteki dosya öğrencinin değiştirebildiği bir klasörde olabilir. Hizmet iki saniyede bir iki sınıra bakar: duvar saati ve açılıştan beri geçen süre (`GetTickCount64`). İkisi de uykuyu sayar, bu yüzden uykuda dolan süre uyanınca görülür. İkinci sınır sayesinde saat geri alınsa da destek uzamaz. Kapatma hata verirse bir dakika sonra yeniden dener.
- Süre kararları `src/Core/DestekSuresi.cs` içindedir: hizmet ve görev sırası, yenileme, izleyici denetimi, devralma ve gösterilen bitiş. `WindowsSureOrtami` yalnız okuyup yazar, testler bellek içi ortam kullanır. Kayıt biçimi ve dolma kuralı `src/Core/BitisKaydi.cs` içindedir. Hizmet programı aynı dosyayı bağlı kaynak olarak derler, bu yüzden dosya başka koda bağlanmamalıdır. Uygulamanın gösterimdeki beş saniyelik payı hizmetin kuralında yoktur.
- Bitiş zamanı hizmet kaydının altındaki geçici (volatile) anahtardadır. Süre yenilenince yalnız bu anahtardaki iki sınır değişir. Yenileme hata verirse destek kapatılır. Anahtar yeniden başlatmada kaybolur. Hizmet otomatik başladığı için kaydı bulamaz ve desteği hemen kapatır. Hizmet süreci çökerse Windows onu yeniden başlatır ve süre korunur.
- Süresi dolmuş hizmet yeniden kullanılmaz. Yeni açılış, süren kapatmanın bitmesini bekler. `kapat.ps1` çalıştığı sürece `kapat.kilit` dosyasını açık tutar; hizmet, yedek görev ve uygulama aynı anda kapatmaz. Uygulama açılışın sonunda bu kilidi bekler ve süre hizmeti çalışmıyorsa desteği kapatır. Eski sürümün açtığı destekte yalnız tünel yeniden denenirse kalan süre uzatılmadan hizmete geçer. Yedek görevin iki dakikalık payı süreye eklenmez, gerçek bitiş görevin açıklamasındadır.
- Hızlı başlatma açıkken bilgisayarı kapatıp açmak yeniden başlatma sayılmaz. Hizmet ve geçici kayıt korunabilir. Bu durumda desteğin açılışta değil, ilk bitiş saatinde kapanması beklenir. Süre kapalıyken dolduysa açılışta kapanmalıdır. Bu davranış denenmedi.
- `KartOnar-SSH-Tunel`, `cloudflared` dosyasının kendisidir. [cloudflared hizmet yöneticisiyle konuşabildiği için](https://github.com/cloudflare/cloudflared/blob/2026.12.2/cmd/cloudflared/windows_service.go) ayrı bir sarmalayıcı veya süreçler arası iletişim gerekmez. Süreç ölürse tünel kendiliğinden açılmaz, SSH ve süre etkilenmez.
- `kapat.ps1` süre hizmetini en son, diğer adımlar hatasız bitince kaldırır. Betiği bu hizmet başlatmış olsa da süreci betik bitene kadar yaşar.
- Pilot betiği exe içermediği için görevleri kullanmayı sürdürür. Enerji tasarrufunda tüneli açılmayabilir ve kapanışı gecikebilir.

sshd hizmeti `WindowsHizmeti` ile doğrudan hizmet yöneticisinden sorgulanır, başlatılır ve durdurulur. Bekleme ve bağımlı hizmet kuralları `Start-Service`, `Stop-Service` ve `Restart-Service` ile aynıdır. `kapat.ps1` güvenlik duvarı kurallarını tek sorguda okur. Tünel, kural ve sshd bölümleri birbirinin hatasından etkilenmez. Bunlardan biri hata verirse TCP 22 engeli, kapanış görevleri ve süre hizmeti yerinde kalır, böylece kapatma yeniden denenebilir. Adın bulunamaması dışındaki sorgu hataları da kapatma hatası sayılır. Adım süreleri `Kapatma sureleri` ve `Tunel sureleri` satırlarında görünür. Açılış, tarama, çalışma klasörü, uzak destek, PowerShell ve arayüz takılması ölçümleri `Süre • ` ile başlar. Açılış süreleri sürecin başlangıcından, uzak destek süreleri düğmeye basılmasından başlar. Ekrandaki özet bu satırları göstermez.

Atölye numarası ve bağlanma (issue #93) aşağıdaki kurallara uyar.

- Numara ve rastgele kurulum kimliği korumalı kökteki `atolye.txt` dosyasındadır. Güvenilmeyen veya bozuk içerik yok sayılır, geçici okuma hatası dosyayı ezmez.
- Öğrenciler değiştirmesin diye numara bir kez yazılır. `AtolyeDosyasi.NumaraYaz` kayıtlı numara varsa hata verir, arayüz de düğme yerine etiket gösterir.
- Öğrenci bilgisayarında yeni dinleyici açılmaz. Destek açılırken `sshd_config` başına `VersionAddendum KartOnar/1 …` satırı yazılır. sshd bu metni bağlantının ilk satırında gönderir. Görünürlük mevcut SSH kuralıyla aynıdır: yalnız destek açıkken ve yalnız LocalSubnet.
- Süre yenileme sshd’yi yeniden başlatmaz, bu nedenle duyurudaki kapanış zamanı alt sınırdır.
- Ağdan gelen numara, ad, hesap ve kimlik güvenilmezdir. `scripts/baglan.py` bunları biçimle denetler ve SSH’ı argüman listesiyle çalıştırır. Duyuru ve tünel kaydı taklit edilebilir. Yalnız künyesi tümüyle aynı kayıtlar birleşir, çelişenler uyarıyla ayrı görünür. Yalnız tünel kaydında bulunan bilgisayara bağlanmadan önce onay istenir. Kimliğe bağlı `HostKeyAlias`, ilk onaydan sonra farklı anahtarlı bir sunucuyu reddeder.
- Numara ve kimlik ham günlüğe yazılmaz, yalnız gönderilen paketin alanlarıdır. Bu nedenle GitHub bildirimine girmez.

### 6.1 Ön koşul

Kod yazmadan önce eğitmen laptopundan, aynı Wi-Fi'daki bir atölye PC'sine `ping` atılmalıdır. Ping gitmiyorsa modemde AP isolation veya misafir ağı açıktır ve SSH planı değişir.

## 7. Sorun bildirme

- "Sorun bildir" butonu doldurulmuş bir GitHub issue linki üretir: `https://github.com/<sahip>/<repo>/issues/new?title=...&body=...`.
- Gövde: PC adı, exe sürümü, teşhis özeti, log kesiti. URL uzunluk sınırı için log kırpılır.
- Link tarayıcıda açılır ve ekranda QR kod olarak gösterilir. Eğitmen kendi telefonundan okutup gönderir.
- Exe'de token yoktur. Çocuk GitHub hesabı açmaz.
- Gövdedeki kullanıcı adı ve profil yolları `<kullanici>` veya `<profil>` ile maskelenir. PC adı görünür kalır.
- Üç link aynı üreticiden çıkar. Kopyalanan tam link en çok 7000 karakterdir. Tarayıcıda açılan link en çok 2000 karakterdir, çünkü ShellExecute uzun URL'yi kesebilir. QR link sürüm 30, L düzeyinde en çok 1732 bayttır. Tam log kesiti yalnız kopyalanan linktedir.
- Komut satırında `--bildir` linki yalnız yazdırır, tarayıcı açmaz.

## 8. Test ve yayın

1. Bir Windows 11 sanal makinesi.
2. Atölyede 2 pilot bilgisayar.
3. Pilot başarılıysa 42 bilgisayara geçilir.

### 8.1 Pilot bulguları

19 Aralık 2026 tarihli Windows 11 build 26200 pilotunda atölye hesabı yerel yönetici grubundaydı. ConsentPromptBehaviorAdmin=5 olduğundan UAC yalnız onay istedi. §3’teki eğitmen parolası varsayımı bu bilgisayarda geçerli değildir. Diğer bilgisayarların hesap türleri ayrıca doğrulanmalıdır.

Yavaş ağdaki OpenSSH.Server Capability kurulumu arka planda sürerek MSI kurulumunu da engelledi. Pilotta yeniden başlatma kilidi çözdü. 1618 çıkış kodunda kullanıcıya yeniden başlatma önerilir.

## 9. Sonraki sürümler

- UDP yayınıyla talepleri listeleyen eğitmen paneli.
- Aracı sunucu (ör. Cloudflare Worker) ile otomatik issue gönderimi.
- Birden çok eğitmen anahtarı.
- Exe ile öğrenci kod hatalarına yardım.
