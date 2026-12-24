using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Ports;
using System.Threading;

namespace ModbusScan
{
    /// <summary>Tek cihaz icin arka plan poll guncellemesi.</summary>
    public sealed class MultiDeviceUpdate
    {
        public int Index;
        public string Name;
        public bool Connected;
        public string Value;
        public string Error;
        public DateTime Timestamp;
        public int PollCount;
        public int ErrorCount;
        public int ConsecutiveErrors;
        public int ElapsedMilliseconds;
    }

    /// <summary>
    /// Birden fazla bagimsiz cihazi (TCP / RTU-over-TCP / RS485) ayni anda izler.
    /// Her cihaz kendi istemcisi ve kendi arka plan is parcacigiyla calisir; istemciler
    /// birbirinin transaction kilidini paylasmaz. Hata alan cihaz bir sonraki turda
    /// otomatik yeniden baglanmayi dener, diger cihazlari etkilemez.
    /// </summary>
    public sealed class MultiDeviceMonitor
    {
        private sealed class Worker
        {
            public DeviceProfile Profile;
            public int Index;
            public Thread Thread;
            public ModbusClient Client;
            public CancellationTokenSource Cts;
        }

        private readonly List<DeviceProfile> _profiles = new List<DeviceProfile>();
        private readonly List<Worker> _workers = new List<Worker>();
        private readonly object _sync = new object();
        private volatile bool _stop;
        private bool _running;
        private int _activeWorkers;

        public int IntervalMs = 1000;
        public int MaxConsecutiveErrors = 0;

        public event Action<MultiDeviceUpdate> Updated;
        public event Action<string> Log;

        public MultiDeviceMonitor(IEnumerable<DeviceProfile> profiles)
        {
            if (profiles != null)
            {
                foreach (DeviceProfile p in profiles)
                    if (p != null) _profiles.Add(p);
            }
        }

        public bool IsRunning
        {
            get { lock (_sync) { return _running; } }
        }

        public List<DeviceProfile> Profiles
        {
            get { return new List<DeviceProfile>(_profiles); }
        }

        public bool Start()
        {
            lock (_sync)
            {
                if (_running) return false;
                if (_profiles.Count == 0) throw new InvalidOperationException("Izlenecek cihaz yok.");
                _stop = false;
                _running = true;
                _workers.Clear();
                _activeWorkers = _profiles.Count;
                for (int i = 0; i < _profiles.Count; i++)
                {
                    Worker w = new Worker();
                    w.Index = i;
                    w.Profile = _profiles[i];
                    w.Cts = new CancellationTokenSource();
                    int captured = i;
                    Worker capturedWorker = w;
                    w.Thread = new Thread(delegate() { Loop(capturedWorker, captured); });
                    w.Thread.IsBackground = true;
                    w.Thread.Name = "ModbusMulti-" + i.ToString(CultureInfo.InvariantCulture);
                    _workers.Add(w);
                }
                for (int i = 0; i < _workers.Count; i++) _workers[i].Thread.Start();
                return true;
            }
        }

        public void Stop()
        {
            _stop = true;
            lock (_sync) { _running = false; }
            List<Worker> copy;
            lock (_sync) { copy = new List<Worker>(_workers); }
            for (int i = 0; i < copy.Count; i++)
            {
                try { copy[i].Cts.Cancel(); }
                catch (Exception) { }
                ModbusClient c = copy[i].Client;
                if (c != null)
                {
                    try { c.CancelToken = new CancellationToken(true); }
                    catch (Exception) { }
                    try { c.Close(); }
                    catch (Exception) { }
                }
            }
        }

        public bool WaitForStop(int ms)
        {
            List<Worker> copy;
            lock (_sync) { copy = new List<Worker>(_workers); }
            DateTime t0 = DateTime.Now;
            bool all = true;
            for (int i = 0; i < copy.Count; i++)
            {
                Thread t = copy[i].Thread;
                if (t == null) continue;
                int elapsed = (int)(DateTime.Now - t0).TotalMilliseconds;
                int remaining = ms < 0 ? 0 : Math.Max(0, ms - elapsed);
                if (!t.Join(remaining)) all = false;
            }
            return all;
        }

        public static ModbusClient CreateClient(DeviceProfile p)
        {
            string mode = p.Mode ?? "TCP";
            if (string.Equals(mode, "RS485", StringComparison.OrdinalIgnoreCase))
                return new ModbusRtuClient();
            if (string.Equals(mode, "RTU/TCP", StringComparison.OrdinalIgnoreCase))
                return new ModbusRtuOverTcpClient();
            return new ModbusTcpClient();
        }

