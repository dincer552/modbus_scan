using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>TCP ag taramasi: IP x port x Unit ID araligi; bulunan cihazlar listelenir.</summary>
    public class TcpScanDialog : Form
    {
        private readonly Action<TcpScanResult> _select;
        private TextBox txtIpStart, txtIpEnd, txtPortStart, txtPortEnd, txtUnitStart, txtUnitEnd, txtTimeout, txtDelay;
        private Button btnStart, btnStop, btnSelect, btnClose;
        private Label lblProgress;
        private DataGridView grid;
        private CancellationTokenSource _cts;
        private Thread _worker;
        private volatile bool _closing;
        private volatile int _foundCount;
        private int _lastPercent = -1;

        public TcpScanDialog(Action<TcpScanResult> select)
        {
            _select = select;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
        }

        private void BuildUi()
        {
            Text = "TCP Cihaz Taraması (IP / Port / Unit ID)";
            ClientSize = new Size(700, 460);
            MinimumSize = new Size(700, 420);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);
            ShowInTaskbar = false;

            int y1 = 12, y2 = 42;
            AddLabel("Başlangıç IP", 12, y1 + 4);
            txtIpStart = AddBox("127.0.0.1", 96, y1, 100);
            AddLabel("Bitiş IP", 204, y1 + 4);
            txtIpEnd = AddBox("127.0.0.1", 260, y1, 100);
            AddLabel("Port", 370, y1 + 4);
            txtPortStart = AddBox("502", 408, y1, 48);
            AddLabel("–", 460, y1 + 4);
            txtPortEnd = AddBox("502", 474, y1, 48);
            Label note = MakeLabel("En fazla 4096 IP, 1024 port", 532, y1 + 4);
            note.SetBounds(532, y1 + 4, 160, 18);
            note.ForeColor = UiTheme.MutedFore;

            AddLabel("Unit ID", 12, y2 + 4);
            txtUnitStart = AddBox("1", 96, y2, 44);
            AddLabel("–", 144, y2 + 4);
            txtUnitEnd = AddBox("247", 160, y2, 44);
            AddLabel("Zaman aşımı ms", 216, y2 + 4);
            txtTimeout = AddBox("200", 308, y2, 50);
            AddLabel("Cihazlar arası bekleme ms", 370, y2 + 4);
            txtDelay = AddBox("0", 510, y2, 46);
            Label note2 = MakeLabel("Her cihazda FC03/04/01/02 @0 denenir", 12, 68);
            note2.SetBounds(12, 68, 400, 18);
            note2.ForeColor = UiTheme.MutedFore;

            btnStart = new Button();
            btnStart.Text = "Taramayı Başlat";
            btnStart.SetBounds(12, 92, 120, 28);
            btnStart.Click += OnStart;

            btnStop = new Button();
            btnStop.Text = "Durdur";
            btnStop.SetBounds(140, 92, 80, 28);
            btnStop.Enabled = false;
            btnStop.Click += OnStop;

            btnSelect = new Button();
            btnSelect.Text = "Seçili cihazı ana pencereye aktar";
            btnSelect.SetBounds(232, 92, 220, 28);
            btnSelect.Enabled = false;
            btnSelect.Click += OnSelect;

            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(608, 92, 80, 28);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += delegate { Close(); };

            lblProgress = new Label();
            lblProgress.SetBounds(12, 126, 676, 18);
            lblProgress.ForeColor = UiTheme.MutedFore;
            lblProgress.Text = "Hazır. Taranacak aralığı girip Başlat'a basın.";

            grid = new DataGridView();
            grid.SetBounds(12, 150, 676, 298);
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
            grid.Columns.Add(Col("tIp", "IP", 140, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("tPort", "Port", 60, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("tUnit", "Unit ID", 70, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("tFc", "Yanıt FC", 80, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("tMs", "Gecikme ms", 90, DataGridViewAutoSizeColumnMode.None));
            DataGridViewTextBoxColumn desc = Col("tDesc", "Cihaz", 220, DataGridViewAutoSizeColumnMode.Fill);
            grid.Columns.Add(desc);
            grid.SelectionChanged += delegate
            {
                btnSelect.Enabled = grid.CurrentRow != null && _worker == null;
            };

            Controls.AddRange(new Control[] {
                txtIpStart, txtIpEnd, txtPortStart, txtPortEnd, txtUnitStart, txtUnitEnd, txtTimeout, txtDelay,
                note, note2, btnStart, btnStop, btnSelect, btnClose, lblProgress, grid
            });
            FormClosing += OnFormClosing;
        }

        private void AddLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 130, 18);
            Controls.Add(l);
        }

        private Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 130, 18);
            return l;
        }

        private TextBox AddBox(string text, int x, int y, int width)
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

        private void OnStart(object sender, EventArgs e)
        {
            if (_worker != null) return;
            TcpScanOptions options = new TcpScanOptions();
            options.StartIp = txtIpStart.Text.Trim();
            options.EndIp = txtIpEnd.Text.Trim();
            int pStart, pEnd, uStart, uEnd, timeout, delay;
            if (!int.TryParse(txtPortStart.Text.Trim(), out pStart) || !int.TryParse(txtPortEnd.Text.Trim(), out pEnd) ||
                !int.TryParse(txtUnitStart.Text.Trim(), out uStart) || !int.TryParse(txtUnitEnd.Text.Trim(), out uEnd) ||
                !int.TryParse(txtTimeout.Text.Trim(), out timeout) || !int.TryParse(txtDelay.Text.Trim(), out delay))
            {
                lblProgress.ForeColor = UiTheme.ErrorFore;
                lblProgress.Text = "Sayısal alanları kontrol edin (port, unit ID, ms).";
                return;
            }
            options.PortStart = pStart;
            options.PortEnd = pEnd;
            options.UnitStart = uStart;
            options.UnitEnd = uEnd;
            options.TimeoutMs = timeout;
            options.DelayMs = delay;
            try
            {
                TcpScanner.ExpandIps(options.StartIp, options.EndIp);
                TcpScanner.ExpandPorts(pStart, pEnd);
                if (uStart < 1 || uEnd > 255 || uStart > uEnd) throw new ArgumentException("Unit ID aralığı 1..255 ve başlangıç <= bitiş olmalı.");
                if (timeout < 20) throw new ArgumentException("Zaman aşımı en az 20 ms olmalı.");
                if (delay < 0) throw new ArgumentException("Bekleme negatif olamaz.");
            }
            catch (Exception ex)
            {
                lblProgress.ForeColor = UiTheme.ErrorFore;
                lblProgress.Text = ex.Message;
                return;
            }

            grid.Rows.Clear();
            _cts = new CancellationTokenSource();
            _lastPercent = -1;
            _foundCount = 0;
            btnStart.Enabled = false;
            btnStop.Enabled = true;
            btnSelect.Enabled = false;
            lblProgress.ForeColor = UiTheme.MutedFore;
            lblProgress.Text = "Taranıyor...";
            CancellationToken token = _cts.Token;
            _worker = new Thread(delegate()
            {
                string final = "";
                try
                {
                    List<TcpScanResult> found = TcpScanner.Scan(options, delegate(TcpScanResult hit)
                    {
                        _foundCount++;
                        SafeUi(delegate
                        {
                            int r = grid.Rows.Add(new object[] {
                                hit.Ip, hit.Port.ToString(), hit.UnitId.ToString(),
                                "FC" + hit.FunctionCode.ToString("D2"), hit.LatencyMilliseconds.ToString(),
                                hit.DeviceDescription
                            });
                            grid.Rows[r].DefaultCellStyle.BackColor = Color.FromArgb(225, 242, 225);
                        });
                    }, delegate(int done, int total)
                    {
                        int percent = total <= 0 ? 0 : (int)(done * 100L / total);
                        if (percent != _lastPercent)
                        {
                            _lastPercent = percent;
                            string text = "Taranıyor: " + done + " / " + total + " (" + percent + "%) · bulunan " + _foundCount;
                            SafeUi(delegate { lblProgress.Text = text; });
                        }
                    }, token);
                    final = "Tarama tamamlandı: " + found.Count + " cihaz bulundu.";
                }
                catch (Exception ex)
                {
                    final = "Tarama hatası: " + ex.Message;
                }
                bool cancelled = token.IsCancellationRequested;
                if (cancelled) final = "Tarama durduruldu.";
                SafeUi(delegate
                {
                    _worker = null;
                    btnStart.Enabled = true;
                    btnStop.Enabled = false;
                    btnSelect.Enabled = grid.CurrentRow != null;
                    lblProgress.ForeColor = UiTheme.MutedFore;
                    lblProgress.Text = final + " (" + grid.RowCount + " sonuç)";
                });
            });
            _worker.IsBackground = true;
            _worker.Name = "TcpScan";
            _worker.Start();
        }

        private void OnStop(object sender, EventArgs e)
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch (Exception) { }
            }
            btnStop.Enabled = false;
            lblProgress.Text = "Durduruluyor...";
        }

        private void OnSelect(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null || _select == null) return;
            TcpScanResult hit = new TcpScanResult();
            hit.Ip = Convert.ToString(grid.CurrentRow.Cells["tIp"].Value);
            int port, unit;
            int.TryParse(Convert.ToString(grid.CurrentRow.Cells["tPort"].Value), out port);
            int.TryParse(Convert.ToString(grid.CurrentRow.Cells["tUnit"].Value), out unit);
            hit.Port = port;
            hit.UnitId = (byte)Math.Max(0, Math.Min(255, unit));
            hit.DeviceDescription = Convert.ToString(grid.CurrentRow.Cells["tDesc"].Value);
            _select(hit);
            Close();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _closing = true;
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch (Exception) { }
            }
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
    }
}
