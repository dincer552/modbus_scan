using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ModbusScan.BACnet.APDU
{
    public interface IBacNetApdu
    {
        byte[] GetBytes();
    }
}
