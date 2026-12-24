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
        private Label _status;
        private bool _busy;
        private bool _bindingDevices;
        private uint _selectedDeviceId;

        public BacNetDeviceBrowserForm(BacNetIpClient client, int timeoutMs)
        {
            _client = client;
            _timeoutMs = timeoutMs < 100 ? 3000 : timeoutMs;
            BuildUi();
            Shown += delegate { DiscoverDevices(); };
        }

        private void BuildUi()
        {
            Text = "BACnet/IP · Cihaz ve nesne listesi";
            ClientSize = new Size(900, 620);
            MinimumSize = new Size(760, 500);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);

            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 48;

            _discoverButton = new Button();
            _discoverButton.Text = "Who-Is ile cihazları tara";
            _discoverButton.SetBounds(10, 9, 170, 29);
            _discoverButton.Click += delegate { DiscoverDevices(); };
            toolbar.Controls.Add(_discoverButton);

            _readObjectsButton = new Button();
            _readObjectsButton.Text = "Nesneleri getir";
            _readObjectsButton.SetBounds(188, 9, 110, 29);
            _readObjectsButton.Enabled = false;
            _readObjectsButton.Click += delegate { LoadSelectedObjects(); };
            toolbar.Controls.Add(_readObjectsButton);

            _openButton = new Button();
            _openButton.Text = "Özellikleri aç";
            _openButton.SetBounds(306, 9, 110, 29);
            _openButton.Enabled = false;
            _openButton.Click += delegate { OpenSelectedObject(); };
            toolbar.Controls.Add(_openButton);

            _status = new Label();
            _status.Text = "BACnet/IP ağı hazır.";
            _status.SetBounds(430, 13, 450, 22);
            _status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _status.ForeColor = Color.DimGray;
            toolbar.Controls.Add(_status);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.SplitterDistance = 190;
            split.Panel1MinSize = 120;
            split.Panel2MinSize = 180;

            _deviceGrid = CreateGrid();
            _deviceGrid.Dock = DockStyle.Fill;
            _deviceGrid.Columns.Add("DeviceId", "Device ID");
            _deviceGrid.Columns.Add("Address", "IP / UDP");
            _deviceGrid.Columns.Add("Vendor", "Vendor ID");
            _deviceGrid.Columns.Add("Apdu", "Max APDU");
            _deviceGrid.Columns.Add("Segmentation", "Segmentation");
            _deviceGrid.Columns[0].Width = 110;
            _deviceGrid.Columns[1].Width = 180;
            _deviceGrid.Columns[2].Width = 100;
            _deviceGrid.Columns[3].Width = 100;
            _deviceGrid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _deviceGrid.SelectionChanged += OnDeviceSelectionChanged;
            split.Panel1.Controls.Add(_deviceGrid);

            Panel objectHeader = new Panel();
            objectHeader.Dock = DockStyle.Top;
            objectHeader.Height = 30;
            Label objectLabel = new Label();
            objectLabel.Text = "Seçilen cihazın BACnet nesneleri (Object_List)";
            objectLabel.SetBounds(8, 5, 600, 20);
            objectHeader.Controls.Add(objectLabel);

            _objectGrid = CreateGrid();
            _objectGrid.Dock = DockStyle.Fill;
            _objectGrid.Columns.Add("ObjectId", "Nesne kimliği");
            _objectGrid.Columns.Add("ObjectType", "Nesne türü");
            _objectGrid.Columns.Add("Instance", "Instance");
            _objectGrid.Columns.Add("Hint", "Açıklama");
            _objectGrid.Columns[0].Width = 180;
            _objectGrid.Columns[1].Width = 230;
            _objectGrid.Columns[2].Width = 100;
            _objectGrid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _objectGrid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { OpenSelectedObject(); };
            _objectGrid.SelectionChanged += delegate
            {
                _openButton.Enabled = !_busy && SelectedObject() != null;
            };

            split.Panel2.Controls.Add(_objectGrid);
            split.Panel2.Controls.Add(objectHeader);

            Controls.Add(split);
            Controls.Add(toolbar);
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
            RunWork("BACnet Who-Is gönderiliyor…", delegate
            {
                return _client.WhoIs(_timeoutMs);
            }, delegate(List<BacNetRemoteDeviceInfo> devices)
            {
                _bindingDevices = true;
                _deviceGrid.Rows.Clear();
                _objectGrid.Rows.Clear();
                _selectedDeviceId = 0;
                foreach (BacNetRemoteDeviceInfo device in devices)
                {
                    int rowIndex = _deviceGrid.Rows.Add(
                        device.InstanceNumber.ToString(),
                        device.EndPoint == null ? "" : device.EndPoint.Address + ":" + device.EndPoint.Port,
                        device.VendorId.ToString(),
                        device.MaxApduLength.ToString(),
                        device.Segmentation.ToString());
                    _deviceGrid.Rows[rowIndex].Tag = device;
                }
                _bindingDevices = false;
                _status.Text = devices.Count + " BACnet cihazı bulundu.";
                _status.ForeColor = devices.Count == 0 ? Color.Firebrick : Color.DarkGreen;
                _readObjectsButton.Enabled = devices.Count > 0;
                _openButton.Enabled = false;
                if (devices.Count > 0)
                {
                    _selectedDeviceId = devices[0].InstanceNumber;
                    _deviceGrid.Rows[0].Selected = true;
                    LoadSelectedObjects();
                }
            });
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

            RunWork("Device " + device.InstanceNumber + " · Object_List okunuyor…", delegate
            {
                return _client.ReadObjectList(device.InstanceNumber, _timeoutMs);
            }, delegate(List<BacNetObject> objects)
            {
                _objectGrid.Rows.Clear();
                foreach (BacNetObject obj in objects)
                {
                    string type = obj.ObjectType.ToString().Replace("OBJECT_", "");
                    string id = GetObjectTypeCode(obj.ObjectType) + ":" + obj.ObjectId;
                    int rowIndex = _objectGrid.Rows.Add(id, type, obj.ObjectId.ToString(), "Çift tık: özellikler");
                    _objectGrid.Rows[rowIndex].Tag = obj;
                }
                _status.Text = "Device " + device.InstanceNumber + " · " + objects.Count + " nesne listelendi.";
                _status.ForeColor = Color.DarkGreen;
                _openButton.Enabled = objects.Count > 0;
            });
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
            _openButton.Enabled = false;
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
                    _readObjectsButton.Enabled = SelectedDevice() != null;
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