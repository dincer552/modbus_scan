using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ModbusScan
{
    /// <summary>
    /// Tek bir commissioning/test kaydı.
    /// </summary>
    public class CommissioningTest
    {
        public int Number { get; set; }
        public string TestName { get; set; }
        public string Method { get; set; }
        public string Expected { get; set; }
        public string Result { get; set; }
        public bool Passed { get; set; }
        public DateTime Timestamp { get; set; }

        public CommissioningTest()
        {
            Timestamp = DateTime.Now;
        }
    }

    /// <summary>
    /// Commissioning ve test kayıtlarını tutar, dosyaya yazar.
    /// </summary>
    public static class CommissioningRecorder
    {
        private static readonly List<CommissioningTest> _tests = new List<CommissioningTest>();
        private static string _recordPath;

        public static void Initialize(string path)
        {
            _recordPath = path;
        }

        public static void AddTest(int number, string name, string method, string expected,
                                   string result, bool passed)
        {
            _tests.Add(new CommissioningTest
            {
                Number = number,
                TestName = name,
                Method = method,
                Expected = expected,
                Result = result,
                Passed = passed
            });
        }

        public static void Clear()
        {
            _tests.Clear();
        }

        public static List<CommissioningTest> Tests
        {
            get { return _tests; }
        }

        public static void Save()
        {
            if (_recordPath == null) return;
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# Commissioning and Test Record");
                sb.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine();
                sb.AppendLine("| # | Test | Method | Expected | Result | Pass |");
                sb.AppendLine("|---|------|--------|----------|--------|------|");
                foreach (var t in _tests)
                {
                    sb.AppendFormat("| {0} | {1} | {2} | {3} | {4} | {5} |",
                        t.Number, t.TestName, t.Method, t.Expected, t.Result, t.Passed ? "✅" : "❌");
                    sb.AppendLine();
                }
                File.WriteAllText(_recordPath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                // Dosya yazılamazsa sessizce devam et
            }
        }
    }
}
