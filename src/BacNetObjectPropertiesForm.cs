using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using ModbusScan.BACnet;
using ModbusScan.BACnet.Types;

namespace ModbusScan
{
    /// <summary>Stage 3: reads an object's properties and opens a value window per property.</summary>
    public class BacNetObjectPropertiesForm : Form
    {
        private sealed class PropertySpec
        {
            public string Name;
            public BacNetEnums.BACNET_PROPERTY_ID Id;
            public PropertySpec(string name, BacNetEnums.BACNET_PROPERTY_ID id) { Name = name; Id = id; }
        }

        private sealed class PropertyRow
        {
            public PropertySpec Spec;
            public object Value;
            public string ValueText;
            public string Status;
            public bool Writable;
        }

        private readonly BacNetIpClient _client;
        private readonly uint _deviceId;
        private readonly BacNetObject _object;
        private readonly int _timeoutMs;
        private readonly List<PropertyRow> _rows = new List<PropertyRow>();
        private DataGridView _grid;
        private Label _status;
        private Button _refresh;
        private Button _open;
        private bool _busy;

        public BacNetObjectPropertiesForm(BacNetIpClient client, uint deviceId, BacNetObject obj, int timeoutMs)
        {
            _client = client;
            _deviceId = deviceId;
            _object = obj;
            _timeoutMs = timeoutMs < 100 ? 3000 : timeoutMs;
            BuildUi();
            Shown += delegate { LoadProperties(); };
        }

        private void BuildUi()
        {
            string code = GetObjectTypeCode(_object.ObjectType) + ":" + _object.ObjectId;
            Text = "BACnet özellikleri · " + code + " · Device " + _deviceId;
            ClientSize = new Size(920, 620);
            MinimumSize = new Size(820, 520);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);

            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Top;
            toolbar.Height = 48;

            _refresh = new Button();
            _refresh.Text = "Özellikleri oku";
            _refresh.SetBounds(10, 9, 118, 29);
            _refresh.Click += delegate { LoadProperties(); };
            toolbar.Controls.Add(_refresh);

            _open = new Button();
            _open.Text = "Seçili değeri aç";
            _open.SetBounds(136, 9, 126, 29);
            _open.Enabled = false;
            _open.Click += delegate { OpenSelected(); };
            toolbar.Controls.Add(_open);

            _status = new Label();
            _status.Text = "Özellikler okunmaya hazır.";
            _status.SetBounds(276, 13, 480, 22);
            _status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _status.ForeColor = Color.DimGray;
            toolbar.Controls.Add(_status);

            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.ReadOnly = true;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.FixedSingle;
            _grid.Columns.Add("Property", "BACnet özelliği");
            _grid.Columns.Add("Value", "Okunan değer");
            _grid.Columns.Add("Access", "Erişim");
            _grid.Columns.Add("Status", "Durum");
            _grid.Columns[0].Width = 190;
            _grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _grid.Columns[2].Width = 90;
            _grid.Columns[3].Width = 130;
            _grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { OpenSelected(); };
            _grid.SelectionChanged += delegate { _open.Enabled = !_busy && SelectedRow() != null; };

            Controls.Add(_grid);
            Controls.Add(toolbar);
            BacNetUiTheme.ApplyStage(this, 3, "Nesne özellikleri",
                "Seçilen BACnet nesnesinin özelliklerini okuyun; izin verilen değerleri açıp düzenleyin.");
        }

