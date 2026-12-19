# Sürüm ve donanım kaynakları

## Paketler

GitHub Releases API yanıtındaki ilgili Windows x64 varlığının `browser_download_url` ve `digest` alanları kullanıldı.

- [Arduino IDE 2.3.11 MSI](https://api.github.com/repos/arduino/arduino-ide/releases/tags/2.3.11)
- [arduino-cli 1.6.1 ZIP](https://api.github.com/repos/arduino/arduino-cli/releases/tags/v1.6.1)
- [Win32-OpenSSH 10.4.0.0p1-Preview MSI](https://api.github.com/repos/PowerShell/Win32-OpenSSH/releases/tags/10.4.0.0p1-Preview)

[Deneyap dizininde](https://raw.githubusercontent.com/deneyapkart/deneyapkart-arduino-core/master/package_deneyapkart_index.json) deneyap:esp32 2.1.1 ve [Arduino dizininde](https://downloads.arduino.cc/packages/package_index.json) arduino:avr 1.8.8 için platform kaydının URL ve SHA-256 alanları kullanıldı. Bunlar platform arşivlerini kapsar. Çevrimdışı paketi hazırlayan `scripts/payload-hazirla.py`, Windows araçlarını doğrulanmış paket dizinlerinden seçer ve `Arduino15/staging/packages` altına kopyalar.

Sürücüler Microsoft Update Catalog'dan alınır (#2): [CH341SER 3.9.2024.09](https://www.catalog.update.microsoft.com/ScopedViewInline.aspx?updateid=537d53e2-68c8-4c60-a39e-2e17eccf2a0f) ve [CP210x silabser 11.3.0.176](https://www.catalog.update.microsoft.com/ScopedViewInline.aspx?updateid=6dd4ddb1-4770-458d-a7a4-b7f20d3a9641). CAB SHA256 değerleri indirilen dosyadan hesaplandı; dosya adındaki SHA1 Microsoft özetiyle eşleşti. Üretici sayfaları ([Silicon Labs](https://www.silabs.com/software-and-tools/usb-to-uart-bridge-vcp-drivers?tab=downloads), [WCH](https://www.wch-ic.com/downloads/CH341SER_ZIP.html)) otomatik indirmeyi engelliyor.

## Kartlar

- [Deneyap Kart şeması](https://cdn.deneyapkart.org/media/upload/userFormUpload/o4evHI10wBVgIkWKeU8fmvKH9jmJw3tF.pdf) CP2102_24P gösterir. [Deneyap Kart 1A şemasında](https://cdn.deneyapkart.org/media/upload/userFormUpload/NjXcSnNBwRqI4D5BjZKviugV2nLB7lIg.pdf) U5 için D+/D−, VIO, TXD ve RXD pinleri [CP2102N QFN24](https://www.silabs.com/documents/public/data-sheets/cp2102n-datasheet.pdf) ile eşleşir. 1A için aile pinlerden çıkarıldı. [CP210x sürücüsünde](https://github.com/torvalds/linux/blob/master/drivers/usb/serial/cp210x.c) fabrika kimliği 10C4:EA60 olarak geçer.
- [`deneyap:esp32` 2.1.1 boards.txt](https://github.com/deneyapkart/deneyapkart-arduino-core/blob/2.1.1/boards.txt) içinde deneyapkart1Av2, ESP32-S3 yerleşik USB bağlantısını ve 303A:8147 ile 303A:1001 kimliklerini tanımlar. İkinci kimlik başka ESP32 kartlarında da kullanılır.
- [Arduino Uno R3](https://docs.arduino.cc/hardware/uno-rev3/) üzerindeki ATmega16U2 için [Arduino AVR kart tanımlarındaki](https://github.com/arduino/ArduinoCore-avr/blob/1.8.8/boards.txt) (1.8.8) 2341:0043, 2A03:0043, 2341:0001, 2341:0243 ve 2341:006A kullanıldı.
- CH340 içeren Uno klonlarında [CH341 sürücüsündeki](https://github.com/torvalds/linux/blob/master/drivers/usb/serial/ch341.c) 1A86:7523 aranır. USB köprüsünün kimliği kart modelini tek başına kanıtlamaz.
