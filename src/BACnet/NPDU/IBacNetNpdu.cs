using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ModbusScan.BACnet.NPDU
{
    public interface IBacNetNpdu
    {
        byte[] GetBytes();
    }
}
