# KartOnar v0.4.0 arayüz denetimi

20 Aralık 2026 · Windows 11 Pro 26H2 · 1280×800 · 96 DPI · fiziksel kart takılı değil

**Öğrenci kartı takıp yeniden kontrol etmek isterken uygulama onu sonuç vermeyen bir onarıma yönlendiriyor.** Bu bilgisayarda sürücüler, IDE ve iki kart paketi hazırdı. Ana ekranın ilk cümlesi “Kartı göremedim”, ana düğmesi “Tekrar kontrol et” olmalıydı.

## Tur ve kanıtlar

GitHub v0.4.0 dosyası ile VM’ye KartOnarAudit.exe adıyla kopyalanan dosyanın SHA-256 özeti yayınla eşleşti. Değer `32f5f5898c5c2c5112905e665d9654fa7b591494eda056a5cdc919d6233ce982`. Etiket ve incelenen kaynak aynı commit’teydi (4e1419a). Uygulama yükseltilmiş görevle açıldı. UAC ve SmartScreen bu turda görülmedi. Destek başlangıçta açıktı. Kapatıp yeniden açtım, iki saatlik süre yenilendi ve VM’ye SSH erişimi geri geldi.

Görüntüler denetim bilgisayarında `/home/Yusa/VMs/ekran/` altında. **ka18 ve ka19 gerçek, maskesiz test kaydına erişim sağlıyor.** Bu iki dosya yalnız sahibine açık. Kodu ve QR’ı yayımlamayın. GitHub bildirimi gönderilmedi.

| Adım | Ekranda gördüğüm ve sonuç | Yerel görüntü |
|---|---|---|
| İlk açılış | Görevle başlatılan pencere terminalin arkasında açıldı. “Ağ bilgileri okunuyor…” ve “Taranıyor…” göründü. Öne getirince sonuçlar hazırdı. Normal çift tıklamada odağın kaybolduğu sonucunu çıkarmıyorum. | [Tarama](/home/Yusa/VMs/ekran/ka04.png) |
| Teşhis | Solda 7 tamam, 1 hata, 0 uyarı. İki sağlam sürücüden sonra COM portu kırmızı. Kablo önerisi sağdaki zaman damgalı özette. Wi-Fi bilinmiyor, IP ve SSH sayacı okunuyor. | [İlk sonuç](/home/Yusa/VMs/ekran/ka05.png) |
| Pencere ve sürüm | İlk boyutta alt şerit görev çubuğunun arkasında. Büyütünce “Sorun bildir” ve uzun commit içeren sürüm göründü. Güncelle düğmesi yoktu. Aynı exe için `vm cli` ile `--guncelle --kontrol` sonucu `Güncel: 0.4.0`, çıkış 0. | [Büyütülmüş](/home/Yusa/VMs/ekran/ka06.png) |
| Toplu onarım | “Hepsini onar” mavi kaldı. Tıklayınca onay, açıklama veya ilerleme gelmedi. Kart yokken toplu işlem dışlanıyor. | [Tıklama](/home/Yusa/VMs/ekran/ka11.png) · [Sonrası](/home/Yusa/VMs/ekran/ka12.png) |
| COM satırından onarım | Hesap, profil yolu, COM sorusu ve IDE sıfırlama uyarısı çıktı. Varsayılan “Hayır”. Onayladım. Başlıkta Adım 1/1, içerikte geçici boş liste ve hareketli çubuk vardı. | [Onay](/home/Yusa/VMs/ekran/ka13.png) · [Çalışıyor](/home/Yusa/VMs/ekran/ka14.png) |
| Sonuç | “COM portu bulunamadı. Kabloyu ve sürücüyü kontrol edin.” Arkada “Onarım sonrası teşhis tamamlandı. Log kaydedildi.” Hata sayısı hâlâ 1. | [Uyarı](/home/Yusa/VMs/ekran/ka15.png) · [Son durum](/home/Yusa/VMs/ekran/ka16.png) |
| Log paylaşımı | “Logu gönder” doğrudan gönderdi. Altı karakter, büyük QR, yedi günlük erişim açıklaması, kopyalama ve GitHub seçeneği geldi. Kopyalama etiketi “Kopyalandı” oldu. Pencere kapanınca kod ana ekranda yok. | [Öncesi](/home/Yusa/VMs/ekran/ka17.png) · özel ka18.png ve ka19.png · [Sonrası](/home/Yusa/VMs/ekran/ka20.png) |
| Dar pencere | Yaklaşık 640 pikselde günlük alta geçti. COM rozetinin hemen altında panel bitti. Hatanın açıklaması için kaydırmak gerekiyor. | [Dar görünüm](/home/Yusa/VMs/ekran/ka20.png) |
| Desteği kapatma | Üstte önce eski sayaç kaldı. Altta “Kapatma betiğini hazırla” ve “SSH desteğini kapat” göründü. 15 sn sonunda SSH kapalıydı. “Desteği kapat” hâlâ etkin görünüyordu. | [Başlangıç](/home/Yusa/VMs/ekran/ka22.png) · [İşlem](/home/Yusa/VMs/ekran/ka23.png) · [Kapalı](/home/Yusa/VMs/ekran/ka24.png) |
| Desteği açma | İki saatlik yönetici erişimi ve SSH değişiklikleri için onay çıktı. Ana durum satırında PowerShell komutları, sonra TCP 22 mesajı gösterildi. | [Onay](/home/Yusa/VMs/ekran/ka27.png) · [Komut 1](/home/Yusa/VMs/ekran/ka28.png) · [Komut 2](/home/Yusa/VMs/ekran/ka29.png) · [Ağ](/home/Yusa/VMs/ekran/ka30.png) |
| Destek sonucu | Günlükte 31 sn, üstte açık ve yaklaşık iki saat kaldı. Hemen altında iki kez bilgisayarı yeniden başlatma uyarısı var. Teknik detayda son adım başarılı. `vm durum` SSH üzerinden makine adını döndürdü. | [Özet](/home/Yusa/VMs/ekran/ka31.png) · [Teknik detay](/home/Yusa/VMs/ekran/ka32.png) |

