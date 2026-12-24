using System.Net;

namespace ModbusScan.BACnet.Network
{
    public interface IBacNetNetwork
    {
        void Send(byte[] message, IPEndPoint endPoint);
    }
}
