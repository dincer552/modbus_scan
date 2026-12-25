# ModbusScan

Kompakt (varsayılan **500 × 600 px**, istediğin boyuta getirilebilen) bir **Modbus test aracı**. `mbpoll`ün okuma tarafını, tek bir `.exe` ve kurulum derdi olmadan sunar; **Modbus TCP** ve **Modbus RTU (RS485/seri)** olmak üzere iki bağlantı modu vardır.

Okuma: FC01 (coil), FC02 (discrete input), FC03 (holding register), FC04 (input register).
Yazma: FC05 (coil), FC06 (tek register), FC16 (birden çok register) — tabloda bir hücreye çift tıklayarak.
Not: her kayıt için kendi adını yazabildiğin **Tanım** sütunu; Excel'den kopyalayıp Ctrl+V ile yapıştırılabilir, Delete tuşu veya sağ tık menüsüyle temizlenebilir.
Adresi olmayan (ilegal) kayıtlar okumayı bozmaz: hücre hatasıyla işaretlenir, geri kalan kayıtlar okunmaya devam eder.
Şeffaf arka planlı bir simgesi vardır; masaüstü ve Başlat Menüsü kısayolları sağ tık menüsünden üretilir.
**Tarama paneli (cihaz keşifli)**: ID aralığı (1..247) ile hattı tarayın; RS485'te **baud/parite/stop** tikle seçilir ve işaretli tüm kombinasyonlar baştan sona denenir. Yanıt veren **Modbus cihazları** bulunur ve adres bilgileriyle ayrı bir **sonuç tablosunda** listelenir (normal register tablosu o sırada gizlenir). Tarama planı dosyası (`scanplan.txt`) bu kod tabanında yoktur.
**Ayar kalıcılığı**: son girilen IP/port/ünite, COM/baud/parite, fonksiyon/adres/adet, çözümleme seçimleri, tema/kontrast/dil `%APPDATA%\ModbusScan\settings.txt` dosyasına kaydedilir; program yeniden açıldığında geri gelir.

> **v0.38.0 güncellemesi (gerçek durum):** Bu sürümde çoklu cihaz izleme (`Çoklu`), arka plan okuma/yazma ve iptal, tüm Modbus diyaloglarında ortak koyu tema + yüksek kontrast + temel erişilebilirlik, İngilizce arayüz seçeneği (`English UI`; statik kontroller çevrilir, bazı dinamik log/status cümleleri Türkçe kalır), ayrı .NET 8 test projeleri ve NModbus PoC eklendi. **Ayrıca** önceki sürüm notlarındaki "segment planı/`scanplan.txt`" ve "EBM-papst fan adresleme paneli" `main` geçmişindeki `4b7b174`, `37ff6a1`, `6e1af72` commit'lerinde koddan çıkarılmıştır; v0.38.0 kaynak kodunda EBM paneli veya `scanplan.txt` yoktur ve geri eklenmemiştir. `tools/GuiTest.ps1` kaldırılan kontrollere başvurduğu için eskidir ve CI'da koşmaz; CI `SelfTest.exe` (270 kontrol), `BacNetSelfTest.exe` (25 kontrol), .NET 8 `ModbusCore.Tests` (270 kontrol) ve `NModbus.PoC` (6 kontrol) çalıştırır. GUI hâlâ .NET Framework 4.8 WinForms/C# 5 tek EXE'dir; .NET 8 yalnızca çekirdek testlerde doğrulanmıştır (`docs/MODERNIZATION.md`).

## İndir

Releases sayfasındaki `ModbusScan-vX.Y.Z.exe` dosyasını indirip çift tıklaman yeterli:
<https://github.com/dincer552/modbus_scan/releases/latest>

Ek bir şey kurmana gerek yok — Windows 10/11'de gelen .NET Framework 4.8 ile çalışır.

## Masaüstü ve Başlat Menüsü simgesi

Program tek `.exe` olduğu için kurulum sihirbazı yok; simge ve kısayollar **programın içinden** üretiliyor:

- **Pencereye sağ tık** (boş alan veya alttaki özet satırı) → **Masaüstü + Başlat Menüsü kısayolu oluştur**.
  Aynı menüdeki **Kısayolları kaldır** iki kısayolu da siler.
- Kısayol, **çalışan exe'nin yanına** yazılır (`Modbus Scan.lnk`): masaüstü + `Başlat Menüsü → Programlar`. Simge olarak exe'nin içine gömülü `.ico` kullanılır (`IconLocation = exe,0`), açıklama ve çalışma klasörü doldurulur.
- **Başlat**'a yazıp `Modbus Scan` aratarak da açabilirsin.
- Exe geçici klasörde (`%TEMP%`) çalışıyorsa log uyarı yazar: dosya silinince kısayol bozulur, önce kalıcı bir klasöre taşı.

Simgenin kendisi (`assets\ModbusScan.ico`) kodla çiziliyor: şeffaf (alfa) arka plan, 16/24/32/48/64/128/256 px. 48 px ve altında detaylar sadeleşiyor — 16 px'te sadece çerçeve + sinyal dalgası kalır, böylece küçük görünümde bulanıklaşmıyor.

```powershell
powershell -ExecutionPolicy Bypass -File tools\MakeIcon.ps1   # assets\ModbusScan.ico + dist\icon-preview\*.png
```

`build.bat` bu dosyayı `/win32icon:` ile exe'ye gömer (Yükleleyici/Gezginde görünen simge), pencere ve görev çubuğu simgesi de çalışma sırasında aynı gömülü simgeden alınır (`Icon.ExtractAssociatedIcon`). `.ico` eksikse `build.bat` kendisi üretir; CI aynen bunu kullanır.

## Kullanım

