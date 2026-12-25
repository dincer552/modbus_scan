using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Types;

namespace ModbusScan
{
    /// <summary>Stage 2: discovers BACnet devices and lists each device's Object_List.</summary>
    public class BacNetDeviceBrowserForm : Form
    {
        private readonly BacNetIpClient _client;
        private readonly int _timeoutMs;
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

        public BacNetDeviceBrowserForm(BacNetIpClient client, int timeoutMs)
        {
            _client = client;
            _timeoutMs = timeoutMs < 100 ? 3000 : timeoutMs;
            BuildUi();
            Shown += delegate
            {
                ConfigureSplitLayout();
                if (_deviceObjectSplit != null)
                    _deviceObjectSplit.SizeChanged += OnDeviceObjectSplitSizeChanged;
                LoadKnownDevicesOrDiscover();
            };
        }

        private void BuildUi()
        {
            Text = "BACnet/IP · Cihaz ve nokta keşfi";
            ClientSize = new Size(1120, 720);
            MinimumSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.5f);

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
            _status.Text = "BACnet/IP ağı hazır.";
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
            _scanDuration = CreateNumber(100, 120000, _timeoutMs, 540, 50, 100);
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

            Controls.Add(split);
            Controls.Add(toolbar);
            FormClosing += delegate { _cancelRequested = true; };
            BacNetUiTheme.ApplyStage(this, 2, "Cihaz tarama ve nokta listesi",
                "Who-Is keşfi, Device ID aralığı, Object_List, filtreleme ve toplu Present Value okuma.");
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

        private void LoadKnownDevicesOrDiscover()
        {
            List<BacNetRemoteDeviceInfo> known = new List<BacNetRemoteDeviceInfo>(_client.DiscoveredDevices);
            if (known.Count == 0)
            {
                DiscoverDevices();
                return;
            }

            _bindingDevices = true;
            _deviceGrid.Rows.Clear();
            _objectGrid.Rows.Clear();
            _allObjects.Clear();
            foreach (BacNetRemoteDeviceInfo device in known)
                AddDiscoveredDevice(device);
            _bindingDevices = false;

            _status.Text = known.Count + " kayıtlı / manuel cihaz hazır. İsterseniz ağ keşfini başlatın.";
            _status.ForeColor = Color.DarkGreen;
            _readObjectsButton.Enabled = known.Count > 0;
            if (_deviceGrid.Rows.Count > 0)
            {
                _deviceGrid.CurrentCell = _deviceGrid.Rows[0].Cells[0];
                _deviceGrid.Rows[0].Selected = true;
                LoadSelectedObjects();
            }
        }

        private void DiscoverDevices()
        {
            uint low = (uint)_deviceIdLow.Value;
            uint high = (uint)_deviceIdHigh.Value;
            int duration = (int)_scanDuration.Value;
            if (_busy) return;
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
            _readValuesButton.Enabled = !_busy && _objectGrid.Rows.Count > 0;
            _openButton.Enabled = !_busy && SelectedObject() != null;
            if (_status != null && _objectGrid.Rows.Count != _allObjects.Count)
                _status.Text = _objectGrid.Rows.Count + " / " + _allObjects.Count + " nesne gösteriliyor.";
        }

        private void ReadVisibleValues()
        {
            if (_busy) return;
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
                    _discoverButton.Enabled = true;
                    _readObjectsButton.Enabled = SelectedDevice() != null;
                    _readValuesButton.Enabled = _objectGrid.Rows.Count > 0;
                    _openButton.Enabled = SelectedObject() != null;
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
                    _discoverButton.Enabled = true;
                    _cancelButton.Enabled = false;
                    _readObjectsButton.Enabled = SelectedDevice() != null;
                    _readValuesButton.Enabled = _objectGrid.Rows.Count > 0;
                    _openButton.Enabled = SelectedObject() != null;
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