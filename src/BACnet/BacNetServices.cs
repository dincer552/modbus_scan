using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using ModbusScan.BACnet.APDU;
using ModbusScan.BACnet.NPDU;
using ModbusScan.BACnet.Network;
using ModbusScan.BACnet.Services;
using ModbusScan.BACnet.Services.Acknowledgement;
using ModbusScan.BACnet.Services.Confirmed;
using ModbusScan.BACnet.Services.Unconfirmed;

namespace ModbusScan.BACnet
{
    public class BacNetServices
    {
        public ConfirmedServices Confirmed { get; private set; }
        public UnconfirmedServices Unconfirmed { get; private set; }
        public AckServices Acknowledgement { get; private set; }

        public BacNetServices()
        {
            Initialize();
        }

        private void Initialize()
        {
            Confirmed = new ConfirmedServices();
            Unconfirmed = new UnconfirmedServices();
            Acknowledgement = new AckServices();
        }       

        internal void Execute(IBacNetNpdu npdu, IBacNetApdu apdu, IPEndPoint endPoint = null, int timeOut = 0)
        {
            byte[] _npdu = npdu.GetBytes();
            byte[] _apdu = apdu.GetBytes();

            List<byte> bacNetMessage = new List<byte>();
            bacNetMessage.AddRange(_npdu);
            bacNetMessage.AddRange(_apdu);
            if (bacNetMessage.Count > UInt16.MaxValue)
                throw new InvalidOperationException("BACnet/IP BVLC mesajı 65535 baytı aşıyor.");
            bacNetMessage[2] = (byte)(bacNetMessage.Count >> 8);
            bacNetMessage[3] = (byte)(bacNetMessage.Count & 0xFF);

            if (BacNetDevice.Instance.Network == null)
                throw new InvalidOperationException("BACnet/IP taşıma katmanı bağlı değil.");
            BacNetDevice.Instance.Network.Send(bacNetMessage.ToArray(), endPoint);
        }
    }
}
