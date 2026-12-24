using System;
using System.Collections.Generic;

namespace ModbusScan
{
    /// <summary>
    /// Turkce/Ingilizce arayuz metinleri. Arayuz kontrolleri olusturulduktan sonra
    /// UiLanguage.Apply ile agac taranir; burada yalnizca saf metin sozlugu ve dil durumu tutulur.
    /// </summary>
    public static class UiText
    {
        public static bool English;
        private static readonly Dictionary<string, string> ToEn = BuildMap();
        private static readonly Dictionary<string, string> ToTr = BuildReverse();

        public static string T(string tr)
        {
            if (!English || tr == null) return tr;
            string en;
            return ToEn.TryGetValue(tr, out en) ? en : tr;
        }

        public static string T(string tr, string en)
        {
            return English ? en : tr;
        }

        /// <summary>Ekranda gorunen metinden kayit/ayar dosyalarinda kullanilan Turkce kaynak metne doner.</summary>
        public static string Source(string displayed)
        {
            if (displayed == null) return null;
            string tr;
            if (ToTr.TryGetValue(displayed, out tr)) return tr;
            return displayed;
        }

        private static Dictionary<string, string> BuildMap()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            // Ana pencere
            d["Bağlantı"] = "Connection";
            d["Okuma"] = "Reading";
            d["Tarama"] = "Scan";
            d["Bağlan"] = "Connect";
            d["Kes"] = "Disconnect";
            d["Durum: bağlı değil"] = "Status: disconnected";
            d["4xxxx göster"] = "Show 4xxxx";
            d["OKU"] = "READ";
            d["Temizle"] = "Clear";
            d["Adres"] = "Address";
            d["Adet"] = "Quantity";
            d["Değer"] = "Value";
            d["Kelime"] = "Word";
            d["Ondalık (uint16)"] = "Decimal (uint16)";
            d["İşaretli (int16)"] = "Signed (int16)";
            d["Yok"] = "None";
            d["Tek"] = "Odd";
            d["Çift"] = "Even";
            d["Hz"] = "Baud";
            d["Par"] = "Parity";
            d["Dur"] = "Stop";
            d["Nesne Türü"] = "Object Type";
            d["Özellik"] = "Property";
            d["Nesne"] = "Object";
            d["BACnet Cihazları"] = "BACnet Devices";
            d["Ad"] = "Name";
            d["Cihaz ID"] = "Device ID";
            d["Ekle"] = "Add";
            d["Düzenle"] = "Edit";
            d["Sil"] = "Delete";
            d["Oku"] = "Read";
            d["Commissioning / Test Kaydı"] = "Commissioning / Test Record";
            d["Test"] = "Test";
            d["Yöntem"] = "Method";
            d["Beklenen"] = "Expected";
            d["Sonuç"] = "Result";
            d["Geçti"] = "Passed";
            d["Kaydet"] = "Save";
            d["Güncelleme: henüz denetlenmedi"] = "Update: not checked yet";
            d["Denetle"] = "Check";
            d["Güncelle"] = "Update";
            d["Tanım"] = "Definition";
            d["Cihaz"] = "Device";
            d["Kullanıcı notu. Hücreyi seç, yaz veya Excel'de kopyaladığın tek sütunu Ctrl+V ile buraya yapıştır."] =
                "User note. Select a cell, type, or paste a single column copied from Excel with Ctrl+V.";
            d["Güncelleme denetleniyor…"] = "Checking for updates...";
            d["Güncelleme hazırlanıyor…"] = "Preparing update...";
            d["İndirildi, program kapanıyor…"] = "Downloaded, closing application...";
            d["İşlem sürüyor..."] = "Operation in progress...";
            d["Denetlenemedi: "] = "Check failed: ";
            d["Güncel: v"] = "Up to date: v";

