using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace ModbusScan
{
    /// <summary>
    /// Basit Modbus TCP slave simülatörü: 65536 coil, discrete input, holding ve input register.
    /// FC01/02/03/04/05/06/15/16/22/23 destekler; bilinmeyen FC'ye exception 01,
    /// gecersiz adrese exception 02, gecersiz deger/adede exception 03 doner.
    /// </summary>
    public sealed class ModbusSlaveSimulator : IDisposable
    {
        private readonly object _sync = new object();
        private TcpListener _listener;
        private Thread _acceptThread;
        private readonly List<TcpClient> _clients = new List<TcpClient>();
        private volatile bool _stop;
        private int _requestCount;
        private string _lastRequest = "";

        public readonly bool[] Coils = new bool[65536];
        public readonly bool[] DiscreteInputs = new bool[65536];
        public readonly ushort[] HoldingRegisters = new ushort[65536];
        public readonly ushort[] InputRegisters = new ushort[65536];

        public byte UnitId = 1;
        public int Port { get; private set; }
        public bool IsRunning { get { return _listener != null && !_stop; } }
        public int RequestCount { get { return _requestCount; } }
        public string LastRequest { get { lock (_sync) return _lastRequest; } }

        /// <summary>Cagri her istekte is parcacigi uzerinden yapilir; UI BeginInvoke ile marsarllenmeli.</summary>
        public event Action<string> RequestLogged;

        public void Start(int port, byte unitId)
        {
            if (_listener != null) throw new InvalidOperationException("Simülatör zaten çalışıyor.");
            UnitId = unitId;
            TcpListener listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _stop = false;
            _requestCount = 0;
            lock (_sync) { _lastRequest = ""; _clients.Clear(); }
            _acceptThread = new Thread(AcceptLoop);
            _acceptThread.IsBackground = true;
            _acceptThread.Name = "ModbusSlaveSim";
            _acceptThread.Start();
        }

        public void Stop()
        {
            _stop = true;
            TcpListener listener = _listener;
            _listener = null;
            if (listener != null)
            {
                try { listener.Stop(); }
                catch (Exception) { }
            }
            lock (_sync)
            {
                for (int i = 0; i < _clients.Count; i++)
                {
                    try { _clients[i].Close(); }
                    catch (Exception) { }
                }
                _clients.Clear();
            }
            Thread t = _acceptThread;
            _acceptThread = null;
            if (t != null && t.IsAlive) t.Join(500);
        }

        public void Dispose()
        {
            Stop();
        }

        private void AcceptLoop()
        {
            while (!_stop)
            {
                TcpListener listener = _listener;
                if (listener == null) break;
                TcpClient client = null;
                try
                {
                    if (!listener.Pending())
                    {
                        Thread.Sleep(10);
                        continue;
                    }
                    client = listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    if (_stop) break;
                    continue;
                }
                TcpClient accepted = client;
                lock (_sync) { _clients.Add(accepted); }
                ThreadPool.QueueUserWorkItem(delegate(object state) { HandleClient((TcpClient)state); }, accepted);
            }
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = 1000;
                while (!_stop)
                {
                    byte[] head = ReadExact(stream, 7);
                    if (head == null) break;
                    int protocol = (head[2] << 8) | head[3];
                    int length = (head[4] << 8) | head[5];
                    byte unit = head[6];
                    if (length < 2 || length > 260)
                    {
                        byte[] bad = ReadExact(stream, Math.Max(0, Math.Min(length - 1, 260)));
                        if (bad == null) break;
                        continue;
                    }
                    byte[] pdu = ReadExact(stream, length - 1);
                    if (pdu == null) break;
                    if (protocol != 0) continue;
                    if (unit != UnitId) continue;
                    byte[] resp = ProcessRequest(pdu);
                    if (resp == null) continue;
                    byte[] frame = new byte[7 + resp.Length];
                    frame[0] = head[0];
                    frame[1] = head[1];
                    frame[2] = 0;
                    frame[3] = 0;
                    int rlen = resp.Length + 1;
                    frame[4] = (byte)((rlen >> 8) & 0xFF);
                    frame[5] = (byte)(rlen & 0xFF);
                    frame[6] = unit;
                    Array.Copy(resp, 0, frame, 7, resp.Length);
                    stream.Write(frame, 0, frame.Length);
                    stream.Flush();
                }
            }
            catch (Exception)
            {
                // Baglanti kapanmasi / zaman asimi normal.
            }
            finally
            {
                try { client.Close(); }
                catch (Exception) { }
                lock (_sync) { _clients.Remove(client); }
            }
        }

        private static byte[] ReadExact(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int done = 0;
            while (done < count)
            {
                int n;
                try { n = stream.Read(buffer, done, count - done); }
                catch (Exception) { return null; }
                if (n <= 0) return null;
                done += n;
            }
            return buffer;
        }

        /// <summary>Tek PDU'yu isler ve yanit PDU'sunu dondurur (istisna yaniti dahil).</summary>
        public byte[] ProcessRequest(byte[] pdu)
        {
            if (pdu == null || pdu.Length == 0) return null;
            byte fc = pdu[0];
            try
            {
                byte[] response;
                switch (fc)
                {
                    case 1:
                    case 2:
                        response = ReadBits(pdu, fc == 1 ? Coils : DiscreteInputs);
                        break;
                    case 3:
                    case 4:
                        response = ReadRegisters(pdu, fc == 3 ? HoldingRegisters : InputRegisters);
                        break;
                    case 5:
                        response = WriteSingleCoil(pdu);
                        break;
                    case 6:
                        response = WriteSingleRegister(pdu);
                        break;
                    case 15:
                        response = WriteMultipleCoils(pdu);
                        break;
                    case 16:
                        response = WriteMultipleRegisters(pdu);
                        break;
                    case 22:
                        response = MaskWriteRegister(pdu);
                        break;
                    case 23:
                        response = ReadWriteMultipleRegisters(pdu);
                        break;
                    default:
                        return ExceptionPdu(fc, 1);
                }
                int count = Interlocked.Increment(ref _requestCount);
                string summary = "#" + count + " FC" + fc.ToString("D2") + " " + DescribeRequest(pdu);
                lock (_sync) { _lastRequest = summary; }
                Action<string> logged = RequestLogged;
                if (logged != null)
                {
                    try { logged(summary); }
                    catch (Exception) { }
                }
                return response;
            }
            catch (SlaveException ex)
            {
                return ExceptionPdu(fc, ex.Code);
            }
            catch (Exception)
            {
                return ExceptionPdu(fc, 4);
            }
        }

        private static string DescribeRequest(byte[] pdu)
        {
            if (pdu.Length < 3) return "";
            int a = (pdu[1] << 8) | pdu[2];
            if (pdu.Length >= 5)
            {
                int b = (pdu[3] << 8) | pdu[4];
                return "@" + a + " x" + b;
            }
            return "@" + a;
        }

        private sealed class SlaveException : Exception
        {
            public readonly byte Code;
            public SlaveException(byte code) { Code = code; }
        }

        private static byte[] ExceptionPdu(byte fc, byte code)
        {
            return new byte[] { (byte)(fc | 0x80), code };
        }

        private static void RequireLength(byte[] pdu, int min)
        {
            if (pdu.Length < min) throw new SlaveException(3);
        }

        private byte[] ReadBits(byte[] pdu, bool[] table)
        {
            RequireLength(pdu, 5);
            int start = (pdu[1] << 8) | pdu[2];
            int qty = (pdu[3] << 8) | pdu[4];
            if (qty < 1 || qty > 2000) throw new SlaveException(3);
            if (start + qty > 65536) throw new SlaveException(2);
            int byteCount = (qty + 7) / 8;
            byte[] resp = new byte[2 + byteCount];
            resp[0] = pdu[0];
            resp[1] = (byte)byteCount;
            lock (_sync)
            {
                for (int i = 0; i < qty; i++)
                    if (table[start + i]) resp[2 + i / 8] |= (byte)(1 << (i % 8));
            }
            return resp;
        }

        private byte[] ReadRegisters(byte[] pdu, ushort[] table)
        {
            RequireLength(pdu, 5);
            int start = (pdu[1] << 8) | pdu[2];
            int qty = (pdu[3] << 8) | pdu[4];
            if (qty < 1 || qty > 125) throw new SlaveException(3);
            if (start + qty > 65536) throw new SlaveException(2);
            byte[] resp = new byte[2 + qty * 2];
            resp[0] = pdu[0];
            resp[1] = (byte)(qty * 2);
            lock (_sync)
            {
                for (int i = 0; i < qty; i++)
                {
                    ushort v = table[start + i];
                    resp[2 + i * 2] = (byte)((v >> 8) & 0xFF);
                    resp[3 + i * 2] = (byte)(v & 0xFF);
                }
            }
            return resp;
        }

        private byte[] WriteSingleCoil(byte[] pdu)
        {
            RequireLength(pdu, 5);
            int addr = (pdu[1] << 8) | pdu[2];
            int value = (pdu[3] << 8) | pdu[4];
            if (value != 0xFF00 && value != 0x0000) throw new SlaveException(3);
            lock (_sync) { Coils[addr] = value == 0xFF00; }
            return new byte[] { 5, pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteSingleRegister(byte[] pdu)
        {
            RequireLength(pdu, 5);
            int addr = (pdu[1] << 8) | pdu[2];
            ushort value = (ushort)((pdu[3] << 8) | pdu[4]);
            lock (_sync) { HoldingRegisters[addr] = value; }
            return new byte[] { 6, pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteMultipleCoils(byte[] pdu)
        {
            RequireLength(pdu, 6);
            int start = (pdu[1] << 8) | pdu[2];
            int qty = (pdu[3] << 8) | pdu[4];
            int byteCount = pdu[5];
            if (qty < 1 || qty > 1968) throw new SlaveException(3);
            if (byteCount != (qty + 7) / 8 || pdu.Length != 6 + byteCount) throw new SlaveException(3);
            if (start + qty > 65536) throw new SlaveException(2);
            lock (_sync)
            {
                for (int i = 0; i < qty; i++)
                    Coils[start + i] = ((pdu[6 + i / 8] >> (i % 8)) & 1) != 0;
            }
            return new byte[] { 15, pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] WriteMultipleRegisters(byte[] pdu)
        {
            RequireLength(pdu, 6);
            int start = (pdu[1] << 8) | pdu[2];
            int qty = (pdu[3] << 8) | pdu[4];
            int byteCount = pdu[5];
            if (qty < 1 || qty > 123) throw new SlaveException(3);
            if (byteCount != qty * 2 || pdu.Length != 6 + byteCount) throw new SlaveException(3);
            if (start + qty > 65536) throw new SlaveException(2);
            lock (_sync)
            {
                for (int i = 0; i < qty; i++)
                    HoldingRegisters[start + i] = (ushort)((pdu[6 + i * 2] << 8) | pdu[7 + i * 2]);
            }
            return new byte[] { 16, pdu[1], pdu[2], pdu[3], pdu[4] };
        }

        private byte[] MaskWriteRegister(byte[] pdu)
        {
            RequireLength(pdu, 7);
            int addr = (pdu[1] << 8) | pdu[2];
            int andMask = (pdu[3] << 8) | pdu[4];
            int orMask = (pdu[5] << 8) | pdu[6];
            lock (_sync)
            {
                int current = HoldingRegisters[addr];
                HoldingRegisters[addr] = (ushort)((current & andMask) | (orMask & (~andMask & 0xFFFF)));
            }
            return new byte[] { 22, pdu[1], pdu[2], pdu[3], pdu[4], pdu[5], pdu[6] };
        }

        private byte[] ReadWriteMultipleRegisters(byte[] pdu)
        {
            RequireLength(pdu, 10);
            int readStart = (pdu[1] << 8) | pdu[2];
            int readQty = (pdu[3] << 8) | pdu[4];
            int writeStart = (pdu[5] << 8) | pdu[6];
            int writeQty = (pdu[7] << 8) | pdu[8];
            int byteCount = pdu[9];
            if (readQty < 1 || readQty > 125) throw new SlaveException(3);
            if (writeQty < 1 || writeQty > 121) throw new SlaveException(3);
            if (byteCount != writeQty * 2 || pdu.Length != 10 + byteCount) throw new SlaveException(3);
            if (readStart + readQty > 65536 || writeStart + writeQty > 65536) throw new SlaveException(2);
            byte[] resp = new byte[2 + readQty * 2];
            resp[0] = 23;
            resp[1] = (byte)(readQty * 2);
            lock (_sync)
            {
                for (int i = 0; i < writeQty; i++)
                    HoldingRegisters[writeStart + i] = (ushort)((pdu[10 + i * 2] << 8) | pdu[11 + i * 2]);
                for (int i = 0; i < readQty; i++)
                {
                    ushort v = HoldingRegisters[readStart + i];
                    resp[2 + i * 2] = (byte)((v >> 8) & 0xFF);
                    resp[3 + i * 2] = (byte)(v & 0xFF);
                }
            }
            return resp;
        }
    }
}
