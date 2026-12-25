using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using ModbusScan.BACnet.NPDU;
using ModbusScan.BACnet.Types;

namespace ModbusScan.BACnet
{
    /// <summary>Receives BACnet/IP packets on the selected local UDP interface.</summary>
    public class BacNetListener
    {
        private readonly NLog.Logger _logger = NLog.LogManager.GetCurrentClassLogger();
        private readonly int _udpPort;
        private readonly IPAddress _address;
        private readonly ManualResetEvent _started = new ManualResetEvent(false);
        private UdpClient _udpReceiveClient;
        private Thread _thread;
        private Exception _startupError;
        private ArrayList messagePool = new ArrayList();

        public BacNetListener(IPAddress address, int udpport = 47808)
        {
            _udpPort = udpport;
            _address = address;
            BacNetDevice.Instance.Listen = true;
            _thread = new Thread(DoListen);
            _thread.IsBackground = true;
            _thread.Name = "BACnet/IP UDP listener";
            _thread.Start();

            if (!_started.WaitOne(3000))
            {
                Close();
                throw new TimeoutException("BACnet/IP UDP dinleyicisi başlatılamadı.");
            }
            if (_startupError != null)
            {
                Exception error = _startupError;
                Close();
                throw new InvalidOperationException("BACnet/IP UDP soketi açılamadı: " + error.Message, error);
            }
        }

        private void DoListen()
        {
            UdpClient udp = null;
            try
            {
                udp = new UdpClient(AddressFamily.InterNetwork);
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(_address, _udpPort));
                udp.EnableBroadcast = true;
                _udpReceiveClient = udp;
                _started.Set();

                while (BacNetDevice.Instance.Listen)
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] bytes;
                    try
                    {
                        bytes = udp.Receive(ref remote);
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException ex)
                    {
                        if (!BacNetDevice.Instance.Listen) break;
                        _logger.WarnException("BACnet/IP UDP receive failed", ex);
                        continue;
                    }

                    try
                    {
                        ParseBacNetMessage(bytes, remote);
                    }
                    catch (Exception ex)
                    {
                        _logger.WarnException("BACnet/IP packet was ignored", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                _startupError = ex;
                _started.Set();
            }
            finally
            {
                if (udp != null) udp.Close();
                _udpReceiveClient = null;
            }
        }

        /// <summary>
        /// Sends through the same socket that receives replies. A transient second
        /// socket on the port would steal the answer under Windows SO_REUSEADDR
        /// semantics (last binder wins) and the response would be lost.
        /// </summary>
        public void Send(byte[] data, IPEndPoint destination)
        {
            UdpClient udp = _udpReceiveClient;
            if (udp == null) throw new InvalidOperationException("BACnet/IP dinleyicisi çalışmıyor.");
            udp.Send(data, data.Length, destination);
        }

        public void Close()
        {
            BacNetDevice.Instance.Listen = false;
            UdpClient udp = _udpReceiveClient;
            if (udp != null)
            {
                try { udp.Close(); }
                catch { }
            }

            Thread thread = _thread;
            if (thread != null && thread.IsAlive && Thread.CurrentThread != thread)
                thread.Join(1000);
        }

        private void ParseBacNetMessage(byte[] bytes, IPEndPoint endPoint)
        {
            if (bytes == null || bytes.Length < 6) return;
            if (bytes[0] != BacNetEnums.BACNET_BVLC_TYPE_BIP ||
                bytes[4] != BacNetEnums.BACNET_PROTOCOL_VERSION)
                return;

            BacNetRawMessage msg = new BacNetRawMessage();
            msg.All = bytes;
            if (msg.All == null || msg.Apdu == null || msg.Apdu.Length == 0)
                return;

            byte type = (byte)(msg.Apdu[0] >> 4);
            switch (type)
            {
                case 0: ParseConfirmed(msg, endPoint); break;
                case 1: ParseUncofirmed(msg, endPoint); break;
                case 2: ParseSimpleAck(msg, endPoint); break;
                case 3: ParseComplexAck(msg, endPoint); break;
                case 5: ParseErrorAck(msg, endPoint); break;
            }
        }

        private void ParseErrorAck(BacNetRawMessage msg, IPEndPoint endPoint)
        {
            BacNetDevice.Instance.Response.ReceivedErrorAck(msg);
        }

