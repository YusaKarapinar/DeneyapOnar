# KartOnar mimari oturumu retrospektifi (23 Aralık 2026)

01:01 – 02:27 (yaklaşık 1 sa 25 dk) · 3 PR birleşti · 3 issue açıldı · 3 bağımsız inceleme tamamlandı, 1'i yarıda kaldı · son Windows CI turu geçti · sürüm çıkmadı.

Aynı gecenin önceki oturumu `retro-2026-12-23.md` dosyasındadır.

## Ne yapıldı

Oturum mimari incelemeyle başladı. Altı aday çıktı, güçlü bulunan üçü alt ajanlarla paralel yapıldı.

| İş | PR | Değişiklik | Sonuç |
|---|---|---|---|
| cloudflared'ı ortak sınıf indirmesinden alma | #120 | +188 / −74 | İnceleme EVET, bulgu yok |
| Destek süresi kararlarını tek modülde toplama | #121 | +798 / −184 | İnceleme EVET, uygulama kodunda bulgu yok |
| Günlük kaydının anlamını tek modülde toplama | #122 | +959 / −473 | İnceleme EVET, 3 küçük bulgu |

### Düzelen kullanıcı hataları (#122)

| Önce | Sonra |
|---|---|
| Hiç onarılmamış 5 hatalı tarama geçmişte "5 sorun onarıldı · her şey hazır" görünüyordu. | "5 sorun · onarım yapılmadı" görünüyor. |
| Teknik detayda teşhis kartı oluşmuyor, hatalar ÇIKTI etiketi alıyordu. | Tek "Teşhis · N kontrol" kartı var, hatalar HATA etiketli. |
| "Yetersiz disk alanı" gibi bazı onarım hataları yeşil görünüyordu. | HATA görünüyor. Yalnız yeni günlüklerde geçerli. |

### Kalan adaylar

- Uzak destek akışını pencereden çıkarma: #124
- Log kutusu paketi için ortak örnekler: #125
- Altıncı aday şimdilik yapılmayacak. O alana yeniden iş düşerse ele alınır.

## Zaman çizelgesi

| Saat | Olay |
|---|---|
| 01:01 | İnceleme başladı. İlk kod taraması Yuşa'nın isteğiyle durdu, önce tasarım kararları özetlendi. |
| 01:13 | Rapor hazırlandı. |
| 01:24 | #120 ve #121 açıldı. |
| 01:26 | #120 birleşti. #121'in ilk CI turu kaldı. |
| 01:31 | #122 açıldı. #121'in ikinci CI turu kaldı. |
| 01:45 | #121 birleşti. |
| 01:58 | #122'nin ikinci CI turu kaldı. |
| 02:07 | #122 birleşti. |

## CI

PR dallarında 7 tur çalıştı, 3'ü kaldı. Üçünün nedeni de testlerdi, uygulama kodu değildi.

| Tur | Kalan test | Neden | Ne zamandan beri |
|---|---|---|---|
| #121, ilk | `SinifSunucusuTests` | Sahte sunucu, istek göndermeden kapanan bağlantıda bütün test sürecini düşürüyordu. | #121'den önce |
| #121, ikinci | `SureHizmetiYenilenir…` | Büyük olasılıkla test, duran hizmetin `0` süreç numarasını yeni süreç sanıyordu. | #121'den önce |
| #122, ikinci | `TopluPortFiltresi…` | Bir test güvenlik duvarına kural eklerken diğeri aynı anda kuralları okuyordu. | #119'dan beri |

- İkinci satırdaki neden kod okunarak bulundu, yarış bilerek yeniden üretilmedi. Düzeltmeden sonraki turlarda bu test bir daha kalmadı.
- Üçüncü kusur eski değildi. Testleri aynı anda çalıştıran #119 ile, bu oturumdan hemen önce geldi. Oturum içinde "eski kusur" diye anlatılması yanlıştı.
- #119'un hız kazancının bir bölümü bu yeniden denemelerle geri verildi.

## Neler iyi gitti

