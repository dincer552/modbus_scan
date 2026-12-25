using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ModbusScan
{
    /// <summary>
    /// Shared KEY=VALUE store for %APPDATA%\ModbusScan\settings.txt. Each window
    /// writes only its own keys and leaves foreign keys untouched, so the main
    /// window and the BACnet window can persist into the same file independently.
    /// </summary>
    internal static class SettingsStore
    {
        public static string GetPath()
        {
            string over = Environment.GetEnvironmentVariable("MODBUSSCAN_SETTINGS");
            if (over != null && over.Trim().Length > 0) return over;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScan");
            return Path.Combine(dir, "settings.txt");
        }

        public static Dictionary<string, string> ReadAll()
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = GetPath();
                if (!File.Exists(path)) return values;
                foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false)))
                {
                    string[] parts = line.Split(new char[] { '=' }, 2);
                    if (parts.Length != 2) continue;
                    values[parts[0].Trim()] = parts[1].Trim();
                }
            }
            catch (Exception) { }
            return values;
        }

        public static string Get(Dictionary<string, string> values, string key, string fallback)
        {
            string val;
            return values.TryGetValue(key, out val) && val.Length > 0 ? val : fallback;
        }

        public static void MergeUpdate(Dictionary<string, string> updates)
        {
            try
            {
                string path = GetPath();
                List<string> lines = new List<string>();
                HashSet<string> written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false)))
                    {
                        string[] parts = line.Split(new char[] { '=' }, 2);
                        if (parts.Length != 2) continue;
                        string key = parts[0].Trim();
                        string val;
                        if (!updates.TryGetValue(key, out val))
                        {
                            lines.Add(line);
                            continue;
                        }
                        if (written.Add(key))
                            lines.Add(key + "=" + val);
                    }
                }

                foreach (KeyValuePair<string, string> kv in updates)
                    if (written.Add(kv.Key))
                        lines.Add(kv.Key + "=" + kv.Value);

                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }
}
