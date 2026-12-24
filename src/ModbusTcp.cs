using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ModbusScan
{
    public enum WordOrder { ABCD = 0, CDAB = 1, BADC = 2, DCBA = 3 }

    /// <summary>Yakalanan ham Modbus cercevesi (TX/RX), monitor ve testler icin.</summary>
    public class ModbusFrame
    {
        public DateTime Timestamp;
        public bool IsTransmit;
        public string Transport = "";
        public byte UnitId;
        public ushort TransactionId;
        public bool HasTransactionId;
        public byte[] Bytes = new byte[0];
        public bool HasCrc;
        public bool CrcValid;
        public ushort CrcCalculated;
        public ushort CrcReceived;

        public string Direction { get { return IsTransmit ? "TX" : "RX"; } }
        public string Hex { get { return ModbusClient.ToHex(Bytes); } }

        public string Info
        {
            get
            {
                string s = "";
                if (HasTransactionId) s += "TID=0x" + TransactionId.ToString("X4");
                if (HasCrc)
                {
                    if (s.Length > 0) s += " ";
                    s += "CRC=0x" + CrcReceived.ToString("X4") + " hesaplanan=0x" +
                         CrcCalculated.ToString("X4") + (CrcValid ? " (gecerli)" : " (HATALI)");
                }
                return s;
            }
        }

        public string ToLogLine()
        {
            string info = Info;
            return Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " +
                   Direction.PadRight(2) + " " + Transport + " ID=" + UnitId +
                   (info.Length > 0 ? " " + info : "") + " | " + Hex;
        }
    }

    public class ModbusException : Exception
    {
        public byte FunctionCode;
        public byte ExceptionCode;

        public ModbusException(byte functionCode, byte exceptionCode)
            : base("Modbus hata yaniti: FC" + functionCode.ToString("D2") +
                   ", hata kodu " + exceptionCode.ToString("D2") + " - " + Name(exceptionCode) +
                   " (" + TurkishDescription(exceptionCode) + ")")
        {
            FunctionCode = functionCode;
            ExceptionCode = exceptionCode;
        }

        /// <summary>Standart Modbus exception kodu adi (Ingilizce, Modbus spesifikasyonu).</summary>
        public static string Name(byte code)
        {
            switch (code)
            {
                case 1: return "ILLEGAL FUNCTION";
                case 2: return "ILLEGAL DATA ADDRESS";
                case 3: return "ILLEGAL DATA VALUE";
                case 4: return "SERVER DEVICE FAILURE";
                case 5: return "ACKNOWLEDGE";
                case 6: return "SERVER DEVICE BUSY";
                case 8: return "MEMORY PARITY ERROR";
                case 10: return "GATEWAY PATH UNAVAILABLE";
                case 11: return "GATEWAY TARGET DEVICE FAILED TO RESPOND";
                default: return "UNKNOWN EXCEPTION";
            }
        }

        /// <summary>Hata kodunun kisa Turkce aciklamasi.</summary>
        public static string TurkishDescription(byte code)
        {
            switch (code)
            {
                case 1: return "Gecersiz fonksiyon kodu";
                case 2: return "Gecersiz veri adresi";
                case 3: return "Gecersiz veri degeri";
                case 4: return "Sunucu cihaz arizasi";
                case 5: return "Istek alindi, islem suruyor";
                case 6: return "Sunucu cihaz mesgul";
                case 8: return "Bellek parite hatasi";
                case 10: return "Ag gecidi yolu kullanilamiyor";
                case 11: return "Ag gecidi hedef cihaz yanit vermedi";
                default: return "Bilinmeyen Modbus hatasi";
            }
        }
    }

    public class RegisterRead
    {
        public byte FunctionCode;
        public int StartAddress;
        public int Quantity;
        public byte[] Data;
        public int ElapsedMilliseconds;
        public int BytesPerItem;
        public int Requests;

        /// <summary>Hata toleranslı okumada kayıt başına hata metni; başarılıysa null. Düz okumada hiç dolu değil.</summary>
        public string[] ItemErrors;

        /// <summary>Üst üste başarısızlık sınırına dayanca kalan kayıtlar okunmadan durma nedeni.</summary>
        public string StopReason;

        public int ErrorCount
        {
            get
            {
                if (ItemErrors == null) return 0;
                int n = 0;
                for (int i = 0; i < ItemErrors.Length; i++)
                    if (!string.IsNullOrEmpty(ItemErrors[i])) n++;
                return n;
            }
        }

        public bool Failed(int index)
        {
            return ItemErrors != null && index >= 0 && index < ItemErrors.Length &&
                   !string.IsNullOrEmpty(ItemErrors[index]);
        }
    }

    /// <summary>
    /// Taşımadan bağımsız Modbus istemcisi: PDU kurma, yanıt çözme ve kodlama burada.
    /// TCP (MBAP) ve seri (RTU) çerçeveleme farklı Transact uygulamalarında yaşar.
    /// </summary>
    public abstract class ModbusClient : IDisposable
    {
        public byte UnitId = 1;

        /// <summary>Iptal belirteci; okuma/yazma donguleri ve transaction baslari bunu kontrol eder.</summary>
        public CancellationToken CancelToken = CancellationToken.None;

        /// <summary>Ham TX/RX cerceveleri; monitor ve testler abone olur. Istisna protokolu bozmaz.</summary>
        public event Action<ModbusFrame> FrameCaptured;

        private readonly object _transactionLock = new object();

        protected void ThrowIfCancelled()
        {
            if (CancelToken.IsCancellationRequested) throw new OperationCanceledException(CancelToken);
        }

        protected void RaiseFrame(ModbusFrame frame)
        {
            Action<ModbusFrame> handler = FrameCaptured;
            if (handler == null) return;
            try { handler(frame); }
            catch (Exception) { /* Dinleyici hatasi iletisimi bozmamali. */ }
        }

        public abstract bool IsConnected { get; }

        /// <summary>Durum satırında gösterilen bağlantı tanımı (ip:port veya COM3 9600 8N1).</summary>
        public abstract string Description { get; }

        public abstract void Close();

        public void Dispose() { Close(); }

        /// <summary>Tek Modbus isteğinin sığdırabildiği en büyük miktarlar; üstü parçalara bölünür.</summary>
        public const int MaxRegistersPerRequest = 125;
        public const int MaxBitsPerRequest = 2000;

        /// <summary>Parçalı okumada her parçadan sonra (okunan, istenen) bildirir; uzun okumada arayüz donmuş görünmesin.</summary>
        public Action<int, int> Progress;

        /// <summary>Üst üste bu kadar kayıt okunamazsa hata toleranslı okuma bağlantı sorunu kabul edip durur.</summary>
        public const int MaxConsecutiveFailures = 5;

        /// <summary>İstenen aralığı taşımanın tek istekte kaldıramayacağı parçalara bölerek okur. Hata olursa durdurur.</summary>
        public RegisterRead Read(byte functionCode, int startAddress, int quantity, int timeoutMs)
        {
            ValidateRange(startAddress, quantity);
            bool bits = IsBits(functionCode);

            byte[] data = new byte[bits ? (quantity + 7) / 8 : quantity * 2];
            int done = 0, requests = 0;
            while (done < quantity)
            {
                ThrowIfCancelled();
                int take = ChunkCount(quantity - done, bits);
                byte[] chunk = ReadChunk(functionCode, startAddress + done, take, timeoutMs);
                Place(data, chunk, done, take, bits);
                requests++;
                done += take;
                if (Progress != null) Progress(done, quantity);
            }

            return BuildRead(functionCode, startAddress, quantity, data, requests, bits, null, null);
        }

        /// <summary>
        /// Aralığı parça parça okur ama vazgeçmez: bir parça Modbus hatası ya da yanıtsızlık verirse
        /// o parçayı kayıt kayıt dener. Hatalı kayıtlar ItemErrors içinde işaretlenir,
        /// sağlıkları normal okumayla birebir aynı biçimde Data içine yazılır.
        /// </summary>
        public RegisterRead ReadTolerant(byte functionCode, int startAddress, int quantity, int timeoutMs)
        {
            ValidateRange(startAddress, quantity);
            bool bits = IsBits(functionCode);

            byte[] data = new byte[bits ? (quantity + 7) / 8 : quantity * 2];
            string[] errors = new string[quantity];
            int done = 0, requests = 0, failures = 0;

            while (done < quantity)
            {
                ThrowIfCancelled();
                int take = ChunkCount(quantity - done, bits);
                try
                {
                    byte[] chunk = ReadChunk(functionCode, startAddress + done, take, timeoutMs);
                    Place(data, chunk, done, take, bits);
                    requests++;
                    failures = 0;
                    done += take;
                    if (Progress != null) Progress(done, quantity);
                    continue;
                }
                catch (Exception chunkEx)
                {
                    requests++;
                    failures++;
                    if (failures >= MaxConsecutiveFailures)
                    {
                        string stop = "Üst üste " + failures + " parça okunamadı (" + ShortReason(chunkEx) +
                                      "); cihaz yanıt vermiyor olabilir.";
                        for (int i = done; i < quantity; i++) errors[i] = "okunmadi";
                        return BuildRead(functionCode, startAddress, quantity, data, requests, bits, errors, stop);
                    }
                }

                // Parça bozuk: kayıtları tek tek deneyerek hatalı olanları işaretleyip devam et.
                for (int i = 0; i < take; i++)
                {
                    ThrowIfCancelled();
                    int index = done + i;
                    try
                    {
                        byte[] one = ReadChunk(functionCode, startAddress + index, 1, timeoutMs);
                        Place(data, one, index, 1, bits);
                        errors[index] = null;
                        failures = 0;
                    }
                    catch (Exception itemEx)
                    {
                        errors[index] = ShortReason(itemEx);
                        if (++failures >= MaxConsecutiveFailures)
                        {
                            requests++;
                            string stop = "Üst üste " + failures + " kayıt okunamadı (" + ShortReason(itemEx) +
                                          "); cihaz yanıt vermiyor olabilir.";
                            for (int j = index + 1; j < quantity; j++) errors[j] = "okunmadi";
                            return BuildRead(functionCode, startAddress, quantity, data, requests, bits, errors, stop);
                        }
                    }
                    requests++;
                    if (Progress != null) Progress(index + 1, quantity);
                }
                done += take;
            }

            return BuildRead(functionCode, startAddress, quantity, data, requests, bits, errors, null);
        }

        /// <summary>
        /// Cihaz keşfi: tek register okur. Herhangi bir yanıt (Modbus hata kodu dahil) cihazın
        /// var olduğunu gösterir ve true döner; yanıtsızlık/bağlantı sorunu false döner.
        /// </summary>
        public bool Probe(byte functionCode, int startAddress, int timeoutMs)
        {
            if (!IsConnected) return false;
            try
            {
                ReadChunk(functionCode, startAddress, 1, timeoutMs);
                return true;
            }
            catch (ModbusException)
            {
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void ValidateRange(int startAddress, int quantity)
        {
            if (!IsConnected) throw new InvalidOperationException("Baglanti yok.");
            if (quantity < 1) throw new ArgumentException("Adet 1 veya daha büyük olmalı.");
            if (startAddress < 0 || startAddress + quantity > 65536)
                throw new ArgumentException("Adres alanı 0..65535: @" + startAddress + " ile en fazla " +
                                           (65536 - startAddress) + " kayıt okunabilir.");
        }

        private static bool IsBits(byte functionCode)
        {
            return functionCode == 1 || functionCode == 2;
        }

        private static int ChunkCount(int remaining, bool bits)
        {
            int limit = bits ? MaxBitsPerRequest : MaxRegistersPerRequest;
            return remaining > limit ? limit : remaining;
        }

        /// <summary>Tek Modbus okuma isteği; PDU kurar, byte count alanını doğrular, veri baytlarını döndürür.</summary>
        private byte[] ReadChunk(byte functionCode, int address, int count, int timeoutMs)
        {
            bool bits = IsBits(functionCode);
            byte[] request = new byte[5];
            request[0] = functionCode;
            request[1] = (byte)((address >> 8) & 0xFF);
            request[2] = (byte)(address & 0xFF);
            request[3] = (byte)((count >> 8) & 0xFF);
            request[4] = (byte)(count & 0xFF);

            byte[] response = Transact(request, timeoutMs);
            if (response.Length == 0)
                throw new IOException("Sunucu boş yanıt verdi (byte count alanı yok).");

            int byteCount = response[0];
            int expected = bits ? (count + 7) / 8 : count * 2;
            if (byteCount != response.Length - 1)
                throw new IOException("Byte count tutarsız: bildirilen " + byteCount + ", gelen " + (response.Length - 1) + ".");
            if (byteCount != expected)
                throw new IOException("Beklenen " + expected + " bayt yerine " + byteCount + " bayt geldi.");

            byte[] data = new byte[byteCount];
            Array.Copy(response, 1, data, 0, byteCount);
            return data;
        }

        /// <summary>Parçayı, startAddress'a göre paketlenmiş tamponun doğru yerine yerleştirir.</summary>
        private static void Place(byte[] buffer, byte[] chunk, int itemOffset, int itemCount, bool bits)
        {
            if (!bits)
            {
                Array.Copy(chunk, 0, buffer, itemOffset * 2, itemCount * 2);
                return;
            }
            for (int i = 0; i < itemCount; i++)
            {
                bool on = ((chunk[i / 8] >> (i % 8)) & 1) != 0;
                int target = itemOffset + i;
                if (on) buffer[target / 8] |= (byte)(1 << (target % 8));
                else buffer[target / 8] &= (byte)~(1 << (target % 8));
            }
        }

        /// <summary>Tabloda tek satırda gösterilecek kadar kısa hata nedeni.</summary>
        public static string ShortReason(Exception ex)
        {
            ModbusException me = ex as ModbusException;
            if (me != null) return "ilegal hata " + me.ExceptionCode.ToString("D2") + " · " +
                                      ModbusException.Name(me.ExceptionCode) + " (" +
                                      ModbusException.TurkishDescription(me.ExceptionCode) + ")";
            if (ex is OperationCanceledException) return "iptal edildi";
            if (ex is TimeoutException) return "yanıt yok";
            if (ex is IOException) return "hatasi: " + OneLine(ex.Message);
            return ex.GetType().Name + ": " + OneLine(ex.Message);
        }

        private static string OneLine(string message)
        {
            if (message == null) return "";
            string s = message.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 40 ? s.Substring(0, 40) + "…" : s;
        }

        private RegisterRead BuildRead(byte functionCode, int startAddress, int quantity, byte[] data,
                                       int requests, bool bits, string[] errors, string stopReason)
        {
            RegisterRead result = new RegisterRead();
            result.FunctionCode = functionCode;
            result.StartAddress = startAddress;
            result.Quantity = quantity;
            result.Data = data;
            result.BytesPerItem = bits ? 1 : 2;
            result.Requests = requests;
            result.ItemErrors = errors;
            result.StopReason = stopReason;
            return result;
        }

        public byte[] WriteSingleRegister(int address, int value, int timeoutMs)
        {
            byte[] body = new byte[5];
            body[0] = 6;
            body[1] = (byte)((address >> 8) & 0xFF);
            body[2] = (byte)(address & 0xFF);
            body[3] = (byte)((value >> 8) & 0xFF);
            body[4] = (byte)(value & 0xFF);

            byte[] echo = Transact(body, timeoutMs);
            ExpectEcho(echo, 6, address, "yazılan değer", value);
            return echo;
        }

        /// <summary>FC05 ile tek bobin (coil) yazar; ACIK 0xFF00, KAPALI 0x0000.</summary>
        public byte[] WriteSingleCoil(int address, bool on, int timeoutMs)
        {
            int value = on ? 0xFF00 : 0x0000;
            byte[] body = new byte[5];
            body[0] = 5;
            body[1] = (byte)((address >> 8) & 0xFF);
            body[2] = (byte)(address & 0xFF);
            body[3] = (byte)((value >> 8) & 0xFF);
            body[4] = (byte)(value & 0xFF);

            byte[] echo = Transact(body, timeoutMs);
            ExpectEcho(echo, 5, address, "durum", value);
            return echo;
        }

        /// <summary>FC16 ile bitişik birden çok holding register yazar. data big-endian, çift uzunlukta.</summary>
        public byte[] WriteMultipleRegisters(int address, byte[] data, int timeoutMs)
        {
            if (data == null || data.Length % 2 != 0)
                throw new ArgumentException("Yazılacak bayt sayısı çift olmalı (2 bayt = 1 kelime).");
            int quantity = data.Length / 2;
            if (quantity < 1 || quantity > 123) throw new ArgumentException("Adet 1..123 kelime olmali.");

            byte[] body = new byte[6 + data.Length];
            body[0] = 16;
            body[1] = (byte)((address >> 8) & 0xFF);
            body[2] = (byte)(address & 0xFF);
            body[3] = (byte)((quantity >> 8) & 0xFF);
            body[4] = (byte)(quantity & 0xFF);
            body[5] = (byte)data.Length;
            Array.Copy(data, 0, body, 6, data.Length);

            byte[] echo = Transact(body, timeoutMs);
            if (echo.Length != 4)
                throw new IOException("FC16 yaniti " + echo.Length + " bayt, beklenen 4.");
            int echoAddress = (echo[0] << 8) | echo[1];
            int echoQuantity = (echo[2] << 8) | echo[3];
            if (echoAddress != address || echoQuantity != quantity)
                throw new IOException("FC16 yankisi tutmadi: adres " + echoAddress + "/" + address +
                                      ", adet " + echoQuantity + "/" + quantity + ".");
            return echo;
        }

        /// <summary>FC15 ile bitisik birden cok bobini yazar. Bitler LSB-once paketlenir (coil 0 = byte0 bit0).</summary>
        public byte[] WriteMultipleCoils(int address, bool[] values, int timeoutMs)
        {
            if (values == null) throw new ArgumentException("Yazilacak bobin degerleri bos.");
            int quantity = values.Length;
            if (quantity < 1 || quantity > 1968) throw new ArgumentException("Adet 1..1968 bobin olmali.");
            if (address < 0 || address + quantity > 65536)
                throw new ArgumentException("Adres alani 0..65535: @" + address + " icin en fazla " +
                                           (65536 - address) + " bobin yazilabilir.");

            byte[] packed = PackBits(values);
            byte[] body = new byte[6 + packed.Length];
            body[0] = 15;
            body[1] = (byte)((address >> 8) & 0xFF);
            body[2] = (byte)(address & 0xFF);
            body[3] = (byte)((quantity >> 8) & 0xFF);
            body[4] = (byte)(quantity & 0xFF);
            body[5] = (byte)packed.Length;
            Array.Copy(packed, 0, body, 6, packed.Length);

            byte[] echo = Transact(body, timeoutMs);
            if (echo.Length != 4)
                throw new IOException("FC15 yaniti " + echo.Length + " bayt, beklenen 4.");
            int echoAddress = (echo[0] << 8) | echo[1];
            int echoQuantity = (echo[2] << 8) | echo[3];
            if (echoAddress != address || echoQuantity != quantity)
                throw new IOException("FC15 yankisi tutmadi: adres " + echoAddress + "/" + address +
                                      ", adet " + echoQuantity + "/" + quantity + ".");
            return echo;
        }

        /// <summary>FC15 icin bobin dizisini LSB-once baytlara paketler.</summary>
        public static byte[] PackBits(bool[] values)
        {
            if (values == null) throw new ArgumentNullException("values");
            byte[] packed = new byte[(values.Length + 7) / 8];
            for (int i = 0; i < values.Length; i++)
                if (values[i]) packed[i / 8] |= (byte)(1 << (i % 8));
            return packed;
        }

        /// <summary>FC22 Mask Write Register: Sonuc = (Mevcut AND AndMask) OR (OrMask AND (NOT AndMask)).</summary>
        public byte[] MaskWriteRegister(int address, int andMask, int orMask, int timeoutMs)
        {
            if (address < 0 || address > 65535) throw new ArgumentException("Adres 0..65535 olmali.");
            if (andMask < 0 || andMask > 0xFFFF || orMask < 0 || orMask > 0xFFFF)
                throw new ArgumentException("Maske degerleri 0..0xFFFF araliginda olmali.");
            byte[] body = new byte[7];
            body[0] = 22;
            body[1] = (byte)((address >> 8) & 0xFF);
            body[2] = (byte)(address & 0xFF);
            body[3] = (byte)((andMask >> 8) & 0xFF);
            body[4] = (byte)(andMask & 0xFF);
            body[5] = (byte)((orMask >> 8) & 0xFF);
            body[6] = (byte)(orMask & 0xFF);

            byte[] echo = Transact(body, timeoutMs);
            if (echo.Length != 6)
                throw new IOException("FC22 yaniti " + echo.Length + " bayt, beklenen 6.");
            for (int i = 0; i < 6; i++)
            {
                if (echo[i] != body[i + 1])
                    throw new IOException("FC22 yankisi tutmadi (bayt " + i + "): gelen 0x" +
                                          echo[i].ToString("X2") + ", beklenen 0x" + body[i + 1].ToString("X2") + ".");
            }
            return echo;
        }

        /// <summary>FC23 Read/Write Multiple Registers: once yazar, ayni istekte istenen araligi okur.</summary>
        public RegisterRead ReadWriteMultipleRegisters(int readAddress, int readQuantity,
                                                      int writeAddress, byte[] writeData, int timeoutMs)
        {
            if (readAddress < 0 || readQuantity < 1 || readQuantity > 125 ||
                readAddress + readQuantity > 65536)
                throw new ArgumentException("Okunacak aralik 1..125 kayit ve 0..65535 icinde olmali.");
            if (writeData == null || writeData.Length % 2 != 0)
                throw new ArgumentException("Yazilacak bayt sayisi cift olmali (2 bayt = 1 kelime).");
            int writeQuantity = writeData.Length / 2;
            if (writeAddress < 0 || writeAddress + writeQuantity > 65536)
                throw new ArgumentException("Yazilacak adres alani 0..65535 icinde olmali.");
            if (writeQuantity < 1 || writeQuantity > 121)
                throw new ArgumentException("Yazilacak adet 1..121 kelime olmali.");

            byte[] body = new byte[10 + writeData.Length];
            body[0] = 23;
            body[1] = (byte)((readAddress >> 8) & 0xFF);
            body[2] = (byte)(readAddress & 0xFF);
            body[3] = (byte)((readQuantity >> 8) & 0xFF);
            body[4] = (byte)(readQuantity & 0xFF);
            body[5] = (byte)((writeAddress >> 8) & 0xFF);
            body[6] = (byte)(writeAddress & 0xFF);
            body[7] = (byte)((writeQuantity >> 8) & 0xFF);
            body[8] = (byte)(writeQuantity & 0xFF);
            body[9] = (byte)writeData.Length;
            Array.Copy(writeData, 0, body, 10, writeData.Length);

            byte[] response = Transact(body, timeoutMs);
            if (response.Length == 0)
                throw new IOException("FC23 bos yanit verdi (byte count alani yok).");
            int byteCount = response[0];
            int expected = readQuantity * 2;
            if (byteCount != response.Length - 1)
                throw new IOException("FC23 byte count tutarsiz: bildirilen " + byteCount + ", gelen " + (response.Length - 1) + ".");
            if (byteCount != expected)
                throw new IOException("FC23 beklenen " + expected + " bayt yerine " + byteCount + " bayt geldi.");

            byte[] data = new byte[byteCount];
            Array.Copy(response, 1, data, 0, byteCount);
            RegisterRead result = new RegisterRead();
            result.FunctionCode = 23;
            result.StartAddress = readAddress;
            result.Quantity = readQuantity;
            result.Data = data;
            result.BytesPerItem = 2;
            result.Requests = 1;
            result.ElapsedMilliseconds = 0;
            return result;
        }

        private static void ExpectEcho(byte[] echo, byte functionCode, int address, string what, int value)
        {
            if (echo.Length != 4)
                throw new IOException("FC" + functionCode.ToString("D2") + " yaniti " + echo.Length + " bayt, beklenen 4.");
            int echoAddress = (echo[0] << 8) | echo[1];
            int echoValue = (echo[2] << 8) | echo[3];
            if (echoAddress != address)
                throw new IOException("Yazılan adres yankisi tutmadi: " + echoAddress + " != " + address + ".");
            if (echoValue != value)
                throw new IOException(what + " yankisi tutmadi: gelen 0x" + echoValue.ToString("X4") +
                                      ", yazilan 0x" + value.ToString("X4") + ".");
        }

        /// <summary>
        /// Ayni istemci uzerindeki transaction'lari siraya sokar: poll, tarama ve yazma ayni
        /// anda ayni soketi karistirmaz. Iptal edilmis istek cihaza gitmez.
        /// </summary>
        protected byte[] Transact(byte[] pdu, int timeoutMs)
        {
            lock (_transactionLock)
            {
                ThrowIfCancelled();
                return TransactCore(pdu, timeoutMs);
            }
        }

        /// <summary>
        /// PDU'yu taşımaya özgü çerçeveye sarıp yanıt gövdesini (fonksiyon kodu sonrası,
        /// CRC/MBAP hariç) döndürür. Modbus exception'ı ModbusException olarak fırlatılır.
        /// </summary>
        protected abstract byte[] TransactCore(byte[] pdu, int timeoutMs);

        public static int UInt16(byte[] d, int i) { return (d[i] << 8) | d[i + 1]; }

        public static int Int16(byte[] d, int i)
        {
            ushort v = (ushort)((d[i] << 8) | d[i + 1]);
            return unchecked((short)v);
        }

        /// <summary>4 ham bayti secilen kelime sirasina gore buyuk-sonlu (ABCD) dizilime cevirir.</summary>
        public static byte[] Reorder(byte[] d, int i, WordOrder order)
        {
            byte a = d[i], b = d[i + 1], c = d[i + 2], e = d[i + 3];
            switch (order)
            {
                case WordOrder.ABCD: return new byte[] { a, b, c, e };
                case WordOrder.CDAB: return new byte[] { c, e, a, b };
                case WordOrder.BADC: return new byte[] { b, a, e, c };
                default: return new byte[] { e, c, b, a };
            }
        }

        public static uint UInt32(byte[] d, int i, WordOrder order)
        {
            byte[] b = Reorder(d, i, order);
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        public static int Int32(byte[] d, int i, WordOrder order)
        {
            return unchecked((int)UInt32(d, i, order));
        }

        public static float Float32(byte[] d, int i, WordOrder order)
        {
            byte[] b = Reorder(d, i, order);
            byte[] little = new byte[] { b[3], b[2], b[1], b[0] };
            return BitConverter.ToSingle(little, 0);
        }

        /// <summary>mbpoll alışkanlığındaki 4xxxx / 3xxxx / 1xxxx / 0xxxx gösterim adresini üretir.</summary>
        public static int DisplayAddress(byte functionCode, int pduAddress, bool convention)
        {
            if (!convention) return pduAddress;
            switch (functionCode)
            {
                case 3: return pduAddress + 40001;
                case 4: return pduAddress + 30001;
                case 2: return pduAddress + 10001;
                default: return pduAddress + 1;
            }
        }

        public static string FormatFloat(float value)
        {
            return value.ToString("0.000000", CultureInfo.InvariantCulture);
        }

        public static byte[] EncodeUInt16(int value)
        {
            return new byte[] { (byte)((value >> 8) & 0xFF), (byte)(value & 0xFF) };
        }

        public static byte[] EncodeInt16(int value)
        {
            return EncodeUInt16(unchecked((ushort)value));
        }

        /// <summary>
        /// 32 bitlik değeri iki kelimeye böler. Reorder kendi tersi olduğu için (involution)
        /// aynı fonksiyon okuma ve yazma yönünde kullanilabilir.
        /// </summary>
        public static byte[] EncodeUInt32(uint value, WordOrder order)
        {
            byte[] abcd = new byte[]
            {
                (byte)((value >> 24) & 0xFF), (byte)((value >> 16) & 0xFF),
                (byte)((value >> 8) & 0xFF), (byte)(value & 0xFF)
            };
            return Reorder(abcd, 0, order);
        }

        public static byte[] EncodeInt32(int value, WordOrder order)
        {
            return EncodeUInt32(unchecked((uint)value), order);
        }

        public static byte[] EncodeFloat32(float value, WordOrder order)
        {
            byte[] little = BitConverter.GetBytes(value);
            byte[] abcd = new byte[] { little[3], little[2], little[1], little[0] };
            return Reorder(abcd, 0, order);
        }

        public static string ToHex(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }
    }

    /// <summary>Modbus TCP (MBAP) istemcisi. Ham soket uzerinden, hicbir ek kutuphane kullanmadan calisir.</summary>
    public class ModbusTcpClient : ModbusClient
    {
        private TcpClient _tcp;
        private NetworkStream _net;
        private ushort _transaction = 0;
        private string _description = "";

        public override bool IsConnected
        {
            get { return _tcp != null && _tcp.Connected; }
        }

        public override string Description { get { return _description; } }

        public void Connect(string host, int port, int timeoutMs)
        {
            Close();
            TcpClient client = new TcpClient();
            IAsyncResult ar = client.BeginConnect(host, port, null, null);
            bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs, true);
            if (!ok)
            {
                client.Close();
                throw new TimeoutException("Baglanma zaman asimi: " + host + ":" + port + " (" + timeoutMs + " ms)");
            }
            client.EndConnect(ar);
            client.NoDelay = true;
            _tcp = client;
            _net = client.GetStream();
            _transaction = 0;
            _description = host + ":" + port;
        }

        public override void Close()
        {
            if (_net != null) { _net.Close(); _net = null; }
            if (_tcp != null) { _tcp.Close(); _tcp = null; }
            _description = "";
        }

        /// <summary>PDU gönderir, MBAP başlığını doğrular, fonksiyon kodu sonrası gövdeyi döndürür.</summary>
        protected override byte[] TransactCore(byte[] pdu, int timeoutMs)
        {
            if (!IsConnected) throw new InvalidOperationException("Bağlantı yok.");

            _transaction = (ushort)(_transaction + 1);
            ushort tid = _transaction;
            int length = pdu.Length + 1;

            byte[] frame = new byte[7 + pdu.Length];
            frame[0] = (byte)((tid >> 8) & 0xFF);
            frame[1] = (byte)(tid & 0xFF);
            frame[2] = 0; frame[3] = 0;
            frame[4] = (byte)((length >> 8) & 0xFF);
            frame[5] = (byte)(length & 0xFF);
            frame[6] = UnitId;
            Array.Copy(pdu, 0, frame, 7, pdu.Length);

            ModbusFrame tx = new ModbusFrame();
            tx.Timestamp = DateTime.Now;
            tx.IsTransmit = true;
            tx.Transport = "TCP";
            tx.UnitId = UnitId;
            tx.TransactionId = tid;
            tx.HasTransactionId = true;
            tx.Bytes = frame;
            RaiseFrame(tx);

            _net.ReadTimeout = timeoutMs;
            _net.WriteTimeout = timeoutMs;
            _net.Write(frame, 0, frame.Length);

            byte[] head = ReadExact(8);
            ushort rid = (ushort)((head[0] << 8) | head[1]);
            if (rid != _transaction)
                throw new IOException("Transaction id uymadı (beklenen " + _transaction + ", gelen " + rid + ").");
            int rlen = (head[4] << 8) | head[5];
            if (head[6] != UnitId)
                throw new IOException("Unit id uymadı (beklenen " + UnitId + ", gelen " + head[6] + ").");

            byte sentFunction = pdu[0];
            byte gotFunction = head[7];

            if (gotFunction == (byte)(sentFunction | 0x80))
            {
                byte code = ReadExact(1)[0];
                byte[] errRaw = new byte[head.Length + 1];
                Array.Copy(head, 0, errRaw, 0, head.Length);
                errRaw[head.Length] = code;
                RaiseTcpReceived(tid, errRaw);
                throw new ModbusException(sentFunction, code);
            }

            if (rlen < 2)
            {
                RaiseTcpReceived(tid, head);
                return new byte[0];
            }
            byte[] body = ReadExact(rlen - 2);
            byte[] raw = new byte[head.Length + body.Length];
            Array.Copy(head, 0, raw, 0, head.Length);
            Array.Copy(body, 0, raw, head.Length, body.Length);
            RaiseTcpReceived(tid, raw);
            return body;
        }

        private void RaiseTcpReceived(ushort tid, byte[] raw)
        {
            ModbusFrame rx = new ModbusFrame();
            rx.Timestamp = DateTime.Now;
            rx.IsTransmit = false;
            rx.Transport = "TCP";
            rx.UnitId = UnitId;
            rx.TransactionId = tid;
            rx.HasTransactionId = true;
            rx.Bytes = raw;
            RaiseFrame(rx);
        }

        private byte[] ReadExact(int count)
        {
            byte[] buf = new byte[count];
            int off = 0;
            while (off < count)
            {
                int n = _net.Read(buf, off, count - off);
                if (n <= 0) throw new IOException("Baglanti sunucu tarafindan kapatildi.");
                off += n;
            }
            return buf;
        }
    }
}