            // Menuler
            d["Masaüstü + Başlat Menüsü kısayolu oluştur"] = "Create Desktop + Start Menu shortcut";
            d["Kısayolları kaldır"] = "Remove shortcuts";
            d["Gelişmiş yazma (FC15/22/23)..."] = "Advanced write (FC15/22/23)...";
            d["Otomatik poll..."] = "Auto poll...";
            d["Çerçeve monitörü..."] = "Frame monitor...";
            d["TCP cihaz taraması..."] = "TCP device scan...";
            d["Çoklu cihaz izleme..."] = "Multi-device monitor...";
            d["Cihaz profilleri..."] = "Device profiles...";
            d["Modbus Slave simülatörü..."] = "Modbus Slave simulator...";
            d["Okuma tablosunu CSV kaydet..."] = "Save read table as CSV...";
            d["Tarama sonuçlarını CSV kaydet..."] = "Save scan results as CSV...";
            d["Adres haritasını dışa aktar (CSV)..."] = "Export address map (CSV)...";
            d["Adres haritasını içe aktar (CSV)..."] = "Import address map (CSV)...";
            d["Örnek adres haritası şablonu kaydet (CSV)..."] = "Save sample address map template (CSV)...";
            d["Koyu tema"] = "Dark theme";
            d["Yüksek kontrast"] = "High contrast";
            d["English UI"] = "English UI";
            d["Okuma tablosunu CSV kaydet (Excel uyumlu)..."] = "Save read table as CSV (Excel compatible)...";
            d["Bu satırın tanımını temizle"] = "Clear definition of this row";
            d["Tanım sütunundaki tüm yazıları temizle"] = "Clear all definitions in the column";
            d["Tabloya dön"] = "Back to table";

            // Arac cubugu
            d["Oto Poll"] = "Auto Poll";
            d["Monitör"] = "Monitor";
            d["TCP Tara"] = "TCP Scan";
            d["Profil"] = "Profiles";
            d["Çoklu"] = "Multi";
            d["BACnet Node"] = "BACnet Node";
            d["BACnet cihazlarını aç…"] = "Open BACnet devices...";

            // Tarama paneli
            d["TARA"] = "SCAN";
            d["DURDUR"] = "STOP";
            d["cihaz keşfi: bu ID aralığı taranır"] = "device discovery: this ID range is scanned";
            d["İşaretli kombinasyonların tümü, seçili ID aralığında baştan sona taranır."] =
                "All checked combinations are scanned end-to-end in the selected ID range.";
            d["Parite"] = "Parity";
            d["Stop"] = "Stop";
            d["Taranıyor..."] = "Scanning...";
            d["Tarama durduruluyor..."] = "Stopping scan...";
            d["Tarama durduruldu: "] = "Scan stopped: ";
            d["Tarama tamamlandı: "] = "Scan completed: ";
            d["Tarama bitti: "] = "Scan finished: ";
            d["Tarama: "] = "Scan: ";

