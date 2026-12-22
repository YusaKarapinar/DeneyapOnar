# KartOnar öğrenci arayüzü

20 Aralık 2026 · Tasarım kararı · Uygulama ve Windows doğrulaması bekliyor.

42 bilgisayarlı Deneyap atölyesinde tek eğitmen var. Ortaokul ve lise öğrencisi açılışta neyin çalışmadığını görmeli, mümkünse tek işlemle sorunu giderip derse dönmeli. Eğitmen aynı ekrandan bileşenleri, sürümleri ve işlem geçmişini inceleyebilmeli.

## Onaylanan ana ekran

![Kart beklenirken teşhis listesi ve işlem günlüğü](konsept/kart-bekleniyor-v2.png)

Bu görüntü yerleşim ve görsel dil için esas alınır. Ağ bilgileri, saatler ve disk alanı örnektir. Sürümler çalışma anındaki verilerden okunur. İlk taslaktaki 760 × 580 pencere, büyük simgeye ayrılmış renkli sütun ve gizlenen teşhis listesi kaldırıldı. Kullanıcı mevcut işlevlerin aynı anda görünmesini seçti.

- Standart Windows başlık çubuğu korunur. Başlangıçta 96 DPI'da 1120 × 732 piksel pencere hedeflenir. Görselde içerik 1120 × 700 pikseldir. Gerçek çerçeve ölçüleri Windows'tan alınır. Pencere yeniden boyutlandırılabilir.
- Lacivert üst şeritte solda devre kartı simgesi ve KartOnar yazısı, ortada bilgisayar adı, Wi-Fi ve IPv4 bilgileri, sağda destek durumu ve işlemleri bulunur. Okunamayan ağ bilgisi “Bilinmiyor” olarak gösterilir. Markanın yanında “Numara gir” düğmesi, numara girildikten sonra tıklanamayan “PC 12” yazısı bulunur (issue #93).
- Sol panel kullanılabilir genişliğin %60'ını, sağdaki işlem günlüğü %40'ını alır. Daralınca günlük kendiliğinden alta geçer. “Alta al” ve “Yana al” seçenekleri yoktur.
- Alt şeritte solda uygulama sürümü, sağda “Sorun bildir” bulunur. Güncelleme varsa sürümün yanında “Güncelle” görünür.
- Açık gri zemin (#F1F5FA), beyaz paneller, ince ayırıcılar ve koyu lacivert (#142844) ana düğme kullanılır. Düğme köşeleri 10 piksel yuvarlatılır. Ana düğmenin solunda işlem simgesi bulunur. Yazı tipi Inter'dir. Onaylanan yoğun düzende ana başlık yaklaşık 23, satır adları 14–15, ikincil bilgiler 13 pikseldir.
- Satırlar soldan sağa simge, ad ve alt açıklama, yazılı durum rozeti ve işlem içerir. Yeşil onay, turuncu bekleme veya uyarı, kırmızı hata simgesiyle eşleşir. Renk tek başına anlam taşımaz.

## Teşhis ve onarım

Açılışta tarama otomatik başlar. Taramanın kendisi ayar değiştirmez. Kontrol satırları hemen “Bekliyor” rozetiyle görünür, çalışan satır “Kontrol ediliyor” olur ve her sonuç kendi satırına yazılır. Başlığın altında “3/10 kontrol edildi” sayacı bulunur. Yeniden taramada eski sonuçlar yenisi gelene kadar kalır, sıralama tarama bitince yenilenir. Sonuçlarda önce hatalar, sonra uyarılar ve bekleyen bağlantı, ardından hazır bileşenler gelir. Eşit öncelikte sıra sabittir. Başlığın altında sayısal özet bulunur.

| Durum | Başlık | Ana işlem |
| --- | --- | --- |
| Tarama sürüyor | Kontrol ediliyor… | Aynı anda ikinci tarama başlatılamaz. |
| Toplu onarıma uygun hata var | 2 sorun bulundu | Hepsini onar |
| Yalnız kart bağlantısı eksik | Kart bekleniyor | Yeniden tara |
| Yalnız elle müdahale gerekiyor | Kontrol gerekiyor | Yeniden tara |
| Onarım sürüyor | Onarılıyor · Adım 2/3 | Günlükte ilerleme ve mümkünse İptal |
| Son kontrol olumlu | Her şey hazır | IDE’yi aç |

Sayılar örnektir. Onarılabilir hata ile eksik bağlantı birlikteyse onarım önceliklidir. “Hepsini onar” yalnızca desteklenen hataları işler. Kaç bileşenin onarılacağı açıkça belirtilir. Kartı beklemek ve elle müdahale gerektiren kontroller toplu onarıma girmez.

- Sürücüler hazırken kart yoksa COM portu satırında turuncu “Kart bekleniyor” ve “Kartını USB kablosuyla bağla.” görünür. Kart takılınca kontrol kendiliğinden yenilenir. Başlıktaki “Yeniden tara” elle tekrar denemek içindir. Bu durumda COM satırında “Onar” bulunmaz ve IDE ayarları sıfırlanmaz.
- Onarılabilir sorunlarda satırda “Onar” görünür. Hazır bileşenlerde desteklenen tekil işlemler üç nokta menüsündedir. İşlem yoksa boş menü gösterilmez. Sürüm farkında kurulu ve hedef sürümler belirtilir.
- IDE sıfırlanacaksa başlamadan tek onayda hedef hesap, profil, etkilenen ayarlar ve yedekleme açıklanır. “Çalışmanı kaydet” uyarısı verilir. Varsayılan seçim “Vazgeç” olur. Süreç kapatma için sürecin adıyla ayrıca açık onay gerekir.
- Günlükte etkin bileşen, işlem, adım sayısı ve ilerleme çubuğu görünür. Ölçüm yoksa hareketli gösterge kullanılır. Yeniden teşhisle adım sayısı değişebilir. İptal isteğinden sonra sonuç gelene kadar “İptal ediliyor…” yazılır.
- Son kontrol sonucu belirler. Sorun sürüyorsa önce uygulanabilir bir öneri verilir. Örneğin “Veri aktarabilen başka bir USB kablosu dene.” Sonraki adım eğitmenden yardım istemektir. Onarımın bitmesi tek başına başarı sayılmaz.

## İşlem günlüğü ve paylaşım

Beyaz zeminde gri saat, durum simgesi ve kısa Türkçe açıklama bulunur. “Teknik detay” aynı panelde ham kayda geçer. “Özet” geri döner. Altta “Günlüğü paylaş” ve “Kopyala” görünür. “İptal” yalnız işlem sırasında görünür. Kopyalama ağ isteği başlatmaz. Gönderim kullanılamıyorsa gerekçe gösterilir.

Aşağıdaki ayrıntılar, kullanıcı kalan tercihleri devrettikten sonra tamamlandı. Paylaşım öncesi açıklama ve ayrı destek penceresi daha önce onaylandı.

1. “Günlüğü paylaş” önce kapsamı gösterir. Önerilen metin şöyledir. “Bu oturumun teknik günlüğü maskelenmeden gönderilecek. Bilgisayar adı, kullanıcı adı ve dosya yolları kayıtta yer alabilir. Kodu veya bağlantıyı bilen herkes günlüğü 7 gün okuyabilir. Yalnızca eğitmeninle paylaş.” Hedef sunucu ve gönderilecek içerik incelenebilir. Varsa kırpma ve kuyruktaki ek kayıtlar belirtilir.
2. “Gönder” açıkça seçilmeden aktarım başlamaz. Varsayılan “Vazgeç” olur. Ağ hatasında “Gönderilemedi” ile “Kuyruğa alındı” ayrılır. Kuyruktaki kayıtlar ancak kullanıcı kapsamı görüp yeniden denediğinde gönderilir.
3. Başarıda ayrı pencerede solda QR, sağda altı karakterli kod, bağlantı, erişim süresi ve kopyalama işlemleri görünür. Pencere kapanınca aynı oturumda “Paylaşım bilgileri” ile tekrar açılır. Yeniden gönderim gerekmez.
4. “Sorun bildir” GitHub taslağını açar. Taslağa günlük bağlantısı eklemek ayrı ve başlangıçta kapalı bir seçimdir. Mevcut otomatik ekleme davranışı değişecektir. Seçimden önce “Herkese açık bir bildirimde bağlantıyı gören herkes günlüğü okuyabilir.” uyarısı gösterilir. Taslak tarayıcıda kullanıcı tarafından yayımlanır. Taslağın QR kodu ve kopyalama seçeneği korunur.

## Uzak destek

“Uzak desteği aç” seçildiğinde erişimin kapsamı açıklanır. “Eğitmenin bu bilgisayara yönetici olarak bağlanabilir. Yerel ağ ve internet üzerinden bağlantı açılacak. Bağlantı için eğitmenin anahtarı gerekir. Destek iki saat sonra veya bilgisayar yeniden başladığında kapanır.” Kullanıcı “Desteği aç” ile devam eder veya vazgeçer.

- Ayrı pencerede solda [#14](https://github.com/YusaKarapinar/KartOnar/issues/14) kapsamındaki geçici tünel adresinin QR kodu, sağda açık adres, “Adresi kopyala”, yerel IP, kalan süre, “Süreyi yenile” ve “Desteği kapat” bulunur. QR yalnızca geçerli tünel adresini taşır. Günlük bağlantısıyla karıştırılmaz.
- Pencereyi kapatmak desteği sonlandırmaz. “Bu pencereyi kapatsan da uzak destek açık kalır.” açıklaması görünür. Üst şeritte kalan süre, “Bağlantıyı göster” ve “Desteği kapat” kalır. Bağlantıyı göstermek süreyi yenilemez.
- Tünel hazırlanırken bekleme durumu gösterilir. Tünel başarısız, yerel SSH açıksa “Yalnızca yerel ağdan destek açık” yazılır. Eski adres ve QR kaldırılır. Yerel erişimi kapatma düğmesi kullanılabilir kalır.
- Kapatma öncesinde etkin bağlantının kesilebileceği belirtilir. Durum doğrulanana kadar “Kapatılıyor…” gösterilir. Kapatma başarısızsa açık olabilecek erişim gizlenmez. Süre dolduğunda durum yeniden okunur.

## WinForms uygulama ve kabul ölçütleri

Mevcut net48 WinExe, Windows Forms, yerleşik kontroller ve proje içindeki QR kodlayıcısı kullanılır. Harici UI paketi eklenmez. Inter uygulama kaynağından yüklenir, yüklenemezse Segoe UI kullanılır. Yazı, simge ve düğme ölçüleri DPI ile ölçeklenir. CLI, JSON ve çıkış kodları bu tasarımın kapsamı dışındadır.

- Başlangıç boyutu ekranın kullanılabilir alanıyla sınırlanır. Üst şerit gerekirse iki satıra geçer. Panellerin ölçülen minimum genişlikleri yan yana sığmadığında günlük alta geçer. Panel içerikleri bağımsız kaydırılır. Alt şerit görev çubuğunun arkasında kalmaz.
- Klavye odağı görünür olur. Üç nokta menüsünün erişilebilir adı bileşeni içerir. Durum değişiklikleri odağı çalmaz. Metin büyüdüğünde satır yüksekliği artar.
- Windows'ta 1280 × 800 ve daha geniş ekranlarda, %100, %125 ve %150 ölçeklerde açılış, daraltma, büyütme ve klavye erişimi sınanır. Kart çıkarma ve takma, yalnız bağlantı eksikliği, karma hata, iptal, kısmi başarı ve IDE açma kontrol edilir.
- Gönderimden vazgeçme, kuyruk, GitHub taslağı, QR okutma, yalnız yerel destek, pencereyi kapatıp yeniden açma, süre sonu ve kapatma hatası ayrı ayrı sınanır. Gerçek paylaşım kodları ve bağlantıları test görsellerine konmaz.

[Arayüz denetimi](arayuz-denetimi.md) mevcut sorunları belgeler. [Kütüphane kurulumu #44](https://github.com/YusaKarapinar/KartOnar/issues/44) ayrı takip edilir. Kütüphane listesi daha sonra belirlenecektir.
