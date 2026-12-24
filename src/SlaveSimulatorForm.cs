using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Modbus TCP slave simülatörü penceresi: yerel portta dinler, istekleri loglar.</summary>
    public class SlaveSimulatorForm : Form
    {
        private readonly Action<string> _log;
        private ModbusSlaveSimulator _sim;
        private TextBox txtPort, txtUnit, txtAddress, txtValue, txtLog;
        private Button btnStart, btnStop, btnApply, btnSeed, btnClearLog, btnClose;
        private Label lblStatus, lblLast;

        public SlaveSimulatorForm(Action<string> log)
        {
            _log = log;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
            FormClosing += delegate { StopSim(); };
        }

        private void BuildUi()
        {
            Text = "Modbus Slave Simülatörü (TCP)";
            ClientSize = new Size(560, 430);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);

            Label l1 = MakeLabel("Port", 12, 14);
            txtPort = MakeBox("1502", 78, 10, 55);
            Label l2 = MakeLabel("Unit ID", 146, 14);
            txtUnit = MakeBox("1", 208, 10, 40);
            btnStart = new Button();
            btnStart.Text = "Başlat";
            btnStart.SetBounds(264, 8, 76, 26);
            btnStart.Click += OnStart;
            btnStop = new Button();
            btnStop.Text = "Durdur";
            btnStop.SetBounds(346, 8, 76, 26);
            btnStop.Enabled = false;
            btnStop.Click += delegate { StopSim(); };
            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(464, 8, 84, 26);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += delegate { Close(); };

            lblStatus = new Label();
            lblStatus.SetBounds(12, 42, 536, 18);
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Durduruldu. Başlat'a basın (varsayılan 127.0.0.1:1502).";

            lblLast = new Label();
            lblLast.SetBounds(12, 62, 536, 18);
            lblLast.ForeColor = Color.FromArgb(0, 90, 158);
            lblLast.Text = "Son istek: —";

            GroupBox gbSet = new GroupBox();
            gbSet.Text = "Holding register ayarla";
            gbSet.SetBounds(12, 86, 536, 62);
            Label l3 = MakeLabel("Adres", 10, 26);
            txtAddress = MakeBox("0", 58, 23, 56);
            Label l4 = MakeLabel("Değer (0..65535 veya 0x..)", 126, 26);
            txtValue = MakeBox("1234", 292, 23, 80);
            btnApply = new Button();
            btnApply.Text = "Uygula";
            btnApply.SetBounds(382, 21, 70, 26);
            btnApply.Click += OnApply;
            btnSeed = new Button();
            btnSeed.Text = "Örnek veri";
            btnSeed.SetBounds(458, 21, 70, 26);
            btnSeed.Click += OnSeed;
            gbSet.Controls.AddRange(new Control[] { l3, txtAddress, l4, txtValue, btnApply, btnSeed });

            Label l5 = MakeLabel("İstek günlüğü (worker thread → UI)", 12, 156);

            btnClearLog = new Button();
            btnClearLog.Text = "Günlüğü temizle";
            btnClearLog.SetBounds(398, 152, 150, 24);
            btnClearLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClearLog.Click += delegate { txtLog.Clear(); };

            txtLog = new TextBox();
            txtLog.SetBounds(12, 182, 536, 236);
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.White;
            txtLog.Font = new Font("Consolas", 8.25f);

            Controls.AddRange(new Control[] {
                l1, txtPort, l2, txtUnit, btnStart, btnStop, btnClose,
                lblStatus, lblLast, gbSet, l5, btnClearLog, txtLog
            });
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 220, 18);
            return l;
        }

        private static TextBox MakeBox(string text, int x, int y, int width)
        {
            TextBox t = new TextBox();
            t.Text = text;
            t.SetBounds(x, y, width, 22);
            return t;
        }

        private void OnStart(object sender, EventArgs e)
        {
            if (_sim != null && _sim.IsRunning) return;
            int port, unit;
            if (!int.TryParse(txtPort.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Port 1..65535 olmalı.";
                return;
            }
            if (!int.TryParse(txtUnit.Text.Trim(), out unit) || unit < 1 || unit > 247)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Unit ID 1..247 olmalı.";
                return;
            }
            try
            {
                ModbusSlaveSimulator sim = new ModbusSlaveSimulator();
                sim.RequestLogged += delegate(string line)
                {
                    Ui(delegate
                    {
                        lblLast.Text = "Son istek: " + line + " (toplam " + sim.RequestCount + ")";
                        txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + line + Environment.NewLine);
                    });
                };
                sim.Start(port, (byte)unit);
                _sim = sim;
                btnStart.Enabled = false;
                btnStop.Enabled = true;
                txtPort.Enabled = false;
                txtUnit.Enabled = false;
                lblStatus.ForeColor = UiTheme.OkFore;
                lblStatus.Text = "Çalışıyor: " + port + " (Unit ID " + unit + ") · FC01/02/03/04/05/06/15/16/22/23";
                if (_log != null) _log("Slave simülatör başladı: port " + port + ", Unit ID " + unit);
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Başlatılamadı: " + ex.Message;
            }
        }

        private void StopSim()
        {
            ModbusSlaveSimulator sim = _sim;
            _sim = null;
            if (sim == null) return;
            int count = sim.RequestCount;
            try { sim.Dispose(); }
            catch (Exception) { }
            if (btnStart != null) btnStart.Enabled = true;
            if (btnStop != null) btnStop.Enabled = false;
            if (txtPort != null) txtPort.Enabled = true;
            if (txtUnit != null) txtUnit.Enabled = true;
            if (lblStatus != null)
            {
                lblStatus.ForeColor = UiTheme.MutedFore;
                lblStatus.Text = "Durduruldu. Toplam " + count + " istek işlendi.";
            }
            if (_log != null) _log("Slave simülatör durdu: " + count + " istek");
        }

        private void OnApply(object sender, EventArgs e)
        {
            ModbusSlaveSimulator sim = _sim;
            if (sim == null || !sim.IsRunning)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Önce simülatörü başlatın.";
                return;
            }
            int addr;
            if (!int.TryParse(txtAddress.Text.Trim(), out addr) || addr < 0 || addr > 65535)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Adres 0..65535 olmalı.";
                return;
            }
            string vt = txtValue.Text.Trim();
            int val;
            bool ok;
            if (vt.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                ok = int.TryParse(vt.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val);
            else
                ok = int.TryParse(vt, out val);
            if (!ok || val < 0 || val > 65535)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Değer 0..65535 veya 0x0000..0xFFFF olmalı.";
                return;
            }
            lock (sim)
            {
                sim.HoldingRegisters[addr] = (ushort)val;
                sim.InputRegisters[addr] = (ushort)val;
                sim.Coils[addr] = val != 0;
                sim.DiscreteInputs[addr] = val != 0;
            }
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Adres " + addr + " = " + val + " (0x" + val.ToString("X4") + ") holding/input/coil/discrete olarak ayarlandı.";
        }

        private void OnSeed(object sender, EventArgs e)
        {
            ModbusSlaveSimulator sim = _sim;
            if (sim == null || !sim.IsRunning)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Önce simülatörü başlatın.";
                return;
            }
            lock (sim)
            {
                for (int i = 0; i < 16; i++)
                {
                    sim.HoldingRegisters[i] = (ushort)(i < 4 ? new ushort[] { 1234, 5678, 1000, 2000 }[i] : 100 + i);
                    sim.InputRegisters[i] = (ushort)(i < 4 ? new ushort[] { 1, 2, 3, 4 }[i] : 50 + i);
                    sim.Coils[i] = (i % 2) == 0;
                    sim.DiscreteInputs[i] = (i % 3) == 0;
                }
            }
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Örnek veriler 0..15 adreslerine yüklendi (holding: 1234, 5678, 1000, 2000, 104...).";
        }

        private void Ui(Action action)
        {
            try
            {
                if (IsDisposed) return;
                if (IsHandleCreated && InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (Exception)
            {
            }
        }
    }
}
