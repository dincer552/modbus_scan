using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Network;
using ModbusScan.BACnet.Types;
using ModbusScan.BACnet.Services.Unconfirmed;
using ModbusScan.BACnet.Services.Confirmed;
using ModbusScan.BACnet.Services.Acknowledgement;

namespace ModbusScan
{
    /// <summary>
    /// Keşfedilen BACnet cihaz bilgisi.
    /// </summary>
    public class BacNetRemoteDeviceInfo
    {
        public uint InstanceNumber;
        public IPEndPoint EndPoint;
        public uint VendorId;
        public string ObjectName;
    }

    /// <summary>
    /// BACnet IP istemcisi: Who-Is cihaz keşfi ve ReadProperty okuma destekler.
    /// UDP port 47808 üzerinden çalışır, BACsharp kütüphanesini kullanır.
    /// </summary>
    public class BacNetIpClient : IDisposable
    {
        private BacNetIpNetwork _network;
        private IPAddress _localAddress;
        private IPAddress _subnetMask;
        private int _udpPort = 47808;
        private string _description = "";

        public bool IsConnected { get { return _network != null; } }

        public string Description { get { return _description; } }

        public List<BacNetRemoteDeviceInfo> DiscoveredDevices { get; private set; }

        /// <summary>BACnet IP arayüzünü başlatır ve dinleyiciyi çalıştırır.</summary>
        public BacNetIpClient()
        {
            DiscoveredDevices = new List<BacNetRemoteDeviceInfo>();
        }

        public void Connect(string ip, string subnetMask, int timeoutMs)
        {
            Close();
            _localAddress = IPAddress.Parse(ip);
            _subnetMask = IPAddress.Parse(subnetMask);
            _network = new BacNetIpNetwork(_localAddress, _subnetMask, _udpPort);
            _description = ip + ":" + _udpPort;
        }

        public void Close()
        {
            try
            {
                BacNetDevice.Instance.Listen = false;
            }
            catch (Exception) { }
            _network = null;
            _description = "";
        }

        /// <summary>Who-Is yayın gönderir ve gelen I-Am cevaplarını toplayarak cihaz listesini doldurur.</summary>
        public List<BacNetRemoteDeviceInfo> WhoIs(int timeoutMs)
        {
            DiscoveredDevices.Clear();

            try
            {
                // Who-Is yayınını gönder (tüm cihazlar)
                BacNetDevice.Instance.Services.Unconfirmed.WhoIs(0, 65535, timeoutMs);
            }
            catch (Exception)
            {
                // Yayın gönderilemezse boş liste döner
            }

            // I-Am cevaplarını topla (BacNetListener arka planda çalışıyor, Remote listesini doldurur)
            int waited = 0;
            int pollInterval = 20;
            while (waited < timeoutMs)
            {
                Thread.Sleep(pollInterval);
                waited += pollInterval;

                lock (BacNetDevice.Instance.Remote)
                {
                    foreach (var dev in BacNetDevice.Instance.Remote)
                    {
                        bool already = DiscoveredDevices.Exists(d => d.InstanceNumber == dev.InstanceNumber);
                        if (!already)
                        {
                            DiscoveredDevices.Add(new BacNetRemoteDeviceInfo
                            {
                                InstanceNumber = dev.InstanceNumber,
                                EndPoint = dev.EndPoint,
                                VendorId = dev.VendorId != null ? dev.VendorId.Value : 0,
                                ObjectName = ""
                            });
                        }
                    }
                }
            }

            return DiscoveredDevices;
        }

        /// <summary>Belirli bir cihazdan ReadProperty ile özellik okur.</summary>
        public string ReadProperty(uint deviceId, string objectTypeAndInstance,
                                   BacNetEnums.BACNET_PROPERTY_ID propertyId, int timeoutMs)
        {
            if (!IsConnected) throw new InvalidOperationException("Bağlantı yok.");

            BacNetRemoteDevice remote = null;
            lock (BacNetDevice.Instance.Remote)
            {
                remote = BacNetDevice.Instance.Remote.Find(d => d.InstanceNumber == deviceId);
            }

            if (remote == null)
            {
                // Cihaz Remote listesinde yoksa, doğrudan endpoint ile dene
                throw new InvalidOperationException("Cihaz keşfedilmedi. Önce Who-Is çalıştırın.");
            }

            BacNetObject obj;
            try
            {
                obj = new BacNetObject(objectTypeAndInstance);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Geçersiz nesne tanımlayıcısı: " + ex.Message);
            }

            string result;
            try
            {
                var property = BacNetDevice.Instance.Services.Confirmed.ReadProperty(
                    deviceId.ToString() + "." + objectTypeAndInstance, propertyId);

                if (property == null || property.Values == null || property.Values.Count == 0)
                    return "(yok)";

                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                foreach (var value in property.Values)
                {
                    if (sb.Length > 0) sb.Append(" ");
                    sb.Append(value != null ? value.ToString() : "null");
                }
                result = sb.ToString();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("ReadProperty hatası: " + ex.Message);
            }

            return result;
        }

        public void Dispose() { Close(); }
    }
}
