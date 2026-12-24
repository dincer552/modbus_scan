# ModbusScan – Modbus TCP/RTU Yol Haritası

Bu plan yalnızca Modbus TCP ve RTU içindir. BACnet kapsam dışıdır. Korunacak temel özellikler: ReadTolerant, RS485 baud/parity/stop kombinasyon taraması, segment planı, tanım sütunu, decode/word order, EBM fan paneli, tek EXE ve ayar kalıcılığı.

## P0 – İlk sprint
1. [ ] Auto-poll: interval, başlat/durdur, çakışma önleme, iptal ve hata politikası.
2. [ ] FC15 Write Multiple Coils: protokol katmanı, bit paketleme, UI, onay ve geri okuma.
3. [ ] CSV export: okuma ve tarama tabloları, UTF-8, timestamp ve hata alanları.
4. [ ] TX/RX frame monitor: hex, timestamp, TCP transaction ID / RTU CRC, filtre ve log dosyası.

## P1 – Orta vadeli
5. [ ] TCP IP/port/Unit ID scanner (rate-limit ve iptal ile).
6. [ ] FC22 Mask Write Register ve FC23 Read/Write Multiple Registers.
7. [ ] RTU-over-TCP.
8. [ ] Yazma sonrası otomatik read-back doğrulaması.
9. [ ] Favori cihaz profilleri ve CSV tanım/segment şablonu.

## P2 – Ürün deneyimi
10. [ ] Trend grafikleri.
11. [ ] Çoklu bağlantı/cihaz izleme.
12. [ ] Log filtreleme ve dosyaya kaydetme.
13. [ ] İngilizce UI.
14. [ ] Modbus Slave simülatörü.
15. [ ] Koyu tema ve kompakt/erişilebilir UI.

## P3 – Teknik kalite
16. [ ] TCP/RTU test projesi ve regresyon test matrisi.
17. [ ] Standart exception kod adı + Türkçe açıklama.
18. [ ] Async/cancellation/timeout tutarlılığı.
19. [ ] .NET 8 self-contained geçişi için boyut/performans/kurulum karşılaştırması.
20. [ ] NModbus/libmodbus entegrasyonunu ancak ölçümlü PoC sonrası değerlendirme.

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