- **Bulgu, rapora girmeden gerçek kodla denendi.** Alt ajan üç günlük hatasını kod okuyarak bildirmişti. Deponun geçici bir kopyasında gerçek `Oturum` çıktısıyla denendi ve üçü de çıktı. En önemli bulgu böylece tahmin olmaktan çıktı.
- **İşler dosya sınırlarıyla bölündü.** Her alt ajana dokunmayacağı dosyalar yazıldı. İki iş aynı dosyayı değiştirdiği hâlde birleştirmelerde hiç çakışma olmadı.
- **CI hatası kör yeniden çalıştırılmadı.** Üç kalan turda da neden arandı. Yalnız yeniden çalıştırmak bu turları geçirebilir, kusurları gizlerdi.
- **Testler gevşetilmedi.** İki düzeltme bekleme ve bağlantı koşulunu doğru yazdı, üçüncüsü testi aynen başka sınıfa taşıdı.
- **Bağımsız inceleme CI'ın göremediğini gördü.** #122'de iki küçük gerileme ve PR açıklamasında yanlış bir cümle bulundu. Gerilemeler testle birlikte birleştirmeden önce düzeldi.
- **Sürüm açılmadı.** Önceki retronun dersi uygulandı, işler `main`'de birikti.

## Neler aksadı

### 1. Test kusurları tek tek kovalandı
- **Olan:** Üç kusur üç ayrı CI turunda ortaya çıktı. Her biri düzeltme, yerel kapı, gönderme ve yaklaşık 3 dakikalık yeni tur demekti. İkinci kusurdan sonra benzer testler taranmadı.
- **Etki:** #121 açıldıktan yaklaşık 20 dakika sonra birleşti. Kod ilk gönderimde hazırdı.
- **Ders:** Zamanlamaya bağlı bir test hatası görülünce, aynı ortak kaynağı (hizmet, güvenlik duvarı, görev, kayıt defteri) kullanan bütün testler aynı turda gözden geçirilir.

### 2. #119 testleri ayırırken ortak kaynaklara eksik bakıldı
- **Olan:** Uzun testler ayrı sınıflara bölündü. Kendi adıyla hizmet kuran testler güvenliydi. Bilgisayarın gerçek güvenlik duvarını okuyan test ise başka sınıfta kaldı ve kural ekleyenlerle çakıştı.
- **Ders:** Testleri paralel yapmadan önce her testin bilgisayar genelinde neyi okuduğu ve değiştirdiği listelenir. Aynı kaynağı değiştiren ve okuyan testler aynı sınıfta kalır.

### 3. Kullanım sınırı hesaba katılmadı
- **Olan:** Üç uygulama ve üç inceleme kısa sürede aynı Opus hesabında çalıştı. #122'nin incelemesi sınıra takılıp yarıda kaldı ve sonucu kullanılamadı.
- **Çözüm:** Yuşa'nın isteğiyle inceleme Neon'a baştan verildi. Neon aynı işi tamamladı ve somut girdilerle kanıtlı bulgu getirdi.
- **Ders:** Çok sayıda paralel iş başlatırken incelemeler farklı sağlayıcıya verilebilir. Bu, incelemeyi kodu yazan modelden de bağımsız kılar. Kalıcı kural olması Yuşa'nın kararı.

### 4. İş önce tek elden başladı
- **Olan:** "Başla" denince elle dal açıldı ve ilgili kodun büyük bölümü okundu. Yuşa alt ajan isteyince dal silindi. Aynı kodu alt ajan yeniden okudu.
- **Ders:** Birbirinden bağımsız birkaç iş varsa bu depoda baştan alt ajanlara bölünür. Alt ajan kullanma izni zaten verilmişti.

### 5. Tasarım soruları sorulmadan geçildi
- **Olan:** İnceleme yöntemi, aday seçilince tasarımın soru cevapla netleşmesini öngörüyor. "Başla" sözü doğrudan uygulama onayı sayıldı.
- **Etki:** `Onarım hatası • ` ön eki ve CLI satırlarının "Konsol sonucu" kartında gösterilmesi gibi görünür kararları Yuşa birleştirmeden önce görmedi. PR'larda yazılılar.
- **Ders:** Geri alınması kolay kararlarda bu hız uygundur. Kullanıcının göreceği metin ve ekran değişiklikleri yine de başlamadan önce tek mesajda özetlenir.

