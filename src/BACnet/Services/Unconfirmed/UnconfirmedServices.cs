using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ModbusScan.BACnet.APDU;
using ModbusScan.BACnet.NPDU;
using ModbusScan.BACnet.Types;

namespace ModbusScan.BACnet.Services.Unconfirmed
{
    public class UnconfirmedServices
    {
        public void WhoIs(uint startAddress = 0, uint endAddress = 4194303, int timeOut = 1000)
        {
            var apdu = new WhoIs(startAddress, endAddress);
            var npdu = new BacNetIpNpdu();
            // Broadcast frames use BVLC function 0x0B with NO destination field;
            // the IP broadcast address carries the "who is out there" scope.
            npdu.Function = BacNetEnums.BACNET_BVLC_FUNCTION.BVLC_ORIGINAL_BROADCAST_NPDU;

            BacNetDevice.Instance.Services.Execute(npdu, apdu);
            //WaitForResponce();
        }

        public void IAm()
        {
            var apdu = new IAm();
            apdu.deviceObject = new BacNetObject {ObjectId = BacNetDevice.Instance.DeviceId, ObjectType = BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_DEVICE};
            apdu.MaxApduLength = new BacNetUInt {Value = 480};
            apdu.SegmentationSupported = BacNetEnums.BACNET_SEGMENTATION.SEGMENTATION_NONE;
            apdu.VendorId = new BacNetUInt { Value = 500 };

            var npdu = new BacNetIpNpdu();
            npdu.Source = new BacNetAddress { Address = ByteConverter.GetBytes(BacNetDevice.Instance.DeviceId), Network = ByteConverter.GetBytes((ushort)60001), HopCount = 255};

            BacNetDevice.Instance.Services.Execute(npdu, apdu);
        }
    }
}