        private void ParseUncofirmed(BacNetRawMessage msg, IPEndPoint endPoint)
        {
            if (msg.Apdu.Length < 2) return;
            switch (msg.Apdu[1])
            {
                case 0: BacNetDevice.Instance.Response.ReceivedIAm(msg, endPoint); break;
                case 1: BacNetDevice.Instance.Response.ReceivedIHave(msg); break;
                case 2: BacNetDevice.Instance.Response.ReceivedCovNotification(msg); break;
                case 3: BacNetDevice.Instance.Response.ReceivedEventNotification(msg); break;
                case 4: BacNetDevice.Instance.Response.ReceivedPrivateTransfer(msg); break;
                case 5: BacNetDevice.Instance.Response.ReceivedTextMessage(msg); break;
                case 6: BacNetDevice.Instance.Response.ReceivedTimeSynchronization(msg); break;
                case 7: BacNetDevice.Instance.Response.ReceivedWhoHas(msg); break;
                case 8: BacNetDevice.Instance.Response.ReceivedWhoIs(msg); break;
                case 9: BacNetDevice.Instance.Response.ReceivedUtcTimeSynchronization(msg); break;
            }
        }

        private void ParseConfirmed(BacNetRawMessage msg, IPEndPoint endPoint)
        {
            if (msg.Apdu.Length > 3 && msg.Apdu[3] == 12)
                BacNetDevice.Instance.Response.ReceivedReadProperty(msg);
        }

        private void ParseSimpleAck(BacNetRawMessage msg, IPEndPoint endPoint)
        {
            BacNetDevice.Instance.Response.ReceivedSimpleAck(msg);
        }

        private void ParseComplexAck(BacNetRawMessage msg, IPEndPoint endPoint)
        {
            if (msg.Apdu.Length <= 2) return;

            if ((msg.Apdu[0] >> 3 & 1) == 1)
            {
                messagePool.Add(msg);
                BacNetIpNpdu npdu = new BacNetIpNpdu(msg.Npdu);
                BacNetDevice.Instance.Services.Acknowledgement.SegmentAck(endPoint, npdu.Source,
                    msg.Apdu[1], msg.Apdu[2], msg.Apdu.Length > 3 ? msg.Apdu[3] : (byte)0);

                if ((msg.Apdu[0] >> 2 & 1) == 1)
                    return;

                msg = ReassembleMessage(messagePool, msg.Apdu[1]);
                messagePool.Clear();
                if (msg == null || msg.Apdu == null || msg.Apdu.Length <= 2) return;
            }

            switch (msg.Apdu[2])
            {
                case 12: BacNetDevice.Instance.Response.ReceivedReadPropertyAck(msg); break;
                case 14: BacNetDevice.Instance.Response.ReceivedReadPropertyMultipleAck(msg); break;
            }
        }

        private BacNetRawMessage ReassembleMessage(ArrayList messageList, byte invokeId)
        {
            bool firstMsg = true;
            ArrayList result = new ArrayList();
            foreach (object item in messageList)
            {
                BacNetRawMessage msg = item as BacNetRawMessage;
                if (msg == null || msg.Apdu == null || msg.Apdu.Length < 5 || msg.Apdu[1] != invokeId)
                    continue;

                if (firstMsg)
                {
                    result.AddRange(msg.Bvlc);
                    result.AddRange(msg.Npdu);
                    byte[] firstApdu = new byte[msg.Apdu.Length - 2];
                    firstApdu[0] = msg.Apdu[0];
                    firstApdu[1] = msg.Apdu[1];
                    for (int i = 4; i < msg.Apdu.Length; i++)
                        firstApdu[i - 2] = msg.Apdu[i];
                    result.AddRange(firstApdu);
                    firstMsg = false;
                }
                else
                {
                    byte[] nextApdu = new byte[msg.Apdu.Length - 5];
                    Array.Copy(msg.Apdu, 5, nextApdu, 0, nextApdu.Length);
                    result.AddRange(nextApdu);
                }
            }

            if (firstMsg || result.Count < 6) return null;
            BacNetRawMessage combined = new BacNetRawMessage();
            byte[] length = ByteConverter.GetBytes((ushort)result.Count);
            result[2] = length[0];
            result[3] = length.Length == 2 ? length[1] : (byte)0;
            combined.All = (byte[])result.ToArray(typeof(byte));
            return combined.All == null ? null : combined;
        }
    }
}