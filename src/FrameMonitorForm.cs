using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Ham Modbus TX/RX cerceve monitoru: zaman, yon, transport, TID/CRC ve hex.</summary>
    public class FrameMonitorForm : Form
    {
        private readonly List<ModbusFrame> _all = new List<ModbusFrame>();
        private readonly List<ModbusFrame> _filtered = new List<ModbusFrame>();
        private DataGridView grid;
        private ComboBox cmbDirection;
        private CheckBox chkErrors;
        private TextBox txtSearch;
        private Label lblCount;
        private Button btnClear, btnSave, btnClose;

        public FrameMonitorForm(List<ModbusFrame> initial)
        {
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
            if (initial != null)
            {
                for (int i = 0; i < initial.Count; i++) _all.Add(initial[i]);
                ApplyFilter();
            }
        }

        private void BuildUi()
        {
            Text = "Modbus Çerçeve Monitörü (TX/RX HEX)";
            ClientSize = new Size(820, 440);
            MinimumSize = new Size(620, 320);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);

            Label lblDir = new Label();
            lblDir.Text = "Yön";
            lblDir.SetBounds(10, 13, 28, 16);
            cmbDirection = new ComboBox();
            cmbDirection.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDirection.SetBounds(40, 9, 80, 22);
            cmbDirection.Items.AddRange(new object[] { "Tümü", "TX", "RX" });
            cmbDirection.SelectedIndex = 0;
            cmbDirection.SelectedIndexChanged += delegate { ApplyFilter(); };

            chkErrors = new CheckBox();
            chkErrors.Text = "Sadece hatalı / exception";
            chkErrors.SetBounds(130, 11, 150, 20);
            chkErrors.CheckedChanged += delegate { ApplyFilter(); };

            Label lblSearch = new Label();
            lblSearch.Text = "Ara (hex/ID)";
            lblSearch.SetBounds(288, 13, 76, 16);
            txtSearch = new TextBox();
            txtSearch.SetBounds(366, 9, 150, 22);
            txtSearch.TextChanged += delegate { ApplyFilter(); };

            btnClear = new Button();
            btnClear.Text = "Temizle";
            btnClear.SetBounds(530, 8, 70, 25);
            btnClear.Click += OnClear;

            btnSave = new Button();
            btnSave.Text = "Log kaydet";
            btnSave.SetBounds(606, 8, 88, 25);
            btnSave.Click += OnSave;

            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(700, 8, 70, 25);
            btnClose.Click += delegate { Close(); };

            grid = new DataGridView();
            grid.SetBounds(10, 40, 800, 360);
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.ReadOnly = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.BackgroundColor = Color.White;
            grid.Font = new Font("Consolas", 8.25f);
            grid.Columns.Add(MakeColumn("fTime", "Zaman", 76));
            grid.Columns.Add(MakeColumn("fDir", "Yön", 34));
            grid.Columns.Add(MakeColumn("fTransport", "Taşıma", 78));
            grid.Columns.Add(MakeColumn("fUnit", "ID", 34));
            grid.Columns.Add(MakeColumn("fInfo", "TID / CRC", 165));
            grid.Columns.Add(MakeColumn("fHex", "HEX", 360));
            grid.Columns["fHex"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            lblCount = new Label();
            lblCount.SetBounds(10, 408, 800, 18);
            lblCount.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblCount.ForeColor = UiTheme.MutedFore;

            Controls.AddRange(new Control[] { lblDir, cmbDirection, chkErrors, lblSearch, txtSearch,
                btnClear, btnSave, btnClose, grid, lblCount });
        }

        private static DataGridViewTextBoxColumn MakeColumn(string name, string header, int width)
        {
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.Width = width;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            return col;
        }

        /// <summary>UI thread'inden cagrilir; monitor kapali olmamali.</summary>
        public void AddFrame(ModbusFrame frame)
        {
            if (frame == null || IsDisposed) return;
            _all.Add(frame);
            if (_all.Count > 5000) _all.RemoveRange(0, _all.Count - 5000);
            if (Matches(frame))
            {
                _filtered.Add(frame);
                AppendRow(frame);
                if (_filtered.Count > 5000) { _filtered.RemoveAt(0); ApplyFilter(); }
                else if (grid.Rows.Count > 0) grid.FirstDisplayedScrollingRowIndex = grid.Rows.Count - 1;
                UpdateCount();
            }
            else UpdateCount();
        }

        public List<ModbusFrame> Snapshot()
        {
            return new List<ModbusFrame>(_all);
        }

        private bool Matches(ModbusFrame f)
        {
            if (cmbDirection.SelectedIndex == 1 && !f.IsTransmit) return false;
            if (cmbDirection.SelectedIndex == 2 && f.IsTransmit) return false;
            if (chkErrors.Checked && !IsErrorFrame(f)) return false;
            string search = txtSearch.Text.Trim();
            if (search.Length > 0)
            {
                string hay = f.Hex + " " + f.Info + " " + f.Transport + " ID " + f.UnitId;
                if (hay.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return true;
        }

        private static bool IsErrorFrame(ModbusFrame f)
        {
            if (f.HasCrc && !f.CrcValid) return true;
            if (!f.IsTransmit && f.Bytes != null)
            {
                if (f.HasTransactionId && f.Bytes.Length > 7 && (f.Bytes[7] & 0x80) != 0) return true;
                if (!f.HasTransactionId && f.Bytes.Length > 1 && (f.Bytes[1] & 0x80) != 0) return true;
            }
            return false;
        }

        private void ApplyFilter()
        {
            if (grid == null) return;
            _filtered.Clear();
            grid.SuspendLayout();
            grid.Rows.Clear();
            for (int i = 0; i < _all.Count; i++)
            {
                ModbusFrame f = _all[i];
                if (!Matches(f)) continue;
                _filtered.Add(f);
                AppendRow(f);
            }
            grid.ResumeLayout();
            UpdateCount();
        }

        private void AppendRow(ModbusFrame f)
        {
            int row = grid.Rows.Add(new object[] {
                f.Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
                f.Direction,
                f.Transport,
                f.UnitId.ToString(),
                f.Info,
                f.Hex
            });
            if (IsErrorFrame(f))
            {
                grid.Rows[row].DefaultCellStyle.BackColor = Color.MistyRose;
                grid.Rows[row].DefaultCellStyle.ForeColor = UiTheme.ErrorFore;
            }
        }

        private void UpdateCount()
        {
            lblCount.Text = "Görünen: " + _filtered.Count + " / Toplam: " + _all.Count +
                            " çerçeve (en fazla 5000 saklanır)";
        }

        private void OnClear(object sender, EventArgs e)
        {
            _all.Clear();
            _filtered.Clear();
            grid.Rows.Clear();
            UpdateCount();
        }

        private void OnSave(object sender, EventArgs e)
        {
            if (_filtered.Count == 0)
            {
                MessageBox.Show(this, "Kaydedilecek çerçeve yok.", "Çerçeve monitörü",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "Log dosyası (*.log;*.txt)|*.log;*.txt|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_frames_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < _filtered.Count; i++) sb.AppendLine(_filtered[i].ToLogLine());
                    CsvExporter.WriteFile(dlg.FileName, sb.ToString());
                    lblCount.Text = "Kaydedildi: " + _filtered.Count + " çerçeve → " + dlg.FileName;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Kaydedilemedi: " + ex.Message, "Çerçeve monitörü",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
