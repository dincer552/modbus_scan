using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Types;

namespace ModbusScan
{
    /// <summary>
    /// Self-contained BACnet/IP station window (Yabe-style): the connection box
    /// (local interface, UDP port, timeout, discovery or manual IP target) lives
    /// here; the main form only opens this window.
    /// </summary>
    public class BacNetDeviceBrowserForm : Form
    {
        private sealed class InterfaceChoice
        {
            public string Name;
            public IPAddress Address;
            public IPAddress Mask;

            public override string ToString()
            {
                return Name + "  ·  " + Address + " / " + Mask;
            }
        }

        private readonly BacNetIpClient _client = new BacNetIpClient();
        private int _timeoutMs = 3000;

        private ComboBox _cmbInterface;
        private TextBox _txtLocalPort;
        private TextBox _txtTimeout;
        private RadioButton _rbDiscovery;
        private RadioButton _rbManual;
        private TextBox _txtRemoteIp;
        private TextBox _txtRemotePort;
        private TextBox _txtDeviceId;
        private Button _btnNetConnect;
        private Button _btnNetDisconnect;
        private Label _lblConnStatus;
        private Label _lblConnError;

        private DataGridView _deviceGrid;
        private DataGridView _objectGrid;
        private Button _discoverButton;
        private Button _readObjectsButton;
        private Button _openButton;
        private Button _cancelButton;
        private Button _readValuesButton;
        private Label _status;
        private TextBox _objectSearch;
        private ComboBox _objectTypeFilter;
        private NumericUpDown _deviceIdLow;
        private NumericUpDown _deviceIdHigh;
        private NumericUpDown _scanDuration;
        private readonly List<BacNetObject> _allObjects = new List<BacNetObject>();
        private volatile bool _cancelRequested;
        private bool _busy;
        private bool _bindingDevices;
        private uint _selectedDeviceId;
        private SplitContainer _deviceObjectSplit;
        private bool _splitLayoutInitialized;
        private bool _configuringSplitLayout;

        public BacNetDeviceBrowserForm()
        {
            BuildUi();
            LoadInterfaces();
            ApplySavedSettings();
            ApplyConnectedState(false);
            Shown += delegate
            {
                ConfigureSplitLayout();
                if (_deviceObjectSplit != null)
                    _deviceObjectSplit.SizeChanged += OnDeviceObjectSplitSizeChanged;
            };
        }

        private void BuildUi()
        {
            Text = "BACnet/IP · Bağlantı, cihaz ve nokta keşfi";
            ClientSize = new Size(1120, 720);
            MinimumSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.5f);

            GroupBox connGroup = new GroupBox();
            connGroup.Text = "01 · Bağlantı — yerel arayüz ve hedef cihaz";
            connGroup.Dock = DockStyle.Top;
            connGroup.Height = 150;

            connGroup.Controls.Add(MakeLabel("Ağ arayüzü", 12, 25, 70));
            _cmbInterface = new ComboBox();
            _cmbInterface.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbInterface.SetBounds(86, 22, 300, 24);
            // Dönüştürücü/VPN takılıp çıkarılabiliyor: liste her açılışta tazelenir.
            _cmbInterface.DropDown += delegate { LoadInterfaces(); };
            connGroup.Controls.Add(_cmbInterface);

            connGroup.Controls.Add(MakeLabel("Yerel UDP", 400, 25, 58));
            _txtLocalPort = MakeTextBox("47808", 462, 22, 52);
            connGroup.Controls.Add(_txtLocalPort);

            connGroup.Controls.Add(MakeLabel("Aşım (ms)", 524, 25, 60));
            _txtTimeout = MakeTextBox("3000", 588, 22, 50);
            connGroup.Controls.Add(_txtTimeout);

            _btnNetConnect = new Button();
            _btnNetConnect.Text = "Bağlan";
            _btnNetConnect.SetBounds(652, 20, 84, 28);
            _btnNetConnect.Click += delegate { OnNetworkConnect(); };
            connGroup.Controls.Add(_btnNetConnect);

            _btnNetDisconnect = new Button();
            _btnNetDisconnect.Text = "Kes";
            _btnNetDisconnect.SetBounds(742, 20, 60, 28);
            _btnNetDisconnect.Enabled = false;
            _btnNetDisconnect.Click += delegate { OnNetworkDisconnect(); };
            connGroup.Controls.Add(_btnNetDisconnect);

            _lblConnStatus = new Label();
            _lblConnStatus.Text = "Bağlı değil";
            _lblConnStatus.SetBounds(812, 25, 120, 20);
            _lblConnStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblConnStatus.ForeColor = Color.DimGray;
            connGroup.Controls.Add(_lblConnStatus);

            _rbDiscovery = new RadioButton();
            _rbDiscovery.Text = "Ağdan otomatik keşif (Who-Is yayını)";
            _rbDiscovery.SetBounds(14, 58, 260, 22);
            _rbDiscovery.Checked = true;
            connGroup.Controls.Add(_rbDiscovery);

