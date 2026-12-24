# ModbusScan – Modbus TCP/RTU Yol Haritası

Bu plan yalnızca Modbus TCP ve RTU içindir. BACnet kapsam dışıdır.

**Korunacak temel özellikler (mevcut kodda doğrulananlar):** ReadTolerant, RS485 baud/parity/stop kombinasyon taraması, tanım sütunu ve Excel'den yapıştırma, decode/word order (ABCD/CDAB/BADC/DCBA), 4xxxx gösterimi, COM port sürücü açıklamaları, TCP ve RS485 bağlantı modları, tek EXE, ayar kalıcılığı.

> **Dürüstlük notu (v0.38.0):** Önceki README/ROADMAP metinlerinde "segment planı" ve "EBM-papst fan adresleme paneli" korunacak özellikler olarak listelenmişti; ancak `main` geçmişindeki `4b7b174`, `37ff6a1`, `6e1af72` commit'lerinde bu özellikler koddan çıkarılmıştır ve `src/` içinde EBM veya `scanplan.txt` izi yoktur. v0.38.0'da da sıfırdan geri eklenmemiştir; CLI'da yalnızca ID aralığı + seri kombinasyon taraması vardır. `tools/GuiTest.ps1` de bu kaldırılan kontrolleri beklediği için eskidir ve CI'da çalıştırılmaz (CI `SelfTest.exe`, `BacNetSelfTest.exe`, .NET 8 `ModbusCore.Tests` ve `NModbus.PoC` koşar).

Durum işaretleri: `[x]` bu sürümde tamamlandı, `[~]` kısmi/yorumlu, `[ ]` yapılmadı.

## P0 – İlk sprint (v0.37.0'da tamamlandı)
1. [x] Auto-poll: interval, başlat/durdur, çakışma önleme (PollEngine tek arka plan iş parçacığı, önceki tur bitmeden yenisi başlamaz), iptal (CancellationToken) ve ardışık hata sınırı.
2. [x] FC15 Write Multiple Coils: protokol katmanı + bit paketleme, gelişmiş yazma diyaloğu (FC15/22/23), onay ve geri okuma karşılaştırması.
3. [x] CSV export: okuma ve tarama tabloları, UTF-8 BOM, timestamp ve hata alanları; RFC4180 kaçışlama; adres haritası (tanım) CSV import/export ve örnek şablon.
4. [x] TX/RX frame monitor: hex, timestamp, TX/RX yönü, TCP transaction ID / RTU CRC doğrulaması, Unit ID; yön/hata/arama filtresi, temizleme ve dosyaya kaydetme (UTF-8).

## P1 – Orta vadeli (v0.37.0'da tamamlandı)
5. [x] TCP IP/port/Unit ID scanner: IPv4 aralığı, port aralığı, Unit ID aralığı, FC03/04/01/02 probe, zaman aşımı, cihazlar arası gecikme (rate-limit), ilerleme ve iptal; bulunan cihaz ana pencereye aktarılabilir.
6. [x] FC22 Mask Write Register ve FC23 Read/Write Multiple Registers: TCP + RTU çerçeveleri, SelfTest ve simülatör desteği.
7. [x] RTU-over-TCP: `ModbusRtuOverTcpClient`, arayüzde `RTU/TCP` modu, RTU ADU + CRC, aynı okuma/yazma yolu.
8. [x] Yazma sonrası otomatik read-back doğrulaması: WriteDialog ve AdvancedWriteDialog yazılan baytları geri okuyup beklenen değerle karşılaştırır (`doğrulandı` / `DOĞRULANAMADI`).
9. [x] Favori cihaz profilleri ve CSV tanım şablonu: `%APPDATA%\ModbusScan\profiles.txt` (veya `MODBUSSCAN_PROFILES`), kaydet/yükle/sil; tanım CSV import/export + örnek şablon (segment planı kaldırıldığı için segment şablonu yoktur).