        private static PropertySpec[] GetPropertySpecs()
        {
            return new PropertySpec[]
            {
                new PropertySpec("Object Name", BacNetEnums.BACNET_PROPERTY_ID.PROP_OBJECT_NAME),
                new PropertySpec("Description", BacNetEnums.BACNET_PROPERTY_ID.PROP_DESCRIPTION),
                new PropertySpec("Present Value", BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE),
                new PropertySpec("Out Of Service", BacNetEnums.BACNET_PROPERTY_ID.PROP_OUT_OF_SERVICE),
                new PropertySpec("Status Flags", BacNetEnums.BACNET_PROPERTY_ID.PROP_STATUS_FLAGS),
                new PropertySpec("Event State", BacNetEnums.BACNET_PROPERTY_ID.PROP_EVENT_STATE),
                new PropertySpec("Reliability", BacNetEnums.BACNET_PROPERTY_ID.PROP_RELIABILITY),
                new PropertySpec("Units", BacNetEnums.BACNET_PROPERTY_ID.PROP_UNITS),
                new PropertySpec("Active Text", BacNetEnums.BACNET_PROPERTY_ID.PROP_ACTIVE_TEXT),
                new PropertySpec("Inactive Text", BacNetEnums.BACNET_PROPERTY_ID.PROP_INACTIVE_TEXT),
                new PropertySpec("Number Of States", BacNetEnums.BACNET_PROPERTY_ID.PROP_NUMBER_OF_STATES),
                new PropertySpec("State Text", BacNetEnums.BACNET_PROPERTY_ID.PROP_STATE_TEXT),
                new PropertySpec("Polarity", BacNetEnums.BACNET_PROPERTY_ID.PROP_POLARITY),
                new PropertySpec("Priority Array", BacNetEnums.BACNET_PROPERTY_ID.PROP_PRIORITY_ARRAY),
                new PropertySpec("Relinquish Default", BacNetEnums.BACNET_PROPERTY_ID.PROP_RELINQUISH_DEFAULT),
                new PropertySpec("Application Software Version", BacNetEnums.BACNET_PROPERTY_ID.PROP_APPLICATION_SOFTWARE_VERSION),
                new PropertySpec("Firmware Revision", BacNetEnums.BACNET_PROPERTY_ID.PROP_FIRMWARE_REVISION),
                new PropertySpec("Location", BacNetEnums.BACNET_PROPERTY_ID.PROP_LOCATION),
                new PropertySpec("Minimum Present Value", BacNetEnums.BACNET_PROPERTY_ID.PROP_MIN_PRES_VALUE),
                new PropertySpec("Maximum Present Value", BacNetEnums.BACNET_PROPERTY_ID.PROP_MAX_PRES_VALUE),
                new PropertySpec("High Limit", BacNetEnums.BACNET_PROPERTY_ID.PROP_HIGH_LIMIT),
                new PropertySpec("Low Limit", BacNetEnums.BACNET_PROPERTY_ID.PROP_LOW_LIMIT),
                new PropertySpec("Resolution", BacNetEnums.BACNET_PROPERTY_ID.PROP_RESOLUTION),
                new PropertySpec("COV Increment", BacNetEnums.BACNET_PROPERTY_ID.PROP_COV_INCREMENT),
                new PropertySpec("Limit Enable", BacNetEnums.BACNET_PROPERTY_ID.PROP_LIMIT_ENABLE),
                new PropertySpec("Ack Required", BacNetEnums.BACNET_PROPERTY_ID.PROP_ACK_REQUIRED),
                new PropertySpec("Notify Type", BacNetEnums.BACNET_PROPERTY_ID.PROP_NOTIFY_TYPE),
                new PropertySpec("Event Enable", BacNetEnums.BACNET_PROPERTY_ID.PROP_EVENT_ENABLE),
                new PropertySpec("Alarm Value", BacNetEnums.BACNET_PROPERTY_ID.PROP_ALARM_VALUE),
                new PropertySpec("Priority", BacNetEnums.BACNET_PROPERTY_ID.PROP_PRIORITY),
                new PropertySpec("Priority For Writing", BacNetEnums.BACNET_PROPERTY_ID.PROP_PRIORITY_FOR_WRITING),
                new PropertySpec("Vendor Name", BacNetEnums.BACNET_PROPERTY_ID.PROP_VENDOR_NAME),
                new PropertySpec("Vendor Identifier", BacNetEnums.BACNET_PROPERTY_ID.PROP_VENDOR_IDENTIFIER),
                new PropertySpec("Protocol Version", BacNetEnums.BACNET_PROPERTY_ID.PROP_PROTOCOL_VERSION),
                new PropertySpec("Protocol Revision", BacNetEnums.BACNET_PROPERTY_ID.PROP_PROTOCOL_REVISION),
                new PropertySpec("System Status", BacNetEnums.BACNET_PROPERTY_ID.PROP_SYSTEM_STATUS)
            };
        }

