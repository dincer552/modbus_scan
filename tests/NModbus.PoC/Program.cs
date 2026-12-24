using System;
using System.Net.Sockets;
using NModbus;
using ModbusScan;

namespace ModbusScan.PoC
{
    /// <summary>
    /// NModbus 3.x degerlendirme kaniti: kendi Modbus TCP slave simulatomuze karsi
    /// NModbus istemcisiyle FC03/FC06/FC16 okuyup yazar. CI'da ayri bir adimda kosar.
    /// </summary>
    internal static class Program
    {
        private static int _failures;

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) Console.WriteLine("GECTI  " + name);
            else { _failures++; Console.WriteLine("KALDI  " + name + " -> " + detail); }
        }

        private static int Main()
        {
            using (ModbusSlaveSimulator sim = new ModbusSlaveSimulator())
            {
                sim.Start(0, 1);
                sim.HoldingRegisters[7] = 4321;
                using (TcpClient tcp = new TcpClient("127.0.0.1", sim.Port))
                {
                    tcp.ReceiveTimeout = 3000;
                    tcp.SendTimeout = 3000;
                    IModbusFactory factory = new ModbusFactory();
                    IModbusMaster master = factory.CreateMaster(tcp);

                    ushort[] read = master.ReadHoldingRegisters(1, 7, 1);
                    Check("NModbus FC03 okuma", read.Length == 1 && read[0] == 4321,
                        "len=" + read.Length + " v=" + (read.Length > 0 ? read[0].ToString() : "-"));

                    master.WriteSingleRegister(1, 5, 1234);
                    Check("NModbus FC06 yazma -> simulator", sim.HoldingRegisters[5] == 1234,
                        "reg5=" + sim.HoldingRegisters[5]);

                    master.WriteMultipleRegisters(1, 10, new ushort[] { 0x1122, 0x3344 });
                    Check("NModbus FC16 yazma -> simulator",
                        sim.HoldingRegisters[10] == 0x1122 && sim.HoldingRegisters[11] == 0x3344,
                        "reg10=0x" + sim.HoldingRegisters[10].ToString("X4"));

                    bool[] coils = master.ReadCoils(1, 20, 4);
                    Check("NModbus FC01 okuma", coils.Length == 4, "len=" + coils.Length);

                    master.WriteSingleCoil(1, 20, true);
                    Check("NModbus FC05 yazma -> simulator", sim.Coils[20], "coil20 kapali");

                    try
                    {
                        master.ReadHoldingRegisters(1, 65535, 2);
                        Check("NModbus exception 02", false, "istisna yok");
                    }
                    catch (SlaveException ex)
                    {
                        Check("NModbus exception 02", ex.SlaveExceptionCode == 2, "kod=" + ex.SlaveExceptionCode);
                    }
                }
            }
            Console.WriteLine(_failures == 0 ? "NModbus PoC: TUM KONTROLLER GECTI" : "NModbus PoC: " + _failures + " HATA");
            return _failures == 0 ? 0 : 1;
        }
    }
}