## P2 – Ürün deneyimi (v0.38.0)
10. [x] Trend grafikleri: Auto-poll penceresinde seçili satır için son 120 sayısal noktanın çizgi grafiği.
11. [x] Çoklu bağlantı/cihaz izleme: `MultiDeviceMonitor` + `MultiDeviceForm`; her cihaz için ayrı istemci ve arka plan iş parçacığı (TCP / RTU-over-TCP / RS485), cihaz bazında otomatik yeniden bağlanma, hata izolasyonu, canlı değer/durum tablosu ve CSV dışa aktarma. Ana pencerenin tek bağlantılı düzeni korunur; çoklu izleme ayrı pencerededir.
12. [x] Log filtreleme ve dosyaya kaydetme: frame monitor filtreleri + log kaydetme; Auto-poll isteğe bağlı CSV dosya günlüğü; Auto-poll geçmişi CSV dışa aktarma.
13. [~] İngilizce UI: sağ tık menüsündeki `English UI` seçeneği (`language=en`) ana pencere, araç çubuğu, menüler, sütun başlıkları ve Modbus diyaloglarının statik etiketlerini çevirir; ayarlarda saklanır. Dinamik durum/log cümlelerinin bir kısmı hâlâ Türkçe kalır; tam kaynak dosyası tabanlı yerelleştirme yapılmadı.
14. [x] Modbus Slave simülatörü: TCP slave (FC01/02/03/04/05/06/15/16/22/23, exception 01/02/03/04), arayüzden port/Unit ID, register/coil ayarlama ve istek günlüğü.
15. [x] Koyu tema ve kompakt UI: ana pencere + tüm Modbus diyalogları (`UiTheme`) ortak koyu temayı kullanır; `Yüksek kontrast` seçeneği siyah/beyaz yüksek kontrast uygular; kontrollere ekran okuyucu için `AccessibleName` atanır; 500×600 kompakt düzen ve alt araç çubuğu korunur (`Çoklu` düğmesi eklendi). Bazı özel satır renkleri diyalog içinde dinamik olarak tema rengine çevrilir.

## P3 – Teknik kalite (v0.38.0)
16. [x] TCP/RTU test projeleri ve regresyon: `tools/SelfTest.cs` 270 kontrol (TCP/RTU, FC15/22/23, RTU-over-TCP, timeout/iptal, frame kayıt, CSV, profil, poll engine, TCP scanner, simülatör, exception kodları, UiText, MultiDeviceMonitor); ayrıca `.NET 8` projeleri `tests/ModbusCore.Tests` (aynı 270 kontrol) ve `tests/NModbus.PoC` (6 kontrol). CI Windows'ta `SelfTest.exe`, `BacNetSelfTest.exe`, iki .NET 8 projesi koşar. (Eski `GuiTest.ps1` hâlâ eskidir ve koşmaz.)
17. [x] Standart exception kod adı + Türkçe açıklama: `ModbusException.Name()` (ILLEGAL FUNCTION, ILLEGAL DATA ADDRESS, ILLEGAL DATA VALUE, SLAVE DEVICE FAILURE, ...) ve `TurkishDescription()`; arayüz/log mesajlarında kullanılır.
18. [x] Async/cancellation/timeout tutarlılığı: ana pencere okuması, `WriteDialog` ve `AdvancedWriteDialog` arka plan iş parçacığında çalışır; okuma `Durdur` ile, yazma diyaloğu kapatılarak iptal edilebilir; TCP/RTU istekleri transaction kilidi + CancellationToken ile korunur. İptal, tek bir bloklu soket okumasının ortasında değil istek sınırlarında etkilidir (bloklu okuma zaman aşımına kadar sürer).
19. [x] .NET 8 değerlendirmesi: çekirdek Modbus kodu `net8.0` üzerinde `ModbusCore.Tests` ile 270 kontrol geçti (Linux ve Windows CI); GUI hâlâ .NET Framework 4.8 WinForms/C# 5 tek EXE olarak kalır. Boyut/bağımlılık/geçiş notları `docs/MODERNIZATION.md` içinde.
20. [x] NModbus/libmodbus değerlendirmesi: NModbus 3.0.81 PoC projesi kendi slave simülatörümüze karşı FC01/03/05/06/16 + exception 02 kontrollerini geçti; libmodbus native C/LGPL bağımlılığı ve tek EXE hedefiyle uyumsuzluğu nedeniyle uygulanmadı. Harici protokol kütüphanesi eklenmedi; ayrıntılar `docs/MODERNIZATION.md`.

## Rakip ve teknik referanslar
- [OpenModScan](https://github.com/sanny32/OpenModScan) – FC15/FC22, scanner, RTU-over-TCP ve parser.
- [ClassicDIY ModbusTool](https://github.com/ClassicDIY/ModbusTool) – master/slave, import/export, polling.
- [QModMaster](https://github.com/elbarbas/QModMaster) – TCP/RTU bus monitor.
- [ModbusTools](https://github.com/serhmarch/ModbusTools) – ASCII, UDP, RTU/TCP varyantları, client/server.
- [mbpoll](https://github.com/epsilonrt/mbpoll) – CLI referansı.
- [libmodbus](https://github.com/stephane/libmodbus) – protokol kütüphanesi.

## Portal ve proje bağlantıları
- [ModbusScan kaynak kodu](https://github.com/dincer552/modbus_scan)
- [Son EXE](https://github.com/dincer552/modbus_scan/releases/latest)
- [Actions / CI](https://github.com/dincer552/modbus_scan/actions)
- [Issues](https://github.com/dincer552/modbus_scan/issues)