## Sorunlar, önem sırasıyla

1. **Kritik — Destek açılınca yanlış yeniden başlatma talimatı veriliyor.** Öğrenci bunu uygularsa yeni açılan destek kapanır, kaydedilmemiş çalışma kaybolabilir. ka31’deki iki uyarının karşılığı VM logunda 12:09:31’de “SSH hizmetini yeniden başlat”, 12:09:32’de aynı adımın başarılı çıkışı (0, 1439 ms). `src/Core/UzakDestek.cs:333` hizmeti başlatıyor. `src/Core/CanliGunluk.cs:145–150` içinde “yeniden başlat” geçen her iki satır da bilgisayara yönelik talimata dönüşüyor. Windows uyarısını yalnız açık yeniden başlatma sonucundan üretin.
2. **Kritik — Paylaşımın sonucu işlemden sonra açıklanıyor.** ka17–19’da öğrenci, kodu bilen herkesin yedi gün maskesiz logu okuyabileceğini ancak aktarım bitince öğreniyor. `src/LogAktarimi.cs` aynı oturumdaki GitHub taslağına log bağlantısını da ekliyor. Paylaşmadan önce kapsamı açıklayın. Herkese açık taslağa eklemeyi ayrı, varsayılanı kapalı bir seçim yapın.
3. **Yüksek — Tek hatada iki çıkmaz var.** ka11–16’da toplu düğme sessiz, tekil düğme sonuç vermiyor. `PortKontrol.KartYok` toplu işlemi dışlıyor, `Listele` tekil düğmeyi yalnız `Onarilabilir` üzerinden üretiyor. Öğrenci kabloyu düzeltse bile bağımsız tekrar tarama bulamıyor.
4. **Yüksek — Başarılı teşhis ile başarılı onarım karışıyor.** ka15–16’da en belirgin metin log kaydını bildiriyor. Öğrenci yüklemeye dönüp dönemeyeceğini günlükten çıkarmak zorunda. Aynı alanda “Kart hâlâ görünmüyor” ve sonraki eylem kalmalı.
5. **Yüksek — Ekran alanı yanlış önceliklendiriliyor.** ka05’te alt eylem, ka20’de tek hatanın açıklaması görünmüyor. Sağlıklı satırlar ve günlük, çözümün önünde. Birincil talimat ve düğme ilk görünümde birlikte kalmalı.
6. **Orta — Gereksiz müdahale kolay.** ka06’da beş sağlıklı bileşenin de “Onar” düğmesi var. ka13’te yalnız port seçildiğinde IDE sıfırlama uyarısı korkutuyor. Sağlam kurulumlara müdahaleyi eğitmen ayrıntılarına taşıyın, onayı seçime göre yazın.
7. **Orta — Destek işlemi öğrenciye teknik komutlarla anlatılıyor.** ka24 ve ka28–30’da kapalı durum, kapatma düğmesi ve açılış komutları çelişiyor. Öğrenci bekleyeceğini veya eğitmene ne söyleyeceğini anlayamıyor.
8. **Orta — Kodu tekrar göstermek ve sürüm durumunu anlamak zor.** ka20’de son kodu geri çağırma yok. Öğrenci ikinci kez gönderebilir. ka06’daki düğme yokluğu güncel, çevrimdışı ve denetim hatasını ayırt ettirmiyor. `AnaPencere.Guncelleme.cs` yalnız yeni sürümde düğmeyi gösteriyor.

