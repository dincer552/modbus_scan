using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.39.1")]
[assembly: AssemblyFileVersion("0.39.1")]
[assembly: AssemblyTitle("Modbus Test")]
[assembly: AssemblyProduct("ModbusScan")]
[assembly: AssemblyInformationalVersion("0.39.1")]

namespace ModbusScan
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            NLogBootstrap.Initialize();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
