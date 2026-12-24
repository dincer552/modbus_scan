using System;
using System.Net;
using System.Net.Sockets;
using ModbusScan.BACnet;

namespace ModbusScan.BACnet.Network
{
    /// <summary>BACnet/IP UDP transport bound to one local IPv4 interface.</summary>
    public class BacNetIpNetwork : IBacNetNetwork, IDisposable
    {
        private static readonly object SyncRoot = new object();
        private readonly IPAddress _address;
        private readonly IPAddress _broadcast;
        private readonly int _udpPort;
        private bool _disposed;

        public BacNetIpNetwork(IPAddress address, IPAddress mask, int udpPort = 47808)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("BACnet/IP yerel adresi IPv4 olmalı.", "address");
            if (mask == null || mask.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("BACnet/IP alt ağ maskesi IPv4 olmalı.", "mask");
            if (udpPort < 1 || udpPort > 65535)
                throw new ArgumentOutOfRangeException("udpPort");

            byte[] addressBytes = address.GetAddressBytes();
            byte[] maskBytes = mask.GetAddressBytes();
            byte[] broadcastBytes = new byte[4];
            for (int i = 0; i < 4; i++)
                broadcastBytes[i] = (byte)(addressBytes[i] | (byte)~maskBytes[i]);

            _address = address;
            _broadcast = new IPAddress(broadcastBytes);
            _udpPort = udpPort;

            BacNetDevice device = BacNetDevice.Instance;
            if (device.Listener != null)
            {
                device.Listener.Close();
                device.Listener = null;
            }

            lock (device.Remote)
                device.Remote.Clear();

            // BacNetServices.Execute sends through this singleton transport.
            device.Network = this;
            try
            {
                device.Listener = new BacNetListener(_address, _udpPort);
            }
            catch
            {
                device.Network = null;
                throw;
            }
        }

        public void Send(byte[] message, IPEndPoint endPoint = null)
        {
            if (_disposed) throw new ObjectDisposedException("BacNetIpNetwork");
            if (message == null || message.Length == 0)
                throw new ArgumentException("BACnet mesajı boş olamaz.", "message");

            lock (SyncRoot)
            {
                using (UdpClient udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.EnableBroadcast = true;
                    udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    udp.Client.Bind(new IPEndPoint(_address, _udpPort));
                    IPEndPoint destination = endPoint ?? new IPEndPoint(_broadcast, _udpPort);
                    udp.Send(message, message.Length, destination);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            BacNetDevice device = BacNetDevice.Instance;
            if (device.Listener != null)
            {
                device.Listener.Close();
                device.Listener = null;
            }
            if (Object.ReferenceEquals(device.Network, this))
                device.Network = null;
        }
    }
}