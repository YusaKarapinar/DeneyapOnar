# KartOnar

Atölye bilgisayarlarında Arduino IDE, kart ve sürücü sorunlarını bulup onaran Windows 11 uygulaması. Arayüzü Türkçedir.

- **Denetler:** sürücüler, COM portu, Arduino IDE, kart paketleri, atölye kütüphaneleri, disk alanı ve çakışan kurulumlar.
- **Onarır:** IDE’yi kurar veya ayarlarını sıfırlar, `deneyap:esp32` ve `arduino:avr` kart paketlerini, CP210x ve CH340 sürücülerini ve eksik kütüphaneleri kurar. Seri portu tutan programı gösterir, onayınızla kapatır.
- **Eğitmene yardım eder:** sınıftaki bilgisayarlara uzaktan bağlanma, hepsinin durumunu tek ekranda görme ve aynı işlemi birçoğunda çalıştırma.

KartOnar’ın doğrudan indirdiği paketler kurulmadan önce SHA256 ile doğrulanır.

- **Kullanım:** [İndirme](#windowsta-indir), [Teşhis](#teşhis), [Onarım](#onarım), [Güncelleme](#güncelleme), [Günlüğü paylaş](#günlüğü-paylaş), [Sorun bildirme](#sorun-bildirme), [Atölye numarası](#atölye-numarası), [Uzak destek](#uzak-destek)
- **Eğitmen:** [Eğitmen komutları](#eğitmen-komutları), [Bilgisayara bağlanma](#bilgisayara-bağlanma), [Sınıfın durumu](#sınıfın-durumunu-görme), [Toplu işlem](#toplu-işlem), [Günlükleri okuma](#günlükleri-okuma), [Süreler](#nerede-zaman-harcanıyor), [Sınıfta ortak indirme](#sınıfta-ortak-indirme), [Flaş paketi](#flaş-paketi-hazırlama), [Çevrimdışı içerik](#çevrimdışı-içerik), [Komut satırı](#komut-satırı)
- **Geliştirici:** [Derleme](#linux-üzerinde-derleme), [Windows doğrulaması](#windows-11-doğrulama-planı), [Eski addan geçiş](#eski-addan-geçiş)

## Windows’ta indir

Tarayıcının adres çubuğuna **[yusakarapinar.github.io/KartOnar/i](https://yusakarapinar.github.io/KartOnar/i)** yazıp Enter’a basın. `KartOnar` adındaki büyük harflere dikkat edin.

PowerShell’den de aynı adresi açabilirsiniz.

```powershell
start https://yusakarapinar.github.io/KartOnar/i
```

Windows 11 için iki seçenek vardır. İkisi de çalışırken yönetici izni ister.

- **[KartOnar-Setup.exe](https://github.com/YusaKarapinar/KartOnar/releases/latest/download/KartOnar-Setup.exe)** önerilen kurulumdur. Açık KartOnar pencerelerini kapatıp kurulumu çalıştırın. Tüm kullanıcılar için `C:\Program Files\KartOnar` altına kurulur, Başlat menüsüne ve masaüstüne kısayol ekler. Kurulum dosyasını silebilirsiniz.
- **[KartOnar-Portable.exe](https://github.com/YusaKarapinar/KartOnar/releases/latest/download/KartOnar-Portable.exe)** doğrudan açılır. KartOnar için kısayol veya kaldırma kaydı oluşturmaz. Sonraki kullanımlar için EXE’yi saklayın.

Windows Ayarları → Uygulamalar → Yüklü uygulamalar → KartOnar üzerinden kaldırabilirsiniz. Kaldırma işlemi Arduino IDE’yi, sürücüleri, kart paketlerini, projeleri veya `C:\ProgramData\KartOnar` altındaki günlük, önbellek ve yedekleri silmez. Uzak desteği sonlandırmak için kaldırmadan önce **Desteği kapat** düğmesini kullanın.

## Teşhis

Pencere açılınca bilgisayar kendiliğinden denetlenir. Sürücüler, COM portu, Arduino IDE, kart paketleri, atölye kütüphaneleri, disk alanı ve çakışan kurulumlar ayrı satırlarda görünür. Teşhis kurulumları değiştirmez. Onarılacak satır yoksa ana düğme “IDE’yi aç” veya “Yeniden tara” olur.

“Atölye kütüphaneleri” satırı hedef hesabın `Documents\Arduino` klasörünü denetler. “Hepsini onar”, satır düğmesi veya `--onar kutuphaneler` yalnız eksik kütüphanelerin en yeni sürümünü kurar. Kurulu sürümler korunur. Bu onarım çevrimdışı kipte kullanılamaz.

## Onarım

Önce çalışmalarınızı kaydedin. Hedef hesabı onay ekranından kontrol edin. “Hepsini onar” yalnız kırmızı ve desteklenen satırları çalıştırır. Farklı sürümleri ve sağlıklı görünen IDE’yi satır düğmesinden onarabilirsiniz. Pencere başlığı etkin adımı gösterir (ör. `Adım 2/3 · Arduino IDE`). Her ara teşhiste kalan onarımlara göre toplam güncellenir. Uygulamanın doğrudan indirdiği dosyalar için pencere ve CLI aktarılan miktarı ve ortalama hızı gösterir. Sunucu boyutu bildirirse yüzde de görünür. 100 ms’den kısa indirmelerde hız gösterilmez. İptal etkin kurucunun bitmesini bekler.

IDE ayarları, önbellek ve değiştirilen kart sürümleri C:\ProgramData\KartOnar\yedek\yyyyMMdd-HHmmss-fff-GUID altına taşınır. Özel kart dizinleri dahil eski yapılandırma yedekte kalır. Yalnız `deneyap:esp32` paket dizini URL’si yeniden eklenir. IDE sürümü doğruysa ayar sıfırlama sonrasında IDE’nin açıldığını elle kontrol edin. Onarım başarısız olursa logu inceleyin ve gerekirse yedekleri eski yollarına geri taşıyın.

Onarım öncesinde profil ve sistem sürücülerinin boş alanı seçilen hedeflerin tahmini ihtiyacıyla karşılaştırılır. Yetersiz alan onarımı durdurur. Gereken alanın 1,3 katından az yer kaldığında uyarıyla devam edilir. Loglar ProgramData\KartOnar\logs altındadır.

## Güncelleme

Arayüz açılışta yalnız kararlı sürümü denetler. Güncelle düğmesi, atlanan sürümler dahil gelen değişiklikleri gösterir ve onaydan sonra uygulamayı yeniden başlatır. Exe yanında `payload\` varsa açılış denetimi atlanır. Komut satırından yine güncelleme yapılabilir.

Her iki sürümde güncelleyici çalıştırdığınız dosyayı yerinde yeniler. Taşınabilir sürümü kurulumluya dönüştürmez. [KartOnar.exe](https://github.com/YusaKarapinar/KartOnar/releases/latest/download/KartOnar.exe) güncelleme ve eski bağlantılar için aynı taşınabilir dosyadır. İki paket henüz yayımlanmadıysa bu bağlantıyı kullanın.

## Günlüğü paylaş

“Günlüğü paylaş” düğmesi, onayınızla geçerli oturumun **maskesiz** günlüğünü log kutusuna gönderir ve bir kod gösterir.

Kodu veya QR bağlantısını bilen herkes logu 7 gün okuyabilir. Aynı oturumda “Sorun bildir” bağlantıyı GitHub gövdesine ekler. **Herkese açık issue yayımlarsanız maskesiz log da bağlantıdan erişilebilir.** Yerel ham log korunur. 1 MiB sınırında yalnız gönderilen kopyanın başı kırpılır. `logs\gonderilenler.json` kodu, zamanı, dosyayı ve sonucu tutar. Yeni oturumlarda 90 günden eski ve toplam 50 MB'ı aşan loglar temizlenir. `kuyruk` elle paylaşımdan en fazla 10 kaydı saklar. Bunlar yalnız düğmeyle veya CLI komutuyla yeniden denenir.

**Otomatik gönderim.** Pencere kapanınca o açılışın günlükleri tek kayıt olarak log kutusuna gider. Onay sorulmaz, pencerede “Günlükler eğitmenine otomatik gönderilir.” yazar. İnternet yoksa, bilgisayar kapatılırsa veya gönderim yarıda kalırsa sonraki açılışta sürer.

- **Gönderilir:** teşhis sonuçları, teknik günlük, Windows ve KartOnar sürümleri, atölye numarası ve kurulum kimliği.
- **Gizlenir:** Windows kullanıcı adları ve profil yolları, Windows bilgisayar adı, Wi-Fi adı, IP adresleri, OneDrive kurum adı, e-posta adresleri, hesap SID'leri, tünel adresi, destek ve log kodları. Kullanıcı adı bu bilgisayarda profili olan her hesap için aranır. Adla aynı olmayan yazımlar (ör. takma ad, klasör adındaki gerçek ad) tanınmaz. Hesap adı `deneyap` veya `arduino` gibi bir ürün adıysa yollarda gizlenir, paket adlarında kalır.
- **Gönderilmez:** sorunsuz ve işlem yapılmamış taramalar, “Günlüğü paylaş” ile gönderilmiş günlükler, komut satırı çalıştırmaları ve yerel derlemeler (`0.0.0`).
- Bir bilgisayar günde en çok 5 otomatik kayıt gönderir. Kutu reddederse 10 dakika denemez. Kalan günlükler sonraki kayda eklenir. Durum `logs\otomatik-gonderilenler.json` dosyasındadır.
- Kayıt 7 gün durur. Eğitmen anahtarı olan veya kodu bilen okuyabilir. Kod ekranda gösterilmez.

## Sorun bildirme

“Sorun bildir” düğmesi doldurulmuş bir GitHub issue linki üretir ve varsayılan tarayıcıda açar. Aynı pencerede bir QR kod ve “Linki kopyala” düğmesi vardır. Eğitmen QR kodu kendi telefonuyla okutup issue’yu gönderir. Exe’de token yoktur.

Gövdede bilgisayar adı, exe sürümü, Windows build, teşhis satırları ve log kesiti bulunur. Log kesiti önceki log dosyasıyla bu oturumun logundan oluşur. Kullanıcı adları ve profil yolları maskelenir; örneğin `C:\Users\ali` yolu `C:\Users\<kullanici>` olur. Sığmayan eski log satırları atılır ve gövdede belirtilir. “Linki kopyala” en çok 7000 karakterlik tam linki verir; tam log için bunu tarayıcıya yapıştırın. Tarayıcıda otomatik açılan link en çok 2000 karakterdir, çünkü Windows uzun adresleri kesebilir. QR kod en çok 1732 baytlık bir link taşır; sürüm 30 QR kodun sınırı budur.

## Atölye numarası

**Atölye numarası**, bilgisayarın üstündeki etikette yazan 1–999 arası sayıdır. Üst şeritteki “Numara gir” düğmesinden bir kez girilir ve onaylanır. Sonra yalnız “PC 12” yazısı görünür, numara uygulamadan değiştirilemez. Yanlış girilirse eğitmen, yönetici olarak aşağıdaki dosyadan yalnız `NUMARA` satırını siler ve uygulamayı yeniden açar. Zorunlu değildir ve Windows adını değiştirmez. Her kurulum ayrıca rastgele bir kimlik üretir. İkisi `C:\ProgramData\KartOnar\atolye.txt` dosyasında durur ve güncellemede korunur. Dosya bozulursa “Numara gir” yeniden görünür. Bir diskin görüntüsünü başka bilgisayarlara kopyalayacaksanız önce bu dosyayı silin, yoksa kopyalar aynı kimliği taşır. Numara ve kimlik uzak destek penceresinde, gönderilen günlükte ve tünel kaydında yer alır, GitHub bildirimine eklenmez.

## Uzak destek

“Uzak destek aç” önce yerel ağda SSH üzerinden yönetici erişimi verir. Ardından Cloudflare Quick Tunnel ile aynı SSH hizmetini internet üzerinden erişilebilir hâle getirir. Oturum açmak için eğitmenin özel anahtarı gerekir. Bilgisayar adı, IPv4 adresleri, Wi-Fi adı ve kalan süre ekranda görünür. SSID okunamadığında “bilinmiyor” gösterilir. Yeniden açma iki saatlik süreyi yeniler. Yeniden başlatma, sürenin dolması veya “Desteği kapat” hizmeti durdurur. SSH oturumları kesilebilir.

KartOnar ilk kullanımda yaklaşık 56 MB boyutundaki `cloudflared` dosyasını [resmî sürümden](https://github.com/cloudflare/cloudflared/releases/tag/2026.12.2) veya `payload\` içinden alır. Her başlatmada SHA256 doğrulanır. Tünel kurulamazsa yerel SSH açık kalır. `--uzak-destek ac` ve `--uzak-destek durum` çıktısında geçici adres veya tünel uyarısı görünür. Tünel hatası tek başına çıkış kodunu değiştirmez.

Çalışan tünelde süre yenileme adresi ve bağlantıyı korur. Tünel, destek süresi dolunca SSH ile birlikte kapanır. Yeni tünel için varsayılan protokol `auto` olur. Pilot ağda karşılaştırmak için desteği kapatıp `--uzak-destek ac --protokol http2` kullanın. Farklı Wi-Fi ağları arasında canlı doğrulama henüz yapılmadı.

Arayüz, açık bir tüneli ilk gördüğünde ve tünel adresi değişince bilgisayar adını, Windows hesap adını, tünel adresini, atölye numarasını, kurulum kimliğini ve kapanış zamanını log kutusuna gönderir. Kayıt `scripts/tunel-kod.ps1` biçimindedir; numara, kimlik ve kapanış zamanı ek alanlardır. Dönen altı karakterli kod “Uzak destek” penceresinde görünür. Eğitmen kodu bu pencereden veya log kutusunun `/liste` ucundan alır ve `python3 -I scripts/baglan.py <KOD>` ile bağlanır. Süre yenileme yeni kayıt oluşturmaz. Kodu bilen herkes bu bilgileri 7 gün okuyabilir. Gönderim başarısız olursa destek açık kalır, pencerede “Kod alınamadı, adresi kullan.” yazar ve uygulama aynı adres için yeniden denemez. Destek kapanınca kod pencereden silinir, ancak kayıt `/liste` sonucunda kalır. Bir bilgisayar için en yeni kaydı kullanın. Komut satırındaki `--uzak-destek` kayıt göndermez ve kod yazdırmaz.

**Uygulama olmadan, kısa kodla tünel açmak için** öğrenci yönetici PowerShell’de şu satırı çalıştırır.

```powershell
irm yusakarapinar.github.io/KartOnar/t.txt|iex
```

Betik bilgisayar adını, Windows kullanıcı adını ve tünel adresini log kutusuna gönderir. Kodu bilenler bu bilgileri okuyabilir. Altı karakterli kodu yalnız eğitmenle paylaşın. Kod alınamazsa ekrandaki adresi iletin. Tünel iki saat sonra kendiliğinden kapanır.

## Eğitmen komutları

Komutlar eğitmenin bilgisayarında çalışır. Python 3.11 veya üstü, `ssh` ve `~/.ssh/deneyap_ed25519` anahtarı gerekir. Öğrenci bilgisayarında uzak destek açık olmalıdır. Yalnız `gecmis`, log kutusuna gönderilmiş günlükleri destek kapalıyken de gösterir.

| Komut | Ne yapar |
|---|---|
| `sinif` | Bütün bilgisayarların durumunu gösterir |
| `baglan 12` | 12 numaralı bilgisayara bağlanır |
| `toplu 12,15 onar CH340` | Aynı işlemi seçilen bilgisayarlarda çalıştırır |
| `gecmis 12` | 12 numaranın günlüklerini gösterir |
| `hiz` | Uygulamanın en çok nerede beklettiğini gösterir |

Linux’ta komutları her terminalde kısa adıyla kullanmak için depo kökünde bir kez şunu çalıştırın, sonra yeni bir terminal açın.

```sh
for k in baglan sinif toplu gecmis hiz; do
  echo "alias $k='python3 -I \"$PWD/scripts/$k.py\"'"
done >> ~/.bashrc
```

Kısayol kurmadan da çalışır: `python3 -I scripts/sinif.py`.

## Bilgisayara bağlanma

**Numarayla bağlanmak için** eğitmen şu komutları kullanır.

```sh
baglan                     # uzak desteği açık bilgisayarları listeler
baglan 12                  # 12 numaralı bilgisayara bağlanır
baglan --ag 10.20.4.0/22   # taranacak ağı elle verir
baglan --tunel             # tünel kayıtlarını da ekler, eğitmen anahtarını sorar
```

Araç yerel ağda 22 numaralı portu tarar ve sshd’nin sürüm satırındaki numarayı, kimliği, Windows adını, hesabı ve kapanış zamanını okur. Bunun için internet, log kutusu veya öğrenci bilgisayarında ek bir dinleyici gerekmez. Bu bilgileri destek açıkken aynı yerel ağdaki herkes okuyabilir. Yalnız `/20` ve daha küçük özel ağlar taranır. Ağ daha genişse yalnız yakın adresler taranır ve araç bunu bildirir. İstemci yalıtımı varsa bilgisayarlar bulunamaz, bu durumda tünel gerekir.

`EGITMEN_ANAHTARI` ortam değişkeni varsa veya `--tunel` verilirse log kutusundaki tünel kayıtları da listelenir. Bunlar için `cloudflared` gerekir. Log kutusuna erişilemezse yerel liste yine çalışır. Bilgisayar iki yoldan da açıksa yerel ağ kullanılır.

Aynı numara farklı kurulumlarda varsa `baglan`, `sinif` ve `gecmis` uyarır ve nasıl düzeltileceğini yazar. Uyarı bilgi amaçlıdır, çünkü ağdaki numara taklit edilebilir. `baglan` hangisine bağlanacağını sorar. “en az 1:05” kalan süredir. Süre yenilenirse gerçek süre daha uzundur, çünkü duyuru ancak destek kapatılıp açılınca yenilenir. Destek açıkken girilen numara için de aynısı geçerlidir. İlk bağlantıda SSH sunucu anahtarını onaylatır ve anahtarı kurulum kimliğine bağlar, böylece IP değişince denetim sürer. Bu sürümden önceki uygulamayla açılan yerel destek numarasız bir uyarı satırında IP ile görünür.

**Kodla bağlanmak için** eğitmen, `ssh`, `cloudflared` ve `~/.ssh/deneyap_ed25519` anahtarının bulunduğu bilgisayarda depo kökünden örnek kodu değiştirerek çalıştırır.

```sh
python3 -I scripts/baglan.py K7M2QX
```

Bağlanmadan komutu görmek için `--yalniz-yazdir` ekleyin.

**Adresle elle bağlanmak için** eğitmen bilgisayarına `cloudflared` kurun. Çıktıdaki adresin `https://` sonrasını aşağıdaki iki örnek alan adının yerine yazın. `hesap` yerine hedef bilgisayardaki yönetici hesabını kullanın.

~~~sh
ssh -o ProxyCommand="cloudflared access ssh --hostname ornek.trycloudflare.com" hesap@ornek.trycloudflare.com
~~~

Pilot betiği varsayılan olarak yalnız yerel SSH açar. Tünel için yönetici PowerShell’de depo kökünden `.\scripts\pilot-ssh-ac.ps1 -Tunel` çalıştırın. Pages sürümünde `& ([scriptblock]::Create((irm https://yusakarapinar.github.io/KartOnar/ac.txt))) -Tunel -Protokol http2` kullanılabilir. Hemen kapatmak için `Start-ScheduledTask -TaskName KartOnar-SSH-Sure` çalıştırın.

Bu işlem mevcut yönetici anahtarlarını ve SSH yapılandırmasını ProgramData\ssh içinde .bak uzantısıyla yedekler. Kapatma önceki SSH ayarlarını veya diğer TCP 22 izin kurallarını geri yüklemez. Yalnız bu yönetim biçimi için ayrılmış atölye bilgisayarlarında kullanın. Anahtar izinleri [Microsoft Windows OpenSSH kılavuzuna](https://learn.microsoft.com/en-us/windows-server/administration/openssh/openssh-server-configuration) göre SID ile ayarlanır. Özel Include veya sertifika ayarları varsa otomatik değişiklik durur.

## Sınıfın durumunu görme

**Bütün bilgisayarları tek ekranda görmek için** şu komutu kullanın.

```sh
sinif                            # --ag 10.20.4.0/22 ile ağ elle verilebilir
```

```text
  ✓ 1 sağlam   ✗ 1 sorunlu   ? 1 yanıt vermedi

    No   Bilgisayar   Sürüm    Durum
    ────────────────────────────────────────
  ✓ 3    PC-03        0.15.0   sağlam
  ✗ 12   PC-07        0.15.0   sorunlu
         └ Arduino IDE, CH340 (uyarı)
  ? 13   PC-08        -        yanıt vermedi

  Uzak desteği kapalı bilgisayarlar görünmez.
```

Araç yerel ağda uzak desteği açık bilgisayarları `baglan` ile aynı yoldan bulur ve aynı anda en çok 48 tanesinde `--teshis` çalıştırır. Onarım yapmaz. Tünel kayıtlarına bakmaz. Yalnız `C:\Program Files\KartOnar` altına kurulu uygulama kullanılır, taşınabilir kopya çalıştırılmaz. Takılı kart olmaması sorun sayılmaz. Numarasız bilgisayarlar altta ayrıca yazar, aynı numarayı taşıyanlar için uyarı çıkar.

Anahtar parolalıysa araç parolayı başta bir kez sorar ve 4 saat hatırlar. Bir bilgisayara ilk kez bağlanacaksanız önce `baglan 12` ile sunucu anahtarını onaylayın, yoksa sonuç “bakılamadı” olur. Bütün bilgisayarlar sağlamsa çıkış kodu 0, değilse 1 olur.

## Toplu işlem

**Aynı işi birden çok bilgisayarda yapmak için** şu komutları kullanın.

```sh
toplu 12,15,20-25 teshis     # yalnız denetler
toplu 12,15 onar CH340       # verilen bileşeni onarır
toplu hepsi onar hepsi       # bulunan bütün bilgisayarlarda hatalı bileşenleri onarır
toplu hepsi guncelle         # KartOnar'ı günceller
```

Araç bilgisayarları `sinif` gibi yerel ağda bulur, listeyi ve işlemi gösterir, onay almadan başlamaz. Aynı numarayı veya kurulum kimliğini taşıyan kayıtları kendiliğinden seçmez, hangisi olduğunu sorar. Bir bilgisayara ilk kez bağlanacaksanız önce `baglan 12` ile sunucu anahtarını onaylayın. Bileşen adları [Komut satırı](#komut-satırı) bölümündedir.

Onarım ve güncelleme aynı anda en çok 4 bilgisayarda çalışır. Onarım en çok 2 saat (uzak desteğin süresi), güncelleme 15 dakika beklenir. `--zorla` kullanılmaz. Arduino IDE açıksa o bilgisayarda onarım başarısız olabilir, önce kapattırın.

Sonuçlar `sinif` ile aynı görünümde yazar, altında ne yapılacağı bulunur. Yalnız başarısız olanlar için yeniden deneme sorulur. Bağlantı koparsa veya süre dolarsa sonuç “bilinmiyor” olur, çünkü iş bilgisayarda sürüyor ya da yarım kalmış olabilir. Bunlar yeniden denenmez, önce `toplu 12 teshis` ile bakın. Bütün işlemler başarılıysa çıkış kodu 0, değilse 1 olur. Teşhiste sorun bulunması başarısızlık sayılmaz.

## Günlükleri okuma

**Bir bilgisayarın günlüklerini görmek için** şu komutları kullanın.

```sh
gecmis 12            # 12 numaranın günlüklerini listeler, seçileni gösterir
gecmis 12 --hepsi    # hepsini sormadan yazdırır
```

Son 7 günün otomatik ve elle gönderilmiş günlükleri log kutusundan gelir. Bunun için `EGITMEN_ANAHTARI` kullanılır, yoksa anahtar sorulur. Uzak destek açıksa bilgisayardaki son 50 günlük de `baglan` ile aynı yoldan, SSH ile okunur. Araç uzakta yalnız `C:\ProgramData\KartOnar\logs` klasörünü okur ve her günlüğün son 1 MB'ını gösterir. Bu günlüklerde adlar gizlenmez. Her satırda kurulum kimliğinin ilk 8 karakteri yazar, aynı numara birden çok kurulumda varsa araç uyarır. Log kutusuna herkes kayıt ekleyebilir, bu yüzden kutudaki bir günlüğün gerçekten o bilgisayardan geldiği kesin değildir.

## Nerede zaman harcanıyor

**Uygulamanın en çok nerede beklettiğini görmek için** şu komutları kullanın.

```sh
hiz                  # uzak desteği açık bütün bilgisayarlar
hiz 12 --son 5       # 12 numaranın son 5 günlüğü
hiz --dosya a.log    # eldeki günlük
```

Uygulama açılış, tarama ve uzak destek sürelerini günlüğe kendisi yazar. Araç bu satırları toplar, en uzun süren işlemi üstte gösterir ve onu parçalarına ayırır. Yeni ölçüm başlatmaz. Onay penceresinde geçen süre sayılmaz. Farklı sürümlerin günlükleri karışabilir, “son” sütunu en yeni ölçümdür.

## Sınıfta ortak indirme

**Sınıfta ortak indirme** için eğitmen Linux veya Windows’ta depo kökünden `python scripts/dagit.py` çalıştırır (Python 3). Güvenlik duvarında yalnız sınıf ağı için gelen UDP ve TCP 42842 trafiğine izin verin. “Dağıtım hazır” yazınca öğrenci aşağıdaki komutu aynen kullanır. Sunucu önce OpenSSH MSI ve cloudflared’i, ardından küçükten büyüğe manifestteki paketleri ve kart araçlarını indirir. Toplam yaklaşık 1,9 GB’tır. Her dosya SHA256 ile doğrulanır ve hazır olunca sunulur. “Bitti” yazısını beklemeden kullanılabilir, ancak hazır olmayan dosyayı öğrenci bilgisayarı internetten indirir. Bu nedenle sunucuyu dersten önce çalıştırıp “Bitti” yazısını beklemek en çok kazancı sağlar. Ctrl+C ile kapatın.

Dosyalar açılışta yazılan önbellek klasöründe kalır (`DENEYAP_ONBELLEK` veya kullanıcı önbelleği altındaki `dagit`). Yeniden başlatmada yalnız eksik veya bozuk olanlar indirilir. Ağ hatası dakikada bir yeniden denenir. Kaynağı SHA256 ile uyuşmayan dosya sunulmaz.

Pilot ve KartOnar.exe aynı ağda UDP yayınıyla sunucuyu arar. EXE cloudflared, Arduino IDE, `arduino-cli`, sürücüler, kart paketleri ve kart araçları için sunucuyu dener. Arama onarım veya destek açılışı başına bir kez yapılır. Aramadan önce 1 MB’a kadar olan paketler (sürücüler) doğrudan internetten denenir, 10 saniyede alınamazsa sunucu aranır. İki saniyede yanıt gelmezse, aktarım başarısız olursa veya SHA256 uyuşmazsa asıl internet kaynağı denenir. Hız 20 saniye boyunca 256 KiB/sn’nin altında kalırsa veya aktarım boyuta göre hesaplanan süreyi (30 saniye + 512 KiB/sn) aşarsa o onarımda veya destek açılışında sunucu bırakılır ve internete dönülür. Teşhis sınıf sunucusunu kullanmaz. Günlükte “Sınıf sunucusundan indiriliyor” satırı kaynağı gösterir. Kart dizinleri ve atölye kütüphaneleri internetten alınır. Yayındaki kart dizini manifestteki `indexSha256` ile uyuşmuyorsa o dizindeki araçlar da internetten iner. İstemci yalıtımı keşfi engelleyebilir. Pages ve tünel için internet yine gerekir.

## Flaş paketi hazırlama

KartOnar-Tam.zip exe ile payload klasörünü birlikte taşır ve internetsiz çalışır. Hazırlama betiği manifest.json’daki her paketi indirir ve SHA256 değerini doğrular. Sürücü CAB dosyaları da URL’deki adıyla payload köküne konur. Özeti tutmayan dosya silinir, betik hata verir ve zip üretilmez. Mevcut manifestte tüm paketlerin SHA256 değeri tanımlıdır. Betik özeti tanımsız paketleri atlar ve listeler. Kart araçları paket dizinlerinden Windows için seçilir. arduino-cli her başlangıçta builtin keşif araçlarının en yeni sürümünü kurar. Bu araçlar manifestteki builtinTools listesine pinlidir ve staging\packages altına konur. Pin dizindeki en yeni sürümle uyuşmazsa betik hata verir.

~~~sh
dotnet build -c Release
python3 scripts/payload-hazirla.py --dry-run   # yalnız plan
python3 scripts/payload-hazirla.py             # dist/KartOnar-Tam.zip
python3 -m unittest discover -s scripts         # ağsız betik testleri
~~~

Doğrulanmış dosyalar dist/payload altında kalır. İkinci çalıştırma bunları yeniden indirmez. OpenSSH MSI derleme için hazırlanmışsa yerel kopya kullanılır. Araçlar yaklaşık 1.5 GiB, zip yaklaşık 1.8 GiB tutar. Zip Zip64 ile yazılır.

Büyük zip birincil olarak yerelde, flaş bellek için hazırlanır. GitHub Release varlık sınırı 2 GiB’dır. Betik 1.95 GiB üstündeki zip’i yine üretir ve uyarır.

GitHub Actions’ta etiket akışı yalnız exe yükler. Büyük zip için “Windows sürümü” iş akışını elle çalıştırın, etiketi girin ve tam_paket seçeneğini işaretleyin. İş akışı zip’i yalnız 1.95 GiB altındaysa yükler. Aşarsa açık hatayla durur ve zip’i kesmez.

Arduino’nun package_index.json dosyası sık değişir ve eski sürümleri sunulmaz. Paketlemeden önce dizin özeti manifestteki indexSha256 değeriyle tutmalıdır. Tutmazsa indexSha256 ve builtinTools pinlerini yeni dizinden güncelleyin ve avr platform kaydını yeniden doğrulayın.

## Çevrimdışı içerik

Exe yanındaki payload klasörü çevrimdışı kipi seçer. Güvenilir bir hazırlama bilgisayarından alınan dosyaları kullanın.

- Manifest URL’lerindeki özgün dosya adlarıyla MSI, CLI ZIP ve iki platform arşivi payload köküne konur. Bunların SHA256 değerleri gömülü manifestten kontrol edilir.
- payload\Arduino15 altında package_index.json, package_deneyapkart_index.json bulunur. İki kartın core download çıktısındaki araç bağımlılıkları payload\Arduino15\staging\packages altına konur.
- İki paket dizininin SHA256 değerleri manifestteki indexSha256 ile eşleşmelidir. Araç arşivleri doğrulanmış dizin kayıtlarıyla karşılaştırılır. Yan .sha256 dosyaları kullanılmaz. Çevrimdışı CLI yapılandırması yerel kapalı proxy kullanır.

## Komut satırı

Yükseltilmiş PowerShell’de WinExe çıktısını beklemek için aşağıdaki gibi bir boru hattı kullanın.

~~~powershell
.\KartOnar.exe --surum | Out-Host
.\KartOnar.exe --guncelle --kontrol | Out-Host
.\KartOnar.exe --guncelle | Out-Host
.\KartOnar.exe --teshis | Out-Host
.\KartOnar.exe --teshis --json | ConvertFrom-Json
.\KartOnar.exe --onar arduino:avr | Out-Host
.\KartOnar.exe --onar hepsi --json | ForEach-Object { $_ | ConvertFrom-Json }
.\KartOnar.exe --uzak-destek durum | Out-Host
Start-Process .\KartOnar.exe -ArgumentList --logu-gonder -Wait -RedirectStandardOutput log-sonuc.txt
~~~

`--surum` yalnız sürüm numarasını yazdırır. `--guncelle [--kontrol] [--on-surum]` GitHub Releases üzerinden çalışır. `--kontrol` dosya değiştirmeden `Güncel: 0.2.0` veya `Yeni sürüm var: 0.3.0` yazdırır. `--on-surum` ön sürümleri de değerlendirir. Kontrol bayrağı olmadan yeni sürüm varsa SHA256 ve çalışabilirlik doğrulanır, exe değiştirilir ve pencere açılmadan `Güncellendi: 0.2.0 → 0.3.0` yazdırılır. Ağ, özet veya çalıştırma hatasında çıkış kodu 1 olur.

`--onar` her adımın başında `[2/3] Arduino IDE` biçiminde bir satır yazdırır. Onarım hedefleri port, arduino-ide, deneyap:esp32, arduino:avr, CP210x, CH340, kutuphaneler ve hepsi değerleridir. hepsi yalnız hatalı satırları onarır; eski sürücüyü güncellemek için CP210x veya CH340 hedefini verin. Süreç kapatılması gerekiyorsa komut durur. `--zorla` ve `--json` seçenekleri onarım hedefinden sonra, herhangi bir sırada birer kez kullanılabilir. Zorla kapatma kaydedilmemiş çalışmaları kaybettirebilir. --uzak-destek ac desteği açar, --uzak-destek kapat geçerli SSH oturumunu da kesebilir.

Metin kipinde indirme ilerlemesi her %10 basamağında veya 5 saniyede bir ve indirme sonunda yazılır. Kalan süre yalnız boyutu bilinen aktarım içindir. İlk 2 saniyede, 256 KB aktarılmadan veya son 5 saniyedeki hız 1 KB/sn altındayken tahmin gösterilmez. Kurulumda geçen süre gösterilir.

`--onar <hedef> --json` her satırda bir JSON nesnesi (NDJSON) yazar. `tur` değeri `ilerleme` olan satırlarda `adim`, `toplam`, `hedef`, `faz` (hazirlaniyor, indiriliyor, kuruluyor), `inenBayt`, `toplamBayt`, `yuzde`, `hizBaytSn`, `gecenSn` ve `kalanSn` bulunur. Ölçülemeyen değerler `null` olur. Son satırın `tur` değeri `sonuc` olur ve `satirlar` son teşhis dizisini içerir. İptalde veya işlem başlatılamadığında bu dizide `hata` kaydı yer alır. `--teshis --json` tek dizi döndürmeye devam eder.

Çıkış kodu 0 başarı, 1 hata veya uyarı, 2 kullanım hatasıdır. Onarım sonundaki genel teşhis de çıkış koduna dahildir. JSON çıktısı `id`, `durum` ve `mesaj` alanlarını içeren bir dizidir. Sistem bölümündeki `disk`, `cakisim` ve `sistem` satırları onarım hedefi değildir. `sistem` satırının `Bilgi` durumu çıkış kodunu etkilemez. Bu satırda ayrıca `windows`, `build`, `sac` (0 kapalı, 1 açık, 2 değerlendirme, -1 bilinmiyor) ve okunabildiğinde `ramToplamMb`, `ramBosMb` bulunur.

`--logu-gonder` teşhis çalıştırır ve geçerli oturumun **maskesiz** logunu gönderir. Başarıda stdout’a `K7M2QX https://<sunucu>/log/K7M2QX` biçiminde tek satır yazar ve 0 döner. Ağ hatasında korumalı dizin hazırsa logu kuyruğa alır ve 1 döner. Gönderim yapılandırılmamışsa veya güvenli dizin yoksa 1 döner. Sunucu adresi `manifest.json` içindeki `logUrl` değeridir. Değer `null` ise gönderim kapalıdır ve “Günlüğü paylaş” düğmesi görünmez. Kendi sunucunuz için [log kutusu belgesine](tools/log-kutusu/README.md) bakın.

Komut satırında linki yazdırmak için aşağıdaki komutu kullanın. Bu komut tarayıcı açmaz.

~~~powershell
.\KartOnar.exe --bildir | Out-Host
~~~

## Linux üzerinde derleme

.NET 10 SDK, Python 3 ve ilk kurulumda NuGet ile GitHub erişimi gerekir. İlk derlemeden önce hazırlama betiğini çalıştırın. Betik manifestteki OpenSSH MSI paketini indirir ve SHA256 değerini doğrular. Windows üzerinde python3 yerine python kullanın. Yerel kopya Git tarafından yok sayılır. Her derleme dosyayı indirmeden denetler. Yerel MSI eksikse doğrulanmış ortak önbellekten kopyalanır. Geçerli kopya yoksa veya yerel dosya bozuksa derleme durur. .NET Framework 4.8 başvuru derlemeleri NuGet üzerinden gelir.

```sh
python3 scripts/msi-hazirla.py
dotnet build -c Release
dotnet test
```

Çıktı `src/bin/Release/net48/KartOnar.exe` dosyasıdır. Testler aynı çekirdek kaynaklarını .NET 10 ile derler ve Windows erişimini taklit eder. [Manifest](manifest.json) derlemede exe içine gömülür. [Kaynaklar ve doğrulama sınırları](docs/KAYNAKLAR.md) ayrı belgelenmiştir.

Windows paketlerini oluşturmak için NSIS 3 kurun (`choco install nsis -y`). Release derlemesinden sonra depo kökünde `python scripts/windows-paketle.py` çalıştırın. EXE dosyaları ve SHA256 özetleri `dist/windows/` altında oluşur. Temiz bir Windows test makinesinde yönetici PowerShell ile `./scripts/test-kurulum.ps1` kurulum, tekrar kurulum ve kaldırmayı sınar. Sessiz kurulum için `KartOnar-Setup.exe /S`, sessiz kaldırma için kurulum dizinindeki `Kaldir.exe /S` kullanılır.

## Windows 11 doğrulama planı

1. Sanal makinede farklı hesapla UAC onayı verin. Hedef profil, altı teşhis, sürücü ipucu, yüksek DPI, iptal ve log kopyalama davranışını kontrol edin.
2. Seri monitörle COM portunu tutun. Doğru PID, reddedilince sürecin açık kalması ve onay sonrası yeni teşhis doğrulanmalıdır.
3. IDE’yi açık ve kapalı deneyin. Yedekleri, MSI ve NSIS kaldırmayı, ALLUSERS kurulumunu ve yeniden başlatma uyarısını sınayın.
4. İki kartı hem ağ açıkken hem ağ tamamen kesikken kurun. IDE içindeki CLI yolunu, geçici kullanıcı görevinin temizlendiğini, öğrenci hesabında kart güncellemeyi ve ek URL’yi doğrulayın.
5. Documents\Arduino ağacını önce ve sonra karşılaştırın. Bozuk SHA256, eksik payload ve yazma izni reddiyle tekrar deneyin. Ardından iki pilot bilgisayarda doğrulayın.

Windows pilotunda mevcut ve eksik sshd hizmeti, Türkçe grup adları, parola reddi, yerel ağ sınırı, anahtar ve betik ACL’leri, yeniden açma, uyku sonrası kapanış ve yeniden başlatma kontrol edilmelidir. Enerji tasarrufu açıkken tünelin açıldığını ve sürenin sonunda desteğin kapandığını doğrulayın. Flaş belleği çıkardıktan sonra da `KartOnar-SSH-Destek` hizmetinin ve iki yedek görevin çalıştığını doğrulayın.

## Eski addan geçiş

Uygulamanın eski adı DeneyapOnar idi. Eski `yusakarapinar.github.io/DeneyapOnar/…` adresleri, `ac.txt` dahil, artık çalışmaz; GitHub Pages eski adresi yönlendirmez. Yer imlerini ve `SSH-AC.cmd` kopyalarını yeni adresle değiştirin. v0.3.0 ve öncesinde güncelleyici yoktur; bu sürümlerdeki exe’yi yeni adresten elle indirin.

KartOnar ilk açılışta `C:\ProgramData\DeneyapOnar` dizinini `C:\ProgramData\KartOnar` adına taşır. Eski dizin bağlantıysa veya sahibi Yöneticiler, SYSTEM ya da çalışan hesap değilse taşınmaz; korumalı dizinlerdeki gibi `.bak` adıyla ayrılır. Yeni dizin zaten varsa iki dizin birleştirilmez. Eski dizin, yeni dizin hazırlandıktan sonra `C:\ProgramData\KartOnar\yedek\DeneyapOnar-<GUID>` altına taşınır. Taşıma başarısız olursa yeni dizin bu açılışta oluşturulmaz ve geçiş sonraki açılışta yinelenir.

Eski adlı `DeneyapOnar-SSH` güvenlik duvarı kuralları yeni ada taşınır. `DeneyapOnar-SSH-Acilis` ve `DeneyapOnar-SSH-Sure` görevleri yeni kapatma betiğiyle ve aynı tetikleyiciyle yeniden kaydedilir. Böylece açık destek oturumu kesilmez ve iki saatlik süre korunur. Eski sürenin zamanı geçmişse (örneğin bilgisayar uyurken kapanış kaçtıysa) görev taşınmaz ve destek kapatılır. Yeni adlı görev zaten varsa ezilmez, yalnız eski görev silinir. Bu adım başarısız olursa destek kapatılır. Adım tamamlanınca `ad-gecisi-ssh.tamam` işareti yazılır ve adım bir daha çalışmaz. Bağlantı, dizin veya sahibi güvenilmeyen bir işaret kaldırılır ve adım yeniden çalışır. Kapatma betiği eski adları da temizler.