            _rbManual = new RadioButton();
            _rbManual.Text = "Manuel hedef: IP / UDP port / Device ID";
            _rbManual.SetBounds(292, 58, 300, 22);
            connGroup.Controls.Add(_rbManual);

            Label ipLabel = MakeLabel("Cihaz IPv4", 20, 90, 60);
            connGroup.Controls.Add(ipLabel);
            _txtRemoteIp = MakeTextBox("192.168.1.100", 84, 87, 110);
            connGroup.Controls.Add(_txtRemoteIp);

            Label rportLabel = MakeLabel("UDP port", 206, 90, 52);
            connGroup.Controls.Add(rportLabel);
            _txtRemotePort = MakeTextBox("47808", 262, 87, 50);
            connGroup.Controls.Add(_txtRemotePort);

            Label idLabel = MakeLabel("Device ID", 324, 90, 56);
            connGroup.Controls.Add(idLabel);
            _txtDeviceId = MakeTextBox("1001", 384, 87, 60);
            connGroup.Controls.Add(_txtDeviceId);

            Label manualHint = new Label();
            manualHint.Text = "Farklı alt ağa tek yönlü okuma çalışır; yayın keşfi yalnız yerel alt ağda duyulur. Device ID: 0–4.194.303";
            manualHint.SetBounds(456, 90, 476, 20);
            manualHint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            manualHint.ForeColor = Color.Gray;
            connGroup.Controls.Add(manualHint);

            _lblConnError = new Label();
            _lblConnError.SetBounds(14, 120, 780, 20);
            _lblConnError.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblConnError.ForeColor = Color.Firebrick;
            connGroup.Controls.Add(_lblConnError);

            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 94;

            _discoverButton = new Button();
            _discoverButton.Text = "Cihazları tara";
            _discoverButton.SetBounds(10, 8, 142, 28);
            _discoverButton.Click += delegate { DiscoverDevices(); };
            toolbar.Controls.Add(_discoverButton);

            _cancelButton = new Button();
            _cancelButton.Text = "Durdur";
            _cancelButton.SetBounds(158, 8, 78, 28);
            _cancelButton.Enabled = false;
            _cancelButton.Click += delegate
            {
                _cancelRequested = true;
                _status.Text = "Tarama durduruluyor…";
                _status.ForeColor = Color.DarkOrange;
            };
            toolbar.Controls.Add(_cancelButton);

            _readObjectsButton = new Button();
            _readObjectsButton.Text = "Nesneleri getir";
            _readObjectsButton.SetBounds(242, 8, 112, 28);
            _readObjectsButton.Enabled = false;
            _readObjectsButton.Click += delegate { LoadSelectedObjects(); };
            toolbar.Controls.Add(_readObjectsButton);

            _readValuesButton = new Button();
            _readValuesButton.Text = "Görünen değerleri oku";
            _readValuesButton.SetBounds(360, 8, 158, 28);
            _readValuesButton.Enabled = false;
            _readValuesButton.Click += delegate { ReadVisibleValues(); };
            toolbar.Controls.Add(_readValuesButton);

            _openButton = new Button();
            _openButton.Text = "Özellikleri aç";
            _openButton.SetBounds(524, 8, 112, 28);
            _openButton.Enabled = false;
            _openButton.Click += delegate { OpenSelectedObject(); };
            toolbar.Controls.Add(_openButton);

            _status = new Label();
            _status.Text = "Yerel arayüzü seçip Bağlan'a basın.";
            _status.SetBounds(646, 12, 420, 20);
            _status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _status.ForeColor = Color.DimGray;
            toolbar.Controls.Add(_status);

            Label lowLabel = new Label();
            lowLabel.Text = "Device ID başlangıç";
            lowLabel.SetBounds(12, 54, 118, 20);
            toolbar.Controls.Add(lowLabel);
            _deviceIdLow = CreateNumber(0, 4194303, 0, 132, 50, 104);
            toolbar.Controls.Add(_deviceIdLow);

            Label highLabel = new Label();
            highLabel.Text = "Bitiş";
            highLabel.SetBounds(250, 54, 42, 20);
            toolbar.Controls.Add(highLabel);
            _deviceIdHigh = CreateNumber(0, 4194303, 4194303, 292, 50, 112);
            toolbar.Controls.Add(_deviceIdHigh);

            Label durationLabel = new Label();
            durationLabel.Text = "Tarama süresi (ms)";
            durationLabel.SetBounds(420, 54, 118, 20);
            toolbar.Controls.Add(durationLabel);
            _scanDuration = CreateNumber(100, 120000, 3000, 540, 50, 100);
            _scanDuration.Increment = 500;
            toolbar.Controls.Add(_scanDuration);

            Label rangeNote = new Label();
            rangeNote.Text = "BACnet Device ID aralığı 0–4.194.303";
            rangeNote.SetBounds(660, 54, 270, 20);
            rangeNote.ForeColor = Color.Gray;
            toolbar.Controls.Add(rangeNote);

