using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Birden fazla bagimsiz Modbus cihazini ayni anda izler; cihaz basina ayri baglanti ve arka plan is parcacigi.</summary>
    public class MultiDeviceForm : Form
    {
        private readonly Action<string> _log;
        private readonly string _profilesPath;
        private readonly List<DeviceProfile> _profiles = new List<DeviceProfile>();
        private MultiDeviceMonitor _monitor;
        private bool _running;
        private volatile bool _closing;

        private TextBox txtName, txtHost, txtPort, txtUnit, txtCom, txtBaud, txtAddress, txtQuantity, txtTimeout, txtInterval;
        private ComboBox cmbMode, cmbParity, cmbStop, cmbFunction, cmbDecode;
        private Button btnAdd, btnLoadProfiles, btnRemove, btnStart, btnStop, btnExport, btnClose;
        private Label lblStatus;
        private DataGridView grid;

        public MultiDeviceForm(string profilesPath, Action<string> log)
        {
            _profilesPath = profilesPath;
            _log = log;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate
            {
                UiTheme.Apply(this);
                UiLanguage.Apply(this);
                RefreshGrid();
            };
            FormClosing += OnFormClosing;
        }

        private void BuildUi()
        {
            Text = "Çoklu Cihaz İzleme";
            ClientSize = new Size(900, 580);
            MinimumSize = new Size(900, 480);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);
            ShowInTaskbar = false;

            Label lblName = MakeLabel("Ad", 10, 24);
            txtName = MakeBox("Cihaz 1", 40, 20, 112);
            Label lblMode = MakeLabel("Mod", 160, 24);
            cmbMode = new ComboBox();
            cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbMode.SetBounds(194, 20, 78, 22);
            cmbMode.Items.AddRange(new object[] { "TCP", "RTU/TCP", "RS485" });
            cmbMode.SelectedIndex = 0;
            Label lblHost = MakeLabel("IP", 280, 24);
            txtHost = MakeBox("127.0.0.1", 302, 20, 112);
            Label lblPort = MakeLabel("Port", 422, 24);
            txtPort = MakeBox("502", 456, 20, 44);
            Label lblUnit = MakeLabel("ID", 508, 24);
            txtUnit = MakeBox("1", 528, 20, 36);
            Label lblFc = MakeLabel("Okuma", 572, 24);
            cmbFunction = new ComboBox();
            cmbFunction.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFunction.SetBounds(622, 20, 166, 22);
            cmbFunction.Items.AddRange(new object[] {
                "03 - Holding Register",
                "04 - Input Register",
                "01 - Coil",
                "02 - Discrete Input"
            });
            cmbFunction.SelectedIndex = 0;

            Label lblCom = MakeLabel("COM", 10, 56);
            txtCom = MakeBox("COM1", 42, 52, 62);
            Label lblBaud = MakeLabel("Hz", 112, 56);
            txtBaud = MakeBox("9600", 134, 52, 54);
            Label lblPar = MakeLabel("Par", 194, 56);
            cmbParity = new ComboBox();
            cmbParity.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbParity.SetBounds(226, 52, 52, 22);
            cmbParity.Items.AddRange(new object[] { "Yok", "Tek", "Çift" });
            cmbParity.SelectedIndex = 0;
            Label lblStop = MakeLabel("Dur", 286, 56);
            cmbStop = new ComboBox();
            cmbStop.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbStop.SetBounds(316, 52, 42, 22);
            cmbStop.Items.AddRange(new object[] { "1", "1.5", "2" });
            cmbStop.SelectedIndex = 0;
            Label lblAddr = MakeLabel("Adres", 368, 56);
            txtAddress = MakeBox("0", 412, 52, 44);
            Label lblQty = MakeLabel("Adet", 466, 56);
            txtQuantity = MakeBox("1", 502, 52, 38);
            Label lblTimeout = MakeLabel("ms", 550, 56);
            txtTimeout = MakeBox("1000", 572, 52, 46);
            Label lblInterval = MakeLabel("Aralık ms", 630, 56);
            txtInterval = MakeBox("1000", 694, 52, 48);
            Label lblDecode = MakeLabel("Değer", 752, 56);
            cmbDecode = new ComboBox();
            cmbDecode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDecode.SetBounds(794, 52, 82, 22);
            cmbDecode.Items.AddRange(new object[] {
                "Ondalık (uint16)",
                "İşaretli (int16)",
                "Hex",
                "Float32",
                "Uint32",
                "Int32"
            });
            cmbDecode.SelectedIndex = 0;

            btnAdd = new Button();
            btnAdd.Text = "Ekle";
            btnAdd.SetBounds(10, 88, 84, 26);
            btnAdd.Click += OnAdd;
            btnLoadProfiles = new Button();
            btnLoadProfiles.Text = "Kayıtlı profillerden yükle";
            btnLoadProfiles.SetBounds(102, 88, 166, 26);
            btnLoadProfiles.Click += OnLoadProfiles;
            btnRemove = new Button();
            btnRemove.Text = "Sil";
            btnRemove.SetBounds(276, 88, 84, 26);
            btnRemove.Click += OnRemove;

            btnStart = new Button();
            btnStart.Text = "Başlat";
            btnStart.SetBounds(12, 128, 92, 28);
            btnStart.Click += OnStart;
            btnStop = new Button();
            btnStop.Text = "Durdur";
            btnStop.SetBounds(112, 128, 92, 28);
            btnStop.Enabled = false;
            btnStop.Click += OnStop;
            btnExport = new Button();
            btnExport.Text = "CSV kaydet";
            btnExport.SetBounds(212, 128, 100, 28);
            btnExport.Click += OnExport;
            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(798, 128, 88, 28);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += delegate { Close(); };

            lblStatus = new Label();
            lblStatus.SetBounds(322, 134, 466, 18);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Cihaz ekleyin veya kayıtlı profillerden yükleyip Başlat'a basın.";

            grid = new DataGridView();
            grid.SetBounds(12, 166, 876, 400);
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
            grid.Columns.Add(Col("mdName", "Ad", 120, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("mdMode", "Mod", 66, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("mdEndpoint", "Bağlantı", 190, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("mdState", "Durum", 84, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("mdValue", "Son Değer", 110, DataGridViewAutoSizeColumnMode.None));
            grid.Columns.Add(Col("mdTime", "Zaman", 90, DataGridViewAutoSizeColumnMode.None));
            DataGridViewTextBoxColumn err = Col("mdError", "Hata", 190, DataGridViewAutoSizeColumnMode.Fill);
            grid.Columns.Add(err);

            Controls.AddRange(new Control[] {
                lblName, txtName, lblMode, cmbMode, lblHost, txtHost, lblPort, txtPort, lblUnit, txtUnit,
                lblFc, cmbFunction, lblCom, txtCom, lblBaud, txtBaud, lblPar, cmbParity, lblStop, cmbStop,
                lblAddr, txtAddress, lblQty, txtQuantity, lblTimeout, txtTimeout, lblInterval, txtInterval,
                lblDecode, cmbDecode, btnAdd, btnLoadProfiles, btnRemove, btnStart, btnStop, btnExport,
                btnClose, lblStatus, grid
            });
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 120, 18);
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

        private void OnAdd(object sender, EventArgs e)
        {
            if (_running) return;
            DeviceProfile p = BuildProfileFromFields();
            if (p == null) return;
            _profiles.Add(p);
            RefreshGrid();
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "Eklendi: " + p.Name + " (" + _profiles.Count + " cihaz)";
        }

        private DeviceProfile BuildProfileFromFields()
        {
            string name = txtName.Text.Trim();
            if (name.Length == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Cihaz adı girin.";
                return null;
            }
            string mode = Convert.ToString(cmbMode.SelectedItem);
            int port, unit, baud, addr, qty, timeout, interval;
            if (!int.TryParse(txtPort.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Port 1..65535 olmalı.";
                return null;
            }
            if (!int.TryParse(txtUnit.Text.Trim(), out unit) || unit < 0 || unit > 255)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Unit ID 0..255 olmalı.";
                return null;
            }
            if (!int.TryParse(txtBaud.Text.Trim(), out baud) || baud < 300)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Baud hızı geçersiz.";
                return null;
            }
            if (!int.TryParse(txtAddress.Text.Trim(), out addr) || addr < 0 || addr > 65535)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Adres 0..65535 olmalı.";
                return null;
            }
            if (!int.TryParse(txtQuantity.Text.Trim(), out qty) || qty < 1 || addr + qty > 65536)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Adet geçersiz veya adres alanını aşıyor.";
                return null;
            }
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeout) || timeout < 50)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Zaman aşımı en az 50 ms olmalı.";
                return null;
            }
            if (!int.TryParse(txtInterval.Text.Trim(), out interval) || interval < 50 || interval > 3600000)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Aralık 50..3600000 ms olmalı.";
                return null;
            }
            if (mode == "RS485" && txtCom.Text.Trim().Length == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "RS485 için COM port girin.";
                return null;
            }
            if (mode != "RS485" && txtHost.Text.Trim().Length == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "IP adresi girin.";
                return null;
            }
            DeviceProfile p = new DeviceProfile();
            p.Name = name;
            p.Mode = mode;
            p.Host = txtHost.Text.Trim();
            p.Port = port;
            p.UnitId = (byte)unit;
            p.TimeoutMs = timeout;
            p.ComPort = txtCom.Text.Trim();
            p.Baud = baud;
            p.Parity = UiText.Source(Convert.ToString(cmbParity.SelectedItem));
            p.Stop = Convert.ToString(cmbStop.SelectedItem);
            p.FunctionIndex = cmbFunction.SelectedIndex;
            p.Address = addr;
            p.Quantity = qty;
            p.DecodeIndex = cmbDecode.SelectedIndex;
            p.WordOrderIndex = 0;
            p.Convention = true;
            return p;
        }

        private void OnLoadProfiles(object sender, EventArgs e)
        {
            if (_running) return;
            List<DeviceProfile> loaded = DeviceProfileStore.Load(_profilesPath);
            if (loaded.Count == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Kayıtlı profil bulunamadı (" + _profilesPath + ").";
                return;
            }
            for (int i = 0; i < loaded.Count; i++) _profiles.Add(loaded[i]);
            RefreshGrid();
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = loaded.Count + " profil yüklendi.";
        }

        private void OnRemove(object sender, EventArgs e)
        {
            if (_running) return;
            if (grid.CurrentRow == null)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Silmek için bir satır seçin.";
                return;
            }
            int idx = grid.CurrentRow.Index;
            if (idx < 0 || idx >= _profiles.Count) return;
            _profiles.RemoveAt(idx);
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            grid.Rows.Clear();
            for (int i = 0; i < _profiles.Count; i++)
            {
                DeviceProfile p = _profiles[i];
                string endpoint = p.Mode == "RS485"
                    ? p.ComPort + " " + p.Baud + " " + p.Parity + " " + p.Stop
                    : p.Host + ":" + p.Port.ToString(CultureInfo.InvariantCulture) + " ID " + p.UnitId;
                grid.Rows.Add(new object[] {
                    p.Name, p.Mode, endpoint, "—", "—", "—", ""
                });
            }
        }

        private void OnStart(object sender, EventArgs e)
        {
            if (_running) return;
            if (_profiles.Count == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Önce en az bir cihaz ekleyin.";
                return;
            }
            int interval;
            if (!int.TryParse(txtInterval.Text.Trim(), out interval) || interval < 50 || interval > 3600000)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Aralık 50..3600000 ms olmalı.";
                return;
            }
            try
            {
                RefreshGrid();
                _monitor = new MultiDeviceMonitor(_profiles);
                _monitor.IntervalMs = interval;
                _monitor.Updated += OnMonitorUpdated;
                _monitor.Log += OnMonitorLog;
                _monitor.Start();
                _running = true;
                btnStart.Enabled = false;
                btnStop.Enabled = true;
                btnAdd.Enabled = false;
                btnLoadProfiles.Enabled = false;
                btnRemove.Enabled = false;
                lblStatus.ForeColor = UiTheme.MutedFore;
                lblStatus.Text = "İzleme başladı: " + _profiles.Count + " cihaz, " + interval + " ms";
                if (_log != null) _log("Çoklu izleme başladı: " + _profiles.Count + " cihaz");
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Başlatılamadı: " + ex.Message;
            }
        }

        private void OnStop(object sender, EventArgs e)
        {
            if (!_running) return;
            StopMonitor();
            lblStatus.ForeColor = UiTheme.MutedFore;
            lblStatus.Text = "İzleme durduruldu.";
            if (_log != null) _log("Çoklu izleme durduruldu");
        }

        private void StopMonitor()
        {
            _running = false;
            MultiDeviceMonitor m = _monitor;
            _monitor = null;
            if (m != null)
            {
                m.Stop();
                m.WaitForStop(1500);
                m.Updated -= OnMonitorUpdated;
                m.Log -= OnMonitorLog;
            }
            if (btnStart != null)
            {
                btnStart.Enabled = true;
                btnStop.Enabled = false;
                btnAdd.Enabled = true;
                btnLoadProfiles.Enabled = true;
                btnRemove.Enabled = true;
            }
        }

        private void OnMonitorUpdated(MultiDeviceUpdate u)
        {
            if (_closing || IsDisposed || !_running) return;
            SafeUi(delegate
            {
                if (_closing || IsDisposed || !_running) return;
                if (u.Index < 0 || u.Index >= grid.Rows.Count) return;
                DataGridViewRow row = grid.Rows[u.Index];
                row.Cells["mdState"].Value = u.Connected
                    ? (string.IsNullOrEmpty(u.Error) ? "Bağlı" : "Hata")
                    : "Bağlı değil";
                row.Cells["mdValue"].Value = string.IsNullOrEmpty(u.Value) ? "—" : u.Value;
                row.Cells["mdTime"].Value = u.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                row.Cells["mdError"].Value = u.Error ?? "";
                if (!string.IsNullOrEmpty(u.Error))
                {
                    row.DefaultCellStyle.BackColor = UiTheme.Dark || UiTheme.HighContrast ? Color.FromArgb(70, 30, 30) : Color.MistyRose;
                    row.Cells["mdError"].Style.ForeColor = UiTheme.ErrorFore;
                }
                else
                {
                    row.DefaultCellStyle.BackColor = UiTheme.Dark || UiTheme.HighContrast ? Color.FromArgb(28, 48, 36) : Color.FromArgb(232, 246, 232);
                    row.Cells["mdError"].Style.ForeColor = UiTheme.OkFore;
                }
            });
        }

        private void OnMonitorLog(string text)
        {
            if (_log != null)
            {
                try { _log(text); }
                catch (Exception) { }
            }
        }

        private void OnExport(object sender, EventArgs e)
        {
            if (grid.Rows.Count == 0)
            {
                lblStatus.ForeColor = UiTheme.ErrorFore;
                lblStatus.Text = "Dışa aktarılacak cihaz yok.";
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV dosyası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_coklu_izleme_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    sb.Append("Zaman,Cihaz,Mod,Baglanti,Durum,Deger,Hata\r\n");
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        DataGridViewRow r = grid.Rows[i];
                        string[] cells = new string[] {
                            ts,
                            Convert.ToString(r.Cells["mdName"].Value),
                            Convert.ToString(r.Cells["mdMode"].Value),
                            Convert.ToString(r.Cells["mdEndpoint"].Value),
                            Convert.ToString(r.Cells["mdState"].Value),
                            Convert.ToString(r.Cells["mdValue"].Value),
                            Convert.ToString(r.Cells["mdError"].Value)
                        };
                        for (int c = 0; c < cells.Length; c++)
                        {
                            if (c > 0) sb.Append(',');
                            sb.Append(CsvExporter.Escape(cells[c]));
                        }
                        sb.Append("\r\n");
                    }
                    CsvExporter.WriteFile(dlg.FileName, sb.ToString());
                    lblStatus.ForeColor = UiTheme.MutedFore;
                    lblStatus.Text = "CSV kaydedildi: " + grid.Rows.Count + " satır → " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    lblStatus.ForeColor = UiTheme.ErrorFore;
                    lblStatus.Text = "CSV kaydedilemedi: " + ex.Message;
                }
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            _closing = true;
            StopMonitor();
        }

        private void SafeUi(Action action)
        {
            if (_closing || IsDisposed) return;
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (Exception) { }
        }
    }
}
