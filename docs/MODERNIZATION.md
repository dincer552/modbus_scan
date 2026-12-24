# Modernizasyon ve bağımlılık değerlendirmesi (v0.38.0)

Bu belge P3 maddeleri kapsamında yapılan ölçümlü değerlendirmeyi özetler. Karar: **uygulama .NET Framework 4.8 / C# 5 / WinForms tek EXE olarak kalır; NModbus veya libmodbus üretim koduna eklenmez.** Aşağıdaki sonuçlar bu kararın gerekçesidir.

## 1. .NET 8 değerlendirmesi

### Ölçülenler

| Öğe | Sonuç |
| --- | --- |
| Eski hedef derleme | `build.bat` / Roslyn csc + net48 referansları, `/langversion:5` ile hatasız derlendi (yalnızca önceden var olan uyarılar). |
| Yerel net48 EXE boyutu | `ModbusScan.exe` ≈ **790 KB** (v0.38.0, tek dosya; .NET Framework 4.8 Windows 10/11'de hazır gelir). |
| `.NET 8` çekirdek test projesi | `tests/ModbusCore.Tests/ModbusCore.Tests.csproj` (`net8.0`) protokol/özellik/simülatör/çoklu izleme/Arayüz metni kodunu derler ve `tools/SelfTest.cs` testlerini koşar. |
| `.NET 8` test sonucu | Linux'ta `dotnet run -c Release`: **270 GECTI, 0 hata**. Windows CI'da aynı adım koşar. |
| `.NET 8` ek paketleri (yalnızca test/çekirdek için) | `System.IO.Ports` 8.0.0 (NuGet önbelleği ≈ 1.7 MB), `System.Management` 8.0.0 (≈ 4.5 MB). |

### GUI neden taşınmadı?

- WinForms arayüzü `net8.0-windows` + `UseWindowsForms` ile taşınabilir; ancak bu, `System.Management`, `System.IO.Ports` ve NLog için NuGet paket yönetimi, `build.bat` yerine SDK tabanlı derleme ve ayrı bir WindowsDesktop hedefi gerektirir.
- Kendiliğinden içeren (self-contained) tek dosya yayın, .NET Framework 4.8'e göre onlarca megabaytlık bir EXE üretir; kurulum gerektirmeme avantajı zaten .NET Framework 4.8'in Windows'ta hazır olmasıyla sağlanıyor. Bu boyut ölçümü bu sürümde yapılmadı; bu nedenle sayısal bir karşılaştırma iddia edilmiyor.
- Arayüz WinForms'tir; WPF/WinUI'ye geçiş ek ürün kararı gerektirir. Mevcut 500×600 kompakt düzen ve tüm akışlar C# 5 uyumlu kalarak korunmuştur.
- Çekirdek kodun .NET 8'de testlerle geçmesi, ileride WinForms taşıması yapılmak istenirse protokol katmanının uyumlu olduğunu gösterir; bu sürümde üretim hedefi değiştirilmemiştir.

### Sonraki adım için öneri

Üretim hedefi değişmeyecekse ek iş gerekmez. WinForms .NET 8 geçişi istenirse ayrı bir dalda şu sıra izlenmeli: (1) `net8.0-windows` WinForms projesi ve paketler, (2) Windows CI'da `dotnet publish` boyut/başlatma ölçümü, (3) yükleyici/güncelleyici davranışının tek dosya EXE ile doğrulanması, (4) en az bir sürüm paralel yayın.

## 2. NModbus PoC (ölçüldü)

`tests/NModbus.PoC/NModbus.PoC.csproj` (`net8.0`, `NModbus` 3.0.81) kendi `ModbusSlaveSimulator` sunucumuza TCP üzerinden bağlanır ve şu 6 kontrolü koşar:

1. FC03 holding register okuma
2. FC06 tek register yazma (simülatör belleğinde doğrulandı)
3. FC16 çoklu register yazma
4. FC01 coil okuma
5. FC05 tek coil yazma
6. Geçersiz adres → exception 02

Sonuç: **6/6 GECTI**. NModbus 3.0.81 `.NET Framework 4.6`, `net6.0` ve `netstandard2.0` hedeflerini içerir (NuGet önbelleği ≈ 1.2 MB); bu yüzden net48'e teknik olarak eklenebilir. Yine de üretim koduna eklenmedi:

- Mevcut özel yığın; RTU-over-TCP, hata toleranslı `ReadTolerant`, zaman aşımı/iptal davranışı, ham çerçeve kaydı, FC15/22/23, Türkçe exception açıklamaları ve 270 regresyon kontrolüyle zaten kapsanıyor.
- NModbus; tarayıcı, çoklu cihaz izleme, UI, CSV/profil, simülatör gibi ürün özelliklerini sağlamaz; bunlar için yine sarmalayıcı yazmak gerekir.
- Ek bağımlılık, güncelleme ve lisans bakım yükü getirir; tek EXE'ye DLL gömmek gerekir.

PoC, birlikte çalışabilirliği kanıtlar ve ileride üçüncü taraf istemcilerle uyum testi gerekirse referans olarak kalır; CI'da ayrı adım olarak koşar, üretim EXE'sine girmez.

## 3. libmodbus değerlendirmesi (uygulanmadı)

- libmodbus bir C kütüphanesidir (LGPLv2.1); Windows'ta kullanmak için mimariye özel (`x86`/`x64`) derlenmiş DLL'lerin paketlenmesi ve P/Invoke sarmalayıcıları gerekir.
- Proje tek `anycpu` yönetilen EXE ve tek dosya dağıtım hedefliyor; yerel DLL bağımlılığı bu hedefi ve kurulumsuz çalışma avantajını bozar.
- PoC bu sürümde çalıştırılmadı; libmodbus yalnızca protokol davranışı/regresyon referansı olarak izlenmeye devam eder.