### 6. Son düzeltmeler yeniden incelenmedi
- **Olan:** #122'nin inceleme bulguları EVET kararından sonra düzeltildi. Bu küçük commit yerel kapıdan ve CI'dan geçti, ikinci bir göz görmedi.
- **Ders:** Etiket ve özet metni için yeterliydi. Adların gizlenmesine, SSH'a veya tünele dokunan bir düzeltme olsaydı yeniden inceleme gerekirdi.

### 7. Araçlarda boşa giden zaman
- **Olan:**
  - Rapor önizlemesi diyagramları beklemeden görüntü aldı. İki deneme sonuç vermedi, sayfa Ardia'da açılınca çizimlerin doğru olduğu görüldü.
  - GitHub'dan CI günlüğü çekmek birkaç kez uzun sürdü veya bağlantı hatası verdi. İki komut arka plana alındı, biri 60 saniyede durduruldu.
- **Ders:** CI hatasında önce PR aracının günlük okuma komutu (`ci_logs`) kullanılır, bu oturumda ilk doğru çağrıda sonuç verdi. Diyagramlı sayfa doğrudan Ardia'da denetlenir.

### 8. Kapanış işleri eksik kaldı
- **Olan:** Rapor önce geçici klasörde durdu, kalıcı yere ancak sonda kopyalandı. İş durumu panosu bu oturumda da güncellenmedi. Önceki oturumun devir notu birkaç kez göründü, sonuca bağlanmadı.
- **Ders:** Saklanacak çıktı baştan kalıcı yere yazılır. Pano kullanılmıyorsa kuralı kaldırılır.

## Henüz kanıtlanmayanlar

Windows CI geçti ama aşağıdakiler gerçek bilgisayarda denenmedi. Hepsi #123'te.

- Sınıf sunucusundan cloudflared indirme ve okulun güvenlik duvarının aramaya izin vermesi
- Eski sürümle açılmış desteğin yeni sürüme geçmesi
- Destek açıkken uyku, yeniden başlatma ve hızlı başlatma
- Yeni teknik detay kartlarının ekrandaki görünümü

#120 bir PowerShell başlatmasını kaldırdı. Bunun kazandırdığı süre ölçülmedi.

## Kararlar

- Güçlü bulunan üç aday yapıldı, kalanlar ayrı issue oldu.
- #122'nin incelemesini Neon yaptı.
- Değişiklikler `main`'de bekliyor, yeni sürüm açılmadı.

## Yapılacaklar (önem sırasıyla)

1. **[Yüksek] Gerçek PC denemesi (#123).** #111'deki süre ölçümüyle aynı oturumda yapılabilir. Yeni sürümden önce bitmesi iyi olur.
2. **[Yüksek] Windows testlerini ortak kaynak açısından bir kez taramak.** Hizmet, güvenlik duvarı, görev ve kayıt defterine dokunan testler listelenir, aynı anda çalışabilen çakışmalar giderilir. Bu oturumda yalnız CI'da kalan testler düzeltildi. Yuşa onayı yok.
3. **[Orta] `sinif` komutu (#106), ardından #108 ve #107.** Önceki planın sıradaki işi.
4. **[Orta] Uzak destek akışını ortaklaştırmak (#124).** Komut satırının destek kodu istememesi bilinçli mi, önce buna karar verilmeli.
5. **[Düşük] Log kutusu için ortak örnekler (#125).** Pakete yeni alan eklenmeden önce yapılırsa en çok işe yarar.
6. **[Düşük] `CODING_STANDARDS.md` içine paralel test kuralı.** "Bilgisayar genelindeki aynı kaynağı değiştiren ve okuyan testler aynı sınıfta durur." Yuşa onayı yok.

## Yuşa'nın kararını bekleyenler

- Komut satırından açılan destek, destek kodu istemeli mi? (#124)
- İncelemeler kalıcı olarak Neon'a mı verilsin?
- İş durumu panosu hâlâ kullanılıyor mu?
- Bu geceki iki retro dosyası commit edilsin mi?
