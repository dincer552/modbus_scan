using System;
using System.Collections;
using System.Net;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Network;
using ModbusScan.BACnet.NPDU;
using ModbusScan.BACnet.Services.Confirmed;
using ModbusScan.BACnet.Services.Unconfirmed;
using ModbusScan.BACnet.Types;

namespace ModbusScan
{
    internal static class BacNetSelfTest
    {
        private sealed class CaptureNetwork : IBacNetNetwork
        {
            public byte[] LastMessage;
            public IPEndPoint LastEndpoint;

            public void Send(byte[] message, IPEndPoint endPoint)
            {
                LastMessage = message;
                LastEndpoint = endPoint;
            }
        }

        private static int _count;

        private static void Assert(bool condition, string name)
        {
            if (!condition)
                throw new Exception("FAIL: " + name);
            _count++;
            Console.WriteLine("OK: " + name);
        }

        private static void TestBvlcLength()
        {
            CaptureNetwork capture = new CaptureNetwork();
            BacNetDevice.Instance.Network = capture;

            BacNetIpNpdu npdu = new BacNetIpNpdu();
            npdu.Destination = new BacNetAddress
            {
                Network = ByteConverter.GetBytes((ushort)65535)
            };
            BacNetDevice.Instance.Services.Execute(npdu, new WhoIs());

            Assert(capture.LastMessage != null && capture.LastMessage.Length > 6,
                "BACnet/IP paket üretildi");
            int declaredLength = (capture.LastMessage[2] << 8) | capture.LastMessage[3];
            Assert(declaredLength == capture.LastMessage.Length,
                "BVLC 16-bit uzunluk alanı paket uzunluğuyla aynı");
            Assert(capture.LastMessage[0] == BacNetEnums.BACNET_BVLC_TYPE_BIP,
                "BVLC type alanı 0x81");

            BacNetDevice.Instance.Network = null;
        }

        private static void TestBooleanWriteEncoding()
        {
            WriteProperty writeTrue = new WriteProperty(
                new BacNetObject("BO:1"),
                BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE,
                new ArrayList { new BacNetBool { Value = true } });

            WriteProperty writeFalse = new WriteProperty(
                new BacNetObject("BO:1"),
                BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE,
                new ArrayList { new BacNetBool { Value = false } });

            byte[] trueBytes = writeTrue.GetBytes();
            byte[] falseBytes = writeFalse.GetBytes();

            Assert(trueBytes.Length >= 4 && falseBytes.Length >= 4,
                "Boolean WriteProperty paketleri oluşturuldu");
            Assert(trueBytes[trueBytes.Length - 4] == 0x11,
                "TRUE application BOOLEAN tag LVT=1");
            Assert(falseBytes[falseBytes.Length - 4] == 0x10,
                "FALSE application BOOLEAN tag LVT=0");
            Assert(trueBytes[trueBytes.Length - 3] == 0x4F &&
                   falseBytes[falseBytes.Length - 3] == 0x4F,
                "Boolean WriteProperty closing tag doğru");
        }

        private static void TestWriteSafetyAndTypes()
        {
            Assert(BacNetIpClient.CanWriteProperty(
                BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_OUTPUT,
                BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE),
                "Binary Output Present Value yazılabilir");

            Assert(!BacNetIpClient.CanWriteProperty(
                BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_INPUT,
                BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE),
                "Binary Input Present Value salt okunur");

            BacNetReal real = BacNetIpClient.CreateWritableValue(
                new BacNetReal(0), "-12.5") as BacNetReal;
            Assert(real != null && Math.Abs(real.Value + 12.5f) < 0.001f,
                "Float Present Value girişi ayrıştırıldı");

            BacNetBool boolean = BacNetIpClient.CreateWritableValue(
                new BacNetBool { Value = false }, "ON") as BacNetBool;
            Assert(boolean != null && boolean.Value,
                "Boolean Out Of Service girişi ayrıştırıldı");
        }

        private static void TestSignedIntegerLength()
        {
            Assert(new BacNetInt(-1).GetLength() == 1,
                "Signed integer -1 için 1 bayt");
            Assert(new BacNetInt(-30000).GetLength() == 2,
                "Signed integer -30000 için 2 bayt");
            Assert(new BacNetInt(-900000).GetLength() == 3,
                "Signed integer -900000 için 3 bayt");
        }