1. **Bağlantı kutusunun başlığındaki seçim**: `TCP` → IP/Port/ID/ms, `RS485` → COM/hız/parite/durdurma/ID/ms. Bağlantı kurulduktan sonra seçim kilitlenir; değiştirmek için önce **Kes**.
2. **Bağlan** → durum satırı yeşile döner (`Durum: bağlı → 10.90.38.24:502` veya `Durum: bağlı → COM3 9600 8N1`).
3. **Fonksiyon** seç, **Adres** (PDU, 0 tabanlı) ve **Adet** gir, **OKU**. Adette sınır yok: tek istekte taşınabilecek en büyük parça (125 register / 2000 bit) kadarlık dilimlere bölünüp ardışık isteklerle okunur. Bir dilim hata verirse o dilim kayıt kayıt denenir; hatalı satır işaretlenir, okumanın geri kalanı devam eder.
4. Tablo dört sütun gösterir: **#** (satıra yazdığın tanım), **Adres**, **Değer** (seçtiğin çözümleme) ve **Tanım** (senin notun).
   - **Değer** sütunu, yukarıdaki **Değer** kutusundaki çözümlemeyi kullanır: `Ondalık (uint16)`, `İşaretli (int16)`, `Hex`, `Float32`, `Uint32`, `Int32`. Ham hex görmek istersen çözümlemeyi `Hex` seç.
   - **4xxxx göster** işaretliyken adresler mbpoll alışkanlığıyla `40001 / 30001 / 10001 / 00001` biçiminde yazılır; kaldırırsan düz PDU adresi görürsün.
   - **Değer** kutusundan `Float32 / Uint32 / Int32` seçince **Kelime** kutusu açılır: `ABCD` (big-endian), `CDAB` (word swap), `BADC` (byte swap), `DCBA` (little-endian).

## Hata toleranslı okuma

Cihazların register haritası seyrek olabilir: 0..500 arası sorduğun adreslerin bir kısmı `ILLEGAL DATA ADDRESS` döndürür, bir kısmı gerçekten vardır. Okuma artık bu yüzden yarıda kesilmez.

- **Yasal olmayan / hata veren kayıt** satırı tablodaki yerini korur; **Değer** sütunu kırmızı olarak kısaca nedeni yazar (`ilegal hata 02`, `yanıt yok`, `okunmadi`) ve tam sebep **hücre ipucunda** durur (`ilegal hata 02 · ILEGAL ADRES`).
- Hatalı satır aralığı bölmez: dilimin geri kalanı ve sonraki dilim okunmaya devam eder. Özet satırı `200 kayıt, 400 bayt, 128 istek, 430 ms · 3 kayıt hatalı` biçiminde kaç kaydın hatalı olduğunu söyler; log satırına da düşer.
- Hatalı satıra çift tıklamak yazma penceresini yine açar (okunmuş değer olmadığı için boş gelir), yani adresi bilip yazabilirsin.
- Cihaz **hiç cevap vermiyorsa** boşuna beklememek için üst üste **5** kayıp okumada iş bırakılır ve özet kırmızı gerekçeyi yazar: `Üst üste 5 kayıt okunamadı (yanıt yok); cihaz yanıt vermiyor olabilir.` Tablonun kalanı yine doludur, bağlantı kapatılmaz — sonra doğru aralığı tekrar okuyabilirsin.

> Not: tek bir adreslik okumada da (adet = 1) hata artık pencereyi kapatan bir istisna değil, işaretlenmiş bir satırdır. Adet/alan hataları (adet 0, adres taşması) önceden olduğu gibi reddedilir.

## Pencere ve sütun boyutları

![Solda varsayılan 500×600, ortada büyütülmüş ve Değer/Adres sütunları sürüklenmiş, sağda en küçük boyut](docs/pencere-boyutlandirma.png)

- Program 500 × 600 px açılır, ama pencere artık **kenarından tutulup büyütülebilir/küçültülebilir**; sağ üstte **Buyut** kutusu da çalışır. Küçültme sınırı tasarım boyutudur (500 px içerik), daha altına inmez.
- Büyütünce **tablo** hem genişler hem uzar; **log** alta yapışık kalır, sağdaki butonlar (`OKU`, `Temizle`, `Denetle`, `Güncelle`, `Bağlan`, `Kes`) sağ kenarı takip eder.
- **Sütun genişlikleri**: tablo başlığındaki sütun sınırını sürükleyerek değiştir. **Tanım** sütunu `Fill` modundadır, yani kalan boşluğu doldurur — pencereyi ne kadar büyütürsen büyüt, tabloda sağda boş şerit kalmaz.
- Ayarlar kalıcı değil; program yeniden 500 × 600 açılır.

## RS485 (Modbus RTU) bağlantısı

