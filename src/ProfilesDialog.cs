using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Favori cihaz/bağlantı profilleri: kaydet, yükle, sil.</summary>
    public class ProfilesDialog : Form
    {
        private readonly string _path;
        private readonly bool _canLoad;
        private readonly Func<string, DeviceProfile> _capture;
        private readonly Action<DeviceProfile> _apply;
        private readonly Action<string> _log;

        private List<DeviceProfile> _profiles = new List<DeviceProfile>();
        private ListBox list;
        private TextBox txtName;
        private Button btnSave, btnLoad, btnDelete, btnClose;
        private Label lblInfo, lblDetail;

        public ProfilesDialog(string path, bool canLoad, Func<string, DeviceProfile> capture,
                              Action<DeviceProfile> apply, Action<string> log)
        {
            _path = path;
            _canLoad = canLoad;
            _capture = capture;
            _apply = apply;
            _log = log;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
            _profiles = DeviceProfileStore.Load(_path);
            RefreshList();
            if (!_canLoad)
            {
                btnLoad.Enabled = false;
                lblInfo.Text = "Profili yüklemek için önce bağlantıyı kesin.";
            }
        }

        private void BuildUi()
        {
            Text = "Cihaz Profilleri";
            ClientSize = new Size(520, 380);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);

            Label lblList = new Label();
            lblList.Text = "Kayıtlı profiller (çift tık: yükle)";
            lblList.SetBounds(12, 12, 300, 18);

            list = new ListBox();
            list.SetBounds(12, 34, 496, 170);
            list.IntegralHeight = false;
            list.SelectedIndexChanged += delegate { UpdateDetail(); };
            list.DoubleClick += delegate { OnLoad(null, EventArgs.Empty); };

            lblDetail = new Label();
            lblDetail.SetBounds(12, 208, 496, 34);
            lblDetail.ForeColor = UiTheme.MutedFore;
            lblDetail.Text = "Profil seçilmedi.";

            lblInfo = new Label();
            lblInfo.SetBounds(12, 246, 496, 18);
            lblInfo.ForeColor = UiTheme.MutedFore;

            Label lblName = new Label();
            lblName.Text = "Yeni profil adı:";
            lblName.SetBounds(12, 274, 96, 18);
            txtName = new TextBox();
            txtName.SetBounds(112, 270, 260, 22);
            btnSave = new Button();
            btnSave.Text = "Mevcut ayarları kaydet";
            btnSave.SetBounds(378, 268, 130, 26);
            btnSave.Click += OnSave;

            btnLoad = new Button();
            btnLoad.Text = "Yükle";
            btnLoad.SetBounds(12, 338, 86, 28);
            btnLoad.Click += OnLoad;

            btnDelete = new Button();
            btnDelete.Text = "Sil";
            btnDelete.SetBounds(104, 338, 86, 28);
            btnDelete.Click += OnDelete;

            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(422, 338, 86, 28);
            btnClose.DialogResult = DialogResult.Cancel;
            btnClose.Click += delegate { Close(); };

            Controls.AddRange(new Control[] {
                lblList, list, lblDetail, lblInfo, lblName, txtName,
                btnSave, btnLoad, btnDelete, btnClose
            });
            CancelButton = btnClose;
        }

        private void RefreshList()
        {
            int sel = list.SelectedIndex;
            list.Items.Clear();
            for (int i = 0; i < _profiles.Count; i++)
                list.Items.Add(FormatProfile(_profiles[i]));
            if (list.Items.Count > 0)
                list.SelectedIndex = Math.Max(0, Math.Min(sel, list.Items.Count - 1));
            UpdateDetail();
        }

        private static string FormatProfile(DeviceProfile p)
        {
            string device = p.Mode == "RS485"
                ? p.ComPort + " " + p.Baud + " " + p.Parity + " " + p.Stop
                : p.Host + ":" + p.Port + " ID " + p.UnitId;
            return p.Name + "  —  " + p.Mode + " · " + device + " · FC@" + p.Address + " x" + p.Quantity;
        }

        private void UpdateDetail()
        {
            int i = list.SelectedIndex;
            if (i < 0 || i >= _profiles.Count)
            {
                lblDetail.Text = "Profil seçilmedi.";
                btnLoad.Enabled = false;
                btnDelete.Enabled = false;
                return;
            }
            DeviceProfile p = _profiles[i];
            btnLoad.Enabled = _canLoad;
            btnDelete.Enabled = true;
            lblDetail.Text = "Mod: " + p.Mode + " · Cihaz: " + (p.Mode == "RS485"
                ? p.ComPort + " " + p.Baud + " " + p.Parity + " " + p.Stop
                : p.Host + ":" + p.Port + " ID " + p.UnitId) +
                " · Zaman aşımı: " + p.TimeoutMs + " ms · Okuma: FC" + p.FunctionIndex +
                " @" + p.Address + " x" + p.Quantity + " · Çözüm: " + p.DecodeIndex + " · Kelime: " + p.WordOrderIndex;
        }

        private void OnSave(object sender, EventArgs e)
        {
            string name = txtName.Text.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show(this, "Profil adı girin.", "Cihaz profilleri",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (name.Length > 60) name = name.Substring(0, 60);
            DeviceProfile p = _capture(name);
            int existing = -1;
            for (int i = 0; i < _profiles.Count; i++)
                if (string.Equals(_profiles[i].Name, name, StringComparison.OrdinalIgnoreCase)) { existing = i; break; }
            if (existing >= 0) _profiles[existing] = p;
            else _profiles.Add(p);
            try
            {
                DeviceProfileStore.Save(_path, _profiles);
                txtName.Text = "";
                RefreshList();
                if (existing >= 0) list.SelectedIndex = existing;
                lblInfo.Text = "Kaydedildi: " + name;
                if (_log != null) _log("Profil kaydedildi: " + name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Profil kaydedilemedi: " + ex.Message, "Cihaz profilleri",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (!_canLoad)
            {
                lblInfo.Text = "Profili yüklemek için önce bağlantıyı kesin.";
                return;
            }
            int i = list.SelectedIndex;
            if (i < 0 || i >= _profiles.Count) return;
            DeviceProfile p = _profiles[i];
            _apply(p);
            if (_log != null) _log("Profil yüklendi: " + p.Name);
            Close();
        }

        private void OnDelete(object sender, EventArgs e)
        {
            int i = list.SelectedIndex;
            if (i < 0 || i >= _profiles.Count) return;
            string name = _profiles[i].Name;
            if (MessageBox.Show(this, "'" + name + "' profili silinsin mi?", "Cihaz profilleri",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _profiles.RemoveAt(i);
            try
            {
                DeviceProfileStore.Save(_path, _profiles);
                RefreshList();
                lblInfo.Text = "Silindi: " + name;
                if (_log != null) _log("Profil silindi: " + name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Profil silinemedi: " + ex.Message, "Cihaz profilleri",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
