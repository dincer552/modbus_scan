using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Network;
using ModbusScan.BACnet.Types;

namespace ModbusScan
{
    public class BacNetRemoteDeviceInfo
    {
        public uint InstanceNumber;
        public IPEndPoint EndPoint;
        public uint VendorId;
        public string ObjectName;
        public string ModelName;
        public string VendorName;
        public uint MaxApduLength;
        public BacNetEnums.BACNET_SEGMENTATION Segmentation;
    }

    /// <summary>
    /// BACnet/IP client for local-subnet discovery, object-list enumeration,
    /// property reads and guarded writes.
    /// </summary>
    public class BacNetIpClient : IDisposable
    {
        private BacNetIpNetwork _network;
        private string _description = "";
        private int _udpPort = 47808;
        private readonly Dictionary<uint, BacNetRemoteDevice> _manualRemoteDevices =
            new Dictionary<uint, BacNetRemoteDevice>();
        private readonly Dictionary<uint, BacNetRemoteDeviceInfo> _manualDeviceInfos =
            new Dictionary<uint, BacNetRemoteDeviceInfo>();
        private readonly object _manualSync = new object();

        public bool IsConnected { get { return _network != null; } }
        public string Description { get { return _description; } }
        public List<BacNetRemoteDeviceInfo> DiscoveredDevices { get; private set; }

        public BacNetIpClient()
        {
            DiscoveredDevices = new List<BacNetRemoteDeviceInfo>();
        }

