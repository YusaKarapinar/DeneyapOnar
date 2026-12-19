# DeneyapOnar

Windows 11 için Türkçe WinForms teşhis ve onarım aracı. M2, IDE ayarlarını sıfırlar, gerektiğinde IDE kurar, Deneyap ESP32 ve Arduino AVR paketlerini onarır. Seri portu tutan süreci gösterir. Süreç kapatma onay gerektirir. Sürücü kurulumu #2 sonuçlanana kadar kapalıdır.

## Linux üzerinde derleme

.NET 10 SDK ve ilk geri yüklemede NuGet erişimi gerekir. .NET Framework 4.8 başvuru derlemeleri NuGet üzerinden gelir.

```sh
dotnet build -c Release
dotnet test
```

Çıktı `src/bin/Release/net48/DeneyapOnar.exe` dosyasıdır. Testler aynı çekirdek kaynaklarını .NET 10 ile derler ve Windows erişimini taklit eder. [Manifest](manifest.json) derlemede exe içine gömülür. [Kaynaklar ve doğrulama sınırları](docs/KAYNAKLAR.md) ayrı belgelenmiştir.

## Onarım

Önce çalışmalarınızı kaydedin. Hedef hesabı onay ekranından kontrol edin. “Hepsini onar” yalnız kırmızı ve desteklenen satırları çalıştırır. Farklı sürümleri ve sağlıklı görünen IDE’yi satır düğmesinden onarabilirsiniz. İptal etkin kurucunun bitmesini bekler.

IDE ayarları, önbellek ve değiştirilen kart sürümleri C:\ProgramData\DeneyapOnar\yedek\yyyyMMdd-HHmmss altına taşınır. Özel kart dizinleri dahil eski yapılandırma yedekte kalır. Yalnız Deneyap URL’si yeniden eklenir. IDE sürümü doğruysa ayar sıfırlama sonrasında IDE’nin açıldığını elle kontrol edin. Onarım başarısız olursa logu inceleyin ve gerekirse yedekleri eski yollarına geri taşıyın.

## Çevrimdışı içerik

Exe yanındaki payload klasörü çevrimdışı kipi seçer. Güvenilir bir hazırlama bilgisayarından alınan dosyaları kullanın.

- Manifest URL’lerindeki özgün dosya adlarıyla MSI, CLI ZIP ve iki platform arşivi payload köküne konur. Bunların SHA256 değerleri gömülü manifestten kontrol edilir.
- payload\Arduino15 altında package_index.json, package_deneyapkart_index.json, library_index.json ve varsa imzaları bulunur. İki kartın core download çıktısındaki araç bağımlılıkları payload\Arduino15\staging\packages altına konur.
- Arduino15 altındaki her dosyanın yanında yalnız 64 haneli SHA256 içeren aynı adlı .sha256 eki gerekir. Bu ekler aktarım bozukluğunu saptar. Kaynağın güvenilirliğini kanıtlamaz. CLI kart dizinindeki platform özeti ayrıca manifestle karşılaştırılır. Eksik indirmelerin ağa çıkmasını engellemek için çevrimdışı CLI yapılandırmasında yerel kapalı proxy kullanılır.

## Windows 11 doğrulama planı

1. Sanal makinede farklı hesapla UAC onayı verin. Hedef profil, altı teşhis, sürücü ipucu, yüksek DPI, iptal ve log kopyalama davranışını kontrol edin.
2. Seri monitörle COM portunu tutun. Doğru PID, reddedilince sürecin açık kalması ve onay sonrası yeni teşhis doğrulanmalıdır.
3. IDE’yi açık ve kapalı deneyin. Yedekleri, MSI ve NSIS kaldırmayı, ALLUSERS kurulumunu ve yeniden başlatma uyarısını sınayın.
4. İki kartı hem ağ açıkken hem ağ tamamen kesikken kurun. IDE içindeki CLI yolunu, geçici kullanıcı görevinin temizlendiğini, öğrenci hesabında kart güncellemeyi ve ek URL’yi doğrulayın.
5. Documents\Arduino ağacını önce ve sonra karşılaştırın. Bozuk SHA256, eksik payload ve yazma izni reddiyle tekrar deneyin. Ardından iki pilot bilgisayarda doğrulayın.