            // Dosyalar / dialoglar
            d["Kapat"] = "Close";
            d["Başlat"] = "Start";
            d["Durdur"] = "Stop";
            d["Dur"] = "Stop";
            d["Durduruluyor..."] = "Stopping...";
            d["Durduruldu. Başlat'a basın."] = "Stopped. Press Start.";
            d["Durduruldu. Başlat'a basın (varsayılan 127.0.0.1:1502)."] = "Stopped. Press Start (default 127.0.0.1:1502).";
            d["CSV kaydet"] = "Save CSV";
            d["Log kaydet"] = "Save log";
            d["Dosyaya logla:"] = "Log to file:";
            d["Aralık (ms)"] = "Interval (ms)";
            d["Ardışık hata sınırı"] = "Max consecutive errors";
            d["Ham HEX"] = "Raw HEX";
            d["Hata"] = "Error";
            d["Zaman"] = "Time";
            d["Yön"] = "Direction";
            d["Taşıma"] = "Transport";
            d["Ara (hex/ID)"] = "Search (hex/ID)";
            d["Sadece hatalı / exception"] = "Errors / exceptions only";
            d["Yön"] = "Direction";
            d["Mevcut ayarları kaydet"] = "Save current settings";
            d["Yeni profil adı:"] = "New profile name:";
            d["Kayıtlı profiller (çift tık: yükle)"] = "Saved profiles (double-click: load)";
            d["Profil seçilmedi."] = "No profile selected.";
            d["Yükle"] = "Load";
            d["Mevcut değeri oku ve formülü göster"] = "Read current value and show formula";
            d["Yaz"] = "Write";
            d["Yaz ve doğrula"] = "Write and verify";
            d["Önizleme: "] = "Preview: ";
            d["Önizleme: adres "] = "Preview: address ";
            d["Önizleme: oku @"] = "Preview: read @";
            d["FC15: bitişik birden fazla bobini tek istekte yazar; her bobinin mevcut değeri korunmaz, gönderilen tüm bitler yazılır."] =
                "FC15: writes multiple adjacent coils in one request; existing values are not preserved, all sent bits are written.";
            d["FC22: bir holding register'ın yalnızca seçili bitlerini AND/OR maskeleriyle değiştirir."] =
                "FC22: changes only selected bits of a holding register using AND/OR masks.";
            d["FC23: tek Modbus isteğinde hem yazar hem okur (atomik okuma-yazma)."] =
                "FC23: writes and reads in a single Modbus request (atomic read-write).";
            d["Holding register ayarla"] = "Set holding register";
            d["Değer (0..65535 veya 0x..)"] = "Value (0..65535 or 0x..)";
            d["Uygula"] = "Apply";
            d["Örnek veri"] = "Sample data";
            d["Günlüğü temizle"] = "Clear log";
            d["İstek günlüğü (worker thread → UI)"] = "Request log (worker thread → UI)";
            d["Son istek: —"] = "Last request: —";
            d["Son istek: "] = "Last request: ";
            d["Çalışıyor: "] = "Running: ";
            d["Durduruldu. Toplam "] = "Stopped. Total ";
            d["Başlatılamadı: "] = "Failed to start: ";
            d["Port"] = "Port";
            d["Unit ID"] = "Unit ID";
            d["Taramayı Başlat"] = "Start Scan";
            d["Başlangıç IP"] = "Start IP";
            d["Bitiş IP"] = "End IP";
            d["En fazla 4096 IP, 1024 port"] = "Max 4096 IPs, 1024 ports";
            d["Zaman aşımı ms"] = "Timeout ms";
            d["Cihazlar arası bekleme ms"] = "Delay between devices ms";
            d["Her cihazda FC03/04/01/02 @0 denenir"] = "FC03/04/01/02 @0 probed on each device";
            d["Yanıt FC"] = "Response FC";
            d["Gecikme ms"] = "Latency ms";
            d["Seçili cihazı ana pencereye aktar"] = "Send selected device to main window";
            d["Hazır. Taranacak aralığı girip Başlat'a basın."] = "Ready. Enter range and press Start.";
            d["Taranıyor: "] = "Scanning: ";
            d["Tarama tamamlandı: "] = "Scan completed: ";
            d["Tarama durduruldu."] = "Scan stopped.";
            d["Dosyaya logla:"] = "Log to file:";
            d["Trend — satır #"] = "Trend — row #";
            d["Veri bekleniyor..."] = "Waiting for data...";
            d["Fazla kayıt"] = "Too many rows";
            d["Test adı girin."] = "Enter test name.";
            d["Cihaz adı girin."] = "Enter device name.";
            d["Önce simülatörü başlatın."] = "Start the simulator first.";
            d["Önce Bağlan butonuyla bağlantı kurun."] = "Connect first using the Connect button.";
            d["Önce Bağlan butonuyla BACnet IP bağlantısı kurun."] = "Connect BACnet/IP first using the Connect button.";
            d["Önce BACnet/IP bağlantısı kurun."] = "Connect BACnet/IP first.";
            d["Yazmak için önce Bağlan gerekiyor."] = "Connect first to write.";
            d["Gelişmiş yazma için önce Bağlan gerekiyor."] = "Connect first for advanced write.";
            d["Otomatik poll için önce Bağlan gerekiyor."] = "Connect first for auto poll.";
            d["Otomatik poll için geçerli adres ve adet girin."] = "Enter valid address and quantity for auto poll.";
            d["Geçersiz adres."] = "Invalid address.";
            d["Adet en az 1 olmalı."] = "Quantity must be at least 1.";
            d["Port 1..65535 olmalı."] = "Port must be 1..65535.";
            d["Unit ID 1..247 olmalı."] = "Unit ID must be 1..247.";
            d["Adres 0..65535 olmalı."] = "Address must be 0..65535.";
            d["Değer 0..65535 veya 0x0000..0xFFFF olmalı."] = "Value must be 0..65535 or 0x0000..0xFFFF.";
            d["Aralık 50..3600000 ms olmalı."] = "Interval must be 50..3600000 ms.";
            d["Hata sınırı 0..1000 olmalı (0 = sınırsız)."] = "Error limit must be 0..1000 (0 = unlimited).";
            d["Syntax: 1,0,1,0 veya 0x0F,1,171 gibi."] = "Syntax: 1,0,1,0 or 0x0F,1,171.";
            d["Örnek: 1,0,1"] = "Example: 1,0,1";
            d["Örnek: 0x00FF,0x000F"] = "Example: 0x00FF,0x000F";
            d["Adet"] = "Quantity";
            d["Okunuyor: "] = "Reading: ";
            d["Okuma iptal edildi."] = "Read cancelled.";
            d["Durum: bağlı → "] = "Status: connected → ";
            d["Adres alanı"] = "Address range";
            d["Hazır."] = "Ready.";
            d["Hata: "] = "Error: ";
            d["Görünen: "] = "Visible: ";
            d["Yön"] = "Direction";
            d["Arama"] = "Search";
            d["Filtre"] = "Filter";
            d["Tümü"] = "All";
            d["TX"] = "TX";
            d["RX"] = "RX";
            d["Sil"] = "Delete";
            d["Ekle"] = "Add";
            d["Değiştir"] = "Modify";
            // Ek görünür etiketler ve sütun başlıkları
            d["Açıklama"] = "Description";
            d["Gecikme ms"] = "Latency ms";
            d["Son Değer"] = "Last Value";
            d["Mod"] = "Mode";
            d["Bağlantı"] = "Connection";
            d["Durum"] = "Status";
            d["Yazma biçimi"] = "Write format";
            d["Mevcut değer okunamadı."] = "Current value could not be read.";
            d["Kullanıcı notu. Hücreyi seç, yaz veya Excel'de kopyaladığın tek sütunu Ctrl+V ile buraya yapıştır."] =
                "User note. Select a cell, type, or paste a single column copied from Excel with Ctrl+V.";
            d["Kayıtlı profillerden yükle"] = "Load from saved profiles";
            d["Cihaz ekleyin veya kayıtlı profillerden yükleyip Başlat'a basın."] =
                "Add a device or load saved profiles, then press Start.";
            d["Profili yüklemek için önce bağlantıyı kesin."] = "Disconnect first to load a profile.";
            d["Tarama"] = "Scan";
            d["Tümünü seç"] = "Select all";
            d["Örnek veri"] = "Sample data";
            d["Cihaz"] = "Device";
            d["Ham HEX"] = "Raw HEX";
            d["Yön"] = "Direction";
            d["Taşıma"] = "Transport";
            d["Bağlı"] = "Connected";
            d["Bağlı değil"] = "Disconnected";
            d["Hata"] = "Error";
            d["TID / CRC"] = "TID / CRC";
            d["HEX"] = "HEX";
            d["Durdur"] = "Stop";
            d["Başlat"] = "Start";
            d["Kes"] = "Disconnect";
            d["Tamam"] = "OK";
            d["İptal"] = "Cancel";
            // Çoklu cihaz izleme penceresi
            d["Çoklu Cihaz İzleme"] = "Multi-Device Monitoring";
            d["Aralık ms"] = "Interval ms";
            d["Unit ID 0..255 olmalı."] = "Unit ID must be 0..255.";
            d["Baud hızı geçersiz."] = "Invalid baud rate.";
            d["Adet geçersiz veya adres alanını aşıyor."] = "Invalid quantity or address range exceeded.";
            d["Zaman aşımı en az 50 ms olmalı."] = "Timeout must be at least 50 ms.";
            d["RS485 için COM port girin."] = "Enter COM port for RS485.";
            d["IP adresi girin."] = "Enter IP address.";
            d["Önce en az bir cihaz ekleyin."] = "Add at least one device first.";
            d["İzleme durduruldu."] = "Monitoring stopped.";
            d["Dışa aktarılacak cihaz yok."] = "No devices to export.";
            d["Okuma sürerken bu işlem açılamaz."] = "Cannot open this while a read is running.";
            d["Okuma sürerken yazılamaz."] = "Cannot write while a read is running.";
            d["Okuma iptal ediliyor..."] = "Cancelling read...";
            d["Okunuyor..."] = "Reading...";
            d["İptal ediliyor..."] = "Cancelling...";
            d["İptal edildi."] = "Cancelled.";
            d["Yazılıyor..."] = "Writing...";
            d["Geri okundu: "] = "Read back: ";
            d[" — doğrulandı"] = " — verified";
            d[" — DOĞRULANAMADI (beklenen "] = " — NOT VERIFIED (expected ";
            d["Mevcut: "] = "Current: ";
            d["Beklenen sonuç: "] = "Expected result: ";
            d["Hazır."] = "Ready.";
            d["Çoklu izleme başladı: "] = "Multi monitoring started: ";
            d["Çoklu izleme durduruldu"] = "Multi monitoring stopped";
            return d;
        }

        private static Dictionary<string, string> BuildReverse()
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in ToEn)
            {
                if (!r.ContainsKey(kv.Value)) r[kv.Value] = kv.Key;
            }
            // "Dur" (stop biti etiketi) ve "Durdur" (durdurma düğmesi) İngilizcede ikisi de "Stop"
            // olabildiğinden geri eşlemede düğme metni öncelikli olsun; AnaForm'daki etiket ayrıca sıfırlanır.
            r["Stop"] = "Durdur";
            r["Read"] = "Oku";
            return r;
        }
    }
}