## Korunacaklar

- Açılışta otomatik tarama ve işlem sonrası gerçek teşhis korunsun. Hatalar, uyarılar ve bilgi ayrı kalsın. Renkle birlikte simge ve metin kullanılsın.
- Hesap doğrulaması, yedekleme, süreç kapatma izni ve riskli sorularda varsayılan “Hayır” korunsun. Etkin kurucu güvenli noktaya gelene kadar iptal beklesin.
- Büyük kısa kod, QR, kopyalama geri bildirimi, teknik kayıt ve ağ kesilince kuyrukta saklama korunsun. Kuyruk davranışı kaynak incelemesine dayanıyor.
- Destek süresi, makine adı, ağ bilgisi, anında kapatma ve kendiliğinden kapanma korunsun.

## Kaldırılacaklar

- Kullanıcı kararıyla “Alta al / Yana al” seçeneği kalkacak. `src/AnaPencere.cs` içindeki `konum`, `altta` ve `Yerlesim` içindeki yön değiştirme mantığı yeni tasarıma taşınmayacak.
- Günlük her genişlikte **ana içeriğin altında**, başlangıçta kapalı bir “İşlem günlüğü” bölümünde kalacak. Açıldığında özet ve teknik detay aynı alanı paylaşacak. Dar pencerede düğmeler satır kıracak, günlük kendi içinde kayacak. Günlük açılınca ana eylem yerinde kalacak.
- Öğrencinin ilk görünümünden sağlıklı bileşenlerin onarım düğmeleri, ham PowerShell satırları ve uzun commit bilgisi çıkarılacak. Eğitmen bunlara ayrıntılardan erişebilecek.

## Önerilen bilgi mimarisi ve akış

Tek pencere. Üstte kısa sürüm, bilgisayar adı ve destek durumu bulunur. Ortada önce en önemli sonuç, sonra tek bir önerilen işlem yer alır. Altta diğer kontroller, eğitmen yardımı ve günlük bulunur. Güncelleme durumu sürüm ayrıntısında gösterilir. Tek tık hedefi ilk anlamlı işlemi başlatır. Veri aktarımı, yönetici erişimi ve kayıp riski olan işlemlerde açık onay korunur.

```text
KartOnar 0.4.0                  PC adı • Destek kapalı
Kartı göremedim
USB kablosunu çıkarıp tekrar tak. Veri kablosu kullan.
[Tekrar kontrol et]                  [Eğitmenden yardım al]
7 kontrol geçti                           [Ayrıntılar]
▸ İşlem günlüğü
```

- Kart yoksa tekrar tara. Kart takıldıysa ve kontroller geçtiyse “Arduino IDE’de doğru portu seçip yüklemeyi tekrar dene” de. Teşhis gerçek bir yükleme yapmadığı için yüklemenin başarılı olduğunu söyleme.
- Desteklenen yazılım hatası varsa “2 sorunu onar” ile kapsamı aç. Yalnız etkilenen ayarları, doğru hesabı ve kaydetme gereğini göster. Port meşgulse uygulama adı ve süreç kimliği ile kapatma izni iste. Disk yetersizse gereken alanı göster.
- Sorun sürerse yardım ekranında makine adını ve bir sonraki adımı göster. Öğrencinin paylaşacağı kodu aynı oturumda tekrar açabilmesini sağla. Gönderim başarısızsa “Henüz gönderilmedi” ve “Tekrar dene” göster.

```text
Arduino IDE kuruluyor                         Adım 2/3
Geçen süre 01:12                            [İptal et]
▸ İşlem günlüğü

Kart hâlâ görünmüyor
Başka bir veri kablosu dene. Sonra tekrar kontrol et.
[Tekrar kontrol et]                  [Eğitmenden yardım al]
▸ İşlem günlüğü

Eğitmenden yardım al                         PC adı
[Log paylaşımını incele]           [Uzak desteği aç]
Gönderimden sonra → Eğitmenine bu kodu söyle
ABC123  [Kodu kopyala]                     [Log QR]
Destek açık • 01:58:40 kaldı        [Desteği kapat]
Eğitmene göster → PC adı, IP, Wi-Fi
▸ İşlem günlüğü
```

ABC123 örnektir. Log paylaşımı ve uzaktan erişim birbirinden bağımsızdır. Destek açılmadan önce kimin ne kadar süreyle yönetici erişimi alacağı ve yeniden başlatmanın desteği kapatacağı açıklanır.

## Core bağlantıları