        private static void TestWhoIsEncoding()
        {
            WhoIs request = new WhoIs(0, 4194303);
            Assert(request.LowLimit != null && request.LowLimit.Value == 0,
                "Who-Is low limit 0 kodlanıyor");
            Assert(request.HighLimit != null && request.HighLimit.Value == 4194303,
                "Who-Is high limit 22-bit üst sınıra kadar kodlanıyor");
            byte[] bytes = request.GetBytes();
            Assert(bytes.Length >= 8 && bytes[bytes.Length - 3] == 0x3F &&
                bytes[bytes.Length - 2] == 0xFF && bytes[bytes.Length - 1] == 0xFF,
                "Who-Is 22-bit üst sınırı üç bayt big-endian kodluyor");
        }

        private static void TestWhoIsRange()
        {
            BacNetIpClient.ValidateWhoIsRange(0, 4194303);
            Assert(true, "BACnet 22-bit Device ID aralığı kabul ediliyor");

            bool rejected = false;
            try { BacNetIpClient.ValidateWhoIsRange(4194304, 4194304); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "BACnet Device ID üst sınırı reddediliyor");

            rejected = false;
            try { BacNetIpClient.ValidateWhoIsRange(100, 99); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "Who-Is aralığında başlangıç bitişi aşamıyor");
        }

        private static void TestManualDeviceAddress()
        {
            BacNetRemoteDevice remote = BacNetIpClient.CreateManualRemoteDevice(
                123456, IPAddress.Parse("192.168.10.22"), 47809);

            Assert(remote.InstanceNumber == 123456,
                "Manuel cihaz Device ID kaydı");
            Assert(remote.EndPoint.Address.Equals(IPAddress.Parse("192.168.10.22")) &&
                   remote.EndPoint.Port == 47809,
                "Manuel cihaz uzak IPv4/UDP endpoint");
            Assert(remote.BacAddress != null && remote.BacAddress.Network != null &&
                   remote.BacAddress.Network.Length == 2 &&
                   remote.BacAddress.Network[0] == 0 && remote.BacAddress.Network[1] == 0,
                "Manuel BACnet/IP hedefi yerel BACnet ağında adresleniyor");
            Assert(remote.BacAddress.Address != null && remote.BacAddress.Address.Length == 6 &&
                   remote.BacAddress.Address[0] == 192 && remote.BacAddress.Address[1] == 168 &&
                   remote.BacAddress.Address[2] == 10 && remote.BacAddress.Address[3] == 22 &&
                   remote.BacAddress.Address[4] == 0xBA && remote.BacAddress.Address[5] == 0xC1,
                "Manuel BACnet MAC alanı IPv4 + UDP port big-endian biçiminde kuruluyor");

            bool rejected = false;
            try { BacNetIpClient.CreateManualRemoteDevice(4194304, IPAddress.Parse("192.168.1.10"), 47808); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "Manuel Device ID 22-bit aralık dışında reddediliyor");

            rejected = false;
            try { BacNetIpClient.CreateManualRemoteDevice(1, IPAddress.Parse("192.168.1.10"), 0); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Assert(rejected, "Manuel uzak UDP portu geçersizse reddediliyor");
        }

        private static void TestVendorCatalog()
        {
            Assert(BacNetIpClient.GetVendorName(7) == "Siemens Schweiz AG",
                "Vendor ID 7 Siemens olarak çözülüyor");
            Assert(BacNetIpClient.GetVendorName(10) == "Schneider Electric",
                "Vendor ID 10 Schneider Electric olarak çözülüyor");
            Assert(BacNetIpClient.GetVendorName(335) == "Schneider Electric",
                "Vendor ID 335 Schneider Electric olarak çözülüyor");
            Assert(BacNetIpClient.GetVendorName(65000) == "Bilinmeyen üretici",
                "Bilinmeyen Vendor ID güvenli varsayılanla gösteriliyor");
        }

        private static void TestReadTimeout()
        {
            BacNetDevice.Instance.Waiter = 123;
            bool timedOut = false;
            try
            {
                BacNetDevice.Instance.Services.Confirmed.WaitForResponce(123, 20);
            }
            catch (TimeoutException)
            {
                timedOut = true;
            }
            finally
            {
                BacNetDevice.Instance.Waiter = null;
            }
            Assert(timedOut, "ReadProperty cevapsız kaldığında timeout oluşuyor");
        }

        private static int Main()
        {
            NLogBootstrap.Initialize();
            try
            {
                TestBvlcLength();
                TestBooleanWriteEncoding();
                TestWriteSafetyAndTypes();
                TestSignedIntegerLength();
                TestWhoIsRange();
                TestWhoIsEncoding();
                TestManualDeviceAddress();
                TestVendorCatalog();
                TestReadTimeout();
                Console.WriteLine();
                Console.WriteLine("BACnet SelfTest: " + _count + " kontrol başarılı.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}