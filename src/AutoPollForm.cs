using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>
    /// Otomatik poll penceresi: periyodik okuma, canli tablo, basit trend grafigi,
    /// CSV disa aktarma ve istege bagli dosyaya log yazma. PollEngine cakismasiz
    /// tek arka plan is parcacigi kullanir; UI guncellemeleri Invoke ile yapilir.
    /// </summary>
    public class AutoPollForm : Form
    {
        private sealed class PollRow
        {
            public int Index;
            public int PduAddress;
            public string Address;
            public string Value;
            public string Hex;
            public string Error;
            public double? Numeric;
        }

        private readonly Func<CancellationToken, RegisterRead> _read;
        private readonly byte _fc;
        private readonly int _startAddress;
        private readonly int _quantity;
        private readonly int _decodeType;
        private readonly WordOrder _order;
        private readonly bool _convention;
        private readonly Action _onStopped;
        private readonly Action<string> _log;

        private TextBox txtInterval, txtMaxErrors, txtFileLog;
        private CheckBox chkFileLog;
        private Button btnStart, btnStop, btnBrowse, btnExport, btnClear, btnClose;
        private Label lblStatus, lblTrendInfo;
        private DataGridView grid;
        private TrendPanel trend;

        private CancellationTokenSource _cts;
        private PollEngine _engine;
        private readonly object _writerLock = new object();
        private StreamWriter _writer;
        private bool _closing;

        private readonly List<string> _historyLines = new List<string>();
        private const int MaxHistoryLines = 5000;
        private const int TrendPoints = 120;
        private readonly Dictionary<int, List<double>> _series = new Dictionary<int, List<double>>();
        private int _selectedIndex = 0;

        public CancellationToken CancelToken
        {
            get
            {
                CancellationTokenSource cts = _cts;
                return cts == null ? CancellationToken.None : cts.Token;
            }
        }

        public bool IsRunning
        {
            get { return _engine != null && _engine.IsRunning; }
        }

        public AutoPollForm(Func<CancellationToken, RegisterRead> read, byte fc, int startAddress,
                            int quantity, int decodeType, WordOrder order, bool convention,
                            Action onStopped, Action<string> log)
        {
            _read = read;
            _fc = fc;
            _startAddress = startAddress;
            _quantity = quantity;
            _decodeType = decodeType;
            _order = order;
            _convention = convention;
            _onStopped = onStopped;
            _log = log;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
            UpdateTrendInfo();
        }

        private void BuildUi()
        {
            Text = "Otomatik Poll — FC" + _fc.ToString("D2") + " @" + _startAddress + " x" + _quantity;
            ClientSize = new Size(820, 560);
            MinimumSize = new Size(820, 500);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);
            ShowInTaskbar = false;

            Label l1 = MakeLabel("Aralık (ms)", 10, 14);
            txtInterval = MakeBox("1000", 78, 10, 56);
            Label l2 = MakeLabel("Ardışık hata sınırı", 144, 14);
            txtMaxErrors = MakeBox("5", 250, 10, 40);

            btnStart = new Button();
            btnStart.Text = "Başlat";
            btnStart.SetBounds(302, 8, 72, 26);
            btnStart.Click += OnStart;

            btnStop = new Button();
            btnStop.Text = "Durdur";
            btnStop.SetBounds(380, 8, 72, 26);
            btnStop.Enabled = false;
            btnStop.Click += OnStop;

            lblStatus = new Label();
            lblStatus.SetBounds(462, 12, 348, 18);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Durduruldu. Başlat'a basın.";
            lblStatus.AutoEllipsis = true;

            chkFileLog = new CheckBox();
            chkFileLog.Text = "Dosyaya logla:";
            chkFileLog.SetBounds(10, 43, 90, 20);

            txtFileLog = new TextBox();
            txtFileLog.SetBounds(104, 41, 506, 22);
            txtFileLog.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            btnBrowse = new Button();
            btnBrowse.Text = "…";
            btnBrowse.SetBounds(614, 39, 32, 25);
            btnBrowse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBrowse.Click += OnBrowse;

            btnExport = new Button();
            btnExport.Text = "CSV kaydet";
            btnExport.SetBounds(652, 39, 86, 25);
            btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnExport.Click += OnExport;

            btnClear = new Button();
            btnClear.Text = "Temizle";
            btnClear.SetBounds(744, 39, 66, 25);
            btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClear.Click += OnClear;

            grid = new DataGridView();
            grid.SetBounds(10, 74, 800, 192);
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.BackgroundColor = Color.White;
            grid.Font = new Font("Consolas", 9f);
            grid.Columns.Add(Col("pIndex", "#", 34, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("pAddress", "Adres", 80, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("pValue", "Değer", 150, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("pHex", "Ham HEX", 130, DataGridViewAutoSizeColumnMode.None));
            DataGridViewTextBoxColumn errCol = Col("pError", "Hata", 360, DataGridViewAutoSizeColumnMode.Fill);
            grid.Columns.Add(errCol);
            grid.SelectionChanged += delegate { SyncSelectedFromGrid(); };

            lblTrendInfo = new Label();
            lblTrendInfo.SetBounds(10, 470, 800, 18);
            lblTrendInfo.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblTrendInfo.ForeColor = UiTheme.MutedFore;

            trend = new TrendPanel();
            trend.SetBounds(10, 272, 800, 194);
            trend.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(734, 496, 76, 26);
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            btnClose.Click += delegate { Close(); };

            Controls.AddRange(new Control[] {
                l1, txtInterval, l2, txtMaxErrors, btnStart, btnStop, lblStatus,
                chkFileLog, txtFileLog, btnBrowse, btnExport, btnClear,
                grid, trend, lblTrendInfo, btnClose
            });
            FormClosing += OnFormClosing;
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 200, 18);
            return l;
        }

        private static TextBox MakeBox(string text, int x, int y, int width)
        {
            TextBox t = new TextBox();
            t.Text = text;
            t.SetBounds(x, y, width, 22);
            return t;
        }

        private static DataGridViewTextBoxColumn Col(string name, string header, int width, DataGridViewAutoSizeColumnMode mode)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.HeaderText = header;
            c.Width = width;
            c.AutoSizeMode = mode;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV log (*.csv)|*.csv|Log dosyası (*.log;*.txt)|*.log;*.txt|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_poll_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                dlg.OverwritePrompt = false;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                txtFileLog.Text = dlg.FileName;
                chkFileLog.Checked = true;
            }
        }

        private void OnStart(object sender, EventArgs e)
        {
            if (IsRunning) return;
            int interval, maxErrors;
            if (!int.TryParse(txtInterval.Text.Trim(), out interval) || interval < 50 || interval > 3600000)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Aralık 50..3600000 ms olmalı.";
                return;
            }
            if (!int.TryParse(txtMaxErrors.Text.Trim(), out maxErrors) || maxErrors < 0 || maxErrors > 1000)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Hata sınırı 0..1000 olmalı (0 = sınırsız).";
                return;
            }
            if (chkFileLog.Checked)
            {
                string path = txtFileLog.Text.Trim();
                if (path.Length == 0)
                {
                    lblStatus.ForeColor = UiTheme.ErrorFore;
                    lblStatus.Text = "Log dosyası yolu seçin veya onay kutusunu kapatın.";
                    return;
                }
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    bool isNew = !File.Exists(path) || new FileInfo(path).Length == 0;
                    StreamWriter w = new StreamWriter(path, true, new UTF8Encoding(isNew));
                    w.AutoFlush = true;
                    if (isNew) w.WriteLine("Zaman,Tur,Adres,PDU_Adres,Deger,Ham_Hex,Hata");
                    lock (_writerLock) { if (_writer != null) _writer.Dispose(); _writer = w; }
                }
                catch (Exception ex)
                {
                    lblStatus.ForeColor = UiTheme.ErrorFore;
                    lblStatus.Text = "Log dosyası açılamadı: " + ex.Message;
                    return;
                }
            }

            _cts = new CancellationTokenSource();
            PollEngine engine = new PollEngine(delegate() { return _read(_cts.Token); }, interval, maxErrors);
            engine.Polled += delegate(PollResult result) { OnPolled(result); };
            engine.Stopped += delegate(string reason) { OnEngineStopped(reason); };
            _engine = engine;
            if (!engine.Start())
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Poll zaten çalışıyor.";
                CloseWriter();
                return;
            }
            btnStart.Enabled = false;
            btnStop.Enabled = true;
            txtInterval.Enabled = false;
            txtMaxErrors.Enabled = false;
            chkFileLog.Enabled = false;
            txtFileLog.Enabled = false;
            btnBrowse.Enabled = false;
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Poll başladı: " + interval + " ms aralık, hata sınırı " + maxErrors + ".";
            if (_log != null) _log("Oto Poll başladı: FC" + _fc.ToString("D2") + " @" + _startAddress + " x" + _quantity + ", " + interval + " ms");
        }

        private void OnStop(object sender, EventArgs e)
        {
            PollEngine engine = _engine;
            if (engine == null || !engine.IsRunning) return;
            btnStop.Enabled = false;
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Durduruluyor...";
            CancellationTokenSource cts = _cts;
            if (cts != null)
            {
                try { cts.Cancel(); }
                catch (Exception) { }
            }
            engine.Stop();
        }

        private void OnPolled(PollResult result)
        {
            if (_closing || IsDisposed) return;
            List<PollRow> rows = new List<PollRow>();
            List<string> csvLines = new List<string>();
            string ts = result.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            RegisterRead read = result.Read;
            if (read != null && read.Data != null)
            {
                for (int i = 0; i < _quantity; i++)
                {
                    PollRow row = new PollRow();
                    row.Index = i;
                    row.PduAddress = _startAddress + i;
                    row.Address = ModbusTcpClient.DisplayAddress(_fc, row.PduAddress, _convention).ToString();
                    bool failed = i < read.Quantity && read.Failed(i);
                    if (failed)
                    {
                        row.Error = (read.ItemErrors != null && i < read.ItemErrors.Length && read.ItemErrors[i] != null)
                            ? read.ItemErrors[i] : "hata";
                    }
                    else
                    {
                        row.Value = CsvExporter.FormatItem(read, i, _decodeType, _order);
                        row.Hex = CsvExporter.RawHexOfItem(read, i);
                        row.Numeric = ParseNumeric(row.Value);
                    }
                    rows.Add(row);
                    csvLines.Add(ts + "," + result.Sequence.ToString(CultureInfo.InvariantCulture) + "," +
                        CsvExporter.Escape(row.Address) + "," + row.PduAddress.ToString(CultureInfo.InvariantCulture) + "," +
                        CsvExporter.Escape(row.Value) + "," + CsvExporter.Escape(row.Hex) + "," +
                        CsvExporter.Escape(row.Error));
                }
            }
            else
            {
                PollRow row = new PollRow();
                row.Index = 0;
                row.PduAddress = _startAddress;
                row.Address = "";
                row.Error = result.Error ?? "okuma sonucu yok";
                rows.Add(row);
                csvLines.Add(ts + "," + result.Sequence.ToString(CultureInfo.InvariantCulture) + ",,,,," +
                    CsvExporter.Escape(row.Error));
            }

            lock (_writerLock)
            {
                if (_writer != null)
                {
                    try
                    {
                        for (int i = 0; i < csvLines.Count; i++) _writer.WriteLine(csvLines[i]);
                    }
                    catch (Exception ex)
                    {
                        try { _writer.Dispose(); } catch (Exception) { }
                        _writer = null;
                        result.Error = (result.Error == null ? "" : result.Error + "; ") + "Log yazılamadı: " + ex.Message;
                    }
                }
            }

            SafeUi(delegate { ApplyResult(result, rows, csvLines); });
        }

        private static double? ParseNumeric(string value)
        {
            double d;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out d)) return d;
            return null;
        }

        private void ApplyResult(PollResult result, List<PollRow> rows, List<string> csvLines)
        {
            if (_closing || IsDisposed) return;
            for (int i = 0; i < csvLines.Count; i++)
            {
                _historyLines.Add(csvLines[i]);
                if (_historyLines.Count > MaxHistoryLines) _historyLines.RemoveRange(0, _historyLines.Count - MaxHistoryLines);
            }

            grid.SuspendLayout();
            grid.Rows.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                PollRow row = rows[i];
                int r = grid.Rows.Add(new object[] {
                    row.Index.ToString(), row.Address, row.Value, row.Hex, row.Error
                });
                if (!string.IsNullOrEmpty(row.Error))
                {
                    grid.Rows[r].DefaultCellStyle.BackColor = Color.MistyRose;
                    grid.Rows[r].DefaultCellStyle.ForeColor = UiTheme.ErrorFore;
                }
                if (row.Numeric.HasValue)
                {
                    List<double> list;
                    if (!_series.TryGetValue(row.Index, out list))
                    {
                        list = new List<double>();
                        _series[row.Index] = list;
                    }
                    list.Add(row.Numeric.Value);
                    if (list.Count > TrendPoints) list.RemoveAt(0);
                }
            }
            grid.ResumeLayout();

            int sel = _selectedIndex;
            if (sel >= grid.Rows.Count) sel = 0;
            if (grid.Rows.Count > 0)
            {
                grid.ClearSelection();
                grid.Rows[sel].Selected = true;
                if (grid.Rows[sel].Cells.Count > 0) grid.CurrentCell = grid.Rows[sel].Cells[0];
                _selectedIndex = sel;
            }
            SyncSelectedFromGrid(sel);

            string status = "Tur #" + result.Sequence + " · " +
                result.Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) +
                " · " + result.ElapsedMilliseconds + " ms";
            int errorRows = 0;
            for (int i = 0; i < rows.Count; i++) if (!string.IsNullOrEmpty(rows[i].Error)) errorRows++;
            if (errorRows > 0) status += " · " + errorRows + " kayıt hatalı";
            if (result.ConsecutiveErrors > 0) status += " · ardışık hata " + result.ConsecutiveErrors;
            if (!string.IsNullOrEmpty(result.Error))
            {
                status += " · " + result.Error;
                lblStatus.ForeColor = UiTheme.ErrorFore;
            }
            else if (errorRows > 0) lblStatus.ForeColor = Color.DarkOrange;
            else lblStatus.ForeColor = UiTheme.OkFore;
            lblStatus.Text = status;
            UpdateTrendInfo();
        }

        private void OnEngineStopped(string reason)
        {
            CloseWriter();
            SafeUi(delegate
            {
                btnStart.Enabled = true;
                btnStop.Enabled = false;
                txtInterval.Enabled = true;
                txtMaxErrors.Enabled = true;
                chkFileLog.Enabled = true;
                txtFileLog.Enabled = true;
                btnBrowse.Enabled = true;
                lblStatus.ForeColor = UiTheme.MutedFore;
                lblStatus.Text = "Durduruldu: " + reason;
                if (_log != null) _log("Oto Poll durdu: " + reason);
            });
            if (_onStopped != null)
            {
                try { _onStopped(); }
                catch (Exception) { }
            }
        }

        private void CloseWriter()
        {
            lock (_writerLock)
            {
                if (_writer != null)
                {
                    try { _writer.Flush(); _writer.Dispose(); }
                    catch (Exception) { }
                    _writer = null;
                }
            }
        }

        private void SyncSelectedFromGrid()
        {
            SyncSelectedFromGrid(grid.CurrentRow == null ? 0 : grid.CurrentRow.Index);
        }

        private void SyncSelectedFromGrid(int fallback)
        {
            int idx = grid.CurrentRow == null ? fallback : grid.CurrentRow.Index;
            if (idx < 0) idx = 0;
            _selectedIndex = idx;
            UpdateTrendInfo();
        }

        private void UpdateTrendInfo()
        {
            if (trend == null || lblTrendInfo == null) return;
            List<double> list;
            if (!_series.TryGetValue(_selectedIndex, out list))
            {
                list = new List<double>();
                _series[_selectedIndex] = list;
            }
            trend.Values = list;
            trend.Title = "Trend — satır #" + _selectedIndex + " (FC" + _fc.ToString("D2") + ", adres " +
                          (_startAddress + _selectedIndex) + ")";
            trend.Invalidate();
            if (list.Count == 0)
            {
                lblTrendInfo.Text = "Trend: seçili satır için henüz sayısal veri yok. Grafikteki değerler son " +
                                    TrendPoints + " turu gösterir.";
            }
            else
            {
                double min = list[0], max = list[0];
                for (int i = 1; i < list.Count; i++)
                {
                    if (list[i] < min) min = list[i];
                    if (list[i] > max) max = list[i];
                }
                lblTrendInfo.Text = "Trend: satır #" + _selectedIndex + " · " + list.Count + " nokta · min " +
                    min.ToString(CultureInfo.InvariantCulture) + " · max " + max.ToString(CultureInfo.InvariantCulture) +
                    " · son " + list[list.Count - 1].ToString(CultureInfo.InvariantCulture);
            }
        }

        private void OnExport(object sender, EventArgs e)
        {
            if (_historyLines.Count == 0)
            {
                MessageBox.Show(this, "Dışa aktarılacak poll geçmişi yok. Önce poll çalıştırın.", "CSV kaydet",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV dosyası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_poll_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("Zaman,Tur,Adres,PDU_Adres,Deger,Ham_Hex,Hata\r\n");
                    for (int i = 0; i < _historyLines.Count; i++) sb.Append(_historyLines[i]).Append("\r\n");
                    CsvExporter.WriteFile(dlg.FileName, sb.ToString());
                    lblTrendInfo.Text = "CSV kaydedildi: " + _historyLines.Count + " satır → " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "CSV kaydedilemedi: " + ex.Message, "CSV kaydet",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnClear(object sender, EventArgs e)
        {
            _historyLines.Clear();
            _series.Clear();
            grid.Rows.Clear();
            UpdateTrendInfo();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _closing = true;
            PollEngine engine = _engine;
            if (engine != null)
            {
                CancellationTokenSource cts = _cts;
                if (cts != null)
                {
                    try { cts.Cancel(); }
                    catch (Exception) { }
                }
                engine.Stop();
                if (engine.IsRunning) engine.WaitForStop(1500);
            }
            CloseWriter();
        }

        private void SafeUi(Action action)
        {
            if (_closing || IsDisposed) return;
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (Exception)
            {
            }
        }

        /// <summary>Basit cizgi grafik: min/max otomatik olcek, son N nokta.</summary>
        private sealed class TrendPanel : Panel
        {
            public List<double> Values = new List<double>();
            public string Title = "Trend";

            public TrendPanel()
            {
                BackColor = Color.White;
                BorderStyle = BorderStyle.FixedSingle;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                Rectangle area = new Rectangle(58, 24, Math.Max(10, Width - 74), Math.Max(10, Height - 44));
                using (Pen border = new Pen(Color.LightGray))
                using (Pen gridPen = new Pen(Color.FromArgb(235, 235, 235)))
                using (Pen line = new Pen(Color.FromArgb(0, 110, 180), 2f))
                using (Brush textBrush = new SolidBrush(Color.DimGray))
                using (Font f = new Font("Segoe UI", 8f))
                {
                    g.DrawRectangle(border, area);
                    g.DrawString(Title, f, Brushes.Black, 8, 5);
                    for (int i = 1; i <= 3; i++)
                    {
                        int y = area.Top + area.Height * i / 4;
                        g.DrawLine(gridPen, area.Left, y, area.Right, y);
                    }
                    if (Values == null || Values.Count == 0)
                    {
                        g.DrawString("Veri bekleniyor...", f, textBrush, area.Left + 10, area.Top + 10);
                        return;
                    }
                    double min = Values[0], max = Values[0];
                    for (int i = 1; i < Values.Count; i++)
                    {
                        if (Values[i] < min) min = Values[i];
                        if (Values[i] > max) max = Values[i];
                    }
                    double span = max - min;
                    if (span < 1e-9) span = 1.0;
                    if (span == 1.0 && max == min)
                    {
                        double pad = Math.Abs(max) * 0.1 + 1.0;
                        min -= pad; max += pad; span = max - min;
                    }
                    else
                    {
                        double pad = span * 0.1;
                        min -= pad; max += pad; span = max - min;
                    }
                    g.DrawString(max.ToString("0.###", CultureInfo.InvariantCulture), f, textBrush, 4, area.Top - 4);
                    g.DrawString(min.ToString("0.###", CultureInfo.InvariantCulture), f, textBrush, 4, area.Bottom - 12);
                    int n = Values.Count;
                    PointF[] pts = new PointF[n];
                    for (int i = 0; i < n; i++)
                    {
                        float x = n == 1 ? area.Left + area.Width / 2f
                                         : area.Left + (float)i * area.Width / (n - 1);
                        float y = area.Bottom - (float)((Values[i] - min) / span) * area.Height;
                        pts[i] = new PointF(x, y);
                    }
                    if (n == 1)
                    {
                        g.DrawEllipse(new Pen(Color.FromArgb(0, 110, 180)), pts[0].X - 3, pts[0].Y - 3, 6, 6);
                    }
                    else
                    {
                        g.DrawLines(line, pts);
                    }
                    g.DrawString("son " + Values[n - 1].ToString("0.###", CultureInfo.InvariantCulture), f,
                        Brushes.Black, area.Right - 70, area.Top + 3);
                }
            }
        }
    }
}