        public void Connect(string localIp, string subnetMask, int timeoutMs, int udpPort)
        {
            if (timeoutMs < 100) throw new ArgumentOutOfRangeException("timeoutMs", "Zaman aşımı en az 100 ms olmalı.");
            if (udpPort < 1 || udpPort > 65535) throw new ArgumentOutOfRangeException("udpPort", "UDP portu 1..65535 olmalı.");

            IPAddress address;
            IPAddress mask;
            if (!IPAddress.TryParse(localIp, out address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                throw new ArgumentException("Yerel BACnet/IP IPv4 adresi geçersiz.", "localIp");
            if (!IPAddress.TryParse(subnetMask, out mask) || mask.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                throw new ArgumentException("Alt ağ maskesi geçersiz.", "subnetMask");

            Close();
            _udpPort = udpPort;
            try
            {
                _network = new BacNetIpNetwork(address, mask, _udpPort);
                _description = address + ":" + _udpPort;
            }
            catch
            {
                _network = null;
                _description = "";
                throw;
            }
        }

        public void Connect(string localIp, string subnetMask, int timeoutMs)
        {
            Connect(localIp, subnetMask, timeoutMs, 47808);
        }

        public void Close()
        {
            BacNetIpNetwork network = _network;
            _network = null;
            if (network != null)
            {
                try { network.Dispose(); }
                catch { }
            }
            else
            {
                try
                {
                    if (BacNetDevice.Instance.Listener != null)
                    {
                        BacNetDevice.Instance.Listener.Close();
                        BacNetDevice.Instance.Listener = null;
                    }
                    BacNetDevice.Instance.Network = null;
                }
                catch { }
            }

            try
            {
                lock (BacNetDevice.Instance.Remote)
                    BacNetDevice.Instance.Remote.Clear();
            }
            catch { }

            DiscoveredDevices.Clear();
            lock (_manualSync)
            {
                _manualRemoteDevices.Clear();
                _manualDeviceInfos.Clear();
            }
            _description = "";
        }

        /// <summary>
        /// Builds a BACnet/IP remote station from a manually supplied IPv4 address,
        /// UDP port and 22-bit Device Object instance number.
        /// </summary>
        public static BacNetRemoteDevice CreateManualRemoteDevice(uint deviceId, IPAddress remoteIp, int remoteUdpPort)
        {
            ValidateWhoIsRange(deviceId, deviceId);
            if (remoteIp == null || remoteIp.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                throw new ArgumentException("Manuel BACnet hedefi IPv4 olmalı.", "remoteIp");
            if (remoteUdpPort < 1 || remoteUdpPort > 65535)
                throw new ArgumentOutOfRangeException("remoteUdpPort", "Uzak UDP portu 1..65535 olmalı.");

            byte[] ipBytes = remoteIp.GetAddressBytes();
            byte[] macAddress = new byte[6];
            Array.Copy(ipBytes, 0, macAddress, 0, 4);
            macAddress[4] = (byte)((remoteUdpPort >> 8) & 0xFF);
            macAddress[5] = (byte)(remoteUdpPort & 0xFF);

            return new BacNetRemoteDevice
            {
                InstanceNumber = deviceId,
                EndPoint = new IPEndPoint(remoteIp, remoteUdpPort),
                BacAddress = new BacNetAddress
                {
                    Network = new byte[] { 0, 0 },
                    Address = macAddress
                },
                MaxApduLength = new BacNetUInt(1476),
                Segmentation = BacNetEnums.BACNET_SEGMENTATION.SEGMENTATION_NONE,
                VendorId = new BacNetUInt(0)
            };
        }

        /// <summary>
        /// Registers a manual endpoint in the same remote-device table used by
        /// Who-Is discovery and subsequent ReadProperty/WriteProperty operations.
        /// </summary>
        public BacNetRemoteDeviceInfo RegisterManualDevice(IPAddress remoteIp, int remoteUdpPort, uint deviceId)
        {
            if (!IsConnected)
                throw new InvalidOperationException("Önce yerel BACnet/IP bağlantısını kurun.");

            BacNetRemoteDevice remote = CreateManualRemoteDevice(deviceId, remoteIp, remoteUdpPort);
            BacNetRemoteDeviceInfo info = new BacNetRemoteDeviceInfo
            {
                InstanceNumber = deviceId,
                EndPoint = remote.EndPoint,
                VendorId = 0,
                VendorName = GetVendorName(0),
                ObjectName = "Manuel hedef",
                ModelName = "Henüz okunmadı",
                MaxApduLength = 1476,
                Segmentation = BacNetEnums.BACNET_SEGMENTATION.SEGMENTATION_NONE
            };

            lock (_manualSync)
            {
                _manualRemoteDevices[deviceId] = remote;
                _manualDeviceInfos[deviceId] = info;
            }

            lock (BacNetDevice.Instance.Remote)
            {
                BacNetRemoteDevice existing = BacNetDevice.Instance.Remote.Find(d => d.InstanceNumber == deviceId);
                if (existing != null) BacNetDevice.Instance.Remote.Remove(existing);
                BacNetDevice.Instance.Remote.Add(remote);
            }

            DiscoveredDevices.RemoveAll(d => d.InstanceNumber == deviceId);
            DiscoveredDevices.Add(info);
            return info;
        }

        private void RestoreManualDevices()
        {
            lock (_manualSync)
            {
                lock (BacNetDevice.Instance.Remote)
                {
                    foreach (KeyValuePair<uint, BacNetRemoteDevice> item in _manualRemoteDevices)
                    {
                        bool exists = BacNetDevice.Instance.Remote.Exists(d => d.InstanceNumber == item.Key);
                        if (!exists) BacNetDevice.Instance.Remote.Add(item.Value);
                    }
                }

                foreach (KeyValuePair<uint, BacNetRemoteDeviceInfo> item in _manualDeviceInfos)
                {
                    if (!DiscoveredDevices.Exists(d => d.InstanceNumber == item.Key))
                        DiscoveredDevices.Add(item.Value);
                }
            }
        }

        public static void ValidateWhoIsRange(uint lowLimit, uint highLimit)
        {
            const uint maximumInstance = 4194303; // BACnet Device Object instance: 22-bit value.
            if (lowLimit > maximumInstance || highLimit > maximumInstance || lowLimit > highLimit)
                throw new ArgumentOutOfRangeException("lowLimit", "Device ID aralığı 0..4194303 olmalı ve başlangıç bitişi aşmamalı.");
        }

        public List<BacNetRemoteDeviceInfo> WhoIs(int timeoutMs)
        {
            return WhoIs(timeoutMs, 0, 4194303, null);
        }

        public List<BacNetRemoteDeviceInfo> WhoIs(int timeoutMs, uint lowLimit, uint highLimit,
            Func<bool> cancellationRequested)
        {
            return WhoIs(timeoutMs, lowLimit, highLimit, cancellationRequested, null);
        }

        public List<BacNetObject> ReadObjectList(uint deviceId, int timeoutMs)
        {
            BacNetProperty property = ReadPropertyRaw(deviceId, "DEV:" + deviceId.ToString(CultureInfo.InvariantCulture),
                BacNetEnums.BACNET_PROPERTY_ID.PROP_OBJECT_LIST, timeoutMs);

            List<BacNetObject> objects = new List<BacNetObject>();
            if (property == null || property.Values == null)
                return objects;

            foreach (object value in property.Values)
            {
                BacNetObject obj = value as BacNetObject;
                if (obj != null)
                    objects.Add(obj);
            }

            if (objects.Count == 0)
                throw new InvalidOperationException("Cihaz Object_List döndürdü ancak nesne kimlikleri çözümlenemedi. Cihazın BACnet yanıtını ve Object_List desteğini kontrol edin.");

            return objects;
        }

        public List<BacNetRemoteDeviceInfo> WhoIs(int timeoutMs, uint lowLimit, uint highLimit,
            Func<bool> cancellationRequested, Action<BacNetRemoteDeviceInfo> deviceFound)
        {
            if (!IsConnected) throw new InvalidOperationException("Önce BACnet/IP bağlantısı kurun.");
            if (timeoutMs < 100) timeoutMs = 3000;
            ValidateWhoIsRange(lowLimit, highLimit);

            DiscoveredDevices.Clear();
            lock (BacNetDevice.Instance.Remote)
                BacNetDevice.Instance.Remote.Clear();

            BacNetDevice.Instance.Services.Unconfirmed.WhoIs(lowLimit, highLimit, timeoutMs);

            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                List<BacNetRemoteDeviceInfo> newlyFound = new List<BacNetRemoteDeviceInfo>();
                lock (BacNetDevice.Instance.Remote)
                {
                    foreach (BacNetRemoteDevice dev in BacNetDevice.Instance.Remote)
                    {
                        if (dev.InstanceNumber < lowLimit || dev.InstanceNumber > highLimit ||
                            DiscoveredDevices.Exists(d => d.InstanceNumber == dev.InstanceNumber))
                            continue;

                        BacNetRemoteDeviceInfo info = new BacNetRemoteDeviceInfo
                        {
                            InstanceNumber = dev.InstanceNumber,
                            EndPoint = dev.EndPoint,
                            VendorId = dev.VendorId != null ? dev.VendorId.Value : 0,
                            VendorName = GetVendorName(dev.VendorId != null ? dev.VendorId.Value : 0),
                            ObjectName = "",
                            ModelName = "",
                            MaxApduLength = dev.MaxApduLength != null ? dev.MaxApduLength.Value : 0,
                            Segmentation = dev.Segmentation
                        };
                        DiscoveredDevices.Add(info);
                        newlyFound.Add(info);
                    }
                }

                if (deviceFound != null)
                    foreach (BacNetRemoteDeviceInfo device in newlyFound)
                        deviceFound(device);

                if (cancellationRequested != null && cancellationRequested()) break;
                if (DateTime.UtcNow >= deadline) break;
                Thread.Sleep(20);
            }

            // Manual endpoints remain available after a refresh; a real I-Am response
            // wins over the stored manual endpoint for the same Device ID.
            RestoreManualDevices();
            return new List<BacNetRemoteDeviceInfo>(DiscoveredDevices);
        }

        public void ReadDeviceMetadata(BacNetRemoteDeviceInfo device, int timeoutMs)
        {
            if (device == null) throw new ArgumentNullException("device");
            string objectId = "DEV:" + device.InstanceNumber.ToString(CultureInfo.InvariantCulture);
            int effectiveTimeout = timeoutMs < 100 ? 1000 : timeoutMs;
            try
            {
                device.ObjectName = ReadProperty(device.InstanceNumber, objectId,
                    BacNetEnums.BACNET_PROPERTY_ID.PROP_OBJECT_NAME, effectiveTimeout);
            }
            catch { device.ObjectName = "(okunamadı)"; }
            try
            {
                device.ModelName = ReadProperty(device.InstanceNumber, objectId,
                    BacNetEnums.BACNET_PROPERTY_ID.PROP_MODEL_NAME, effectiveTimeout);
            }
            catch { device.ModelName = "(okunamadı)"; }
        }

        public static string GetVendorName(uint vendorId)
        {
            switch (vendorId)
            {
                case 0: return "ASHRAE";
                case 1: return "NIST";
                case 2: return "The Trane Company";
                case 3: return "Daikin Applied Americas";
                case 4: return "PolarSoft";
                case 5: return "Johnson Controls, Inc.";
                case 6: return "ABB";
                case 7:
                case 9: return "Siemens Schweiz AG";
                case 8: return "Delta Controls";
                case 10: return "Schneider Electric";
                case 11: return "TAC";
                case 12: return "Orion Analysis Corporation";
                case 335: return "Schneider Electric";
                default: return "Bilinmeyen üretici";
            }
        }

        public BacNetProperty ReadPropertyRaw(uint deviceId, string objectTypeAndInstance,
            BacNetEnums.BACNET_PROPERTY_ID propertyId, int timeoutMs)
        {
            if (!IsConnected) throw new InvalidOperationException("BACnet/IP bağlantısı yok.");
            if (timeoutMs < 100) timeoutMs = 2000;

            lock (BacNetDevice.Instance.Remote)
            {
                if (!BacNetDevice.Instance.Remote.Exists(d => d.InstanceNumber == deviceId))
                    throw new InvalidOperationException("Cihaz keşfedilmedi. Önce Who-Is çalıştırın.");
            }

            try
            {
                return BacNetDevice.Instance.Services.Confirmed.ReadProperty(
                    deviceId.ToString(CultureInfo.InvariantCulture) + "." + objectTypeAndInstance,
                    propertyId, timeoutMs);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("ReadProperty " + objectTypeAndInstance + " / " +
                    propertyId + " başarısız: " + ex.Message, ex);
            }
        }

        public string ReadProperty(uint deviceId, string objectTypeAndInstance,
            BacNetEnums.BACNET_PROPERTY_ID propertyId, int timeoutMs)
        {
            BacNetProperty property = ReadPropertyRaw(deviceId, objectTypeAndInstance, propertyId, timeoutMs);
            if (property == null || property.Values == null || property.Values.Count == 0)
                return "(değer yok)";

            StringBuilder sb = new StringBuilder();
            foreach (object value in property.Values)
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(FormatValue(value));
            }
            return sb.ToString();
        }

        public static bool CanWriteProperty(BacNetEnums.BACNET_OBJECT_TYPE objectType,
            BacNetEnums.BACNET_PROPERTY_ID propertyId)
        {
            if (propertyId == BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE)
            {
                return objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_VALUE ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_VALUE ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_VALUE;
            }

            if (propertyId == BacNetEnums.BACNET_PROPERTY_ID.PROP_OUT_OF_SERVICE)
            {
                return objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_INPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_VALUE ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_INPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_VALUE ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_INPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_OUTPUT ||
                       objectType == BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_VALUE;
            }

            return false;
        }

        public string WriteProperty(uint deviceId, string objectTypeAndInstance,
            BacNetEnums.BACNET_PROPERTY_ID propertyId, object value, int timeoutMs)
        {
            if (!IsConnected) throw new InvalidOperationException("BACnet/IP bağlantısı yok.");
            BacNetObject obj = new BacNetObject(objectTypeAndInstance);
            if (!CanWriteProperty(obj.ObjectType, propertyId))
                throw new InvalidOperationException("Bu nesne türünde bu özellik güvenli yazma listesinde değil.");

            ArrayList values = new ArrayList();
            values.Add(value);
            string result = BacNetDevice.Instance.Services.Confirmed.WritePropertySync(
                deviceId, obj, propertyId, values, timeoutMs);
            return result;
        }

        public static object CreateWritableValue(object currentValue, string text)
        {
            if (currentValue is BacNetReal)
            {
                float value;
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                    !float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                    throw new FormatException("Geçerli bir sayısal değer girin.");
                return new BacNetReal(value);
            }

            if (currentValue is BacNetUInt)
            {
                uint value;
                if (!uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    throw new FormatException("0 veya daha büyük tam sayı girin.");
                return new BacNetUInt(value);
            }

            if (currentValue is BacNetInt)
            {
                int value;
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    throw new FormatException("Geçerli bir tam sayı girin.");
                return new BacNetInt(value);
            }

            if (currentValue is BacNetBool)
            {
                string value = (text ?? "").Trim().ToLowerInvariant();
                if (value == "true" || value == "1" || value == "on" || value == "acik" || value == "açık")
                    return new BacNetBool { Value = true };
                if (value == "false" || value == "0" || value == "off" || value == "kapali" || value == "kapalı")
                    return new BacNetBool { Value = false };
                throw new FormatException("Boolean değer için True/False veya 1/0 girin.");
            }

            if (currentValue is BacNetEnumeration)
            {
                uint value;
                if (!uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    throw new FormatException("Enum değerini sayısal olarak girin.");
                return new BacNetEnumeration(value);
            }

            if (currentValue is BacNetString)
                return new BacNetString(text ?? "");

            throw new InvalidOperationException("Bu BACnet veri tipi için düzenleyici tanımlı değil.");
        }

        public static string FormatValue(object value)
        {
            if (value == null) return "null";
            BacNetObject bacnetObject = value as BacNetObject;
            if (bacnetObject != null)
                return bacnetObject.ObjectType.ToString() + ":" + bacnetObject.ObjectId.ToString(CultureInfo.InvariantCulture);
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        public void Dispose()
        {
            Close();
        }
    }
}