WinForms ve .NET Framework 4.8 içinde `TableLayoutPanel` ile tek sütun, `FlowLayoutPanel` ile satır kıran eylemler, `AutoSize` etiketler ve salt okunur `RichTextBox` yeterli. `Screen.WorkingArea` ile ilk boyutu sınırla. `AutoScaleMode.Dpi` ve PerMonitorV2 desteğini koru. DPI değişince metin genişliğini ve QR boyutunu yeniden hesapla. Kısa ekranlarda yalnız ayrıntılar kaymalı. UI güncellemelerini mevcut `Arayuzde` üzerinden ilet.

| Kaynak | Gösterim ve karar |
|---|---|
| `Oturum.Tara(guncellendi)`, `SonTeshis.Satirlar` | Kimliğe göre güncelle. `Sonuc.Durum`, `Mesaj`, `TopluAtlamaNedeni`, `TopluUygun` ve `TopluOnarilabilir` ile yönlendir. Kart yokluğunu yapılandırılmış bir neden olarak ayır. Her COM hatasını aynı sayma. |
| `Oturum.Onar` ve `src/Core/KonsolSonucu.cs` | Arayüz doğrudan Core geri çağrılarını kullanır. NDJSON aynı olayların CLI karşılığıdır. `baslayanKontrol` → `tur=ilerleme`, `adim/toplam/hedef`, `faz=hazirlaniyor`. Ara teşhiste toplam değişebilir. `adim` metni ayrıntıya gider. |
| `indirme`, `kalpAtisi` | `indiriliyor` için `inenBayt/toplamBayt/yuzde/hizBaytSn/gecenSn/kalanSn` kullanılır. Bilinmeyen değerler boş kalır. Boyut bilinmiyorsa hareketli çubuk gösterilir. `kuruluyor` sırasında geçen süre güncellenir, aktif hedef korunur. |
| `teshisGuncellendi`, `SonTeshis`, `HataVar`, `Durduruldu`, `YenidenBaslat`, `Bildirimler` | `tur=sonuc` içindeki `satirlar` son teşhisi temsil eder. Başlatılamama ve iptal için `hata` kaydını işle. Kalan sorun, durdurma, yeniden başlatma ve hazır sonuçlarını ayır. Günlük metninden sistem kararı çıkarma. |
| `DestekDurumu.Olustur`, `Ag/Acik/Bitis`, `UzakDestek.Ac/Kapat` | Açılıyor ve kapanıyor durumlarını hemen göster. İşlem sonrası yeniden oku. Süreyi yerel sayaçla, gerçek hizmeti periyodik sorguyla doğrula. Okunamadı, kapanış görevi yok ve kapanış bekleniyor durumlarını ayrı göster. |
| Gelecek #14 | Tünel hazır olduğunda destek bölümüne adres, kopyalama ve “Destek QR” ekle. Bağlanıyor, hazır, hata ve kapalı durumlarını SSH durumundan ayrı tut. Kapanınca adresi ve QR’ı kaldır. Log QR’ıyla karıştırma. Bu alanlar v0.4.0’da yok. |
| `LogGonderimi.Adres`, `LogYolu`, `LogKuyrugu.Adet`, `sonLog.kod/url` | Kullanılamıyor, gönderiliyor, bekliyor ve gönderildi durumlarını ayır. Gönderim sürerken çakışan düğmeleri devre dışı bırak. Eski kodu yeni teşhisin sonucu gibi gösterme. |
| `SurumDenetle`, `Guncelleme.KontrolEt/Uygula` | Denetleniyor, güncel, yeni sürüm, çevrimdışı ve denetlenemedi sonuçlarını ayır. Yeniden başlatma onayında kapanacak olanın KartOnar olduğunu belirt. |

## Doğrulama sınırı

Manuel görev ölçütüyle **10 çalıştırıldı, 8 geçti, 2 başarısız, 1 atlandı**. Geçenler açılış ve otomatik tarama, kart yokluğunu tanıma, log gönderme, kod kopyalama geri bildirimi, destek kapatma, desteği geri açıp bağlantıyı doğrulama, güncellik kontrolü ve pencereyi daraltınca panellerin yer değiştirmesiydi. Başarısız olanlar kart yokken uygulanabilir bir ana eylem bulma ve başarılı SSH açılışında doğru son talimatı görmeydi. Yüksek DPI atlandı. Windows oturumunda AppliedDPI 96 idi. %125 ve %150 ayrıca doğrulanmalı.

Fiziksel kart, meşgul port, gerçek paket kurulumu, güncelleme kurulumu, telefonla QR okuma ve ağ kesintisi bu turun dışındaydı. Otomatik test çalıştırılmadı. Kod değişmedi.