        private void LoadProperties()
        {
            if (_busy) return;
            _busy = true;
            _refresh.Enabled = false;
            _open.Enabled = false;
            _status.Text = "BACnet özellikleri tek tek okunuyor…";
            _status.ForeColor = Color.RoyalBlue;

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PropertyRow> result = new List<PropertyRow>();
                foreach (PropertySpec spec in GetPropertySpecs())
                {
                    PropertyRow row = new PropertyRow();
                    row.Spec = spec;
                    row.Writable = BacNetIpClient.CanWriteProperty(_object.ObjectType, spec.Id);
                    try
                    {
                        BacNetProperty property = _client.ReadPropertyRaw(_deviceId,
                            GetObjectTypeCode(_object.ObjectType) + ":" + _object.ObjectId,
                            spec.Id, _timeoutMs);
                        if (property == null || property.Values == null || property.Values.Count == 0)
                        {
                            row.ValueText = "";
                            row.Status = "Yanıt yok";
                        }
                        else
                        {
                            row.Value = property.Values[0];
                            row.ValueText = JoinValues(property.Values);
                            row.Status = "Okundu";
                        }
                    }
                    catch (Exception ex)
                    {
                        row.ValueText = "";
                        row.Status = "Desteklenmiyor / " + ShortError(ex.Message);
                    }
                    result.Add(row);
                }

                Ui(delegate
                {
                    _rows.Clear();
                    _rows.AddRange(result);
                    _grid.Rows.Clear();
                    int readable = 0;
                    foreach (PropertyRow row in _rows)
                    {
                        bool hasValue = row.Value != null;
                        if (hasValue) readable++;
                        int index = _grid.Rows.Add(row.Spec.Name, row.ValueText,
                            row.Writable && hasValue ? "Yazılabilir" : "Salt okunur",
                            row.Status);
                        _grid.Rows[index].Tag = row;
                    }
                    _busy = false;
                    _refresh.Enabled = true;
                    _open.Enabled = SelectedRow() != null;
                    _status.Text = readable + " / " + _rows.Count + " özellik okundu. Satıra çift tıklayarak ayrıntıyı açın.";
                    _status.ForeColor = readable > 0 ? Color.DarkGreen : Color.Firebrick;
                });
            });
        }

        private PropertyRow SelectedRow()
        {
            if (_grid.CurrentRow == null) return null;
            return _grid.CurrentRow.Tag as PropertyRow;
        }

        private void OpenSelected()
        {
            PropertyRow row = SelectedRow();
            if (row == null) return;
            using (BacNetPropertyValueForm form = new BacNetPropertyValueForm(
                _client, _deviceId, _object, row.Spec.Name, row.Spec.Id, row.Value, row.Writable, _timeoutMs))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                    LoadProperties();
            }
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

        private static string JoinValues(System.Collections.ArrayList values)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (object value in values)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(BacNetIpClient.FormatValue(value));
            }
            return sb.ToString();
        }

        private static string ShortError(string value)
        {
            if (String.IsNullOrEmpty(value)) return "hata";
            value = value.Replace("\r", " ").Replace("\n", " ");
            return value.Length > 48 ? value.Substring(0, 48) + "…" : value;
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

    /// <summary>Modal value view/editor; writes are limited to known commandable properties.</summary>
    public class BacNetPropertyValueForm : Form
    {
        private readonly BacNetIpClient _client;
        private readonly uint _deviceId;
        private readonly BacNetObject _object;
        private readonly string _objectId;
        private readonly string _propertyName;
        private readonly BacNetEnums.BACNET_PROPERTY_ID _propertyId;
        private object _currentValue;
        private readonly bool _writable;
        private readonly int _timeoutMs;
        private TextBox _txtValue;
        private Label _status;
        private Button _write;
        private Button _refresh;

        public BacNetPropertyValueForm(BacNetIpClient client, uint deviceId, BacNetObject obj,
            string propertyName, BacNetEnums.BACNET_PROPERTY_ID propertyId,
            object currentValue, bool writable, int timeoutMs)
        {
            _client = client;
            _deviceId = deviceId;
            _object = obj;
            _objectId = GetObjectTypeCode(obj.ObjectType) + ":" + obj.ObjectId;
            _propertyName = propertyName;
            _propertyId = propertyId;
            _currentValue = currentValue;
            _writable = writable && currentValue != null &&
                BacNetIpClient.CanWriteProperty(obj.ObjectType, propertyId);
            _timeoutMs = timeoutMs < 100 ? 3000 : timeoutMs;
            BuildUi();
        }

        private void BuildUi()
        {
            Text = "BACnet değer · " + _objectId + " · " + _propertyName;
            ClientSize = new Size(520, 245);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);

            Label lblObject = new Label();
            lblObject.Text = "Cihaz: " + _deviceId + "    Nesne: " + _objectId;
            lblObject.SetBounds(14, 16, 490, 22);
            Controls.Add(lblObject);

            Label lblProperty = new Label();
            lblProperty.Text = "Özellik: " + _propertyName;
            lblProperty.SetBounds(14, 46, 490, 22);
            Controls.Add(lblProperty);

            Label lblValue = new Label();
            lblValue.Text = _writable ? "Yeni değer" : "Okunan değer (salt okunur)";
            lblValue.SetBounds(14, 82, 150, 22);
            Controls.Add(lblValue);

            _txtValue = new TextBox();
            _txtValue.Text = BacNetIpClient.FormatValue(_currentValue);
            _txtValue.SetBounds(166, 80, 338, 25);
            _txtValue.ReadOnly = !_writable;
            Controls.Add(_txtValue);

            Label note = new Label();
            note.Text = _writable
                ? "Yazma BACnet WriteProperty ile Priority 10 üzerinden gönderilir. Cihazın yazma izni ayrıca geçerli olmalıdır."
                : "Bu nesne/özellik için yazma etkinleştirilmedi. Değer yalnızca görüntülenir.";
            note.SetBounds(14, 119, 490, 38);
            note.ForeColor = Color.DimGray;
            Controls.Add(note);

            _status = new Label();
            _status.SetBounds(14, 164, 490, 22);
            _status.ForeColor = Color.DimGray;
            Controls.Add(_status);

            _refresh = new Button();
            _refresh.Text = "Yeniden oku";
            _refresh.SetBounds(224, 199, 92, 29);
            _refresh.Click += OnRefresh;
            Controls.Add(_refresh);

            _write = new Button();
            _write.Text = "Yaz";
            _write.SetBounds(322, 199, 82, 29);
            _write.Enabled = _writable;
            _write.Click += OnWrite;
            Controls.Add(_write);

            Button close = new Button();
            close.Text = "Kapat";
            close.SetBounds(412, 199, 92, 29);
            close.DialogResult = DialogResult.Cancel;
            Controls.Add(close);
            CancelButton = close;
            BacNetUiTheme.ApplyCompact(this);
        }

        private void OnRefresh(object sender, EventArgs e)
        {
            _refresh.Enabled = false;
            _write.Enabled = false;
            _status.Text = "Yeniden okunuyor…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                object value = null;
                Exception error = null;
                try
                {
                    BacNetProperty property = _client.ReadPropertyRaw(_deviceId, _objectId, _propertyId, _timeoutMs);
                    if (property != null && property.Values != null && property.Values.Count > 0)
                        value = property.Values[0];
                }
                catch (Exception ex) { error = ex; }

                Ui(delegate
                {
                    _refresh.Enabled = true;
                    _write.Enabled = _writable;
                    if (error != null)
                    {
                        _status.Text = "Okuma hatası: " + error.Message;
                        _status.ForeColor = Color.Firebrick;
                    }
                    else
                    {
                        _currentValue = value;
                        _txtValue.Text = BacNetIpClient.FormatValue(value);
                        _write.Enabled = _writable && value != null;
                        _status.Text = "Değer güncellendi.";
                        _status.ForeColor = Color.DarkGreen;
                    }
                });
            });
        }

        private void OnWrite(object sender, EventArgs e)
        {
            if (!_writable) return;
            DialogResult confirm = MessageBox.Show(this,
                "Bu BACnet değeri gerçek cihaza yazılacak ve otomasyon davranışını değiştirebilir. Devam edilsin mi?",
                "BACnet WriteProperty onayı", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            object value;
            try { value = BacNetIpClient.CreateWritableValue(_currentValue, _txtValue.Text.Trim()); }
            catch (Exception ex)
            {
                _status.Text = ex.Message;
                _status.ForeColor = Color.Firebrick;
                return;
            }

            _write.Enabled = false;
            _refresh.Enabled = false;
            _status.Text = "WriteProperty gönderiliyor…";
            _status.ForeColor = Color.RoyalBlue;

            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception error = null;
                Exception readBackError = null;
                string status = null;
                object readBack = null;
                try
                {
                    status = _client.WriteProperty(_deviceId, _objectId, _propertyId, value, _timeoutMs);
                    try
                    {
                        BacNetProperty property = _client.ReadPropertyRaw(_deviceId, _objectId, _propertyId, _timeoutMs);
                        if (property != null && property.Values != null && property.Values.Count > 0)
                            readBack = property.Values[0];
                    }
                    catch (Exception ex) { readBackError = ex; }
                }
                catch (Exception ex) { error = ex; }

                Ui(delegate
                {
                    _write.Enabled = _writable;
                    _refresh.Enabled = true;
                    if (error != null)
                    {
                        _status.Text = "WriteProperty başarısız: " + error.Message;
                        _status.ForeColor = Color.Firebrick;
                    }
                    else if (readBack == null)
                    {
                        _status.Text = "WriteProperty kabul edildi (" + status +
                            "), ancak geri okuma doğrulanamadı" +
                            (readBackError == null ? "." : ": " + readBackError.Message);
                        _status.ForeColor = Color.DarkOrange;
                    }
                    else
                    {
                        _currentValue = readBack;
                        _txtValue.Text = BacNetIpClient.FormatValue(readBack);
                        _write.Enabled = _writable;
                        _status.Text = "Yazma onaylandı (" + status + "), geri okuma yapıldı.";
                        _status.ForeColor = Color.DarkGreen;
                        DialogResult = DialogResult.OK;
                    }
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