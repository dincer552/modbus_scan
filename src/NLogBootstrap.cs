using System;
using System.IO;
using System.Reflection;

namespace ModbusScan
{
    /// <summary>
    /// Loads the bundled NLog dependency from the executable itself.
    /// This keeps the Windows app and BACnet self-test deployable as single files.
    /// </summary>
    internal static class NLogBootstrap
    {
        private static bool _initialized;

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveBundledNLog;
        }

        private static Assembly ResolveBundledNLog(object sender, ResolveEventArgs args)
        {
            AssemblyName requested;
            try { requested = new AssemblyName(args.Name); }
            catch { return null; }

            if (!String.Equals(requested.Name, "NLog", StringComparison.OrdinalIgnoreCase))
                return null;

            Assembly host = typeof(NLogBootstrap).Assembly;
            using (Stream stream = host.GetManifestResourceStream("NLog.dll"))
            {
                if (stream == null) return null;
                byte[] bytes = new byte[stream.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read <= 0) throw new EndOfStreamException("Bundled NLog resource is incomplete.");
                    offset += read;
                }
                return Assembly.Load(bytes);
            }
        }
    }
}