        public static Parity ParseParity(string text)
        {
            if (string.Equals(text, "Tek", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(text, "Odd", StringComparison.OrdinalIgnoreCase)) return Parity.Odd;
            if (string.Equals(text, "Çift", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(text, "Even", StringComparison.OrdinalIgnoreCase)) return Parity.Even;
            return Parity.None;
        }

        public static StopBits ParseStopBits(string text)
        {
            if (text == "1.5") return StopBits.OnePointFive;
            if (text == "2") return StopBits.Two;
            return StopBits.One;
        }

        public static byte FunctionCode(int functionIndex)
        {
            switch (functionIndex)
            {
                case 1: return 4;
                case 2: return 1;
                case 3: return 2;
                default: return 3;
            }
        }

        private static void ConnectClient(ModbusClient client, DeviceProfile p)
        {
            client.UnitId = p.UnitId;
            string mode = p.Mode ?? "TCP";
            if (string.Equals(mode, "RS485", StringComparison.OrdinalIgnoreCase))
            {
                ModbusRtuClient rtu = (ModbusRtuClient)client;
                if (string.IsNullOrEmpty(p.ComPort) || p.ComPort.Trim().Length == 0)
                    throw new InvalidOperationException("COM port secilmedi.");
                rtu.Connect(p.ComPort.Trim(), p.Baud, ParseParity(p.Parity), 8, ParseStopBits(p.Stop), p.TimeoutMs);
            }
            else if (string.Equals(mode, "RTU/TCP", StringComparison.OrdinalIgnoreCase))
            {
                ((ModbusRtuOverTcpClient)client).Connect(p.Host, p.Port, p.TimeoutMs);
            }
            else
            {
                ((ModbusTcpClient)client).Connect(p.Host, p.Port, p.TimeoutMs);
            }
        }

        private void Loop(Worker w, int index)
        {
            DeviceProfile p = w.Profile;
            ModbusClient client = null;
            w.Client = null;
            try
            {
                client = CreateClient(p);
                w.Client = client;
                CancellationToken token = w.Cts.Token;
                client.CancelToken = token;
                int pollCount = 0;
                int errorCount = 0;
                int consecutive = 0;
                while (!_stop && !token.IsCancellationRequested)
                {
                    DateTime t0 = DateTime.Now;
                    MultiDeviceUpdate update = new MultiDeviceUpdate();
                    update.Index = index;
                    update.Name = p.Name;
                    update.Timestamp = t0;
                    try
                    {
                        if (!client.IsConnected) ConnectClient(client, p);
                        update.Connected = true;
                        client.CancelToken = token;
                        byte fc = FunctionCode(p.FunctionIndex);
                        RegisterRead read = client.ReadTolerant(fc, p.Address, p.Quantity, p.TimeoutMs);
                        if (read.StopReason != null) throw new InvalidOperationException(read.StopReason);
                        pollCount++;
                        update.Value = CsvExporter.FormatItem(read, 0, p.DecodeIndex,
                            (WordOrder)Math.Max(0, Math.Min(3, p.WordOrderIndex)));
                        if (p.Quantity > 1) update.Value += " (+" + (p.Quantity - 1).ToString(CultureInfo.InvariantCulture) + ")";
                        update.Error = null;
                        consecutive = 0;
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        errorCount++;
                        consecutive++;
                        update.Error = ex.Message;
                        update.Connected = client.IsConnected;
                        try { client.Close(); }
                        catch (Exception) { }
                    }
                    update.PollCount = pollCount;
                    update.ErrorCount = errorCount;
                    update.ConsecutiveErrors = consecutive;
                    update.ElapsedMilliseconds = (int)(DateTime.Now - t0).TotalMilliseconds;
                    RaiseUpdated(update);
                    if (MaxConsecutiveErrors > 0 && consecutive >= MaxConsecutiveErrors)
                    {
                        RaiseLog("Coklu izleme: " + p.Name + " ardisik " + consecutive + " hata nedeniyle durdu.");
                        break;
                    }
                    int wait = IntervalMs - (int)(DateTime.Now - t0).TotalMilliseconds;
                    while (wait > 0 && !_stop && !token.IsCancellationRequested)
                    {
                        int slice = wait > 25 ? 25 : wait;
                        try { Thread.Sleep(slice); }
                        catch (Exception) { }
                        wait -= slice;
                    }
                }
            }
            catch (Exception ex)
            {
                RaiseLog("Coklu izleme baslatilamadi (" + p.Name + "): " + ex.Message);
            }
            finally
            {
                try { if (client != null) client.Close(); }
                catch (Exception) { }
                if (System.Threading.Interlocked.Decrement(ref _activeWorkers) <= 0)
                {
                    lock (_sync) { _running = false; }
                }
            }
        }

        private void RaiseUpdated(MultiDeviceUpdate update)
        {
            Action<MultiDeviceUpdate> handler = Updated;
            if (handler == null) return;
            try { handler(update); }
            catch (Exception) { }
        }

        private void RaiseLog(string text)
        {
            Action<string> handler = Log;
            if (handler == null) return;
            try { handler(text); }
            catch (Exception) { }
        }
    }
}