            SplitContainer split = new SplitContainer();
            _deviceObjectSplit = split;
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            // SplitterDistance and panel minimums are applied after the docked
            // control receives its real client size (see ConfigureSplitLayout).
            // Setting 205 here is unsafe: a new SplitContainer starts at 150x100.

            _deviceGrid = CreateGrid();
            _deviceGrid.Dock = DockStyle.Fill;
            _deviceGrid.Columns.Add("DeviceId", "Device ID");
            _deviceGrid.Columns.Add("ObjectName", "Object Name");
            _deviceGrid.Columns.Add("ModelName", "Model");
            _deviceGrid.Columns.Add("Address", "IP / UDP");
            _deviceGrid.Columns.Add("VendorId", "Vendor ID");
            _deviceGrid.Columns.Add("VendorName", "Üretici");
            _deviceGrid.Columns.Add("Apdu", "Max APDU");
            _deviceGrid.Columns.Add("Segmentation", "Segmentation");
            _deviceGrid.Columns[0].Width = 90;
            _deviceGrid.Columns[1].Width = 150;
            _deviceGrid.Columns[2].Width = 130;
            _deviceGrid.Columns[3].Width = 145;
            _deviceGrid.Columns[4].Width = 70;
            _deviceGrid.Columns[5].Width = 145;
            _deviceGrid.Columns[6].Width = 85;
            _deviceGrid.Columns[7].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _deviceGrid.SelectionChanged += OnDeviceSelectionChanged;
            split.Panel1.Controls.Add(_deviceGrid);

            Panel objectHeader = new Panel();
            objectHeader.Dock = DockStyle.Top;
            objectHeader.Height = 44;

            Label objectLabel = new Label();
            objectLabel.Text = "Cihaz nesneleri / noktalar";
            objectLabel.SetBounds(8, 12, 205, 20);
            objectHeader.Controls.Add(objectLabel);

            Label searchLabel = new Label();
            searchLabel.Text = "Ara";
            searchLabel.SetBounds(220, 12, 30, 20);
            objectHeader.Controls.Add(searchLabel);

            _objectSearch = new TextBox();
            _objectSearch.SetBounds(252, 9, 190, 24);
            _objectSearch.TextChanged += delegate { ApplyObjectFilters(); };
            objectHeader.Controls.Add(_objectSearch);

            Label typeLabel = new Label();
            typeLabel.Text = "Nesne türü";
            typeLabel.SetBounds(456, 12, 66, 20);
            objectHeader.Controls.Add(typeLabel);

            _objectTypeFilter = new ComboBox();
            _objectTypeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _objectTypeFilter.SetBounds(526, 9, 190, 24);
            _objectTypeFilter.Items.Add("Tüm türler");
            _objectTypeFilter.SelectedIndex = 0;
            _objectTypeFilter.SelectedIndexChanged += delegate { ApplyObjectFilters(); };
            objectHeader.Controls.Add(_objectTypeFilter);

            _objectGrid = CreateGrid();
            _objectGrid.Dock = DockStyle.Fill;
            _objectGrid.Columns.Add("ObjectId", "Nesne kimliği");
            _objectGrid.Columns.Add("ObjectType", "Nesne türü");
            _objectGrid.Columns.Add("Instance", "Instance");
            _objectGrid.Columns.Add("PresentValue", "Present Value");
            _objectGrid.Columns.Add("Hint", "İşlem");
            _objectGrid.Columns[0].Width = 150;
            _objectGrid.Columns[1].Width = 205;
            _objectGrid.Columns[2].Width = 100;
            _objectGrid.Columns[3].Width = 190;
            _objectGrid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _objectGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { OpenSelectedObject(); };
            _objectGrid.SelectionChanged += delegate
            {
                _openButton.Enabled = !_busy && SelectedObject() != null;
            };

            split.Panel2.Controls.Add(_objectGrid);
            split.Panel2.Controls.Add(objectHeader);

            // Docking stacks from the last added control inward:
            // connGroup on top, toolbar below it, split filling the rest.
            Controls.Add(split);
            Controls.Add(toolbar);
            Controls.Add(connGroup);
            FormClosing += delegate
            {
                _cancelRequested = true;
                SaveBacnetSettings();
                _client.Close();
            };
            BacNetUiTheme.ApplyStage(this, 1, "Bağlantı, cihaz tarama ve nokta listesi",
                "Yerel arayüzü seçip bağlan; ardından Who-Is yayını veya manuel IP hedefiyle cihaz ve noktaları getir.");
        }

        private static Label MakeLabel(string text, int x, int y, int width)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(x, y, width, 22);
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        private static TextBox MakeTextBox(string text, int x, int y, int width)
        {
            TextBox box = new TextBox();
            box.Text = text;
            box.SetBounds(x, y, width, 24);
            return box;
        }