![Bağlantı kutusunda RS485 seçimi: COM listesi açıkken her portun yanında Windows'taki adı yazılı](docs/rs485-modu.png)

Seçimi `RS485` yapınca kutunun içeriği seri ayarlara döner; okuma/yazma tarafı aynı kalır, sadece taşıma değişir.

- **COM**: sistemdeki portlar listelenir (COM1, COM2, … sayı sırasıyla). Kutuyu açtığında her portun **sağında Windows'taki görünen adı** yazar — örn. `COM14  USB-SERIAL Ch A` ya da `COM15  Standard Serial over Bluetooth link` — böylece RS485 dönüştürücünün hangisi olduğunu listeyi açmadan bulursun. Kutu **kapalıyken** yalnızca port adı görünür; 58 px'lik alana açıklama sığmaz, o yüzden açıklamayı sadece açılır listede, listenin genişletilmiş alanında görürsün.
- **COM açıklaması nereden geliyor?**: Windows'un PnP kaydından (`Win32_PnPEntity` sorgusu, `(COM14)` parçası çıkarılmış hâli). Port listesi değiştiğinde yeniden sorgulanır; WMI yanıt vermezse (kapalı/bloke) liste çıplak COM adlarıyla çalışmaya devam eder, bağlantı etkilenmez. Dönüştürücüyü taktı-çıktıysan kutuyu açtığın an liste yenilenir. Port seçilmezse **Bağlan** `COM port bulunamadı` diye log'a yazar ve denemeye bırakır.
- **Hz**: 1200 … 115200; varsayılan `9600`. **Par**: `Yok / Tek / Çift` (None/Odd/Even). **Dur**: `1 / 1.5 / 2`. Veri biti Modbus RTU standardı gereği sabit **8**'dir; özet `8N1` olarak görünür.
- **ID**: RTU'da **slave (cihaz) adresi** — TCP'deki unit id ile aynı alan, 1..247 kullanılır, `0` broadcast'tır (bu araç broadcast yapmaz).
- **ms**: yanıt bekleme süresi. RS485'te cihaz cevap vermezse `Yanıt gelmedi (2000 ms) — cihaz adresi, hız ve pariteyi kontrol et` yazar; port açık kalır, doğru adresi deneyene kadar bağlantıyı koparmaz.
- Çerçeve `birim id + PDU + CRC16` (düşük bayt önce) biçimindedir. CRC tutmazsa `CRC hatalı: beklenen X, gelen Y (gürültü, yanlış hız veya parite olabilir)`, başka bir cihaz cevap verirse `Birim id uyuşmadı (beklenen 1, gelen 14)` satırını görürsün. Yarım kalan yanıt okuma tamponundan atılır, bir sonraki istek bozulmaz.
- **Bağlan** hatası genellikle şunlardır: port başka programda (`UnauthorizedAccessException` → `Bağlantı hatası: Erişim engellendi…`), sürücü yok (`Bağlantı hatası: … bulunamadı`) veya USB dönüştürücü uyku modunda.
- USB-RS485 adaptörlerinin çoğu için DTR/RTS açık tutulur; otomatik yönlendirmeli (auto-direction) adaptörlerde bu zaten gereksizdir ama zararsızdır.

> RS485 hattı yarım dupleks ve çok noktalıdır: aynı porta aynı anda başka bir program bağlanamaz, başka slave'ler de cevap verirse CRC/birim id hataları görürsün.

## Tanım sütunu (Excel'den yapıştır)

Kayıtların adını programın kendisi değil **sen** belirlersin: **Tanım** sütunu boş gelir, istediğin metni yazarsın.

![Tanım sütunu ve Excel'den yapıştırma](docs/tanim-sutunu.png)

- **Yazmak:** hücreyi seç, yazmaya başla (veya F2), Enter ile bitir. Tanım sütununa çift tıklamak hücreyi düzenler; yazma penceresi **Değer** sütununa çift tıklamayla açılır.
- **Tek satırı temizlemek:** o satırda bir hücreyi seç (hücre düzenleme modunda değilken) **Delete**'e bas, ya da satıra sağ tıkla → **Bu satırın tanımını temizle**. Silinen yazı kalıcı dosyadan da düşer.
- **Sütunu tamamen temizlemek:** sağ tık → **Tanım sütunundaki tüm yazıları temizle**. Program, kaç satırın silineceğini söyleyen bir onay penceresi açar (yazılar kalıcı dosyadan da düşeceği için); **Hayır** dersen hiçbir şey silinmez.
- Sağ tık seçenekleri yalnızca silecek yazı varsa aktiftir; boş tabloda veya tanım yokken gri durur.
- **Excel'den yapıştırmak:** Excel'de tanım sütununu kopyala, programda bir satıra tıkla, **Ctrl+V**'ye bas. Satır satır metin o satırdan itibaren Tanım'a dağıtılır; Excel'in sonda bıraktığı boş satır yok sayılır, kopya tablodan uzunsaysa sığmayan kısım log'a yazılır. Birden çok sütun kopyaladıysan her satırın ilk alanı alınır.
- **Kalıcılık:** tanımlar fonksiyon kodu + PDU adresi ile birlikte `%APPDATA%\ModbusScan\definitions.txt` dosyasına yazılır. Programı kapatıp açtığında, adresi veya adedi değiştirdiğinde notların kaybolmaz; `Temizle` yalnızca tabloyu boşaltır, dosyaya dokunmaz.
- **Paylaşım:** dosya düz metindir, olduğu gibi yedeklenir. Her satır üç alan taşır ve alanlar tab ile ayrılır: fonksiyon kodu, PDU adresi, tanım. Örneğin `3 0 sicaklik set` FC03 · adres 0 için tanımdır.

## Tarama paneli (çoklu aralık tarama)

Okuma kutusunun altındaki **Tarama** düğmesi paneli açar/kapatır. Panelde **ID başlangıç / bitiş** (1..247), keşif **zaman aşımı (ms)** alanları bulunur; RS485 modunda ayrıca baud/parite/stop onay kutuları görünür. Bu kod tabanında segment tablosu ve `%APPDATA%\ModbusScan\scanplan.txt` **yoktur** (önceki commit'lerde kaldırılmıştır).

**TARA** butonu: bağlantı varken seçili ID aralığını sırayla dener (her ID için FC03/04/01/02 @0 probe; yanıt gelirse cihaz bulunmuş sayılır) ve bulunan cihazları **ayrı sonuç tablosuna** (`Cihaz / Adres / Değer / Tanım`) yazar. Normal register tablosu bu sırada gizlenir; **Tabloya dön** düğmesiyle geri gelinir. Hatalı kayıtlar okumayı bozmaz. Tarama sırasında **DURDUR** ile iptal edilebilir; bulunanlar listede kalır.

**Seri parametre taraması (RS485)**: RS485 modunda panelde ayrıca **Baud** (1200…115200), **Parite** (Yok / Tek / Çift) ve **Stop** (1 / 1.5 / 2) onay kutuları görünür; hangi parametrelerle tarama yapılacağı tikle seçilir. **TARA**, işaretli **tüm baud × parite × stop kombinasyonlarını** sırayla dener: her kombinasyon için COM portu o ayarlarla yeniden açılır ve seçili ID aralığı baştan sona taranır. Sonuç tablosunda her kombinasyon `=== 9600 Yok 1 ===` başlığıyla gruplanır, bulunan cihaz başlığında `[9600 Yok 1]` etiketi yer alır. Tarama bitince port eski (bağlantıdaki) ayarlarına geri döner. TCP modunda bu kutular gizlidir (seri parametre yoktur), tarama tek geçişte çalışır. Seçimler `settings.txt` ile kalıcıdır.

**Alt canlı durum satırı**: pencerenin en altında (log'un hemen üstünde) mavi bir satır tarama boyunca **o an hangi modda (TCP / RS485 + baud/parite/stop) ve hangi ID / register adresini** taradığını canlı gösterir (`Taranıyor: RS485 9600 Yok 1 — ID 12/247 FC03 adres 0..4`). Cihaz buldukça tarama **kesintisiz devam eder**; bulunanlar anında sonuç tablosuna ve alt log'a eklenir. Tarama bitince satır `Tarama bitti: X cihaz / Y ID` özetini gösterir.

## Ayar kalıcılığı

Son kullandığın bağlantı ve okuma ayarları kapanışta (ve her başarılı bağlantıda) `%APPDATA%\ModbusScan\settings.txt` dosyasına yazılır: TCP/RS485 modu, IP, port, ünite id, zaman aşımı, COM portu, baud/parite/durdurma, fonksiyon, adres, adet, çözümleme, kelime sırası, 4xxxx gösterimi ve tarama ID aralığı/ms ile **seri tarama onay kutuları** (baud/parite/stop seçimleri). Programı yeniden açtığında alanlar dolu gelir; sıfırlamak istersen dosyayı silmen yeterli.

## EBM fan adresleme (ebm-papst) — kaldırıldı

> Bu kod tabanında (`main`) **EBM-papst fan adresleme paneli yoktur**. Önceki sürümlerde bulunan panel ve ilgili `scanplan.txt` segment planı `main` geçmişindeki `4b7b174`, `37ff6a1`, `6e1af72` commit'lerinde kaldırılmıştır; v0.38.0'da geri eklenmemiştir. Eski README'deki EBM akışı (D100/D101/D001 sayaç adresleme, %25 start vb.) bu sürüm için geçerli değildir. EBM fanlar standart Modbus RTU okuma/yazma (FC03/04/06/16) ile manuel adreslenebilir; ancak hazır panel yoktur.

## v0.38.0 araçları (kısa kullanım)

- **Alt araç çubuğu** (Tarama düğmesinin yanında): `FC15/22/23` gelişmiş yazma, `Oto Poll`, `Monitör`, `Çoklu`, `CSV`, `TCP Tara`, `Profil`. Tamamı ayrıca pencereye sağ tık menüsünde ve `...` uygulama menüsündedir.
- **Çoklu cihaz izleme**: `Çoklu` düğmesi veya sağ tık menüsündeki `Çoklu cihaz izleme...`; cihazları elle ekle veya kayıtlı profillerden yükle (TCP / RTU/TCP / RS485). Her cihaz kendi bağlantısı ve arka plan iş parçacığıyla okunur; hata izolasyonu ve otomatik yeniden bağlanma vardır; tablo canlı değer/durum/hata gösterir, `CSV kaydet` ile dışa aktarılır.
- **Arka plan okuma/yazma**: ana pencere `OKU` işlemi arka planda çalışır, düğme `Durdur` olur ve iptal edilebilir; `WriteDialog` ve `AdvancedWriteDialog` işlemleri de arka plandadır, pencere kapanırken iptal edilir.
- **Koyu tema / yüksek kontrast / erişilebilirlik**: `Koyu tema` ve `Yüksek kontrast` sağ tık menüsündedir (`theme=dark`, `contrast=high` olarak saklanır); tüm Modbus diyalogları ortak `UiTheme` uygular, kontrollere ekran okuyucu için `AccessibleName` atanır.
- **English UI**: sağ tık menüsündeki `English UI` (`language=en`) statik etiketleri, menüleri, sütun başlıklarını ve diyalog kontrollerini İngilizce yapar; varsayılan Türkçe kalır.
- **FC15 / FC22 / FC23**: `FC15/22/23` düğmesi bağlantı açıkken gelişmiş yazma diyaloğunu açar. FC15 çoklu coil (virgülle `1,0,1` veya aralık), FC22 mask write (AND/OR maske 0x..), FC23 read/write multiple registers. Her yazma öncesi onay ve sonrası geri okuma karşılaştırması vardır (`doğrulandı` / `DOĞRULANAMADI`).
- **Oto Poll**: geçerli fonksiyon/adres/adet/çözümleme seçimiyle periyodik okuma yapar; aralık ms ve ardışık hata sınırı girilir. Canlı tablo, seçili satır için trend grafiği (son 120 nokta), CSV geçmişi kaydetme ve isteğe bağlı dosyaya CSV loglama vardır. Poll tek arka plan iş parçacığında çalışır, önceki tur bitmeden yenisi başlamaz; Durdur iptal eder.
- **Monitör**: tüm TCP/RTU/RTU-over-TCP istek ve yanıtlarının ham HEX çerçevelerini zaman damgası, yön (TX/RX), taşıma, Unit ID, TCP transaction ID veya RTU CRC doğrulaması ile listeler; yön/hata/arama filtresi, temizleme ve UTF-8 log kaydetme (son 5000 çerçeve).
- **CSV**: okuma tablosu, tarama sonuçları, adres haritası (tanım) dışa/içe aktarma ve örnek şablon (`Function,Address,Definition`). Dosyalar UTF-8 BOM + CRLF ile Excel uyumludur; okuma/tarama CSV'lerinde zaman damgası ve hata alanı bulunur.
- **TCP Tara**: IPv4 başlangıç–bitiş, port aralığı, Unit ID aralığı (1..255), zaman aşımı ve cihazlar arası bekleme (rate-limit) ile FC03/04/01/02 probe taraması; ilerleme, Durdur ve bulunan cihazı ana pencereye aktarma.
- **BACnet/IP manuel cihaz bağlantısı**: Bağlantı penceresinde otomatik Who-Is keşfi veya manuel hedef seçilebilir. Manuel modda yerel ağ kartı/yerel UDP dinleme portundan ayrı olarak hedef IPv4, uzak UDP portu ve BACnet Device ID (0..4.194.303) girilir. Hedef, Cihaz/Nokta Keşfi listesindeki aynı cihaz akışına eklenir; Object_List ve property okuma bu endpoint üzerinden yapılır. Uzak IP alt ağları için BBMD/Foreign Device desteği bu sürümde yoktur.
- **Profil**: bağlantı + okuma ayarlarını adlandırıp `%APPDATA%\ModbusScan\profiles.txt` dosyasına kaydeder, yükler, siler (`MODBUSSCAN_PROFILES` ortam değişkeniyle yol değiştirilebilir).
- **RTU/TCP**: bağlantı modu kutusunda dördüncü seçenek; TCP socket üzerinden RTU ADU + CRC taşır (gateway uyumlu).
- **Modbus Slave simülatörü**: sağ tık menüsünden açılır; seçilen port ve Unit ID ile TCP slave dinler, FC01/02/03/04/05/06/15/16/22/23 destekler, arayüzden holding/input/coil/discrete değeri ayarlanır ve istekleri loglar.
- **Koyu tema**: sağ tık menüsündeki `Koyu tema` ana pencereyi ve tüm Modbus diyaloglarını koyulaştırır; `Yüksek kontrast` ayrı seçenektir; ikisi de `settings.txt` içinde saklanır.
- **Standart exception mesajları**: `ILLEGAL FUNCTION`, `ILLEGAL DATA ADDRESS`, `ILLEGAL DATA VALUE`, `SLAVE DEVICE FAILURE` gibi standart adlar + Türkçe açıklama log ve hücre ipuçlarında görünür.

## Hücreye çift tıkla → yaz

Okuma tablosundaki bir **Değer** hücresine çift tıklayınca yazma penceresi açılır. Pencere, o satırın gerçek PDU adresini ve okunan ham baytları temel alır; bağlantı kopuksa veya henüz okuma yoksa açılmaz. Cihaz **RS485**'e bağlıysa yazma aynen çalışır: tek fark, çerçevenin MBAP yerine CRC16 ile taşınmasıdır.

![Hücreye çift tıklayınca açılan yazma penceresi](docs/write-dialog.png)

- **Uint16 / Int16 / Hex** → FC06 ile tek register yazılır (`0..65535`, `-32768..32767`, `0x1A2B` veya `1A2B`).
- **Float32 / Uint32 / Int32** → FC16 ile iki register yazılır; **Kelime** kutusundan `ABCD / CDAB / BADC / DCBA` sırası seçilir (gönderilen bayt dizilimi, okurken kullandığın sıranın aynısıdır).
- **Coil** satırı → FC05; `ACIK` için `0xFF00`, `KAPALI` için `0x0000` gönderilir.
- **FC02 / FC04** alanları Modbus'ta salt okunurdur: tür kutusu "Salt okunur alan" olur, **Yaz** pasif kalır ve pencere nedeni yazar.

Pencerede gönderilecek baytlar **önizleme** satırında görünür — örn. `FC06 @6 (40007) → 03 09` veya `FC16 @6 x2 (40007) → 40 10 00 00`. Değer aralık dışıysa önizleme kırmızıya döner ve **Yaz** butonu kapanır, yani geçersiz bir istek cihaza gitmez.

**Yaz**'a bastıktan sonra program aynı adresi geri okur ve sonucu gösterir: `Geri okundu: 03 09 = 777 (int16 777)`. Cihaz exception dönerse (örn. `hata kodu 02 – geçersiz adres`) burada yazılıdır. Yazma başarılıysa pencereyi kapattığında tablo otomatik tazelenir ve log'a `YAZMA FC06 @6 başarılı` satırı düşer.

> Yazma cihazda anında etkili olabilir (motor, setpoint, röle). Emin olmadığın bir adrese yazmadan önce okuma yapıp ham baytları karşılaştır.

## Güncelleme denetimi

Pencerenin altındaki şerit programın kendi güncelliğini takip eder:

- Program açıldıktan ~1 saniye sonra bir kez, sonra **her 60 saniyede** GitHub'daki en yeni release etiketi sorgulanır.
- Yeni sürüm varsa satır **yeşile** döner (`YENİ sürüm var: v0.9.0 (59.0 KB)`) ve **Güncelle** butonu aktif olur.
- Sürüm sende ise gri `Güncel: v0.9.0 · son kontrol 08:31` yazarsın; ağ yoksa satır gri kalır ve denemeye devam eder.
- **Denetle** butonu aynı sorguyu elle, hemen yaptırır (log satırında sonucu görünür).
- **Güncelle** exe'yi geçici klasöre indirir, boyutunu ve `MZ` başlığını doğrular, sonra kendini değiştiren kısa bir betik başlatır: program kapanır, betik dosya kilidi çözülünce yenisiyle değiştirip uygulamayı yeniden açar. Değişim olmazsa eski exe açılır ve sürüm sayfası tarayıcıda açılır.
- İndirme sırasında sağ tıklamaya gerek yok; buton **Sayfayı aç** olur ve sürüm sayfasına gider (asset henüz hazır değilse).

Denetim `api.github.com` yerine `https://github.com/dincer552/modbus_scan/releases/latest` yönlendirmesini (302 `Location`) okur; kimliksiz API hız sınırına (saatte 60 istek) takılmamak için dakikada bir kontrol API kullanmaz.

> Exe'nin olduğu klasöre yazma iznin yoksa (ör. `Program Files`) indirme doğrulanır ama değişim başarısız olur; satır nedeni yazar. Bu durumda **Sayfayı aç** ile indirip kendin yerleştirebilirsin.

## BACnet/IP kullanımı

BACnet/IP akışı Modbus TCP/RS485 kontrollerinden ayrı pencerelerde yürür. Bağlantı, cihaz keşfi, nesne özellikleri ve tekil değer düzenleme ekranları ortak koyu temayı ve aşama göstergesini kullanır.

1. **Bağlantı ayarları:** Yerel IPv4 ağ kartı, alt ağ maskesi, UDP portu (varsayılan 47808) ve yanıt zaman aşımı seçilir. BACnet modu ve son seçilen arayüz/port/zaman aşımı ayarlara kaydedilir.
2. **Cihaz tarama:** Who-Is / I-Am ile cihazlar anlık olarak listeye eklenir. Tarama başlangıç/bitiş Device ID ve süre ayarları alır; tarama durdurulabilir. Device ID alanı BACnet'in 22-bit 0..4.194.303 aralığını destekler. Vendor ID bilinen üreticiler için adlandırılır; seçilen cihaz için Object Name ve Model Name otomatik okunur.
3. **Nesne listesi:** Seçilen cihazın Object_List özelliği okunur. Nesneler kimlik veya tür ile aranabilir/filtrelenebilir. "Görünen değerleri oku" seçeneği filtrelenmiş noktaların Present Value değerlerini sırayla okur; işlem durdurulabilir.
4. **Özellik ve değer:** Object Name, Description, Present Value, Out Of Service, Status Flags, Event State, Reliability, Units ve desteklenen diğer yaygın özellikler listelenir. Bir özellik açılarak ayrı pencerede okunabilir veya izin varsa düzenlenebilir.

**Yazma güvenliği:** Present Value yalnızca Analog/Binary/Multi-state Output ve Value nesnelerinde; Out Of Service ise desteklenen Analog/Binary/Multi-state nesnelerinde düzenlemeye açılır. Diğer özellikler salt okunur görünür. Yazma öncesi onay istenir, BACnet WriteProperty Priority 10 ile gönderilir ve ardından değer tekrar okunur. Cihazın kendi yazma kısıtları her zaman geçerlidir.

**Ağ sınırı:** Şu an yerel alt ağ BACnet/IP yayın keşfi desteklenir. Farklı IP alt ağları için BBMD / Foreign Device Registration ve BACnet MS/TP henüz bu akışa dahil değildir. Gerçek cihaz üzerinde keşif, property okuma ve yazma doğrulaması ayrıca yapılmalıdır.

---

## Geliştirme

### Derleme

Windows'ta gelen C# derleyicisini kullanır, SDK gerekmez:

```bat
build.bat
```

Çıktı: `dist\ModbusScan.exe` (GUI), `dist\SelfTest.exe` (kendi kendine test), `dist\BacNetSelfTest.exe` ve `dist\Probe.exe` (konsol okuma aracı).
`.NET 8` testleri (SDK gerekir): `dotnet run --project tests\ModbusCore.Tests\ModbusCore.Tests.csproj -c Release` ve `dotnet run --project tests\NModbus.PoC\NModbus.PoC.csproj -c Release`.
`assets\ModbusScan.ico` eksikse önce `tools\MakeIcon.ps1` çalıştırılır, sonra exe `/win32icon:` ile o simgeyi içine alarak derlenir.

### Testler

Soket seviyesindeki testler harici sunucu gerektirmez — kendi process'i içinde loopback sunucusu açar:

```bat
dist\SelfTest.exe
```

`SelfTest.exe` 270 kontrol çalıştırır: MBAP çerçevelemesi; FC01/02/03/04/05/06/15/16/22/23; RTU-over-TCP; timeout/iptal; frame kaydı; CSV; profil; PollEngine; TCP scanner; slave simülatörü; `UiText` çeviri sözlüğü; `MultiDeviceMonitor` (iki simülatörden eşzamanlı okuma + hata izolasyonu). Aynı testler `tests/ModbusCore.Tests` projesiyle .NET 8 üzerinde de koşar (270 kontrol). NModbus 3.0.81 PoC projesi (`tests/NModbus.PoC`) kendi simülatörümüze karşı 6 kontrol koşar.

Ayrıntılı açıklama: bu araç MBAP çerçevelemesini (transaction/unit id, big-endian adres/adet), dört fonksiyon kodunun yanıtını, `uint16/int16/float32/uint32` çözümlerini, kelime sırasını, Modbus exception'ını ve byte count tutarsızlığını doğrular. Yazma tarafında FC05/FC06/FC16 çerçevelerinin doğru baytları taşıdığını, yankı uyuşmazlığını ve her kelime sırası için kodlama ↔ çözme gidiş-dönüşünü kontrol eder. Parçalı okuma tarafında 125 register'ın tek istekte kaldığını, 300 register'in 3 isteğe bölündüğünü, 2100 bit'in 2 istek ve 263 bayt olduğunu, dilimlerin birleşince kesintisiz tek desen oluşturduğunu, ilerleme geri çağrısının her dilimde artarak çağrıldığını ve `0` adet ile `Adres + Adet > 65536` taşmasının istisnayla reddedildiğini denetler. Hata toleranslı okumada (`ReadTolerant`) sahte cihazın yasadisi ilan ettiği 6003/6004/6010 kayıtlarının işaretlenip aralığın geri kalanının desenle aynı geldiği, kaç dilimin tek tek denendiği, `ItemErrors` metninin hata kodunu taşıdığı, temiz aralıkta toleranslı okumanın tek istekte kalıp düz okuma ile bit bit aynı veriyi verdiği ve cevapsız bir aralıkta üst üste beş kayıptan sonra okumanın `StopReason` ile durduğu (kalanının `okunmadi` işaretli, bağlantının ve sonraki okumaların sağlam kaldığı) doğrulanır. RTU tarafı iki parçaya ayrılır: çerçeveleme testleri CRC16'nın bilinen vektörlerle (`01 03 00 00 00 0A → C5 CD`) aynı baytları ürettiğini, `HasValidCrc`'nin bozuk çerçeveyi yakaladığını ve `8N1 / 8E2` özetini denetler; tam yığın testi ise COM port açmadan, sahte bir çift yönlü akış üzerinden RTU cihazını taklit eder — okuma/yazma gidiş-dönüşü, exception, CRC hatası, yanlış birim id, yanıtsızlıktan doğan zaman aşımı ve zaman aşımından sonra tamponun temiz kalıp bir sonraki okumanın çalıştığı burada doğrulanır. Ayrıca güncelleyicinin saf fonksiyonlarını (etiket çözümleme, 302 hedefinden etiket çıkarma, asset URL'i, sürüm karşılaştırması, boyut biçimleme) ağa çıkmadan test eder. COM listesi açıklamalarında ise `Win32_PnPEntity` başlıklarının ayrıştırılması (`USB Serial Port (COM14)` → port `COM14`, açıklama `USB Serial Port`) ve WMI sorgusunun hata vermeden boş dönebilmesi doğrulanır.

Gerçek cihaz yokken arayüzü ve tam yığınını denemek için sahte Modbus TCP sunucusu. Sunucu `0..19` aralığında gerçekçi değerler (float `3.14`, `-1`, `100000`), üstünde adres deseni döndürür; **400/401/450** kayıtlarına dokunan okumalara `exception 2` (yasadisi adres), **60000..60099** okumalarına ise hiç cevap vermez (yanıt bekleme senaryosu), `9000+` her zaman `exception 2`'dir:

```powershell
# 1. terminal
powershell -ExecutionPolicy Bypass -File tools\FakeServer.ps1 -Port 5021

# 2. terminal — konsol probe (TCP)
dist\Probe.exe --port 5021 --fc 3 --addr 0 --qty 10

# hata toleransli okuma: hatali satirlari isaretler, kalanini okur, durma nedenini yazar
dist\Probe.exe --port 5021 --tolerant --fc 3 --addr 350 --qty 200
dist\Probe.exe --port 5021 --tolerant --fc 3 --addr 60000 --qty 50 --timeout 400

# RS485 / RTU tarafı — gerçek portun adı ile
dist\Probe.exe --list-ports
dist\Probe.exe --com COM3 --baud 9600 --parity N --stop 1 --unit 1 --fc 3 --addr 0 --qty 10

# arayüz mantığı (headless, pencere açmadan)
powershell -ExecutionPolicy Bypass -File tools\GuiTest.ps1 -Port 5021
```

> **Uyarı:** `GuiTest.ps1` kaldırılan EBM/segment planı kontrollerine başvurduğu için güncel değildir ve CI'da koşmaz; aşağıdaki tarihsel açıklama yalnızca eski sürümü belgeler. Güncel testler `SelfTest.exe`, `BacNetSelfTest.exe` ve `tests/` altındaki .NET 8 projeleridir.

`GuiTest.ps1` 132 kontrolü doğrular: dört fonksiyon kodu, `uint16/int16/hex/float32/uint32` çözümleri, `ABCD/CDAB` kelime sırası, `4xxxx` ↔ PDU adres biçimi, adet sınırı olmadığı (300 register 3 istek, 125 register tek istek, `0` adet ve adres taşması reddi), Modbus exception yanıtı (tek adreslik okumada bile satırın `ilegal hata 02` olarak işaretlenmesi), bağlantı kurulamayan durum, hata toleransı (yasadisi 400/401/450 kayıtlarının işaretlenip 200 satırlık aralığın tam dolması, yalnızca üç kaydın hatalı sayılması, hatasız satırların değer göstermesi, özet ve logda hata adedi, hatalı hücrenin rengi ve ipucu, hatalı satırdan yazma penceresinin açılması, hiçbir satıra cevap vermeyen aralıkta okumanın `Üst üste 5 kayıt` gerekçesiyle durması, bağlantının kapanmaması ve sonraki okumanın çalışması), yazma penceresi (çift tıkla açılış, adres ve bayt önizleme, FC06/FC16/FC05 yazma + geri okuma, tablonun tazelenmesi, geçersiz değer ve salt okunur alanda pasif **Yaz**), tanım sütunu (hücreye yazma, Excel biçimli metinden satır satır yapıştırma, çok sütunlu kopyada ilk alan, seçili satırdan başlama, taşan satırların loglanması, okuma tekrarında korunma, dosyaya yazılma ve yeni pencerede geri yüklenme, Delete tuşu ve sağ tık ile tek satır temizleme, toplu temizlemenin onay sonrası hem tabloyu hem dosyayı boşaltması, yazı yokken menü seçeneklerinin pasif kalması), boyutlandırma (Sizable kenarlık, Buyut kutusu, varsayılan 500×600 içerik, küçültme sınırının 500 px içeriğe inmesi, sütunların sürüklenebilir olması ve `Fill` Tanım sütunu, büyütünce tablonun uzayıp genişlemesi, logun alta yapışması, sağ butonların etikete/kenara taşmaması, büyütülmüş pencerede 200 kayıtlık parçalı okuma, ilerleme geri çağrısının okuma sonunda temizlenmesi), RS485 modu (TCP'de IP/Port görünür ve COM gizli, RS485'te alanlar yer değiştirir, kutuya sığar, `9600/Yok/1` varsayılanları ve parite/durdurma enum eşlemesi, sistem COM listesiyle aynı liste, listenin owner-draw olması ve yalnızca sade port adlarını saklaması, açılır liste genişliğinin kutudan dar olmaması, açıklamaların sadece mevcut portlara yazılmış olması, port seçilmeden bağlanmanın reddi, TCP'ye dönüşte test sunucusuna bağlantı, bağlıyken mod seçiminin kilitlenmesi), güncelleme şeridi (yeşil "yeni sürüm" + aktif Güncelle, asset yoksa "Sayfayı aç", güncelse pasif buton, denetim hatası, şerit/tablo yerleşimi) ve simge/kısayol (`.ico` başlığının geçerli ve çok boyutlu olması, pencere simgesinin exe'den gelmesi, sağ tık menüsünün iki seçeneği, özet satırının aynı menüye bağlı olması, kısayolların hedef/simge/çalışma klasörü/açıklama alanları, kaldırınca iki dosyanın silinmesi ve tekrar çağrıda sessiz kalması, geçici klasör hedefinin ayrıştırılması, kullanıcının `%APPDATA%` tanım dosyasının test boyunca bayt bayt aynı kalması).

### CI ve yeni surum yayinlama

GitHub Actions iki yolla release yayinlar:

1. **Git etiketiyle:** `v*` etiketi push edilince Windows ortaminda derleme ve `SelfTest.exe` testleri calisir; testler basariliysa EXE release olarak yayinlanir.
2. **GitHub arayuzunden:** Actions → **build-and-release** → **Run workflow** sec. Surum alanina `0.8.0` gibi X.Y.Z yaz ve calistir. Workflow, mevcut `main` commitine otomatik `v0.8.0` etiketi olusturur, o etiketten derler, testleri kosar ve release'i yayinlar.

Manuel yayinlama icin artik yerel bilgisayarda tag komutu calistirmak gerekmez. Workflow etiketi olusturduktan sonra derleme veya test basarisiz olursa release adimi calismaz; Git etiketi kalir. Duzeltme sonrasi yeni bir surum numarasi kullan.

Yayinlanan EXE'nin adi `ModbusScan-vX.Y.Z.exe` olur. Uygulamanin guncelleyicisi bu dosya adini `releases/latest` etiketiyle eslestirir; etiket veya asset adlandirmasini degistirme.

## Dosyalar

| Yol | Açıklama |
| --- | --- |
| `src/ModbusTcp.cs` | `ModbusClient` tabanı (PDU kurma, okuma/yazma FC01–FC06/FC16/FC15/FC22/FC23, `Read` + kayıt kayıt düşen `ReadTolerant`, veri çözme ve kodlama: hex, uint, int, float, kelime sırası, standart exception adları/Türkçe açıklama, transaction kilidi, CancellationToken, `ModbusFrame` + `FrameCaptured` olayı) + TCP MBAP taşıması |
| `src/ModbusRtu.cs` | RS485/seri taşıması: SerialPort açma, COM listesi ve `Win32_PnPEntity` sürücü açıklamaları, `birim id + PDU + CRC16` çerçeveleme, yanıt uzunluğunu byte count'tan çözme, zaman aşımı ve yarım çerçeve temizliği; FC15/22/23, RTU frame/CRC kaydı ve `ModbusRtuOverTcpClient` |
| `src/Updater.cs` | GitHub sürüm denetimi (302 yönlendirmesi), indirme doğrulama, kendini değiştiren betik |
| `src/ModbusFeatures.cs` | `PollEngine` (çakışmasız periyodik okuma), `CsvExporter` (okuma/tarama/tanım CSV + RFC4180), `TcpScanner`, `DeviceProfileStore` |
| `src/FrameMonitorForm.cs` | TX/RX ham çerçeve monitörü (filtre, temizle, UTF-8 log kaydet) |
| `src/AdvancedWriteDialog.cs` | FC15/FC22/FC23 gelişmiş yazma + geri okuma doğrulama diyaloğu |
| `src/AutoPollForm.cs` | Otomatik poll penceresi: aralık/hata sınırı, canlı tablo, trend grafiği, CSV geçmişi/dosya logu |
| `src/TcpScanDialog.cs` | TCP IP/port/Unit ID tarama penceresi (iptal, ilerleme, cihazı aktar) |
| `src/ProfilesDialog.cs` | Cihaz profilleri: kaydet/yükle/sil |
| `src/ModbusSlaveSimulator.cs` + `src/SlaveSimulatorForm.cs` | Modbus TCP slave simülatörü ve arayüzü |
| `src/UiTheme.cs` | Ortak koyu tema, yüksek kontrast ve `AccessibleName` uygulaması |
| `src/UiText.cs` + `src/UiLanguage.cs` | Türkçe/İngilizce metin sözlüğü ve WinForms kontrol/menü çevirisi |
| `src/MultiDeviceMonitor.cs` + `src/MultiDeviceForm.cs` | Eşzamanlı çoklu cihaz izleme (cihaz başına istemci/iş parçacığı), hata izolasyonu, CSV dışa aktarma |
| `src/WriteDialog.cs` | Hücreye çift tıklayınca açılan yazma penceresi (tür seçimi, bayt önizleme, arka plan yazma + iptal, geri okuma doğrulaması) — TCP/RS485 ayrımı yoktur, ortak istemciyi kullanır |
| `src/MainForm.cs` | 500 × 600 px pencere, TCP/RS485/RTU-over-TCP seçimli bağlantı kutusu, arka plan okuma + iptal, sonuç tablosu (# / Adres / Değer / Tanım), hatalı kayıtları işaretleyen tablo, tanım yapıştırma/temizleme ve `%APPDATA%\ModbusScan\definitions.txt` kalıcılığı, gömülü simge + masaüstü/Başlat Menüsü kısayol menüsü, **Tarama paneli** (ID aralığıyla cihaz keşfi + baud/parite/stop kombinasyon taraması + ayrı sonuç tablosu), araç çubuğu, koyu tema/yüksek kontrast/dil seçimi, `settings.txt` ayar kalıcılığı, log alanı |
| `src/Program.cs` | Giriş noktası ve sürüm bilgisi |
| `tools/SelfTest.cs` | Loopback soket + sahte seri akış ile çerçeve/protokol seviyesinde 270 kontrollük kendi kendine test (CI bunu koşar) |
| `tests/ModbusCore.Tests/` | Aynı testleri .NET 8 (`net8.0`) üzerinde koşan ayrı test projesi (CI) |
| `tests/NModbus.PoC/` | NModbus 3.0.81 ile simülatöre karşı 6 kontrollük ölçümlü PoC (CI; üretim EXE'sine girmez) |
| `docs/MODERNIZATION.md` | .NET 8 / NModbus / libmodbus ölçüm ve karar notları |
| `tools/Probe.cs` | Konsol okuma aracı (`--ip/--port` veya `--com/--baud/--parity/--stop`, `--list-ports`, `--tolerant`) |
| `tools/FakeServer.ps1` | Sahte Modbus TCP sunucusu (yasadisi 400/401/450, yanıtsız 60000..60099, `9000+` exception 2) |
| `tools/GuiTest.ps1` | Arayüz mantığını yansıtma ile test eden betik |
| `tools/MakeIcon.ps1` | İkonu GDI+ ile çizip `assets\ModbusScan.ico` (16–256 px, şeffaf) ve `dist\icon-preview\*.png` üretir |
| `assets/ModbusScan.ico` | Exe'ye gömülen simge (`build.bat` → `/win32icon`) |

## Bilinen sınırlar

- **Adet sınırı yok**, ama taşıma sınırından dolayı aralık dilimlere bölünür: register okumalarında 125, bit okumalarında 2000 kayıt/istek. 300 register = 3 istek; durum satırında `300 kayıt, 600 bayt, 3 istek, 15 ms` olarak görünür. Dilimler hâlâ tek bir zaman aşımı süresine tabidir ve okuma sırasında durum satırı `Okunuyor: 125 / 300 kayıt` diye ilerler.
- Kalan gerçek sınır adres alanıdır: `Adres + Adet ≤ 65536`. Aşarsan cihaz sorulmadan `Adres alanı 0..65535: @65500 için en fazla 36 kayıt.` yazılır. Çok büyük okumalarda tabloyu doldurmak da süreye eklenir (6000 kayıt ≈ 1 sn).
- Hata toleransı **üst üste 5** okuma kaybında durur (yarıdaki bir ölü bölge için yüzlerce zaman aşımı beklemeyesin diye). Durma nedenini özet satırı kırmızı yazar, okunamayan satırlar `okunmadi` işaretli kalır; aralığın devamını ayrıca okuyabilirsin. Bu eşik `ModbusClient.MaxConsecutiveFailures` sabitindedir.
- RS485'te veri biti sabit **8**, tek istek/tek slave; broadcast yazma, otomatik hız denemesi ve çoklu slave taraması yok.
- RS485 zaman aşımı cihazın cevap vermemesi anlamına gelir: port açık kalır, **OKU** ile farklı adresi deneyebilirsin; **Kes** portu bırakır.
- Seri port tek sahiplidir: aynı COM portunu başka bir program (PLC yazılımı, terminal) kullanıyorsa **Bağlan** "erişim engellendi" hatası verir.
- Tanımlar bilgisayarda, adres bazlı tutulur; cihazdan isim okunamaz ve iki farklı cihaz aynı adres için aynı tanımı paylaşır.
- Kısayol, **o an çalıştırılan exe'nin yolunu** hedefler. Exe'yi başka bir klasöre taşırsan kısayolu yeni yerden bir kez daha oluştur (eskisini "Kısayolları kaldır" ile temizleyebilirsin).
- TCP'de hata durumunda bağlantı kapanır, **Bağlan** ile yeniden dene.
- Güncelleme denetimi ağa çıkabilmek için TLS 1.2 destekleyen bir Windows sürümü ister; proxy arkasında `github.com` erişimi kapalıysa satır `Denetlenemedi` gösterir ve okuma tarafı bundan etkilenmez.
- Çoklu cihaz izleme ayrı pencerede çalışır; aynı RS485 COM portunu iki cihaz aynı anda kullanamaz (her cihaz kendi TCP uç noktası veya ayrı COM portu ile izlenmelidir). Ana pencere tek bağlantı düzenini korur.
- `English UI` statik görünen kontrolleri çevirir; dinamik durum ve log cümlelerinin bir kısmı Türkçe kalabilir.
- Arka plan iptali istek sınırlarında etkilidir: bloklu tek bir soket okuması zaman aşımına kadar sürebilir. GUI .NET 8'e taşınmadı; .NET 8 yalnızca çekirdek testlerde doğrulanmıştır. NModbus/libmodbus üretim koduna eklenmedi (`docs/MODERNIZATION.md`).
