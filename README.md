# DeneyapOnar

Windows 11 için Türkçe WinForms teşhis aracı. M1 açılışta CP210x ve CH340 sürücü paketlerini, desteklenen USB kimliklerine sahip COM portlarını, Arduino IDE sürümünü ve Arduino15 kart paketlerini kontrol eder. Onarım düğmeleri devre dışıdır. Uygulama indirme veya kurulum yapmaz.

## Linux üzerinde derleme

.NET 10 SDK ve ilk geri yüklemede NuGet erişimi gerekir. .NET Framework 4.8 başvuru derlemeleri NuGet üzerinden gelir.

```sh
dotnet build -c Release
dotnet test
```

Çıktı `src/bin/Release/net48/DeneyapOnar.exe` dosyasıdır. Testler aynı çekirdek kaynaklarını .NET 10 ile derler ve Windows erişimini taklit eder. [Manifest](manifest.json) derlemede exe içine gömülür. [Kaynaklar ve doğrulama sınırları](docs/KAYNAKLAR.md) ayrı belgelenmiştir.

## Windows 11 kontrolü

1. Önce sanal makinede exe'yi açıp UAC istemini ve altı teşhis satırını kontrol edin. Kart bağlı değilken COM hatası beklenir. Onarım düğmeleri kapalı kalmalıdır.
2. Kartları sırayla takıp uygulamayı tekrar açın. COM numaralarını Aygıt Yöneticisi ile karşılaştırın. OEM INF eşleşmesi sürücü paketinin varlığını gösterir. Portun meşgul olup olmadığı sınanmaz.
3. IDE'nin standart Program Files veya kullanıcı Programs kurulumunu ve sürümünü karşılaştırın. Tüm sürüm dizinlerinde boards.txt ve platform.txt aranır. UAC için farklı yönetici kullanıldığında logda konsol kullanıcısını, profil yolunu ve exe sürümünü doğrulayın. Konsol profili bulunamazsa yöneticiye geçiş uyarısını kontrol edin.
4. “Logu kopyala” sonucunu `C:\ProgramData\DeneyapOnar\logs\` altındaki yeni kayıtla karşılaştırın. Ardından iki pilot bilgisayarda yineleyin.

GitHub Actions, v ile başlayan etiketlerde Windows üzerinde derleyip testlerden sonra exe'yi yayımlar.