        private void LoadInterfaces()
        {
            string preferred = SelectedInterfaceAddress() ?? "";
            _cmbInterface.Items.Clear();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;

                    IPInterfaceProperties properties;
                    try { properties = nic.GetIPProperties(); }
                    catch { continue; }

                    foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
                    {
                        if (unicast.Address == null ||
                            unicast.Address.AddressFamily != AddressFamily.InterNetwork ||
                            unicast.IPv4Mask == null)
                            continue;

                        _cmbInterface.Items.Add(new InterfaceChoice
                        {
                            Name = nic.Name,
                            Address = unicast.Address,
                            Mask = unicast.IPv4Mask
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _lblConnError.Text = "Ağ arayüzleri okunamadı: " + ex.Message;
            }

            if (_cmbInterface.Items.Count == 0)
            {
                _lblConnError.Text = "Etkin IPv4 ağ arayüzü bulunamadı.";
                return;
            }

            int selected = 0;
            for (int i = 0; i < _cmbInterface.Items.Count; i++)
            {
                InterfaceChoice choice = _cmbInterface.Items[i] as InterfaceChoice;
                if (choice != null && choice.Address.ToString() == preferred)
                {
                    selected = i;
                    break;
                }
            }
            _cmbInterface.SelectedIndex = selected;
        }

        private string SelectedInterfaceAddress()
        {
            InterfaceChoice choice = _cmbInterface.SelectedItem as InterfaceChoice;
            return choice == null ? null : choice.Address.ToString();
        }

        private void ApplySavedSettings()
        {
            Dictionary<string, string> saved = SettingsStore.ReadAll();
            string localIp = SettingsStore.Get(saved, "bacnetlocalip", "");

            if (_cmbInterface.Items.Count > 0 && localIp.Length > 0)
            {
                for (int i = 0; i < _cmbInterface.Items.Count; i++)
                {
                    InterfaceChoice choice = _cmbInterface.Items[i] as InterfaceChoice;
                    if (choice != null && choice.Address.ToString() == localIp)
                    {
                        _cmbInterface.SelectedIndex = i;
                        break;
                    }
                }
            }

            _txtLocalPort.Text = SettingsStore.Get(saved, "bacnetudpport", "47808");
            _txtTimeout.Text = SettingsStore.Get(saved, "bacnettimeout", "3000");
            _txtRemoteIp.Text = SettingsStore.Get(saved, "bacnetremoteip", "192.168.1.100");
            _txtRemotePort.Text = SettingsStore.Get(saved, "bacnetremoteport", "47808");
            _txtDeviceId.Text = SettingsStore.Get(saved, "bacnetdeviceid", "1001");
            if (SettingsStore.Get(saved, "bacnetmanual", "0") == "1") _rbManual.Checked = true;

            int scanDuration;
            if (int.TryParse(SettingsStore.Get(saved, "bacnetscanduration", ""),
                NumberStyles.None, CultureInfo.InvariantCulture, out scanDuration) &&
                scanDuration >= (int)_scanDuration.Minimum && scanDuration <= (int)_scanDuration.Maximum)
                _scanDuration.Value = scanDuration;
        }

        private void SaveBacnetSettings()
        {
            Dictionary<string, string> updates = new Dictionary<string, string>();
            InterfaceChoice choice = _cmbInterface.SelectedItem as InterfaceChoice;
            updates["bacnetlocalip"] = choice == null ? "" : choice.Address.ToString();
            updates["bacnetsubnet"] = choice == null ? "" : choice.Mask.ToString();
            updates["bacnetudpport"] = _txtLocalPort.Text.Trim();
            updates["bacnettimeout"] = _txtTimeout.Text.Trim();
            updates["bacnetmanual"] = _rbManual.Checked ? "1" : "0";
            updates["bacnetremoteip"] = _txtRemoteIp.Text.Trim();
            updates["bacnetremoteport"] = _txtRemotePort.Text.Trim();
            updates["bacnetdeviceid"] = _txtDeviceId.Text.Trim();
            updates["bacnetscanduration"] = ((int)_scanDuration.Value).ToString(CultureInfo.InvariantCulture);
            SettingsStore.MergeUpdate(updates);
        }

        private void OnNetworkConnect()
        {
            _lblConnError.Text = "";
            InterfaceChoice choice = _cmbInterface.SelectedItem as InterfaceChoice;
            if (choice == null)
            {
                _lblConnError.Text = "Önce yerel ağ arayüzü seçin.";
                return;
            }

            int localPort;
            if (!int.TryParse(_txtLocalPort.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out localPort) ||
                localPort < 1 || localPort > 65535)
            {
                _lblConnError.Text = "Yerel UDP portu 1..65535 arasında olmalı.";
                _txtLocalPort.Focus();
                return;
            }

            int timeout;
            if (!int.TryParse(_txtTimeout.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out timeout) ||
                timeout < 100 || timeout > 120000)
            {
                _lblConnError.Text = "Zaman aşımı 100..120000 ms arasında olmalı.";
                _txtTimeout.Focus();
                return;
            }

            bool manual = _rbManual.Checked;
            IPAddress remoteIp = null;
            int remotePort = 47808;
            uint deviceId = 0;
            if (manual)
            {
                if (!IPAddress.TryParse(_txtRemoteIp.Text.Trim(), out remoteIp) ||
                    remoteIp.AddressFamily != AddressFamily.InterNetwork)
                {
                    _lblConnError.Text = "Geçerli bir cihaz IPv4 adresi girin.";
                    _txtRemoteIp.Focus();
                    return;
                }
                if (!int.TryParse(_txtRemotePort.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out remotePort) ||
                    remotePort < 1 || remotePort > 65535)
                {
                    _lblConnError.Text = "Uzak UDP portu 1..65535 arasında olmalı.";
                    _txtRemotePort.Focus();
                    return;
                }
                if (!uint.TryParse(_txtDeviceId.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out deviceId) ||
                    deviceId > 4194303)
                {
                    _lblConnError.Text = "Device ID 0..4.194.303 arasında olmalı.";
                    _txtDeviceId.Focus();
                    return;
                }
            }

            try
            {
                _client.Connect(choice.Address.ToString(), choice.Mask.ToString(), timeout, localPort);
            }
            catch (Exception ex)
            {
                _client.Close();
                _lblConnError.Text = "Bağlantı hatası: " + ex.Message;
                ApplyConnectedState(false);
                return;
            }

            _timeoutMs = timeout;
            SaveBacnetSettings();
            ClearDeviceView();
            _lblConnStatus.Text = "Bağlı: " + _client.Description;
            _lblConnStatus.ForeColor = Color.DarkGreen;
            ApplyConnectedState(true);

            if (manual)
            {
                BacNetRemoteDeviceInfo info = _client.RegisterManualDevice(remoteIp, remotePort, deviceId);
                AddDiscoveredDevice(info);
                _status.Text = "Manuel hedef eklendi: " + remoteIp + ":" + remotePort +
                    " · Device ID " + deviceId + " — Object_List okunuyor…";
                _status.ForeColor = Color.RoyalBlue;
                if (_deviceGrid.Rows.Count > 0)
                {
                    _deviceGrid.CurrentCell = _deviceGrid.Rows[0].Cells[0];
                    _deviceGrid.Rows[0].Selected = true;
                    LoadSelectedObjects();
                }
            }
            else
            {
                DiscoverDevices();
            }
        }

        private void OnNetworkDisconnect()
        {
            _cancelRequested = true;
            _client.Close();
            ClearDeviceView();
            SaveBacnetSettings();
            _lblConnStatus.Text = "Bağlı değil";
            _lblConnStatus.ForeColor = Color.DimGray;
            _lblConnError.Text = "";
            _status.Text = "Bağlantı kesildi.";
            _status.ForeColor = Color.DimGray;
            ApplyConnectedState(false);
        }

        private void ClearDeviceView()
        {
            _bindingDevices = true;
            _deviceGrid.Rows.Clear();
            _objectGrid.Rows.Clear();
            _allObjects.Clear();
            _selectedDeviceId = 0;
            _bindingDevices = false;
        }

        private void ApplyConnectedState(bool connected)
        {
            _btnNetConnect.Enabled = !connected;
            _btnNetDisconnect.Enabled = connected;
            _discoverButton.Enabled = connected;
            _readObjectsButton.Enabled = false;
            _readValuesButton.Enabled = false;
            _openButton.Enabled = false;
            _cancelButton.Enabled = false;
        }

        private void OnDeviceObjectSplitSizeChanged(object sender, EventArgs e)
        {
            ConfigureSplitLayout();
        }

        /// <summary>
        /// Applies SplitContainer constraints only after WinForms has laid out the
        /// docked control. The initial 150x100 size is too small for the desired
        /// 130/220 panel minimums and a 205 pixel split distance.
        /// </summary>
        private void ConfigureSplitLayout()
        {
            SplitContainer split = _deviceObjectSplit;
            if (split == null || split.IsDisposed || _configuringSplitLayout ||
                !split.IsHandleCreated)
                return;

            int dimension = split.Orientation == Orientation.Vertical
                ? split.ClientSize.Width
                : split.ClientSize.Height;
            if (dimension < 2)
                return;

            // Keep both panes usable even if Windows applies an unusually small
            // client area (for example, with DPI scaling or a constrained desktop).
            int availableForPanels = Math.Max(0, dimension - 1);
            int panel1Minimum = Math.Min(130, availableForPanels / 2);
            int panel2Minimum = Math.Min(220, availableForPanels - panel1Minimum);

            int desiredDistance = _splitLayoutInitialized ? split.SplitterDistance : 205;
            int maximumDistance = Math.Max(panel1Minimum, dimension - panel2Minimum);
            desiredDistance = Math.Max(panel1Minimum,
                Math.Min(desiredDistance, maximumDistance));

            _configuringSplitLayout = true;
            try
            {
                // Relax existing limits first so a resize can be handled in either
                // direction without a transient invalid SplitterDistance.
                split.Panel1MinSize = 0;
                split.Panel2MinSize = 0;
                split.SplitterDistance = Math.Max(0,
                    Math.Min(desiredDistance, Math.Max(0, dimension - 1)));

                // Move the divider into the final valid range before applying
                // Panel2MinSize; otherwise its setter can reject the old position.
                split.Panel1MinSize = panel1Minimum;
                split.SplitterDistance = desiredDistance;
                split.Panel2MinSize = panel2Minimum;
                split.SplitterDistance = desiredDistance;
                _splitLayoutInitialized = true;
            }
            catch (Exception ex)
            {
                NLog.LogManager.GetCurrentClassLogger().Error(
                    "BACnet SplitContainer yerleşimi ayarlanamadı: " + ex);
                if (_status != null)
                {
                    _status.Text = "Pencere yerleşimi ayarlanamadı; güvenli düzen deneniyor.";
                    _status.ForeColor = Color.Firebrick;
                }
                try
                {
                    split.Panel1MinSize = 0;
                    split.Panel2MinSize = 0;
                    split.SplitterDistance = Math.Max(0,
                        Math.Min(205, Math.Max(0, dimension - 1)));
                }
                catch (Exception fallbackException)
                {
                    NLog.LogManager.GetCurrentClassLogger().Error(
                        "BACnet SplitContainer güvenli düzeni de uygulanamadı: " + fallbackException);
                }
            }
            finally
            {
                _configuringSplitLayout = false;
            }
        }

        private static NumericUpDown CreateNumber(decimal minimum, decimal maximum, decimal value,
            int x, int y, int width)
        {
            NumericUpDown number = new NumericUpDown();
            number.Minimum = minimum;
            number.Maximum = maximum;
            number.Value = value < minimum ? minimum : (value > maximum ? maximum : value);
            number.ThousandsSeparator = true;
            number.SetBounds(x, y, width, 24);
            return number;
        }

        private static DataGridView CreateGrid()
        {
            DataGridView grid = new DataGridView();
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.ReadOnly = true;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            return grid;
        }

        private void DiscoverDevices()
        {
            if (!_client.IsConnected || _busy) return;
            uint low = (uint)_deviceIdLow.Value;
            uint high = (uint)_deviceIdHigh.Value;
            int duration = (int)_scanDuration.Value;
            try { BacNetIpClient.ValidateWhoIsRange(low, high); }
            catch (Exception ex)
            {
                _status.Text = ex.Message;
                _status.ForeColor = Color.Firebrick;
                return;
            }

            _cancelRequested = false;
            _bindingDevices = true;
            _deviceGrid.Rows.Clear();
            _objectGrid.Rows.Clear();
            _allObjects.Clear();
            _selectedDeviceId = 0;
            _bindingDevices = false;
            RunWork("Who-Is gönderiliyor · Device ID " + low + "–" + high + "…", delegate
            {
                return _client.WhoIs(duration, low, high, delegate { return _cancelRequested; },
                    delegate(BacNetRemoteDeviceInfo device)
                    {
                        Ui(delegate
                        {
                            AddDiscoveredDevice(device);
                            _status.Text = "Who-Is taranıyor · " + _deviceGrid.Rows.Count + " cihaz bulundu…";
                        });
                    });
            }, delegate(List<BacNetRemoteDeviceInfo> devices)
            {
                _bindingDevices = true;
                foreach (BacNetRemoteDeviceInfo device in devices)
                    AddDiscoveredDevice(device);
                _bindingDevices = false;
                _status.Text = (_cancelRequested ? "Tarama durduruldu · " : "Tarama tamamlandı · ") +
                    devices.Count + " BACnet cihazı bulundu.";
                _status.ForeColor = devices.Count == 0 ? Color.Firebrick : Color.DarkGreen;
                _readObjectsButton.Enabled = devices.Count > 0;
                _readValuesButton.Enabled = false;
                _openButton.Enabled = false;
                if (devices.Count > 0 && _deviceGrid.Rows.Count > 0)
                {
                    _deviceGrid.CurrentCell = _deviceGrid.Rows[0].Cells[0];
                    _deviceGrid.Rows[0].Selected = true;
                    LoadSelectedObjects();
                }
            });
        }

        private void AddDiscoveredDevice(BacNetRemoteDeviceInfo device)
        {
            if (device == null) return;
            foreach (DataGridViewRow existing in _deviceGrid.Rows)
                if (existing.Tag is BacNetRemoteDeviceInfo &&
                    ((BacNetRemoteDeviceInfo)existing.Tag).InstanceNumber == device.InstanceNumber)
                    return;

            bool previousBinding = _bindingDevices;
            _bindingDevices = true;
            int rowIndex = _deviceGrid.Rows.Add(
                device.InstanceNumber.ToString(),
                String.IsNullOrEmpty(device.ObjectName) ? "Okunmadı" : device.ObjectName,
                String.IsNullOrEmpty(device.ModelName) ? "—" : device.ModelName,
                device.EndPoint == null ? "" : device.EndPoint.Address + ":" + device.EndPoint.Port,
                device.VendorId.ToString(),
                String.IsNullOrEmpty(device.VendorName) ? BacNetIpClient.GetVendorName(device.VendorId) : device.VendorName,
                device.MaxApduLength.ToString(),
                device.Segmentation.ToString());
            _deviceGrid.Rows[rowIndex].Tag = device;
            _bindingDevices = previousBinding;
        }

        private void UpdateDeviceMetadataRow(BacNetRemoteDeviceInfo device)
        {
            foreach (DataGridViewRow row in _deviceGrid.Rows)
            {
                if (Object.ReferenceEquals(row.Tag, device))
                {
                    row.Cells["ObjectName"].Value = String.IsNullOrEmpty(device.ObjectName) ? "Okunamadı" : device.ObjectName;
                    row.Cells["ModelName"].Value = String.IsNullOrEmpty(device.ModelName) ? "—" : device.ModelName;
                    break;
                }
            }
        }

        private void OnDeviceSelectionChanged(object sender, EventArgs e)
        {
            if (_bindingDevices || _busy) return;
            BacNetRemoteDeviceInfo device = SelectedDevice();
            if (device == null) return;
            if (_selectedDeviceId == device.InstanceNumber) return;
            LoadSelectedObjects();
        }

        private BacNetRemoteDeviceInfo SelectedDevice()
        {
            if (_deviceGrid.CurrentRow == null) return null;
            return _deviceGrid.CurrentRow.Tag as BacNetRemoteDeviceInfo;
        }

        private BacNetObject SelectedObject()
        {
            if (_objectGrid.CurrentRow == null) return null;
            return _objectGrid.CurrentRow.Tag as BacNetObject;
        }

        private void LoadSelectedObjects()
        {
            if (!_client.IsConnected) return;
            BacNetRemoteDeviceInfo device = SelectedDevice();
            if (device == null) return;
            _selectedDeviceId = device.InstanceNumber;

            RunWork("Device " + device.InstanceNumber + " · kimlik ve Object_List okunuyor…", delegate
            {
                _client.ReadDeviceMetadata(device, Math.Min(_timeoutMs, 1000));
                return _client.ReadObjectList(device.InstanceNumber, _timeoutMs);
            }, delegate(List<BacNetObject> objects)
            {
                UpdateDeviceMetadataRow(device);
                _allObjects.Clear();
                _allObjects.AddRange(objects);
                RebuildObjectTypeFilter();
                ApplyObjectFilters();
                _status.Text = "Device " + device.InstanceNumber + " · " + objects.Count + " nesne listelendi.";
                _status.ForeColor = Color.DarkGreen;
            });
        }

        private void RebuildObjectTypeFilter()
        {
            string previous = _objectTypeFilter.SelectedItem as string;
            _objectTypeFilter.Items.Clear();
            _objectTypeFilter.Items.Add("Tüm türler");
            List<string> types = new List<string>();
            foreach (BacNetObject obj in _allObjects)
            {
                string type = obj.ObjectType.ToString().Replace("OBJECT_", "");
                if (!types.Contains(type)) types.Add(type);
            }
            types.Sort();
            foreach (string type in types) _objectTypeFilter.Items.Add(type);
            int selected = _objectTypeFilter.Items.IndexOf(previous);
            _objectTypeFilter.SelectedIndex = selected >= 0 ? selected : 0;
        }

        private void ApplyObjectFilters()
        {
            if (_objectGrid == null) return;
            _objectGrid.Rows.Clear();
            string search = (_objectSearch.Text ?? "").Trim();
            string selectedType = _objectTypeFilter.SelectedItem as string;
            foreach (BacNetObject obj in _allObjects)
            {
                string type = obj.ObjectType.ToString().Replace("OBJECT_", "");
                string id = GetObjectTypeCode(obj.ObjectType) + ":" + obj.ObjectId;
                if (!String.IsNullOrEmpty(selectedType) && selectedType != "Tüm türler" && type != selectedType)
                    continue;
                if (search.Length > 0 &&
                    id.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    type.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    obj.ObjectId.ToString().IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                int rowIndex = _objectGrid.Rows.Add(id, type, obj.ObjectId.ToString(), "—", "Çift tık: özellikler");
                _objectGrid.Rows[rowIndex].Tag = obj;
            }
            _readValuesButton.Enabled = _client.IsConnected && !_busy && _objectGrid.Rows.Count > 0;
            _openButton.Enabled = _client.IsConnected && !_busy && SelectedObject() != null;
            if (_status != null && _objectGrid.Rows.Count != _allObjects.Count)
                _status.Text = _objectGrid.Rows.Count + " / " + _allObjects.Count + " nesne gösteriliyor.";
        }

        private void ReadVisibleValues()
        {
            if (!_client.IsConnected || _busy) return;
            List<BacNetObject> visible = new List<BacNetObject>();
            foreach (DataGridViewRow row in _objectGrid.Rows)
            {
                BacNetObject obj = row.Tag as BacNetObject;
                if (obj != null) visible.Add(obj);
            }
            if (visible.Count == 0) return;

            _cancelRequested = false;
            _busy = true;
            _discoverButton.Enabled = false;
            _readObjectsButton.Enabled = false;
            _readValuesButton.Enabled = false;
            _openButton.Enabled = false;
            _cancelButton.Enabled = true;
            _status.Text = "Present Value okunuyor: 0 / " + visible.Count;
            _status.ForeColor = Color.RoyalBlue;

            ThreadPool.QueueUserWorkItem(delegate
            {
                int completed = 0;
                foreach (BacNetObject obj in visible)
                {
                    if (_cancelRequested) break;
                    string valueText = "Okunamadı";
                    try
                    {
                        BacNetProperty property = _client.ReadPropertyRaw(_selectedDeviceId,
                            GetObjectTypeCode(obj.ObjectType) + ":" + obj.ObjectId,
                            BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE,
                            Math.Min(_timeoutMs, 1500));
                        if (property != null && property.Values != null && property.Values.Count > 0)
                            valueText = BacNetIpClient.FormatValue(property.Values[0]);
                        else
                            valueText = "Değer yok";
                    }
                    catch (Exception ex)
                    {
                        valueText = "Hata: " + ShortStatus(ex.Message);
                    }
                    completed++;
                    string result = valueText;
                    Ui(delegate
                    {
                        foreach (DataGridViewRow row in _objectGrid.Rows)
                        {
                            if (Object.ReferenceEquals(row.Tag, obj))
                            {
                                row.Cells["PresentValue"].Value = result;
                                break;
                            }
                        }
                        _status.Text = "Present Value okunuyor: " + completed + " / " + visible.Count;
                    });
                }

                Ui(delegate
                {
                    _busy = false;
                    bool connected = _client.IsConnected;
                    _discoverButton.Enabled = connected;
                    _readObjectsButton.Enabled = connected && SelectedDevice() != null;
                    _readValuesButton.Enabled = connected && _objectGrid.Rows.Count > 0;
                    _openButton.Enabled = connected && SelectedObject() != null;
                    _cancelButton.Enabled = false;
                    _status.Text = (_cancelRequested ? "Okuma durduruldu · " : "Okuma tamamlandı · ") +
                        completed + " / " + visible.Count + " nokta işlendi.";
                    _status.ForeColor = _cancelRequested ? Color.DarkOrange : Color.DarkGreen;
                });
            });
        }

        private static string ShortStatus(string value)
        {
            if (String.IsNullOrEmpty(value)) return "yanıt yok";
            value = value.Replace("\\r", " ").Replace("\\n", " ");
            return value.Length > 36 ? value.Substring(0, 36) + "…" : value;
        }

        private void OpenSelectedObject()
        {
            BacNetObject obj = SelectedObject();
            BacNetRemoteDeviceInfo device = SelectedDevice();
            if (obj == null || device == null) return;

            using (BacNetObjectPropertiesForm form = new BacNetObjectPropertiesForm(
                _client, device.InstanceNumber, obj, _timeoutMs))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                    _status.Text = "Özellikler güncellendi · " + GetObjectTypeCode(obj.ObjectType) + ":" + obj.ObjectId;
            }
        }

        private void RunWork<T>(string message, Func<T> work, Action<T> completed)
        {
            if (_busy) return;
            _busy = true;
            _discoverButton.Enabled = false;
            _readObjectsButton.Enabled = false;
            _readValuesButton.Enabled = false;
            _openButton.Enabled = false;
            _cancelButton.Enabled = message.StartsWith("Who-Is", StringComparison.Ordinal);
            _status.Text = message;
            _status.ForeColor = Color.RoyalBlue;

            ThreadPool.QueueUserWorkItem(delegate
            {
                T result = default(T);
                Exception error = null;
                try { result = work(); }
                catch (Exception ex) { error = ex; }

                Ui(delegate
                {
                    _busy = false;
                    bool connected = _client.IsConnected;
                    _discoverButton.Enabled = connected;
                    _cancelButton.Enabled = false;
                    _readObjectsButton.Enabled = connected && SelectedDevice() != null;
                    _readValuesButton.Enabled = connected && _objectGrid.Rows.Count > 0;
                    _openButton.Enabled = connected && SelectedObject() != null;
                    if (error != null)
                    {
                        _status.Text = "Hata: " + error.Message;
                        _status.ForeColor = Color.Firebrick;
                        return;
                    }
                    completed(result);
                });
            });
        }

        private void Ui(Action action)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private static string GetObjectTypeCode(BacNetEnums.BACNET_OBJECT_TYPE type)
        {
            switch (type)
            {
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_INPUT: return "AI";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_OUTPUT: return "AO";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_ANALOG_VALUE: return "AV";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_INPUT: return "BI";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_OUTPUT: return "BO";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_BINARY_VALUE: return "BV";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_DEVICE: return "DEV";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_INPUT: return "MI";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_OUTPUT: return "MO";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_MULTI_STATE_VALUE: return "MV";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_SCHEDULE: return "SCH";
                case BacNetEnums.BACNET_OBJECT_TYPE.OBJECT_TRENDLOG: return "TL";
                default: return type.ToString().Replace("OBJECT_", "");
            }
        }
    }
}
