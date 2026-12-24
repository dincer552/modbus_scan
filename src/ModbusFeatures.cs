using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ModbusScan
{
    /// <summary>Tek poll turunun sonucu. Hata varsa Error dolu, Read null olabilir.</summary>
    public sealed class PollResult
    {
        public DateTime Timestamp;
        public RegisterRead Read;
        public string Error;
        public int Sequence;
        public int ConsecutiveErrors;
        public int ElapsedMilliseconds;

        public bool Ok { get { return Error == null && Read != null; } }
    }

    /// <summary>
    /// Tek is parcacikli auto-poll motoru: ayni anda ikinci tur baslamaz (cakisma yok),
    /// interval tur basindan itibaren hesaplanir, Stop en fazla mevcut turun bitmesini bekler,
    /// ardisik hata siniri asilirsa durur. UI'dan bagimsiz test edilebilir.
    /// </summary>
    public sealed class PollEngine
    {
        private readonly Func<RegisterRead> _read;
        private readonly object _stateLock = new object();
        private Thread _thread;
        private volatile bool _stop;
        private bool _running;

        public int IntervalMs;
        public int MaxConsecutiveErrors;
        public int Iterations { get; private set; }
        public int ErrorCount { get; private set; }

        public event Action<PollResult> Polled;
        public event Action<string> Stopped;

        public PollEngine(Func<RegisterRead> read, int intervalMs, int maxConsecutiveErrors)
        {
            if (read == null) throw new ArgumentNullException("read");
            _read = read;
            IntervalMs = intervalMs < 0 ? 0 : intervalMs;
            MaxConsecutiveErrors = maxConsecutiveErrors;
        }

        public bool IsRunning
        {
            get { lock (_stateLock) { return _running; } }
        }

        public bool Start()
        {
            lock (_stateLock)
            {
                if (_running) return false;
                _stop = false;
                _running = true;
                Iterations = 0;
                ErrorCount = 0;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Name = "ModbusPoll";
                _thread.Start();
                return true;
            }
        }

        public void Stop()
        {
            _stop = true;
        }

        /// <summary>Durdurmayi ister ve thread'in bitmesini en fazla ms kadar bekler.</summary>
        public bool WaitForStop(int ms)
        {
            Thread t;
            lock (_stateLock) { t = _thread; }
            if (t == null) return true;
            return t.Join(ms);
        }

        private void Loop()
        {
            int seq = 0;
            int consecutive = 0;
            string reason = null;
            try
            {
                while (!_stop)
                {
                    DateTime t0 = DateTime.Now;
                    PollResult result = new PollResult();
                    result.Timestamp = t0;
                    result.Sequence = ++seq;
                    try
                    {
                        RegisterRead read = _read();
                        if (read == null) throw new InvalidOperationException("Bos okuma sonucu.");
                        result.Read = read;
                        if (read.StopReason != null)
                        {
                            result.Error = read.StopReason;
                            consecutive++;
                            ErrorCount++;
                        }
                        else
                        {
                            consecutive = 0;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        reason = "Iptal edildi";
                        break;
                    }
                    catch (Exception ex)
                    {
                        result.Error = ex.Message;
                        consecutive++;
                        ErrorCount++;
                    }

                    result.ConsecutiveErrors = consecutive;
                    result.ElapsedMilliseconds = (int)(DateTime.Now - t0).TotalMilliseconds;
                    Iterations++;
                    Action<PollResult> polled = Polled;
                    if (polled != null)
                    {
                        try { polled(result); }
                        catch (Exception) { }
                    }

                    if (MaxConsecutiveErrors > 0 && consecutive >= MaxConsecutiveErrors)
                    {
                        reason = "Ardisik " + consecutive + " poll hatasi: " + (result.Error ?? "bilinmiyor");
                        break;
                    }

                    int wait = IntervalMs - (int)(DateTime.Now - t0).TotalMilliseconds;
                    while (wait > 0 && !_stop)
                    {
                        int slice = wait > 25 ? 25 : wait;
                        try { Thread.Sleep(slice); }
                        catch (Exception) { }
                        wait -= slice;
                    }
                }
            }
            finally
            {
                if (reason == null) reason = "Kullanici durdurdu";
                lock (_stateLock) { _running = false; }
                Action<string> stopped = Stopped;
                if (stopped != null)
                {
                    try { stopped(reason); }
                    catch (Exception) { }
                }
            }
        }
    }

    /// <summary>Okuma ve tarama tablolarini UTF-8 (BOM'lu) CSV'ye ceviren saf yardimcilar.</summary>
    public static class CsvExporter
    {
        public const string ReadHeader = "Zaman,Mod,Cihaz,FC,Adres,PDU_Adres,Deger,Ham_Hex,Tanim,Hata";
        public const string ScanHeader = "Zaman,Mod,Baglanti,Cihaz,Adres,Deger,Tanim";

        public static string Escape(string value)
        {
            if (value == null) return "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Ana tablodaki ValueOf ile ayni cozumleme: 0 uint16, 1 int16, 2 hex, 3 float, 4 uint32, 5 int32.</summary>
        public static string FormatItem(RegisterRead read, int index, int decodeType, WordOrder order)
        {
            if (read == null || read.Data == null) return "";
            bool bits = read.FunctionCode == 1 || read.FunctionCode == 2;
            int offset = index * (bits ? 1 : 2);
            if (bits)
            {
                if (offset / 8 >= read.Data.Length) return "";
                return (((read.Data[offset / 8] >> (offset % 8)) & 1)).ToString();
            }
            if (offset + 1 >= read.Data.Length) return "";
            if (decodeType == 0) return ModbusTcpClient.UInt16(read.Data, offset).ToString();
            if (decodeType == 1) return ModbusTcpClient.Int16(read.Data, offset).ToString();
            if (decodeType == 2)
                return "0x" + read.Data[offset].ToString("X2") + read.Data[offset + 1].ToString("X2");
            bool wide = offset % 4 == 0 && offset + 3 < read.Data.Length;
            if (!wide) return "";
            switch (decodeType)
            {
                case 3:
                    return ModbusTcpClient.FormatFloat(ModbusTcpClient.Float32(read.Data, offset, order));
                case 4:
                    return ModbusTcpClient.UInt32(read.Data, offset, order).ToString();
                default:
                    return ModbusTcpClient.Int32(read.Data, offset, order).ToString();
            }
        }

        public static string RawHexOfItem(RegisterRead read, int index)
        {
            if (read == null || read.Data == null) return "";
            bool bits = read.FunctionCode == 1 || read.FunctionCode == 2;
            if (bits)
            {
                int byteIndex = index / 8;
                if (byteIndex >= read.Data.Length) return "";
                int bit = (read.Data[byteIndex] >> (index % 8)) & 1;
                return bit == 1 ? "01" : "00";
            }
            int offset = index * 2;
            if (offset + 1 >= read.Data.Length) return "";
            return read.Data[offset].ToString("X2") + " " + read.Data[offset + 1].ToString("X2");
        }

        public static string BuildReadCsv(RegisterRead read, bool convention, int decodeType, WordOrder order,
                                           string mode, string device, DateTime timestamp,
                                           Dictionary<string, string> definitions)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(ReadHeader).Append("\r\n");
            if (read == null) return sb.ToString();
            string ts = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            string fc = read.FunctionCode.ToString("D2");
            for (int i = 0; i < read.Quantity; i++)
            {
                int pduAddress = read.StartAddress + i;
                bool failed = read.Failed(i);
                string def = "";
                if (definitions != null)
                {
                    definitions.TryGetValue(read.FunctionCode.ToString() + ":" + pduAddress.ToString(), out def);
                    if (def == null) def = "";
                }
                string error = failed ? (read.ItemErrors[i] ?? "") : "";
                string[] cells = new string[]
                {
                    ts,
                    mode ?? "",
                    device ?? "",
                    fc,
                    ModbusTcpClient.DisplayAddress(read.FunctionCode, pduAddress, convention).ToString(),
                    pduAddress.ToString(),
                    failed ? "" : FormatItem(read, i, decodeType, order),
                    failed ? "" : RawHexOfItem(read, i),
                    def,
                    error
                };
                AppendRow(sb, cells);
            }
            return sb.ToString();
        }

        public static string BuildScanCsv(List<string[]> rows, string mode, string device, DateTime timestamp)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(ScanHeader).Append("\r\n");
            if (rows == null) return sb.ToString();
            string ts = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r == null) continue;
                string[] cells = new string[]
                {
                    ts,
                    mode ?? "",
                    device ?? "",
                    r.Length > 0 ? r[0] : "",
                    r.Length > 1 ? r[1] : "",
                    r.Length > 2 ? r[2] : "",
                    r.Length > 3 ? r[3] : ""
                };
                AppendRow(sb, cells);
            }
            return sb.ToString();
        }

        private static void AppendRow(StringBuilder sb, string[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Escape(cells[i]));
            }
            sb.Append("\r\n");
        }

        /// <summary>Excel'in Turkce karakterleri dogru acmasi icin BOM'lu UTF-8 yazar.</summary>
        public static void WriteFile(string path, string content)
        {
            File.WriteAllText(path, content, new UTF8Encoding(true));
        }

        public static string BuildDefinitionsCsv(Dictionary<string, string> definitions)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Function,Address,Definition\r\n");
            if (definitions == null) return sb.ToString();
            foreach (KeyValuePair<string, string> kv in definitions)
            {
                if (string.IsNullOrEmpty(kv.Value)) continue;
                int sep = kv.Key.IndexOf(':');
                if (sep <= 0) continue;
                AppendRow(sb, new string[] { kv.Key.Substring(0, sep), kv.Key.Substring(sep + 1), kv.Value });
            }
            return sb.ToString();
        }

        public static Dictionary<string, string> ParseDefinitionsCsv(string csv, out int imported)
        {
            imported = 0;
            Dictionary<string, string> result = new Dictionary<string, string>();
            List<List<string>> records = ParseCsv(csv);
            for (int i = 0; i < records.Count; i++)
            {
                List<string> rec = records[i];
                if (rec.Count < 3) continue;
                string first = rec[0].Trim();
                if (i == 0 && (string.Equals(first, "Function", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(first, "Fonksiyon", StringComparison.OrdinalIgnoreCase))) continue;
                byte fc;
                int address;
                if (!byte.TryParse(first, out fc)) continue;
                if (!int.TryParse(rec[1].Trim(), out address) || address < 0 || address > 65535) continue;
                string text = rec[2].Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (text.Length > 120) text = text.Substring(0, 120);
                if (text.Length == 0) continue;
                result[fc.ToString() + ":" + address.ToString()] = text;
                imported++;
            }
            return result;
        }

        /// <summary>RFC 4180 uyumlu basit CSV ayristirici (tirnak icindeki virgul/satir sonu destekli).</summary>
        public static List<List<string>> ParseCsv(string text)
        {
            List<List<string>> rows = new List<List<string>>();
            if (string.IsNullOrEmpty(text)) return rows;
            List<string> row = new List<string>();
            StringBuilder field = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(c);
                    continue;
                }
                if (c == '"') { inQuotes = true; continue; }
                if (c == ',') { row.Add(field.ToString()); field.Length = 0; continue; }
                if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(field.ToString());
                    field.Length = 0;
                    if (!(row.Count == 1 && row[0].Length == 0)) rows.Add(row);
                    row = new List<string>();
                    continue;
                }
                field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                if (!(row.Count == 1 && row[0].Length == 0)) rows.Add(row);
            }
            return rows;
        }
    }

    /// <summary>TCP ag taramasi: IP araligi x port araligi x Unit ID; rate-limit ve iptal destekli.</summary>
    public sealed class TcpScanResult
    {
        public string Ip;
        public int Port;
        public byte UnitId;
        public byte FunctionCode;
        public int LatencyMilliseconds;
        public string DeviceDescription;
    }

    public sealed class TcpScanOptions
    {
        public string StartIp = "127.0.0.1";
        public string EndIp = "127.0.0.1";
        public int PortStart = 502;
        public int PortEnd = 502;
        public int UnitStart = 1;
        public int UnitEnd = 247;
        public int TimeoutMs = 250;
        public int DelayMs = 0;
    }

    public static class TcpScanner
    {
        public static List<string> ExpandIps(string startIp, string endIp)
        {
            IPAddress start = ParseIpv4(startIp);
            IPAddress end = ParseIpv4(endIp);
            byte[] a = start.GetAddressBytes();
            byte[] b = end.GetAddressBytes();
            uint sa = (((uint)a[0] << 24) | ((uint)a[1] << 16) | ((uint)a[2] << 8) | a[3]);
            uint ea = (((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]);
            if (sa > ea) throw new ArgumentException("Baslangic IP bitis IP'den buyuk olamaz.");
            long count = (long)ea - sa + 1;
            if (count > 4096) throw new ArgumentException("IP araligi en fazla 4096 adres olabilir.");
            List<string> list = new List<string>();
            for (uint v = sa; v <= ea; v++)
            {
                list.Add(((v >> 24) & 0xFF) + "." + ((v >> 16) & 0xFF) + "." + ((v >> 8) & 0xFF) + "." + (v & 0xFF));
                if (v == uint.MaxValue) break;
            }
            return list;
        }

        public static List<int> ExpandPorts(int startPort, int endPort)
        {
            if (startPort < 1 || endPort > 65535 || startPort > endPort)
                throw new ArgumentException("Port araligi 1..65535 ve baslangic <= bitis olmali.");
            int count = endPort - startPort + 1;
            if (count > 1024) throw new ArgumentException("Port araligi en fazla 1024 port olabilir.");
            List<int> list = new List<int>();
            for (int p = startPort; p <= endPort; p++) list.Add(p);
            return list;
        }

        private static IPAddress ParseIpv4(string text)
        {
            IPAddress ip;
            if (string.IsNullOrEmpty(text) || !IPAddress.TryParse(text.Trim(), out ip) ||
                ip.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("Gecersiz IPv4 adresi: " + (text ?? ""));
            return ip;
        }

        public static List<TcpScanResult> Scan(TcpScanOptions options, Action<TcpScanResult> onFound,
                                               Action<int, int> onProgress, CancellationToken token)
        {
            if (options == null) throw new ArgumentNullException("options");
            if (options.UnitStart < 1 || options.UnitEnd > 255 || options.UnitStart > options.UnitEnd)
                throw new ArgumentException("Unit ID araligi 1..255 ve baslangic <= bitis olmali.");
            if (options.TimeoutMs < 20) throw new ArgumentException("Zaman asimi en az 20 ms olmali.");
            int delay = options.DelayMs < 0 ? 0 : options.DelayMs;
            List<string> ips = ExpandIps(options.StartIp, options.EndIp);
            List<int> ports = ExpandPorts(options.PortStart, options.PortEnd);
            int total = ips.Count * ports.Count * (options.UnitEnd - options.UnitStart + 1);
            List<TcpScanResult> found = new List<TcpScanResult>();
            int attempted = 0;

            for (int ii = 0; ii < ips.Count; ii++)
            {
                for (int pi = 0; pi < ports.Count; pi++)
                {
                    for (int unit = options.UnitStart; unit <= options.UnitEnd; unit++)
                    {
                        if (token.IsCancellationRequested) return found;
                        DateTime t0 = DateTime.Now;
                        bool ok = false;
                        byte hitFc = 0;
                        try
                        {
                            ModbusTcpClient client = new ModbusTcpClient();
                            client.UnitId = (byte)unit;
                            try
                            {
                                client.Connect(ips[ii], ports[pi], options.TimeoutMs);
                                byte[] fcs = new byte[] { 3, 4, 1, 2 };
                                for (int f = 0; f < fcs.Length; f++)
                                {
                                    if (token.IsCancellationRequested) break;
                                    if (client.Probe(fcs[f], 0, options.TimeoutMs))
                                    {
                                        ok = true;
                                        hitFc = fcs[f];
                                        break;
                                    }
                                    // Ilk probe baglanti hatasi disinda yanitsizliksa devam et.
                                }
                            }
                            finally
                            {
                                client.Close();
                            }
                        }
                        catch (Exception)
                        {
                            ok = false;
                        }
                        attempted++;
                        if (ok)
                        {
                            TcpScanResult r = new TcpScanResult();
                            r.Ip = ips[ii];
                            r.Port = ports[pi];
                            r.UnitId = (byte)unit;
                            r.FunctionCode = hitFc;
                            r.LatencyMilliseconds = (int)(DateTime.Now - t0).TotalMilliseconds;
                            r.DeviceDescription = r.Ip + ":" + r.Port + " ID " + r.UnitId;
                            found.Add(r);
                            if (onFound != null)
                            {
                                try { onFound(r); }
                                catch (Exception) { }
                            }
                        }
                        if (onProgress != null)
                        {
                            try { onProgress(attempted, total); }
                            catch (Exception) { }
                        }
                        if (delay > 0)
                        {
                            if (token.WaitHandle.WaitOne(delay)) return found;
                        }
                    }
                }
            }
            return found;
        }
    }

    /// <summary>Favori cihaz profili: baglanti + okuma ayarlari tek satirda.</summary>
    public sealed class DeviceProfile
    {
        public string Name = "";
        public string Mode = "TCP";
        public string Host = "127.0.0.1";
        public int Port = 502;
        public byte UnitId = 1;
        public int TimeoutMs = 2000;
        public string ComPort = "";
        public int Baud = 9600;
        public string Parity = "Yok";
        public string Stop = "1";
        public int FunctionIndex = 0;
        public int Address = 0;
        public int Quantity = 10;
        public int DecodeIndex = 0;
        public int WordOrderIndex = 0;
        public bool Convention = true;

        public string ToLine()
        {
            string[] parts = new string[]
            {
                Clean(Name), Clean(Mode), Clean(Host), Port.ToString(CultureInfo.InvariantCulture),
                UnitId.ToString(CultureInfo.InvariantCulture), TimeoutMs.ToString(CultureInfo.InvariantCulture),
                Clean(ComPort), Baud.ToString(CultureInfo.InvariantCulture), Clean(Parity), Clean(Stop),
                FunctionIndex.ToString(CultureInfo.InvariantCulture), Address.ToString(CultureInfo.InvariantCulture),
                Quantity.ToString(CultureInfo.InvariantCulture), DecodeIndex.ToString(CultureInfo.InvariantCulture),
                WordOrderIndex.ToString(CultureInfo.InvariantCulture), Convention ? "1" : "0"
            };
            return string.Join("\t", parts);
        }

        private static string Clean(string s)
        {
            return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        public static DeviceProfile Parse(string line)
        {
            if (string.IsNullOrEmpty(line)) return null;
            string[] p = line.Split('\t');
            if (p.Length < 16) return null;
            DeviceProfile d = new DeviceProfile();
            d.Name = p[0];
            d.Mode = p[1];
            d.Host = p[2];
            int port, baud, fn, addr, qty, dec, word, timeout;
            byte unit;
            if (!int.TryParse(p[3], out port) || !byte.TryParse(p[4], out unit) ||
                !int.TryParse(p[5], out timeout) || !int.TryParse(p[7], out baud) ||
                !int.TryParse(p[10], out fn) || !int.TryParse(p[11], out addr) ||
                !int.TryParse(p[12], out qty) || !int.TryParse(p[13], out dec) ||
                !int.TryParse(p[14], out word)) return null;
            d.Port = port;
            d.UnitId = unit;
            d.TimeoutMs = timeout;
            d.ComPort = p[6];
            d.Baud = baud;
            d.Parity = p[8];
            d.Stop = p[9];
            d.FunctionIndex = fn;
            d.Address = addr;
            d.Quantity = qty;
            d.DecodeIndex = dec;
            d.WordOrderIndex = word;
            d.Convention = p[15] == "1";
            return d;
        }
    }

    public static class DeviceProfileStore
    {
        public static string Serialize(List<DeviceProfile> profiles)
        {
            StringBuilder sb = new StringBuilder();
            if (profiles == null) return "";
            for (int i = 0; i < profiles.Count; i++)
            {
                if (profiles[i] == null) continue;
                sb.Append(profiles[i].ToLine()).Append("\r\n");
            }
            return sb.ToString();
        }

        public static List<DeviceProfile> Parse(string text)
        {
            List<DeviceProfile> list = new List<DeviceProfile>();
            if (string.IsNullOrEmpty(text)) return list;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                DeviceProfile p = DeviceProfile.Parse(lines[i]);
                if (p != null) list.Add(p);
            }
            return list;
        }

        public static List<DeviceProfile> Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return new List<DeviceProfile>();
                return Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception)
            {
                return new List<DeviceProfile>();
            }
        }

        public static void Save(string path, List<DeviceProfile> profiles)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, Serialize(profiles), new UTF8Encoding(false));
        }
    }
}
