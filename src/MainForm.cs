using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using ModbusScan.BACnet;

namespace ModbusScan
{
    public class MainForm : Form
    {
        private readonly ModbusTcpClient _tcp = new ModbusTcpClient();
        private readonly ModbusRtuClient _rtu = new ModbusRtuClient();
        private readonly ModbusRtuOverTcpClient _rtuOverTcp = new ModbusRtuOverTcpClient();
        private readonly BacNetIpClient _bacnet = new BacNetIpClient();

        private GroupBox gbConnection;
        private GroupBox gbRead;
        private TextBox txtIp, txtPort, txtUnit, txtTimeout, txtAddress, txtQuantity, txtLog;
        private ComboBox cmbMode, cmbSerialPort, cmbBaud, cmbParity, cmbStop, cmbFunction, cmbDecode, cmbWordOrder;
        private Label lblIp, lblTcpPort, lblUnit, lblMs, lblCom, lblBaud, lblParity, lblStop;
        private Label lblBacnetSubnet, lblBacnetObject;
        private TextBox txtBacnetSubnet, txtBacnetObject;
        private CheckBox chkConvention;
        private Label lblAddress, lblQuantity, lblDecode, lblWords;
        private Button btnConnect, btnDisconnect, btnRead, btnClear;
        private Button btnBacnetNode, btnBacnetBrowse;
        private int _bacnetTimeoutMs = 3000;
        private string _bacnetLocalIp = "";
        private string _bacnetSubnetMask = "";
        private int _bacnetUdpPort = 47808;
        private bool _bacnetManualTargetEnabled;
        private string _bacnetRemoteIp = "192.168.1.100";
        private int _bacnetRemoteUdpPort = 47808;
        private uint _bacnetRemoteDeviceId = 1001;

        // BACnet IP okuma kontrolleri
        private Label lblBacnetObjectType, lblBacnetObjectInstance, lblBacnetProperty;
        private ComboBox cmbBacnetObjectType;
        private TextBox txtBacnetObjectInstance;
        private ComboBox cmbBacnetProperty;
        private Button btnBacnetWhoIs;

        // BACnet IP cihaz listesi (manuel ekleme)
        private sealed class BacNetDeviceEntry
        {
            public string Name;
            public string Ip;
            public uint DeviceId;
            public string ObjectType;
            public uint ObjectInstance;
            public string PropertyName;
        }
        private readonly List<BacNetDeviceEntry> _bacnetDevices = new List<BacNetDeviceEntry>();
        private DataGridView bacnetDeviceGrid;
        private GroupBox gbBacnetDevices;
        private Label lblBacnetDeviceName, lblBacnetDeviceIp, lblBacnetDeviceId, lblBacnetDeviceObjType, lblBacnetDeviceObjInst, lblBacnetDeviceProp;
        private Button btnBacnetDeviceAdd, btnBacnetDeviceEdit, btnBacnetDeviceDelete, btnBacnetDeviceRead;
        private TextBox txtBacnetDeviceName, txtBacnetDeviceIp, txtBacnetDeviceId, txtBacnetDeviceObjType, txtBacnetDeviceObjInst, txtBacnetDeviceProp;

        // Commissioning / test kaydı
        private DataGridView commissioningGrid;
        private GroupBox gbCommissioning;
        private Button btnCommissioningAdd, btnCommissioningSave, btnCommissioningClear;
        private TextBox txtCommissioningTest, txtCommissioningMethod, txtCommissioningExpected, txtCommissioningResult;
        private CheckBox chkCommissioningPass;
        private Label lblCommissioningTest, lblCommissioningMethod, lblCommissioningExpected, lblCommissioningResult;
        private int _commissioningCounter = 0;
        private Label lblStatus, lblSummary;
        private Label lblScanLive;
        private Label lblUpdate;
        private Button btnCheckUpdate, btnUpdate;
        private Timer updateTimer;
        private Timer firstCheckTimer;
        private UpdateInfo _updateInfo;
        private bool _updateCheckRunning;
        private bool _updateInstallRunning;
        private DataGridView grid;
        private readonly Dictionary<string, string> _definitions = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _portLabels = new Dictionary<string, string>();
        private string _portLabelKey = "";
        private ContextMenuStrip _definitionMenu;
        private ContextMenuStrip _appMenu;
        private Icon _appIcon;

        // Tarama (cihaz keşfi)
        private GroupBox gbScan;
        private Button btnScanRun, btnScanStop;
        private DataGridView scanResultGrid;
        private Panel scanOptions;
        private TextBox txtScanUnitStart, txtScanUnitEnd, txtScanTimeout;
        private Panel scanSerial;
        private CheckBox[] _scanBaudChecks, _scanParityChecks, _scanStopChecks;
        private Label lblScanSerialInfo;
        private static readonly int[] ScanBaudRates = { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };
        private static readonly string[] ScanParityNames = { "Yok", "Tek", "Çift" };
        private static readonly string[] ScanStopNames = { "1", "1.5", "2" };
        private sealed class SerialCombo
        {
            public int Baud;
            public Parity Parity;
            public StopBits Stop;
            public string Text;
        }
        private volatile bool _scanStopRequested;

        // Tarama cihazina baglan
        private Button btnScanToggle;

        // P0/P1 arac butonlari ve ham cerceve kaydi
        private Button btnAdvancedWrite, btnAutoPoll, btnMonitor, btnMultiDevice, btnCsvTools, btnTcpScan, btnProfiles;
        private readonly List<ModbusFrame> _frameLog = new List<ModbusFrame>();
        private readonly object _frameLogLock = new object();
        private FrameMonitorForm _frameMonitor;
        private AutoPollForm _autoPoll;
        private ToolStripMenuItem _themeMenuItem, _highContrastMenuItem, _englishMenuItem;
        private bool _darkTheme, _highContrast;
        private const int MaxFrameLog = 5000;

        // Ana okuma islemi arka plan is parcaciginda calisir; UI donmaz ve Durdur ile iptal edilebilir.
        private volatile bool _reading;
        private volatile bool _readCancelling;
        private System.Threading.CancellationTokenSource _readCts;
        private long _lastReadProgressTicks;

        // Ayar kalıcılığı
        private static string SettingsPath()
        {
            string over = Environment.GetEnvironmentVariable("MODBUSSCAN_SETTINGS");
            if (over != null && over.Trim().Length > 0) return over;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScan");
            return Path.Combine(dir, "settings.txt");
        }

        private void LoadSettings()
        {
            try
            {
                string path = SettingsPath();
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
                foreach (string line in lines)
                {
                    string[] parts = line.Split(new char[] { '=' }, 2);
                    if (parts.Length != 2) continue;
                    string key = parts[0].Trim();
                    string val = parts[1].Trim();
                    switch (key)
                    {
                        case "mode":
                            cmbMode.SelectedIndex = val == "RS485" ? 1 : (val == "BACnet IP" ? 2 : (val == "RTU/TCP" ? 3 : 0));
                            break;
                        case "bacnetlocalip": _bacnetLocalIp = val; break;
                        case "bacnetsubnet": _bacnetSubnetMask = val; break;
                        case "bacnetudpport": { int parsedPort; if (int.TryParse(val, out parsedPort) && parsedPort >= 1 && parsedPort <= 65535) _bacnetUdpPort = parsedPort; break; }
                        case "bacnettimeout": { int parsedTimeout; if (int.TryParse(val, out parsedTimeout) && parsedTimeout >= 100 && parsedTimeout <= 120000) _bacnetTimeoutMs = parsedTimeout; break; }
                        case "bacnetmanual": _bacnetManualTargetEnabled = val == "1"; break;
                        case "bacnetremoteip": _bacnetRemoteIp = val; break;
                        case "bacnetremoteport": { int parsedRemotePort; if (int.TryParse(val, out parsedRemotePort) && parsedRemotePort >= 1 && parsedRemotePort <= 65535) _bacnetRemoteUdpPort = parsedRemotePort; break; }
                        case "bacnetdeviceid": { uint parsedDeviceId; if (uint.TryParse(val, out parsedDeviceId) && parsedDeviceId <= 4194303) _bacnetRemoteDeviceId = parsedDeviceId; break; }
                        case "ip": txtIp.Text = val; break;
                        case "port": txtPort.Text = val; break;
                        case "unit": txtUnit.Text = val; break;
                        case "timeout": txtTimeout.Text = val; break;
                        case "com": SetComboByText(cmbSerialPort, val); break;
                        case "baud": SetComboByText(cmbBaud, val); break;
                        case "parity": SetComboByText(cmbParity, val); break;
                        case "stop": SetComboByText(cmbStop, val); break;
                        case "function": SetComboByText(cmbFunction, val); break;
                        case "address": txtAddress.Text = val; break;
                        case "quantity": txtQuantity.Text = val; break;
                        case "decode": SetComboByText(cmbDecode, val); break;
                        case "wordorder": SetComboByText(cmbWordOrder, val); break;
                        case "convention": chkConvention.Checked = val == "1"; break;
                        case "scanunitstart": txtScanUnitStart.Text = val; break;
                        case "scanunitend": txtScanUnitEnd.Text = val; break;
                        case "scantimeout": txtScanTimeout.Text = val; break;
                        case "scanbauds": ApplyScanChecks(_scanBaudChecks, ScanBaudRates, val); break;
                        case "scanparities": ApplyScanChecks(_scanParityChecks, ScanParityNames, val); break;
                        case "scanstops": ApplyScanChecks(_scanStopChecks, ScanStopNames, val); break;
                        case "theme": _darkTheme = string.Equals(val, "dark", StringComparison.OrdinalIgnoreCase); break;
                        case "contrast": _highContrast = string.Equals(val, "high", StringComparison.OrdinalIgnoreCase); break;
                        case "language": UiText.English = string.Equals(val, "en", StringComparison.OrdinalIgnoreCase); break;
                    }
                }
            }
            catch (Exception) { }
        }

        private static void SetComboByText(ComboBox cmb, string val)
        {
            string wanted = UiText.Source(val);
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                string item = UiText.Source(Convert.ToString(cmb.Items[i]));
                if (string.Equals(item, wanted, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
        }

        private static void ApplyScanChecks(CheckBox[] checks, int[] values, string csv)
        {
            string[] parts = csv.Split(',');
            for (int i = 0; i < checks.Length; i++)
            {
                bool found = false;
                for (int j = 0; j < parts.Length; j++)
                    if (parts[j].Trim() == values[i].ToString()) { found = true; break; }
                checks[i].Checked = found;
            }
        }

        private static void ApplyScanChecks(CheckBox[] checks, string[] values, string csv)
        {
            string[] parts = csv.Split(',');
            for (int i = 0; i < checks.Length; i++)
            {
                bool found = false;
                for (int j = 0; j < parts.Length; j++)
                    if (string.Equals(parts[j].Trim(), values[i], StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                checks[i].Checked = found;
            }
        }

        private static string CheckedCsv(CheckBox[] checks, int[] values)
        {
            List<string> sel = new List<string>();
            for (int i = 0; i < checks.Length; i++)
                if (checks[i].Checked) sel.Add(values[i].ToString());
            return string.Join(",", sel.ToArray());
        }

        private static string CheckedCsv(CheckBox[] checks, string[] values)
        {
            List<string> sel = new List<string>();
            for (int i = 0; i < checks.Length; i++)
                if (checks[i].Checked) sel.Add(values[i]);
            return string.Join(",", sel.ToArray());
        }

        private void SaveSettings()
        {
            try
            {
                string path = SettingsPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                List<string> lines = new List<string>
                {
                    "mode=" + ModeLabel(),
                    "bacnetlocalip=" + _bacnetLocalIp,
                    "bacnetsubnet=" + _bacnetSubnetMask,
                    "bacnetudpport=" + _bacnetUdpPort.ToString(CultureInfo.InvariantCulture),
                    "bacnettimeout=" + _bacnetTimeoutMs.ToString(CultureInfo.InvariantCulture),
                    "bacnetmanual=" + (_bacnetManualTargetEnabled ? "1" : "0"),
                    "bacnetremoteip=" + _bacnetRemoteIp,
                    "bacnetremoteport=" + _bacnetRemoteUdpPort.ToString(CultureInfo.InvariantCulture),
                    "bacnetdeviceid=" + _bacnetRemoteDeviceId.ToString(CultureInfo.InvariantCulture),
                    "ip=" + txtIp.Text.Trim(),
                    "port=" + txtPort.Text.Trim(),
                    "unit=" + txtUnit.Text.Trim(),
                    "timeout=" + txtTimeout.Text.Trim(),
                    "com=" + cmbSerialPort.Text.Trim(),
                    "baud=" + cmbBaud.Text.Trim(),
                    "parity=" + UiText.Source(cmbParity.Text.Trim()),
                    "stop=" + UiText.Source(cmbStop.Text.Trim()),
                    "function=" + UiText.Source(cmbFunction.Text.Trim()),
                    "address=" + txtAddress.Text.Trim(),
                    "quantity=" + txtQuantity.Text.Trim(),
                    "decode=" + UiText.Source(cmbDecode.Text.Trim()),
                    "wordorder=" + cmbWordOrder.Text.Trim(),
                    "convention=" + (chkConvention.Checked ? "1" : "0"),
                    "scanunitstart=" + txtScanUnitStart.Text.Trim(),
                    "scanunitend=" + txtScanUnitEnd.Text.Trim(),
                    "scantimeout=" + txtScanTimeout.Text.Trim(),
                    "scanbauds=" + CheckedCsv(_scanBaudChecks, ScanBaudRates),
                    "scanparities=" + CheckedCsv(_scanParityChecks, ScanParityNames),
                    "scanstops=" + CheckedCsv(_scanStopChecks, ScanStopNames),
                    "theme=" + (_darkTheme ? "dark" : "light"),
                    "contrast=" + (_highContrast ? "high" : "normal"),
                    "language=" + (UiText.English ? "en" : "tr")
                };
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log("Ayarlar kaydedilemedi: " + ex.Message);
            }
        }

        public MainForm()
        {
            _tcp.FrameCaptured += OnFrameCaptured;
            _rtu.FrameCaptured += OnFrameCaptured;
            _rtuOverTcp.FrameCaptured += OnFrameCaptured;
            BuildUi();
            FormClosing += delegate { SaveSettings(); };
            LoadDefinitions();
            LoadSettings();
            ApplyMode();
            UpdateConnectionState(false);
            RelayoutPanels();
            if (_themeMenuItem != null) _themeMenuItem.Checked = _darkTheme;
            if (_highContrastMenuItem != null) _highContrastMenuItem.Checked = _highContrast;
            if (_englishMenuItem != null) _englishMenuItem.Checked = UiText.English;
            ApplyTheme(_darkTheme);
            ApplyLanguage();
        }

        private ModbusClient Client
        {
            get
            {
                if (SelectedIsBacnet()) return null;
                if (SelectedIsRtu()) return _rtu;
                if (SelectedIsRtuOverTcp()) return _rtuOverTcp;
                return _tcp;
            }
        }

        private bool SelectedIsRtu()
        {
            return cmbMode.SelectedIndex == 1;
        }

        private bool SelectedIsRtuOverTcp()
        {
            return cmbMode.SelectedIndex == 3;
        }

        private string ModeLabel()
        {
            if (SelectedIsBacnet()) return "BACnet IP";
            if (SelectedIsRtu()) return "RS485";
            if (SelectedIsRtuOverTcp()) return "RTU/TCP";
            return "TCP";
        }

        private void BuildUi()
        {
            Text = "Modbus Test v" + typeof(Program).Assembly.GetName().Version.ToString(3);
            ClientSize = new Size(500, 600);
            // Varsayılan 500x600 ama kullanıcı kenardan tutup büyütebilsin; öğeler anchor ile dağılıyor.
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            // MinimumSize çerçeve payını da içerir; pay düşülmezse küçültme sınırı yüzünden
            // istenen 500 px'lik içerik genisligine inilemiyor (ClientSize 502'de takılıyor).
            MinimumSize = new Size(ClientSize.Width + (Size.Width - ClientSize.Width), 430);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 8.25f);
            LoadAppIcon();

            gbConnection = new GroupBox();
            gbConnection.Text = "Bağlantı";
            gbConnection.SetBounds(8, 4, 484, 74);
            gbConnection.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            // Başlık satırındaki seçim kutusu grubun içeriğini TCP / RS485 arasında değiştirir.
            cmbMode = new ComboBox();
            cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbMode.SetBounds(66, 1, 64, 22);
            cmbMode.Items.AddRange(new object[] { "TCP", "RS485", "BACnet IP", "RTU/TCP" });
            cmbMode.SelectedIndex = 0;
            cmbMode.SelectedIndexChanged += OnModeChanged;
            gbConnection.Controls.Add(cmbMode);

            lblIp = MakeLabel("IP", 10, 28);
            txtIp = MakeTextBox("127.0.0.1", 30, 25, 92);
            lblTcpPort = MakeLabel("Port", 128, 28);
            txtPort = MakeTextBox("502", 158, 25, 38);
            lblUnit = MakeLabel("ID", 202, 28);
            txtUnit = MakeTextBox("1", 216, 25, 30);
            lblMs = MakeLabel("ms", 252, 28);
            txtTimeout = MakeTextBox("2000", 268, 25, 40);
            gbConnection.Controls.Add(lblIp);
            gbConnection.Controls.Add(txtIp);
            gbConnection.Controls.Add(lblTcpPort);
            gbConnection.Controls.Add(txtPort);
            gbConnection.Controls.Add(lblUnit);
            gbConnection.Controls.Add(txtUnit);
            gbConnection.Controls.Add(lblMs);
            gbConnection.Controls.Add(txtTimeout);

            lblCom = MakeLabel("COM", 10, 28);
            cmbSerialPort = new ComboBox();
            cmbSerialPort.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSerialPort.SetBounds(42, 25, 68, 22);
            // Açılır listede port adının sağına sürücü açıklaması yazılır (COM14 = USB-SERIAL Ch A).
            cmbSerialPort.DrawMode = DrawMode.OwnerDrawFixed;
            cmbSerialPort.ItemHeight = 16;
            cmbSerialPort.DrawItem += OnPortDrawItem;
            // Listeyi açtıkca yeniden sorgula: dönüştürücü takılıp çıkarılabiliyor.
            cmbSerialPort.DropDown += delegate { RefreshPorts(); };
            lblBaud = MakeLabel("Hz", 114, 28);
            cmbBaud = new ComboBox();
            cmbBaud.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBaud.SetBounds(130, 25, 54, 22);
            cmbBaud.Items.AddRange(new object[] { "1200", "2400", "4800", "9600", "19200", "38400", "57600", "115200" });
            cmbBaud.SelectedIndex = 3;
            lblParity = MakeLabel("Par", 188, 28);
            cmbParity = new ComboBox();
            cmbParity.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbParity.SetBounds(212, 25, 50, 22);
            cmbParity.Items.AddRange(new object[] { "Yok", "Tek", "Çift" });
            cmbParity.SelectedIndex = 0;
            lblStop = MakeLabel("Dur", 266, 28);
            cmbStop = new ComboBox();
            cmbStop.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbStop.SetBounds(290, 25, 40, 22);
            cmbStop.Items.AddRange(new object[] { "1", "1.5", "2" });
            cmbStop.SelectedIndex = 0;
            gbConnection.Controls.Add(lblCom);
            gbConnection.Controls.Add(cmbSerialPort);
            gbConnection.Controls.Add(lblBaud);
            gbConnection.Controls.Add(cmbBaud);
            gbConnection.Controls.Add(lblParity);
            gbConnection.Controls.Add(cmbParity);
            gbConnection.Controls.Add(lblStop);
            gbConnection.Controls.Add(cmbStop);

            // BACnet IP alanları: alt ağ maskesi (port alanında gösterilir) ve nesne tanımlayıcısı.
            lblBacnetSubnet = MakeLabel("Alt Ağ", 114, 28);
            txtBacnetSubnet = MakeTextBox("255.255.255.0", 158, 25, 70);
            lblBacnetObject = MakeLabel("Nesne", 234, 28);
            txtBacnetObject = MakeTextBox("AI:1", 270, 25, 60);
            gbConnection.Controls.Add(lblBacnetSubnet);
            gbConnection.Controls.Add(txtBacnetSubnet);
            gbConnection.Controls.Add(lblBacnetObject);
            gbConnection.Controls.Add(txtBacnetObject);

            // BACnet Node diyalogunu açan buton
            btnBacnetNode = new Button();
            btnBacnetNode.Text = "BACnet Node";
            btnBacnetNode.SetBounds(340, 23, 80, 25);
            btnBacnetNode.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBacnetNode.Click += OnBacnetNode;
            gbConnection.Controls.Add(btnBacnetNode);

            btnConnect = new Button();
            btnConnect.Text = "Bağlan";
            btnConnect.SetBounds(314, 23, 74, 25);
            btnConnect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnConnect.Click += OnConnect;
            gbConnection.Controls.Add(btnConnect);

            btnDisconnect = new Button();
            btnDisconnect.Text = "Kes";
            btnDisconnect.SetBounds(392, 23, 80, 25);
            btnDisconnect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnDisconnect.Click += OnDisconnect;
            btnDisconnect.Enabled = false;
            gbConnection.Controls.Add(btnDisconnect);

            lblStatus = new Label();
            lblStatus.SetBounds(10, 50, 462, 16);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.Text = "Durum: bağlı değil";
            lblStatus.ForeColor = UiTheme.MutedFore;
            gbConnection.Controls.Add(lblStatus);

            gbRead = new GroupBox();
            gbRead.Text = "Okuma";
            gbRead.SetBounds(8, 82, 484, 112);
            gbRead.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            cmbFunction = new ComboBox();
            cmbFunction.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFunction.SetBounds(10, 20, 190, 22);
            cmbFunction.Items.AddRange(new object[] {
                "03 - Holding Register",
                "04 - Input Register",
                "01 - Coil",
                "02 - Discrete Input"
            });
            cmbFunction.SelectedIndex = 0;
            cmbFunction.SelectedIndexChanged += OnFunctionChanged;
            gbRead.Controls.Add(cmbFunction);

            chkConvention = new CheckBox();
            chkConvention.Text = "4xxxx göster";
            chkConvention.SetBounds(208, 23, 96, 18);
            chkConvention.Checked = true;
            chkConvention.CheckedChanged += OnRedisplay;
            gbRead.Controls.Add(chkConvention);

            btnRead = new Button();
            btnRead.Text = "OKU";
            btnRead.SetBounds(312, 19, 76, 25);
            btnRead.Enabled = false;
            btnRead.Click += OnRead;
            gbRead.Controls.Add(btnRead);

            btnClear = new Button();
            btnClear.Text = "Temizle";
            btnClear.SetBounds(392, 19, 80, 25);
            btnClear.Click += OnClear;
            gbRead.Controls.Add(btnClear);

            lblAddress = MakeLabel("Adres", 10, 52);
            gbRead.Controls.Add(lblAddress);
            txtAddress = MakeTextBox("0", 52, 49, 56);
            gbRead.Controls.Add(txtAddress);
            lblQuantity = MakeLabel("Adet", 116, 52);
            gbRead.Controls.Add(lblQuantity);
            txtQuantity = MakeTextBox("10", 142, 49, 44);
            gbRead.Controls.Add(txtQuantity);

            lblDecode = MakeLabel("Değer", 194, 52);
            gbRead.Controls.Add(lblDecode);
            cmbDecode = new ComboBox();
            cmbDecode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDecode.SetBounds(230, 49, 116, 22);
            cmbDecode.Items.AddRange(new object[] {
                "Ondalık (uint16)",
                "İşaretli (int16)",
                "Hex",
                "Float32",
                "Uint32",
                "Int32"
            });
            cmbDecode.SelectedIndex = 0;
            cmbDecode.SelectedIndexChanged += OnRedisplay;
            gbRead.Controls.Add(cmbDecode);

            lblWords = MakeLabel("Kelime", 352, 52);
            gbRead.Controls.Add(lblWords);
            cmbWordOrder = new ComboBox();
            cmbWordOrder.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbWordOrder.SetBounds(396, 49, 76, 22);
            cmbWordOrder.Items.AddRange(new object[] { "ABCD", "CDAB", "BADC", "DCBA" });
            cmbWordOrder.SelectedIndex = 0;
            cmbWordOrder.SelectedIndexChanged += OnRedisplay;
            gbRead.Controls.Add(cmbWordOrder);

            // BACnet IP okuma kontrolleri (yalnız BACnet IP modunda görünür)
            lblBacnetObjectType = MakeLabel("Nesne Türü", 10, 80);
            cmbBacnetObjectType = new ComboBox();
            cmbBacnetObjectType.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBacnetObjectType.SetBounds(70, 77, 80, 22);
            cmbBacnetObjectType.Items.AddRange(new object[] { "AI", "AO", "AV", "BI", "BO", "BV", "DEV" });
            cmbBacnetObjectType.SelectedIndex = 0;
            gbRead.Controls.Add(lblBacnetObjectType);
            gbRead.Controls.Add(cmbBacnetObjectType);

            lblBacnetObjectInstance = MakeLabel("No", 156, 80);
            txtBacnetObjectInstance = MakeTextBox("1", 176, 77, 40);
            gbRead.Controls.Add(lblBacnetObjectInstance);
            gbRead.Controls.Add(txtBacnetObjectInstance);

            lblBacnetProperty = MakeLabel("Özellik", 222, 80);
            cmbBacnetProperty = new ComboBox();
            cmbBacnetProperty.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBacnetProperty.SetBounds(262, 77, 120, 22);
            cmbBacnetProperty.Items.AddRange(new object[] {
                "Present Value",
                "Object Name",
                "Status Flags",
                "Event State",
                "Reliability",
                "Out Of Service",
                "Units"
            });
            cmbBacnetProperty.SelectedIndex = 0;
            gbRead.Controls.Add(lblBacnetProperty);
            gbRead.Controls.Add(cmbBacnetProperty);

            btnBacnetWhoIs = new Button();
            btnBacnetWhoIs.Text = "Who-Is";
            btnBacnetWhoIs.SetBounds(390, 77, 70, 25);
            btnBacnetWhoIs.Click += OnBacnetWhoIs;
            gbRead.Controls.Add(btnBacnetWhoIs);

            // BACnet/IP akışı kendi pencerelerine ayrılır; Modbus okuma alanlarıyla çakışmaz.
            btnBacnetBrowse = new Button();
            btnBacnetBrowse.Text = "BACnet cihazlarını aç…";
            btnBacnetBrowse.SetBounds(12, 20, 190, 28);
            btnBacnetBrowse.Visible = false;
            btnBacnetBrowse.Click += OnBacnetBrowse;
            gbRead.Controls.Add(btnBacnetBrowse);

            // BACnet IP cihaz listesi paneli (manuel cihaz ekleme)
            gbBacnetDevices = new GroupBox();
            gbBacnetDevices.Text = "BACnet Cihazları";
            gbBacnetDevices.SetBounds(8, 110, 484, 100);
            gbBacnetDevices.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbBacnetDevices.Visible = false;

            bacnetDeviceGrid = new DataGridView();
            bacnetDeviceGrid.SetBounds(10, 20, 300, 60);
            bacnetDeviceGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bacnetDeviceGrid.AllowUserToAddRows = false;
            bacnetDeviceGrid.AllowUserToDeleteRows = false;
            bacnetDeviceGrid.RowHeadersVisible = false;
            bacnetDeviceGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            bacnetDeviceGrid.MultiSelect = false;
            bacnetDeviceGrid.ReadOnly = true;
            bacnetDeviceGrid.BackgroundColor = Color.White;
            bacnetDeviceGrid.BorderStyle = BorderStyle.Fixed3D;
            bacnetDeviceGrid.Font = new Font("Consolas", 8.5f);
            bacnetDeviceGrid.Columns.Add(NewColumn("bdevName", "Ad", 80, DataGridViewAutoSizeColumnMode.None, true));
            bacnetDeviceGrid.Columns.Add(NewColumn("bdevIp", "IP", 100, DataGridViewAutoSizeColumnMode.None, true));
            bacnetDeviceGrid.Columns.Add(NewColumn("bdevId", "Cihaz ID", 60, DataGridViewAutoSizeColumnMode.None, true));
            bacnetDeviceGrid.Columns.Add(NewColumn("bdevObj", "Nesne", 60, DataGridViewAutoSizeColumnMode.None, true));
            gbBacnetDevices.Controls.Add(bacnetDeviceGrid);

            // Cihaz ekleme/düzenleme alanları
            int yy = 85;
            lblBacnetDeviceName = MakeLabel("Ad", 10, yy + 2);
            txtBacnetDeviceName = MakeTextBox("", 35, yy, 70);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceName);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceName);

            lblBacnetDeviceIp = MakeLabel("IP", 110, yy + 2);
            txtBacnetDeviceIp = MakeTextBox("192.168.1.100", 130, yy, 80);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceIp);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceIp);

            lblBacnetDeviceId = MakeLabel("Cihaz ID", 215, yy + 2);
            txtBacnetDeviceId = MakeTextBox("1", 255, yy, 40);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceId);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceId);

            lblBacnetDeviceObjType = MakeLabel("Nesne Türü", 300, yy + 2);
            txtBacnetDeviceObjType = MakeTextBox("AI", 355, yy, 40);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceObjType);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceObjType);

            lblBacnetDeviceObjInst = MakeLabel("No", 400, yy + 2);
            txtBacnetDeviceObjInst = MakeTextBox("1", 415, yy, 30);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceObjInst);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceObjInst);

            lblBacnetDeviceProp = MakeLabel("Özellik", 450, yy + 2);
            txtBacnetDeviceProp = MakeTextBox("Present Value", 485, yy, 60);
            gbBacnetDevices.Controls.Add(lblBacnetDeviceProp);
            gbBacnetDevices.Controls.Add(txtBacnetDeviceProp);

            // Butonlar
            btnBacnetDeviceAdd = new Button();
            btnBacnetDeviceAdd.Text = "Ekle";
            btnBacnetDeviceAdd.SetBounds(10, yy + 30, 55, 25);
            btnBacnetDeviceAdd.Click += OnBacnetDeviceAdd;
            gbBacnetDevices.Controls.Add(btnBacnetDeviceAdd);

            btnBacnetDeviceEdit = new Button();
            btnBacnetDeviceEdit.Text = "Düzenle";
            btnBacnetDeviceEdit.SetBounds(70, yy + 30, 60, 25);
            btnBacnetDeviceEdit.Click += OnBacnetDeviceEdit;
            gbBacnetDevices.Controls.Add(btnBacnetDeviceEdit);

            btnBacnetDeviceDelete = new Button();
            btnBacnetDeviceDelete.Text = "Sil";
            btnBacnetDeviceDelete.SetBounds(135, yy + 30, 50, 25);
            btnBacnetDeviceDelete.Click += OnBacnetDeviceDelete;
            gbBacnetDevices.Controls.Add(btnBacnetDeviceDelete);

            btnBacnetDeviceRead = new Button();
            btnBacnetDeviceRead.Text = "Oku";
            btnBacnetDeviceRead.SetBounds(190, yy + 30, 55, 25);
            btnBacnetDeviceRead.Click += OnBacnetDeviceRead;
            gbBacnetDevices.Controls.Add(btnBacnetDeviceRead);

            gbRead.Controls.Add(gbBacnetDevices);

            // Commissioning / test kaydı paneli
            gbCommissioning = new GroupBox();
            gbCommissioning.Text = "Commissioning / Test Kaydı";
            gbCommissioning.SetBounds(8, 216, 484, 100);
            gbCommissioning.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbCommissioning.Visible = false;

            commissioningGrid = new DataGridView();
            commissioningGrid.SetBounds(10, 20, 300, 50);
            commissioningGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            commissioningGrid.AllowUserToAddRows = false;
            commissioningGrid.AllowUserToDeleteRows = false;
            commissioningGrid.RowHeadersVisible = false;
            commissioningGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            commissioningGrid.MultiSelect = false;
            commissioningGrid.ReadOnly = true;
            commissioningGrid.BackgroundColor = Color.White;
            commissioningGrid.BorderStyle = BorderStyle.Fixed3D;
            commissioningGrid.Font = new Font("Consolas", 8.5f);
            commissioningGrid.Columns.Add(NewColumn("cTest", "Test", 80, DataGridViewAutoSizeColumnMode.None, true));
            commissioningGrid.Columns.Add(NewColumn("cMethod", "Yöntem", 80, DataGridViewAutoSizeColumnMode.None, true));
            commissioningGrid.Columns.Add(NewColumn("cExpected", "Beklenen", 70, DataGridViewAutoSizeColumnMode.None, true));
            commissioningGrid.Columns.Add(NewColumn("cResult", "Sonuç", 70, DataGridViewAutoSizeColumnMode.None, true));
            commissioningGrid.Columns.Add(NewColumn("cPass", "Geçti", 30, DataGridViewAutoSizeColumnMode.None, true));
            gbCommissioning.Controls.Add(commissioningGrid);

            int cy = 75;
            lblCommissioningTest = MakeLabel("Test", 10, cy + 2);
            txtCommissioningTest = MakeTextBox("", 35, cy, 70);
            gbCommissioning.Controls.Add(lblCommissioningTest);
            gbCommissioning.Controls.Add(txtCommissioningTest);

            lblCommissioningMethod = MakeLabel("Yöntem", 110, cy + 2);
            txtCommissioningMethod = MakeTextBox("", 145, cy, 70);
            gbCommissioning.Controls.Add(lblCommissioningMethod);
            gbCommissioning.Controls.Add(txtCommissioningMethod);

            lblCommissioningExpected = MakeLabel("Beklenen", 220, cy + 2);
            txtCommissioningExpected = MakeTextBox("", 255, cy, 60);
            gbCommissioning.Controls.Add(lblCommissioningExpected);
            gbCommissioning.Controls.Add(txtCommissioningExpected);

            lblCommissioningResult = MakeLabel("Sonuç", 320, cy + 2);
            txtCommissioningResult = MakeTextBox("", 355, cy, 60);
            gbCommissioning.Controls.Add(lblCommissioningResult);
            gbCommissioning.Controls.Add(txtCommissioningResult);

            chkCommissioningPass = new CheckBox();
            chkCommissioningPass.Text = "Geçti";
            chkCommissioningPass.SetBounds(420, cy + 2, 50, 18);
            chkCommissioningPass.Checked = true;
            gbCommissioning.Controls.Add(chkCommissioningPass);

            btnCommissioningAdd = new Button();
            btnCommissioningAdd.Text = "Ekle";
            btnCommissioningAdd.SetBounds(10, cy + 30, 55, 25);
            btnCommissioningAdd.Click += OnCommissioningAdd;
            gbCommissioning.Controls.Add(btnCommissioningAdd);

            btnCommissioningSave = new Button();
            btnCommissioningSave.Text = "Kaydet";
            btnCommissioningSave.SetBounds(70, cy + 30, 60, 25);
            btnCommissioningSave.Click += OnCommissioningSave;
            gbCommissioning.Controls.Add(btnCommissioningSave);

            btnCommissioningClear = new Button();
            btnCommissioningClear.Text = "Temizle";
            btnCommissioningClear.SetBounds(135, cy + 30, 60, 25);
            btnCommissioningClear.Click += OnCommissioningClear;
            gbCommissioning.Controls.Add(btnCommissioningClear);

            gbRead.Controls.Add(gbCommissioning);

            lblSummary = new Label();
            lblSummary.SetBounds(10, 80, 462, 16);
            lblSummary.Text = "—";
            lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            lblSummary.ForeColor = UiTheme.MutedFore;
            gbRead.Controls.Add(lblSummary);

            // Buyume davranisi: sagdaki buton/secim sag kenara, soldaki alanlar sol kenara yapik kalir.
            btnRead.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblWords.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cmbWordOrder.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            lblUpdate = new Label();
            lblUpdate.SetBounds(8, 229, 296, 16);
            lblUpdate.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblUpdate.Text = "Yüklü sürüm: v" + Updater.CurrentVersion.ToString(3) + " · güncelleme kontrolü bekleniyor";
            lblUpdate.ForeColor = UiTheme.MutedFore;

            btnCheckUpdate = new Button();
            btnCheckUpdate.Text = "Denetle";
            btnCheckUpdate.SetBounds(310, 224, 82, 25);
            btnCheckUpdate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCheckUpdate.Click += OnCheckUpdate;

            btnUpdate = new Button();
            btnUpdate.Text = "Güncelle";
            btnUpdate.SetBounds(396, 224, 96, 25);
            btnUpdate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnUpdate.Enabled = false;
            btnUpdate.Click += OnInstallUpdate;

            grid = new DefinitionGrid();
            grid.SetBounds(8, 254, 484, 218);
            grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AllowUserToResizeColumns = true;
            grid.ScrollBars = ScrollBars.Vertical;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.Fixed3D;
            grid.Font = new Font("Consolas", 9f);
            grid.Columns.Add(NewColumn("colIndex", "#", 28, DataGridViewAutoSizeColumnMode.None, true));
            grid.Columns.Add(NewColumn("colAddress", "Adres", 62, DataGridViewAutoSizeColumnMode.None, true));
            grid.Columns.Add(NewColumn("colValue", "Değer", 110, DataGridViewAutoSizeColumnMode.None, true));

            DataGridViewTextBoxColumn colDef = NewColumn("colDef", "Tanım", 260, DataGridViewAutoSizeColumnMode.Fill, false);
            colDef.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            colDef.ToolTipText = "Kullanıcı notu. Hücreyi seç, yaz veya Excel'de kopyaladığın tek sütunu Ctrl+V ile buraya yapıştır.";
            grid.Columns.Add(colDef);

            grid.CellContentDoubleClick += OnGridCellDoubleClick;
            grid.CellEndEdit += OnDefinitionCellEndEdit;
            ((DefinitionGrid)grid).PasteDefinitionsHandler = PasteDefinitions;
            ((DefinitionGrid)grid).DeleteDefinitionHandler = ClearCurrentDefinition;

            _definitionMenu = new ContextMenuStrip();
            _definitionMenu.Items.Add("Bu satırın tanımını temizle", null, OnClearDefinitionRow);
            _definitionMenu.Items.Add("Tanım sütunundaki tüm yazıları temizle", null, OnClearAllDefinitions);
            _definitionMenu.Opening += OnDefinitionMenuOpening;
            grid.ContextMenuStrip = _definitionMenu;

            btnScanToggle = new Button();
            btnScanToggle.Text = "Tarama";
            btnScanToggle.SetBounds(8, 196, 84, 23);
            btnScanToggle.Click += OnScanToggle;

            btnAdvancedWrite = MakeToolButton("FC15/22/23", 96, 64);
            btnAdvancedWrite.Click += OnAdvancedWrite;
            btnAutoPoll = MakeToolButton("Oto Poll", 164, 48);
            btnAutoPoll.Click += OnAutoPoll;
            btnMonitor = MakeToolButton("Monitör", 216, 50);
            btnMonitor.Click += OnFrameMonitor;
            btnMultiDevice = MakeToolButton("Çoklu", 270, 46);
            btnMultiDevice.Click += OnMultiDevice;
            btnCsvTools = MakeToolButton("CSV", 320, 34);
            btnCsvTools.Click += OnCsvMenu;
            btnTcpScan = MakeToolButton("TCP Tara", 358, 58);
            btnTcpScan.Click += OnTcpScan;
            btnProfiles = MakeToolButton("Profil", 420, 46);
            btnProfiles.Click += OnProfiles;
            Controls.Add(btnAdvancedWrite);
            Controls.Add(btnAutoPoll);
            Controls.Add(btnMonitor);
            Controls.Add(btnMultiDevice);
            Controls.Add(btnCsvTools);
            Controls.Add(btnTcpScan);
            Controls.Add(btnProfiles);

            BuildAppMenu();
            BuildScanUi();

            txtLog = new TextBox();
            txtLog.SetBounds(8, 502, 484, 90);
            txtLog.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.White;
            txtLog.Font = new Font("Consolas", 8.25f);

            // Alt canlı tarama satırı: o an hangi mod/kombinasyon ve hangi ID/adres taranıyor.
            lblScanLive = new Label();
            lblScanLive.SetBounds(8, 486, 484, 14);
            lblScanLive.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lblScanLive.Font = new Font("Segoe UI", 8.25f);
            lblScanLive.ForeColor = Color.FromArgb(0, 90, 158);
            lblScanLive.Text = "";

            Controls.Add(gbConnection);
            Controls.Add(gbRead);
            Controls.Add(btnScanToggle);
            Controls.Add(gbScan);
            Controls.Add(lblUpdate);
            Controls.Add(btnCheckUpdate);
            Controls.Add(btnUpdate);
            Controls.Add(grid);
            Controls.Add(scanResultGrid);
            Controls.Add(txtLog);
            Controls.Add(lblScanLive);

            UpdateDecodeControls();
            AcceptButton = btnRead;
        }

        /// <summary>
        /// Pencere ve görev çubuğu simgesi: build.bat /win32icon ile exe'ye gömülen assets\ModbusScan.ico.
        /// Assembly konumundan okunur; kısayoldan veya yansıtarak (test) çalıştırıldığında da doğru exe bulunur.
        /// </summary>
        private void LoadAppIcon()
        {
            try
            {
                string path = typeof(MainForm).Assembly.Location;
                if (path.Length == 0 || !File.Exists(path)) return;
                Icon icon = Icon.ExtractAssociatedIcon(path);
                if (icon == null) return;
                _appIcon = icon;
                Icon = icon;
            }
            catch (Exception)
            {
                // Simgesiz de çalışır: Windows varsayılan uygulama simgesi kalır.
            }
        }

        /// <summary>Pencere sag tik menuyu: masaustu ve Baslat Menuusu kisayol islemleri.</summary>
        private void BuildAppMenu()
        {
            _appMenu = new ContextMenuStrip();
            _appMenu.Items.Add("Masaüstü + Başlat Menüsü kısayolu oluştur", null, OnCreateShortcuts);
            _appMenu.Items.Add("Kısayolları kaldır", null, OnRemoveShortcuts);
            _appMenu.Items.Add(new ToolStripSeparator());
            _appMenu.Items.Add("Gelişmiş yazma (FC15/22/23)...", null, OnAdvancedWrite);
            _appMenu.Items.Add("Otomatik poll...", null, OnAutoPoll);
            _appMenu.Items.Add("Çerçeve monitörü...", null, OnFrameMonitor);
            _appMenu.Items.Add("TCP cihaz taraması...", null, OnTcpScan);
            _appMenu.Items.Add("Çoklu cihaz izleme...", null, OnMultiDevice);
            _appMenu.Items.Add("Cihaz profilleri...", null, OnProfiles);
            _appMenu.Items.Add("Modbus Slave simülatörü...", null, OnSlaveSimulator);
            _appMenu.Items.Add("Okuma tablosunu CSV kaydet...", null, OnExportReadCsv);
            _appMenu.Items.Add("Tarama sonuçlarını CSV kaydet...", null, OnExportScanCsv);
            _appMenu.Items.Add("Adres haritasını dışa aktar (CSV)...", null, OnExportDefinitions);
            _appMenu.Items.Add("Adres haritası içe aktar (CSV)...", null, OnImportDefinitions);
            _appMenu.Items.Add("Örnek adres haritası şablonu kaydet (CSV)...", null, OnExportDefinitionTemplate);
            _appMenu.Items.Add(new ToolStripSeparator());
            _themeMenuItem = new ToolStripMenuItem("Koyu tema");
            _themeMenuItem.CheckOnClick = true;
            _themeMenuItem.Click += OnToggleTheme;
            _appMenu.Items.Add(_themeMenuItem);
            _highContrastMenuItem = new ToolStripMenuItem("Yüksek kontrast");
            _highContrastMenuItem.CheckOnClick = true;
            _highContrastMenuItem.Click += OnToggleHighContrast;
            _appMenu.Items.Add(_highContrastMenuItem);
            _englishMenuItem = new ToolStripMenuItem("English UI");
            _englishMenuItem.CheckOnClick = true;
            _englishMenuItem.Click += OnToggleEnglish;
            _appMenu.Items.Add(_englishMenuItem);
            ContextMenuStrip = _appMenu;
            // Özet satırı her zaman görünür: butonların yerini bozmadan menüye oradan da erişilebiliyor.
            lblSummary.ContextMenuStrip = _appMenu;
        }

        /// <summary>Tarama planı paneli: segment listesi + TARA butonu.</summary>
        private void BuildScanUi()
        {
            gbScan = new GroupBox();
            gbScan.Text = "Tarama";
            gbScan.SetBounds(8, 224, 484, 28);
            gbScan.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbScan.Visible = false;

            // Tarama başlat/durdur butonları (sağ taraf)
            btnScanRun = new Button();
            btnScanRun.Text = "TARA";
            btnScanRun.SetBounds(392, 70, 84, 28);
            btnScanRun.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnScanRun.BackColor = Color.FromArgb(0, 128, 0);
            btnScanRun.ForeColor = Color.White;
            btnScanRun.Click += OnScanRun;

            btnScanStop = new Button();
            btnScanStop.Text = "DURDUR";
            btnScanStop.SetBounds(392, 70, 84, 28);
            btnScanStop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnScanStop.BackColor = Color.FromArgb(128, 0, 0);
            btnScanStop.ForeColor = Color.White;
            btnScanStop.Visible = false;
            btnScanStop.Click += OnScanStop;

            // Cihaz keşfi seçenekleri: taranacak ünite ID aralığı ve keşif zaman aşımı.
            scanOptions = new Panel();
            scanOptions.SetBounds(6, 182, 380, 24);
            scanOptions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            scanOptions.Controls.Add(MakeLabel("ID", 2, 4));
            txtScanUnitStart = MakeTextBox("1", 22, 0, 40);
            scanOptions.Controls.Add(txtScanUnitStart);
            scanOptions.Controls.Add(MakeLabel("–", 66, 4));
            txtScanUnitEnd = MakeTextBox("247", 78, 0, 40);
            scanOptions.Controls.Add(txtScanUnitEnd);
            scanOptions.Controls.Add(MakeLabel("ms", 124, 4));
            txtScanTimeout = MakeTextBox("150", 142, 0, 44);
            scanOptions.Controls.Add(txtScanTimeout);
            Label lblScanHint = MakeLabel("cihaz keşfi: bu ID aralığı taranır", 196, 4);
            lblScanHint.ForeColor = UiTheme.MutedFore;
            scanOptions.Controls.Add(lblScanHint);

            // Seri parametre seçimi: işaretli baud × parite × stop kombinasyonlarının tümü denenir (yalnız RS485).
            scanSerial = new Panel();
            scanSerial.SetBounds(6, 210, 472, 66);
            scanSerial.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            scanSerial.Visible = false;
            scanSerial.Controls.Add(MakeLabel("Baud", 2, 3));
            _scanBaudChecks = new CheckBox[ScanBaudRates.Length];
            for (int i = 0; i < ScanBaudRates.Length; i++)
            {
                CheckBox cb = new CheckBox();
                cb.Text = ScanBaudRates[i].ToString();
                cb.SetBounds(38 + i * 54, 0, 54, 20);
                cb.AutoSize = false;
                cb.Font = new Font("Segoe UI", 7.5f);
                cb.Checked = ScanBaudRates[i] == 9600;
                _scanBaudChecks[i] = cb;
                scanSerial.Controls.Add(cb);
            }
            scanSerial.Controls.Add(MakeLabel("Parite", 2, 25));
            _scanParityChecks = new CheckBox[ScanParityNames.Length];
            for (int i = 0; i < ScanParityNames.Length; i++)
            {
                CheckBox cb = new CheckBox();
                cb.Text = ScanParityNames[i];
                cb.SetBounds(44 + i * 52, 22, 52, 20);
                cb.AutoSize = false;
                cb.Checked = i == 0;
                _scanParityChecks[i] = cb;
                scanSerial.Controls.Add(cb);
            }
            scanSerial.Controls.Add(MakeLabel("Stop", 208, 25));
            _scanStopChecks = new CheckBox[ScanStopNames.Length];
            for (int i = 0; i < ScanStopNames.Length; i++)
            {
                CheckBox cb = new CheckBox();
                cb.Text = ScanStopNames[i];
                cb.SetBounds(242 + i * 44, 22, 44, 20);
                cb.AutoSize = false;
                cb.Checked = i == 0;
                _scanStopChecks[i] = cb;
                scanSerial.Controls.Add(cb);
            }
            lblScanSerialInfo = MakeLabel("İşaretli kombinasyonların tümü, seçili ID aralığında baştan sona taranır.", 2, 47);
            lblScanSerialInfo.ForeColor = UiTheme.MutedFore;
            scanSerial.Controls.Add(lblScanSerialInfo);

            gbScan.Controls.Add(scanOptions);
            gbScan.Controls.Add(scanSerial);
            gbScan.Controls.Add(btnScanRun);
            gbScan.Controls.Add(btnScanStop);

            // Tarama sonuçları tablosu: normal register tablosunun yerini alır.
            scanResultGrid = new DataGridView();
            scanResultGrid.SetBounds(8, 254, 484, 218);
            scanResultGrid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            scanResultGrid.AllowUserToAddRows = false;
            scanResultGrid.AllowUserToDeleteRows = false;
            scanResultGrid.AllowUserToResizeRows = false;
            scanResultGrid.RowHeadersVisible = false;
            scanResultGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            scanResultGrid.MultiSelect = false;
            scanResultGrid.ReadOnly = true;
            scanResultGrid.ScrollBars = ScrollBars.Vertical;
            scanResultGrid.BackgroundColor = Color.White;
            scanResultGrid.BorderStyle = BorderStyle.Fixed3D;
            scanResultGrid.Font = new Font("Consolas", 9f);
            scanResultGrid.Visible = false;
            scanResultGrid.Columns.Add(NewColumn("rDevice", "Cihaz", 56, DataGridViewAutoSizeColumnMode.None, true));
            scanResultGrid.Columns.Add(NewColumn("rAddress", "Adres", 70, DataGridViewAutoSizeColumnMode.None, true));
            scanResultGrid.Columns.Add(NewColumn("rValue", "Değer", 120, DataGridViewAutoSizeColumnMode.None, true));
            DataGridViewTextBoxColumn colRDef = NewColumn("rDef", "Tanım", 220, DataGridViewAutoSizeColumnMode.Fill, false);
            colRDef.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            scanResultGrid.Columns.Add(colRDef);
        }

        private void ShowScanResults(bool show)
        {
            grid.Visible = !show;
            scanResultGrid.Visible = show;
        }


        /// <summary>Tarama paneli ac/kapa.</summary>
        private void OnScanToggle(object sender, EventArgs e)
        {
            gbScan.Visible = !gbScan.Visible;
            if (gbScan.Visible)
            {
                UpdateScanSerialInfo();
                UpdateScanPanelSize();
            }
            RelayoutPanels();
        }

        private void UpdateScanPanelSize()
        {
            int extra = scanSerial.Visible ? scanSerial.Height + 4 : 0;
            gbScan.Height = Math.Max(46, 60 + extra);
        }

        /// <summary>Tarama paneli açıkken güncelleme şeridini ve tabloyu aşağı kaydırır; çakışmayı önler.</summary>
        private void RelayoutPanels()
        {
            int off = 0;
            if (gbScan != null && gbScan.Visible) off = gbScan.Height + 4;

            lblUpdate.Top = 229 + off;
            btnCheckUpdate.Top = 224 + off;
            btnUpdate.Top = 224 + off;
            grid.Top = 254 + off;
            grid.Height = Math.Max(60, 472 - grid.Top);
            scanResultGrid.Top = 254 + off;
            scanResultGrid.Height = Math.Max(60, 472 - scanResultGrid.Top);

            int minH = 430 + off;
            if (MinimumSize.Height != minH)
            {
                MinimumSize = new Size(MinimumSize.Width, minH);
                if (ClientSize.Height < minH) ClientSize = new Size(ClientSize.Width, minH);
            }
        }


        private void OnScanRun(object sender, EventArgs e)
        {
            if (Client == null || !Client.IsConnected)
            {
                lblSummary.Text = "Önce Bağlan butonuyla bağlantı kurun.";
                return;
            }
            int uStart, uEnd, scanMs;
            if (!int.TryParse(txtScanUnitStart.Text.Trim(), out uStart) || uStart < 1 || uStart > 247)
            {
                lblSummary.Text = "ID başlangıç 1..247 olmalı.";
                return;
            }
            if (!int.TryParse(txtScanUnitEnd.Text.Trim(), out uEnd) || uEnd < uStart || uEnd > 247)
            {
                lblSummary.Text = "ID bitiş, başlangıçtan küçük olamaz (1..247).";
                return;
            }
            if (!int.TryParse(txtScanTimeout.Text.Trim(), out scanMs) || scanMs < 50) scanMs = 150;

            bool rtu = SelectedIsRtu();
            bool rtuOverTcp = SelectedIsRtuOverTcp();
            List<SerialCombo> combos = null;
            if (rtu)
            {
                combos = CollectSerialCombos();
                if (combos.Count == 0)
                {
                    lblSummary.Text = "En az bir baud/parite/stop kombinasyonu işaretleyin.";
                    return;
                }
            }

            scanResultGrid.Rows.Clear();
            ShowScanResults(true);
            _scanStopRequested = false;
            btnScanRun.Visible = false;
            btnScanRun.Enabled = false;
            btnScanStop.Visible = true;
            btnScanStop.Enabled = true;
            RunScanAsync(uStart, uEnd, scanMs, rtu, combos, rtuOverTcp);
        }

        private void OnScanStop(object sender, EventArgs e)
        {
            _scanStopRequested = true;
            btnScanStop.Enabled = false;
            lblSummary.Text = "Tarama durduruluyor...";
        }

        private void RunScanAsync(int uStart, int uEnd, int scanMs, bool rtu, List<SerialCombo> combos, bool rtuOverTcp)
        {
            btnScanRun.Enabled = false;
            btnScanRun.Text = "Taranıyor...";
            btnRead.Enabled = false;

            // UI değerlerini iş parçacığı başlamadan yakala (cross-thread okuma güvenliği).
            string portName = cmbSerialPort.Text.Trim();
            int origBaud;
            if (!int.TryParse(cmbBaud.Text.Trim(), out origBaud) || origBaud < 300) origBaud = 9600;
            Parity origParity = SelectedParity();
            StopBits origStop = SelectedStopBits();
            int connTimeout;
            if (!int.TryParse(txtTimeout.Text.Trim(), out connTimeout) || connTimeout < 100) connTimeout = 2000;
            int comboCount = (combos != null) ? combos.Count : 1;
            string modeText = rtu ? "RS485" : (rtuOverTcp ? "RTU/TCP" : "TCP");

            System.Threading.Thread worker = new System.Threading.Thread(delegate()
            {
                ModbusClient client = rtu ? (ModbusClient)_rtu : (rtuOverTcp ? (ModbusClient)_rtuOverTcp : (ModbusClient)_tcp);
                byte origUnit = client.UnitId;
                int found = 0;
                int scanned = 0;
                bool stopped = false;
                try
                {
                    for (int ci = 0; ci < comboCount; ci++)
                    {
                        if (_scanStopRequested) { stopped = true; break; }
                        string comboLabel = "";
                        if (rtu && combos != null)
                        {
                            SerialCombo combo = combos[ci];
                            comboLabel = combo.Text;
                            try
                            {
                                _rtu.Close();
                                _rtu.Connect(portName, combo.Baud, combo.Parity, 8, combo.Stop, connTimeout);
                            }
                            catch (Exception ex)
                            {
                                Log("Kombinasyon açılamadı (" + comboLabel + "): " + ex.Message);
                                continue;
                            }
                            int ciNow = ci;
                            Ui(delegate
                            {
                                lblSummary.Text = "Tarama: " + comboLabel + " (" + (ciNow + 1) + "/" + comboCount + ")";
                                int row = scanResultGrid.Rows.Add();
                                scanResultGrid.Rows[row].Cells["rValue"].Value = "=== " + comboLabel + " ===";
                                scanResultGrid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(220, 230, 241);
                                scanResultGrid.Rows[row].DefaultCellStyle.Font = new Font(scanResultGrid.Font, FontStyle.Bold);
                            });
                            Log("Kombinasyon taranıyor: " + comboLabel);
                        }

                        for (int unit = uStart; unit <= uEnd; unit++)
                        {
                            if (_scanStopRequested) { stopped = true; break; }
                            if (!client.IsConnected) break;
                            client.UnitId = (byte)unit;
                            bool deviceSeen = false;
                            string liveBase = modeText + (comboLabel.Length > 0 ? " " + comboLabel : "") + " — ID " + unit + "/" + uEnd;
                            SetScanLive("Taranıyor: " + liveBase + " (var/yok: FC03/04/01/02 @0)");

                            if (ProbeAny(client, scanMs))
                            {
                                deviceSeen = true;
                                found++;
                                AddScanDeviceHeader(unit, found, comboLabel);
                            }


                            scanned++;
                            int scannedNow = scanned;
                            int foundNow2 = found;
                            int unitNow2 = unit;
                            string cl2 = comboLabel;
                            Ui(delegate
                            {
                                string prefix = cl2.Length > 0 ? cl2 + " — " : "";
                                lblSummary.Text = "Tarama: " + prefix + "ID " + unitNow2 + "/" + uEnd + " — " + foundNow2 + " cihaz bulundu";
                            });
                        }
                    }
                }
                finally
                {
                    client.UnitId = origUnit;
                    if (rtu && combos != null && combos.Count > 0)
                    {
                        try { _rtu.Close(); _rtu.Connect(portName, origBaud, origParity, 8, origStop, connTimeout); }
                        catch (Exception) { }
                    }
                }

                Ui(delegate
                {
                    btnScanRun.Enabled = true;
                    btnScanRun.Text = "TARA";
                    btnScanRun.Visible = true;
                    btnScanStop.Visible = false;
                    btnRead.Enabled = client.IsConnected;
                    string comboNote = comboCount > 1 ? ", " + comboCount + " kombinasyon" : "";
                    if (stopped)
                    {
                        lblSummary.Text = "Tarama durduruldu: " + found + " cihaz bulundu (" + scanned + " ID tarandı" + comboNote + ")";
                        lblScanLive.Text = "Tarama durduruldu: " + found + " cihaz / " + scanned + " ID" + comboNote;
                        Log("Tarama durduruldu: " + found + " cihaz / " + scanned + " ID" + comboNote);
                    }
                    else
                    {
                        lblSummary.Text = "Tarama tamamlandı: " + found + " cihaz bulundu (" + scanned + " ID tarandı" + comboNote + ")";
                        lblScanLive.Text = "Tarama bitti: " + found + " cihaz / " + scanned + " ID" + comboNote;
                        Log("Tarama bitti: " + found + " cihaz / " + scanned + " ID" + comboNote);
                    }
                });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        /// <summary>Segment yokken "herhangi bir veri geliyor mu" kontrolü: FC03/04/01/02 @0 probe, ilk yanıtta durur.</summary>
        private static bool ProbeAny(ModbusClient client, int scanMs)
        {
            byte[] fcs = { 3, 4, 1, 2 };
            for (int i = 0; i < fcs.Length; i++)
                if (client.Probe(fcs[i], 0, scanMs)) return true;
            return false;
        }

        private void AddScanDeviceHeader(int unit, int foundNow, string comboLabel)
        {
            Ui(delegate
            {
                int row = scanResultGrid.Rows.Add();
                scanResultGrid.Rows[row].Cells["rDevice"].Value = "ID " + unit;
                string hdr = "--- cihaz bulundu (" + foundNow + ".) ---";
                if (comboLabel.Length > 0) hdr = "--- cihaz bulundu (" + foundNow + ".) [" + comboLabel + "] ---";
                scanResultGrid.Rows[row].Cells["rValue"].Value = hdr;
                scanResultGrid.Rows[row].DefaultCellStyle.BackColor = Color.LightGray;
                scanResultGrid.Rows[row].DefaultCellStyle.Font = new Font(scanResultGrid.Font, FontStyle.Bold);
            });
            Log("Cihaz bulundu: ID " + unit + (comboLabel.Length > 0 ? " @ " + comboLabel : ""));
        }

        private void SetScanLive(string text)
        {
            Ui(delegate { lblScanLive.Text = text; });
        }

        private const string ShortcutName = "Modbus Scan.lnk";

        private static string DesktopDirectory()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        private static string StartMenuDirectory()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        }

        private void OnCreateShortcuts(object sender, EventArgs e)
        {
            string exe = Application.ExecutablePath;
            try
            {
                string[] written = CreateShortcutsIn(DesktopDirectory(), StartMenuDirectory(), exe);
                if (written.Length == 0)
                {
                    lblSummary.Text = "Kısayol yazılacak klasör bulunamadı.";
                    return;
                }
                for (int i = 0; i < written.Length; i++) Log("Kısayol oluşturuldu: " + written[i]);
                if (IsTemporaryLocation(exe))
                    Log("UYARI: program geçici klasörde; silinirse kısayollar bozulur. Önce kalıcı bir klasöre taşı.");
                lblSummary.Text = written.Length + " kısayol oluşturuldu (masaüstü + Başlat Menüsü).";
            }
            catch (Exception ex)
            {
                lblSummary.Text = "Kısayol oluşturulamadı: " + ShortMessage(ex);
                Log("Kısayol hatası: " + ex.Message);
            }
        }

        private void OnRemoveShortcuts(object sender, EventArgs e)
        {
            int removed = RemoveShortcutsIn(DesktopDirectory(), StartMenuDirectory());
            lblSummary.Text = removed > 0 ? removed + " kısayol kaldırıldı." : "Kısayol yok, kaldırılacak bir şey bulunamadı.";
            Log(removed > 0 ? "Kısayol kaldırıldı: " + removed + " dosya." : "Kısayol kaldırma: dosya bulunamadı.");
        }

        /// <summary>Test edilebilir çekirdek: kısayolları verilen klasörlere yazar, yazılan yolları döner.</summary>
        private static string[] CreateShortcutsIn(string desktopDir, string startMenuDir, string exePath)
        {
            List<string> written = new List<string>();
            string[] dirs = new string[] { desktopDir, startMenuDir };
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                if (dir.Length == 0) continue;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string lnk = Path.Combine(dir, ShortcutName);
                WriteShortcut(lnk, exePath, "Modbus TCP/RS485 test aracı — kayıt okuma, yazma ve tarama");
                written.Add(lnk);
            }
            return written.ToArray();
        }

        /// <summary>Test edilebilir çekirdek: iki klasördeki kısayolu siler, silinen sayısını döner.</summary>
        private static int RemoveShortcutsIn(string desktopDir, string startMenuDir)
        {
            int removed = 0;
            string[] dirs = new string[] { desktopDir, startMenuDir };
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                if (dir.Length == 0) continue;
                string lnk = Path.Combine(dir, ShortcutName);
                try
                {
                    if (File.Exists(lnk))
                    {
                        File.Delete(lnk);
                        removed++;
                    }
                }
                catch (Exception)
                {
                    // Silinemese sorun değil: kullanıcı klasörden elle kaldırabilir.
                }
            }
            return removed;
        }

        /// <summary>WScript.Shell ile .lnk üretir: hedef, çalışma klasörü ve exe'nin gömülü simgesi (0).</summary>
        private static void WriteShortcut(string lnkPath, string exePath, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("WScript.Shell bulunamadı");
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object link = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod | BindingFlags.Instance | BindingFlags.Public, null, shell,
                    new object[] { lnkPath });
                Type linkType = link.GetType();
                SetComProperty(linkType, link, "TargetPath", exePath);
                SetComProperty(linkType, link, "WorkingDirectory", Path.GetDirectoryName(exePath));
                SetComProperty(linkType, link, "IconLocation", exePath + ",0");
                SetComProperty(linkType, link, "WindowStyle", 1);
                SetComProperty(linkType, link, "Description", description);
                linkType.InvokeMember("Save",
                    BindingFlags.InvokeMethod | BindingFlags.Instance | BindingFlags.Public, null, link, null);
            }
            finally
            {
                IDisposable com = shell as IDisposable;
                if (com != null) com.Dispose();
            }
        }

        private static void SetComProperty(Type type, object target, string name, object value)
        {
            type.InvokeMember(name, BindingFlags.SetProperty | BindingFlags.Instance | BindingFlags.Public,
                null, target, new object[] { value });
        }

        private static bool IsTemporaryLocation(string path)
        {
            string temp = Path.GetTempPath().TrimEnd('\\', '/');
            return path.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.AutoSize = true;
            lbl.Location = new Point(x, y);
            return lbl;
        }

        private static TextBox MakeTextBox(string text, int x, int y, int width)
        {
            TextBox tb = new TextBox();
            tb.Text = text;
            tb.SetBounds(x, y, width, 21);
            return tb;
        }

        private static void AnchorRight(params Control[] controls)
        {
            for (int i = 0; i < controls.Length; i++)
                controls[i].Anchor = AnchorStyles.Top | AnchorStyles.Right;
        }

        private static void AnchorLeft(params Control[] controls)
        {
            for (int i = 0; i < controls.Length; i++)
                controls[i].Anchor = AnchorStyles.Top | AnchorStyles.Left;
        }

        private static DataGridViewTextBoxColumn NewColumn(string name, string header, int width,
                                                           DataGridViewAutoSizeColumnMode mode, bool readOnly)
        {
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn();
            col.Name = name;
            col.HeaderText = header;
            col.Width = width;
            col.AutoSizeMode = mode;
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.ReadOnly = readOnly;
            col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            return col;
        }

        private byte SelectedFunction()
        {
            switch (cmbFunction.SelectedIndex)
            {
                case 1: return 4;
                case 2: return 1;
                case 3: return 2;
                default: return 3;
            }
        }

        private bool SelectedIsBits()
        {
            byte fc = SelectedFunction();
            return fc == 1 || fc == 2;
        }

        private void OnFunctionChanged(object sender, EventArgs e)
        {
            UpdateDecodeControls();
            OnRedisplay(sender, e);
        }

        private void UpdateDecodeControls()
        {
            bool bits = SelectedIsBits();
            cmbDecode.Enabled = !bits;
            cmbWordOrder.Enabled = !bits && IsWideType();
        }

        private bool IsWideType()
        {
            return cmbDecode.SelectedIndex >= 3;
        }

        /// <summary>Bağlantı moduna göre yalnızca ilgili çalışma alanını gösterir.</summary>
        private void ApplyMode()
        {
            bool rtu = SelectedIsRtu();
            bool bacnet = SelectedIsBacnet();
            bool rtuOverTcp = SelectedIsRtuOverTcp();

            lblIp.Visible = !rtu && !bacnet;
            txtIp.Visible = !rtu && !bacnet;
            lblTcpPort.Visible = !rtu && !bacnet;
            txtPort.Visible = !rtu && !bacnet;

            lblCom.Visible = rtu;
            cmbSerialPort.Visible = rtu;
            lblBaud.Visible = rtu;
            cmbBaud.Visible = rtu;
            lblParity.Visible = rtu;
            cmbParity.Visible = rtu;
            lblStop.Visible = rtu;
            cmbStop.Visible = rtu;

            // BACnet bağlantısı yerel arayüz seçen ayrı pencerede yapılır; eski gömülü alanlar kullanılmaz.
            if (lblBacnetObjectType != null) lblBacnetObjectType.Visible = false;
            if (cmbBacnetObjectType != null) cmbBacnetObjectType.Visible = false;
            if (lblBacnetObjectInstance != null) lblBacnetObjectInstance.Visible = false;
            if (txtBacnetObjectInstance != null) txtBacnetObjectInstance.Visible = false;
            if (lblBacnetProperty != null) lblBacnetProperty.Visible = false;
            if (cmbBacnetProperty != null) cmbBacnetProperty.Visible = false;
            lblBacnetSubnet.Visible = false;
            txtBacnetSubnet.Visible = false;
            lblBacnetObject.Visible = false;
            txtBacnetObject.Visible = false;
            if (btnBacnetNode != null) btnBacnetNode.Visible = false;
            if (btnBacnetWhoIs != null) btnBacnetWhoIs.Visible = false;
            if (gbBacnetDevices != null) gbBacnetDevices.Visible = false;
            if (gbCommissioning != null) gbCommissioning.Visible = false;

            cmbFunction.Visible = !bacnet;
            chkConvention.Visible = !bacnet;
            btnRead.Visible = !bacnet;
            btnClear.Visible = !bacnet;
            lblAddress.Visible = !bacnet;
            txtAddress.Visible = !bacnet;
            lblQuantity.Visible = !bacnet;
            txtQuantity.Visible = !bacnet;
            lblDecode.Visible = !bacnet;
            cmbDecode.Visible = !bacnet;
            lblWords.Visible = !bacnet && IsWideType();
            cmbWordOrder.Visible = !bacnet && IsWideType();
            btnBacnetBrowse.Visible = bacnet;
            btnBacnetBrowse.Enabled = bacnet && _bacnet.IsConnected;
            gbRead.Text = bacnet ? "BACnet/IP" : (rtuOverTcp ? "Okuma (RTU/TCP)" : "Okuma");

            if (rtu)
            {
                lblUnit.Visible = true;
                txtUnit.Visible = true;
                lblMs.Visible = true;
                txtTimeout.Visible = true;
                lblUnit.Location = new Point(336, 28);
                txtUnit.SetBounds(352, 25, 30, 21);
                lblMs.Location = new Point(388, 28);
                txtTimeout.SetBounds(408, 25, 40, 21);
                btnConnect.SetBounds(314, 1, 74, 21);
                btnDisconnect.SetBounds(392, 1, 78, 21);
                AnchorRight(lblUnit, txtUnit, lblMs, txtTimeout);
                RefreshPorts();
            }
            else
            {
                lblUnit.Visible = !bacnet;
                txtUnit.Visible = !bacnet;
                lblMs.Visible = !bacnet;
                txtTimeout.Visible = !bacnet;
                lblUnit.Location = new Point(202, 28);
                txtUnit.SetBounds(216, 25, 30, 21);
                lblMs.Location = new Point(252, 28);
                txtTimeout.SetBounds(268, 25, 40, 21);
                btnConnect.SetBounds(314, 23, 74, 25);
                btnDisconnect.SetBounds(392, 23, 80, 25);
                AnchorLeft(lblUnit, txtUnit, lblMs, txtTimeout);
            }

            if (scanSerial != null)
            {
                scanSerial.Visible = rtu;
                UpdateScanSerialInfo();
                if (gbScan != null && gbScan.Visible) { UpdateScanPanelSize(); RelayoutPanels(); }
            }
        }

        private bool SelectedIsBacnet()
        {
            return cmbMode.SelectedIndex == 2;
        }

        private void UpdateScanSerialInfo()
        {
            if (lblScanSerialInfo == null) return;
            lblScanSerialInfo.Text = "Şu an: " + cmbBaud.Text + " " + cmbParity.Text + " " + cmbStop.Text
                + " — işaretli tüm kombinasyonlar, seçili ID aralığında taranır.";
        }

        private List<SerialCombo> CollectSerialCombos()
        {
            List<SerialCombo> list = new List<SerialCombo>();
            for (int b = 0; b < _scanBaudChecks.Length; b++)
            {
                if (!_scanBaudChecks[b].Checked) continue;
                for (int p = 0; p < _scanParityChecks.Length; p++)
                {
                    if (!_scanParityChecks[p].Checked) continue;
                    for (int s = 0; s < _scanStopChecks.Length; s++)
                    {
                        if (!_scanStopChecks[s].Checked) continue;
                        SerialCombo c = new SerialCombo();
                        c.Baud = ScanBaudRates[b];
                        c.Parity = p == 1 ? Parity.Odd : (p == 2 ? Parity.Even : Parity.None);
                        c.Stop = s == 1 ? StopBits.OnePointFive : (s == 2 ? StopBits.Two : StopBits.One);
                        c.Text = c.Baud + " " + ScanParityNames[p] + " " + ScanStopNames[s];
                        list.Add(c);
                    }
                }
            }
            return list;
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            ApplyMode();
            UpdateConnectionState(false);
        }

        private Parity SelectedParity()
        {
            switch (cmbParity.SelectedIndex)
            {
                case 1: return Parity.Odd;
                case 2: return Parity.Even;
                default: return Parity.None;
            }
        }

        private StopBits SelectedStopBits()
        {
            switch (cmbStop.SelectedIndex)
            {
                case 1: return StopBits.OnePointFive;
                case 2: return StopBits.Two;
                default: return StopBits.One;
            }
        }

        /// <summary>Sistemdeki COM portlarını sayı sırasıyla listeye yeniler (COM2, COM10 gibi).</summary>
        private void RefreshPorts()
        {
            string[] names = SerialPort.GetPortNames();
            Array.Sort(names, delegate(string a, string b)
            {
                int na = PortNumber(a), nb = PortNumber(b);
                if (na != nb) return na.CompareTo(nb);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            string previous = cmbSerialPort.Text;
            FillPortLabels(names);
            cmbSerialPort.BeginUpdate();
            cmbSerialPort.Items.Clear();
            for (int i = 0; i < names.Length; i++) cmbSerialPort.Items.Add(names[i]);
            cmbSerialPort.EndUpdate();

            if (names.Length == 0)
            {
                cmbSerialPort.SelectedIndex = -1;
                return;
            }
            int keep = previous.Length > 0 ? Array.IndexOf(names, previous) : -1;
            cmbSerialPort.SelectedIndex = keep >= 0 ? keep : 0;
        }

        /// <summary>Port listesi değiştiyse açıklamaları (sürücü adları) yeniden sorgular.</summary>
        private void FillPortLabels(string[] names)
        {
            StringBuilder key = new StringBuilder();
            for (int i = 0; i < names.Length; i++) key.Append(names[i]).Append(';');
            if (key.ToString() == _portLabelKey) return;
            _portLabelKey = key.ToString();
            _portLabels.Clear();
            if (names.Length == 0) return;

            Dictionary<string, string> found = SerialPortInfo.Describe();
            for (int i = 0; i < names.Length; i++)
            {
                string label;
                if (found.TryGetValue(names[i], out label)) _portLabels[names[i]] = label;
            }

            int width = cmbSerialPort.Width;
            for (int i = 0; i < names.Length; i++)
            {
                string label;
                if (!_portLabels.TryGetValue(names[i], out label)) label = "";
                Size measured = TextRenderer.MeasureText(names[i] + "   " + label, cmbSerialPort.Font,
                    Size.Empty, TextFormatFlags.NoPrefix);
                if (measured.Width + 24 > width) width = measured.Width + 24;
            }
            cmbSerialPort.DropDownWidth = width > 320 ? 320 : width;
        }

        private void OnPortDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            string name = Convert.ToString(cmbSerialPort.Items[e.Index]);
            string label;
            if (!_portLabels.TryGetValue(name, out label)) label = "";
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool editBox = (e.State & DrawItemState.ComboBoxEdit) != 0;

            e.DrawBackground();
            Color textColor = selected ? SystemColors.HighlightText : SystemColors.WindowText;
            TextRenderer.DrawText(e.Graphics, name, cmbSerialPort.Font, e.Bounds, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // Kutu kapalıyken yer dar; açıklama yalnızca açılır listede yazılır.
            if (!editBox && label.Length > 0)
            {
                int nameWidth = TextRenderer.MeasureText(name, cmbSerialPort.Font, Size.Empty,
                    TextFormatFlags.NoPrefix).Width;
                Rectangle tail = new Rectangle(e.Bounds.X + nameWidth + 8, e.Bounds.Y,
                    e.Bounds.Width - nameWidth - 10, e.Bounds.Height);
                Color labelColor = selected ? Color.FromArgb(215, 228, 255) : Color.Gray;
                TextRenderer.DrawText(e.Graphics, label, cmbSerialPort.Font, tail, labelColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            e.DrawFocusRectangle();
        }

        private static int PortNumber(string name)
        {
            if (name == null) return 0;
            StringBuilder digits = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                if (name[i] >= '0' && name[i] <= '9') digits.Append(name[i]);
            }
            int value;
            return int.TryParse(digits.ToString(), out value) ? value : 0;
        }

        private void OnConnect(object sender, EventArgs e)
        {
            if (_reading) return;
            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100)
            {
                Log("Geçersiz zaman aşımı (en az 100 ms).");
                return;
            }

            bool rtu = SelectedIsRtu();
            bool bacnet = SelectedIsBacnet();
            bool rtuOverTcp = SelectedIsRtuOverTcp();
            byte unit = 1;
            if (!bacnet && !byte.TryParse(txtUnit.Text.Trim(), out unit))
            {
                Log("Geçersiz ünite id (0..255).");
                return;
            }

            btnConnect.Enabled = false;
            try
            {
                DateTime t0 = DateTime.Now;
                if (rtu)
                {
                    string portName = cmbSerialPort.Text.Trim();
                    if (portName.Length == 0)
                    {
                        RefreshPorts();
                        Log(cmbSerialPort.Items.Count == 0
                            ? "COM port bulunamadı — RS485 dönüştürücünü tak, sonra listeyi yenile."
                            : "COM port seçilmedi.");
                        UpdateConnectionState(false);
                        return;
                    }

                    int baud;
                    if (!int.TryParse(cmbBaud.Text.Trim(), out baud) || baud < 300)
                    {
                        Log("Geçersiz baud hızı.");
                        UpdateConnectionState(false);
                        return;
                    }

                    _rtu.UnitId = unit;
                    _rtu.Connect(portName, baud, SelectedParity(), 8, SelectedStopBits(), timeoutMs);
                }
                else if (bacnet)
                {
                    using (BacNetConnectionDialog dialog = new BacNetConnectionDialog(
                        _bacnetLocalIp, _bacnetSubnetMask, _bacnetUdpPort, _bacnetTimeoutMs,
                        _bacnetManualTargetEnabled, _bacnetRemoteIp, _bacnetRemoteUdpPort, _bacnetRemoteDeviceId))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK)
                        {
                            UpdateConnectionState(false);
                            return;
                        }

                        _bacnetTimeoutMs = dialog.TimeoutMs;
                        _bacnetLocalIp = dialog.LocalAddress.ToString();
                        _bacnetSubnetMask = dialog.SubnetMask.ToString();
                        _bacnetUdpPort = dialog.UdpPort;
                        _bacnetManualTargetEnabled = dialog.ManualTargetEnabled;
                        _bacnetRemoteIp = dialog.RemoteAddress == null ? _bacnetRemoteIp : dialog.RemoteAddress.ToString();
                        if (dialog.ManualTargetEnabled)
                        {
                            _bacnetRemoteUdpPort = dialog.RemoteUdpPort;
                            _bacnetRemoteDeviceId = dialog.RemoteDeviceId;
                        }

                        _bacnet.Connect(dialog.LocalAddress.ToString(), dialog.SubnetMask.ToString(),
                            dialog.TimeoutMs, dialog.UdpPort);
                        if (dialog.ManualTargetEnabled)
                        {
                            _bacnet.RegisterManualDevice(dialog.RemoteAddress, dialog.RemoteUdpPort, dialog.RemoteDeviceId);
                            Log("Manuel BACnet hedefi eklendi: " + dialog.RemoteAddress + ":" +
                                dialog.RemoteUdpPort + " · Device ID " + dialog.RemoteDeviceId +
                                ". Cihaz yanıtı Cihaz/Nokta Keşfi ekranında doğrulanacak.");
                        }
                    }
                }
                else
                {
                    string ip = txtIp.Text.Trim();
                    int port;
                    if (!int.TryParse(txtPort.Text.Trim(), out port) || port < 1 || port > 65535)
                    {
                        Log("Geçersiz port.");
                        UpdateConnectionState(false);
                        return;
                    }
                    if (rtuOverTcp)
                    {
                        _rtuOverTcp.UnitId = unit;
                        _rtuOverTcp.Connect(ip, port, timeoutMs);
                    }
                    else
                    {
                        _tcp.UnitId = unit;
                        _tcp.Connect(ip, port, timeoutMs);
                    }
                }

                int ms = (int)(DateTime.Now - t0).TotalMilliseconds;
                string modeName = rtu ? "RS485" : (bacnet ? "BACnet IP" : (rtuOverTcp ? "RTU/TCP" : "TCP"));
                Log("Bağlandı (" + modeName + "): " + ClientDescription(modeName) + " " + ms + " ms");
                UpdateConnectionState(true);
                SaveSettings();
            }
            catch (Exception ex)
            {
                Log("Bağlantı hatası: " + ex.Message);
                UpdateConnectionState(false);
            }
        }

        private void OnBacnetBrowse(object sender, EventArgs e)
        {
            if (!_bacnet.IsConnected)
            {
                lblSummary.Text = "Önce BACnet/IP bağlantısı kurun.";
                lblSummary.ForeColor = UiTheme.ErrorFore;
                return;
            }

            using (BacNetDeviceBrowserForm form = new BacNetDeviceBrowserForm(_bacnet, _bacnetTimeoutMs))
                form.ShowDialog(this);
        }

        private string ClientDescription(string modeName)
        {
            if (modeName == "BACnet IP") return _bacnet.Description;
            return Client != null ? Client.Description : "";
        }

        private void OnDisconnect(object sender, EventArgs e)
        {
            if (_reading) return;
            if (_autoPoll != null && !_autoPoll.IsDisposed) _autoPoll.Close();
            _tcp.Close();
            _rtu.Close();
            _rtuOverTcp.Close();
            _bacnet.Close();
            Log("Bağlantı kesildi.");
            UpdateConnectionState(false);
        }

        private void UpdateConnectionState(bool connected)
        {
            bool busy = _reading;
            btnConnect.Enabled = !connected && !busy;
            btnDisconnect.Enabled = connected && !busy;
            bool bacnet = SelectedIsBacnet();
            bool modbus = connected && !bacnet;
            btnRead.Enabled = modbus && !(busy && _readCancelling);
            btnBacnetBrowse.Enabled = connected && bacnet && !busy;
            cmbMode.Enabled = !connected;
            txtIp.Enabled = !connected;
            txtPort.Enabled = !connected;
            txtUnit.Enabled = !connected;
            cmbSerialPort.Enabled = !connected;
            cmbBaud.Enabled = !connected;
            cmbParity.Enabled = !connected;
            cmbStop.Enabled = !connected;
            lblStatus.Text = connected
                ? UiText.T("Durum: bağlı → ", "Status: connected → ") + ClientDescription(ModeLabel())
                : UiText.T("Durum: bağlı değil", "Status: disconnected");
            lblStatus.ForeColor = connected ? UiTheme.OkFore : (_darkTheme || _highContrast ? Color.Silver : Color.Gray);
        }

        private void OnRead(object sender, EventArgs e)
        {
            if (SelectedIsBacnet())
            {
                OnBacnetRead(sender, e);
                return;
            }

            if (_reading)
            {
                // Ayni buton ikinci kez tiklaninca devam eden okumayi iptal eder.
                _readCancelling = true;
                System.Threading.CancellationTokenSource cts = _readCts;
                if (cts != null)
                {
                    try { cts.Cancel(); }
                    catch (Exception) { }
                    ModbusClient c = Client;
                    if (c != null) c.CancelToken = cts.Token;
                }
                btnRead.Text = UiText.T("Durduruluyor...", "Stopping...");
                btnRead.Enabled = false;
                lblSummary.ForeColor = UiTheme.MutedFore;
                lblSummary.Text = UiText.T("Okuma iptal ediliyor...", "Cancelling read...");
                return;
            }

            int address, quantity, timeoutMs;
            if (!int.TryParse(txtAddress.Text.Trim(), out address) || address < 0 || address > 65535)
            {
                lblSummary.Text = UiText.T("Geçersiz adres.", "Invalid address.");
                return;
            }
            if (!int.TryParse(txtQuantity.Text.Trim(), out quantity) || quantity < 1)
            {
                lblSummary.Text = UiText.T("Adet en az 1 olmalı.", "Quantity must be at least 1.");
                return;
            }
            if (address + quantity > 65536)
            {
                lblSummary.Text = UiText.T("Adres alanı 0..65535: @", "Address range 0..65535: @") + address +
                    UiText.T(" için en fazla ", " allows at most ") + (65536 - address) + UiText.T(" kayıt.", " registers.");
                return;
            }
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100) timeoutMs = 2000;

            ModbusClient reader = Client;
            if (reader == null || !reader.IsConnected)
            {
                lblSummary.Text = UiText.T("Önce Bağlan butonuyla bağlantı kurun.", "Connect first using the Connect button.");
                UpdateConnectionState(false);
                return;
            }

            byte fc = SelectedFunction();
            DateTime start = DateTime.Now;
            _reading = true;
            _readCancelling = false;
            _lastReadProgressTicks = 0;
            System.Threading.CancellationTokenSource readCts = new System.Threading.CancellationTokenSource();
            _readCts = readCts;
            reader.CancelToken = readCts.Token;
            reader.Progress = ReportReadProgress;
            btnRead.Text = UiText.T("Durdur", "Stop");
            btnRead.Enabled = true;
            btnConnect.Enabled = false;
            btnDisconnect.Enabled = false;
            btnScanToggle.Enabled = false;
            lblSummary.ForeColor = UiTheme.MutedFore;
            lblSummary.Text = UiText.T("Okunuyor...", "Reading...");

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                RegisterRead result = null;
                Exception error = null;
                try
                {
                    // Hata toleransli: yasadisi olmayan register tabloya isaretlenir, digerleri okunmaya devam eder.
                    result = reader.ReadTolerant(fc, address, quantity, timeoutMs);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                int elapsed = (int)(DateTime.Now - start).TotalMilliseconds;
                Ui(delegate { FinishRead(reader, fc, address, quantity, readCts, result, error, elapsed); });
            });
        }

        private void FinishRead(ModbusClient reader, byte fc, int address, int quantity,
            System.Threading.CancellationTokenSource readCts, RegisterRead read, Exception error, int elapsedMs)
        {
            if (reader != null)
            {
                reader.Progress = null;
                // Iptal edilmis token istemcide kalirsa sonraki tarama/okuma hemen iptal olur.
                try { reader.CancelToken = System.Threading.CancellationToken.None; }
                catch (Exception) { }
            }
            if (object.ReferenceEquals(_readCts, readCts))
            {
                _readCts = null;
                try { readCts.Dispose(); }
                catch (Exception) { }
            }
            bool cancelled = _readCancelling || error is OperationCanceledException;
            bool connected = reader != null && reader.IsConnected;
            _reading = false;
            _readCancelling = false;
            btnScanToggle.Enabled = true;
            btnRead.Text = UiText.T("OKU", "READ");
            if (cancelled)
            {
                lblSummary.ForeColor = UiTheme.MutedFore;
                lblSummary.Text = UiText.T("Okuma iptal edildi.", "Read cancelled.");
                Log("Okuma iptal edildi.");
                UpdateConnectionState(connected);
                return;
            }
            if (error != null)
            {
                lblSummary.Text = UiText.T("Hata: ", "Error: ") + ShortMessage(error);
                lblSummary.ForeColor = UiTheme.ErrorFore;
                Log("OKUMA FC" + fc.ToString("D2") + " @" + address + " x" + quantity + " → HATA: " + error.Message);
                // RS485'te yanıt alamamak hattın kapandığı anlamına gelmez; port açık kalır.
                bool linkLost = !connected || error is SocketException ||
                                (!SelectedIsRtu() && error is TimeoutException);
                if (linkLost) UpdateConnectionState(false);
                else UpdateConnectionState(true);
                return;
            }
            read.ElapsedMilliseconds = elapsedMs;
            _lastRead = read;
            lblSummary.ForeColor = UiTheme.MutedFore;
            ShowRead(read);
            Log("OKUMA FC" + fc.ToString("D2") + " @" + address + " x" + quantity +
                " → " + read.Data.Length + " bayt, " + read.Requests + " istek, " + read.ElapsedMilliseconds + " ms" +
                (read.ErrorCount > 0 ? ", " + read.ErrorCount + " kayıt hatalı" : ""));
            if (read.StopReason != null) Log("DURDU: " + read.StopReason);
            UpdateConnectionState(connected);
        }

        private void OnBacnetRead(object sender, EventArgs e)
        {
            if (!_bacnet.IsConnected)
            {
                lblSummary.Text = "Önce Bağlan butonuyla BACnet IP bağlantısı kurun.";
                return;
            }

            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100) timeoutMs = 2000;

            string objectType = cmbBacnetObjectType.Text;
            string instance = txtBacnetObjectInstance.Text.Trim();
            string objectId = objectType + ":" + instance;

            BacNetEnums.BACNET_PROPERTY_ID propId;
            switch (cmbBacnetProperty.SelectedIndex)
            {
                case 1: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_OBJECT_NAME; break;
                case 2: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_STATUS_FLAGS; break;
                case 3: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_EVENT_STATE; break;
                case 4: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_RELIABILITY; break;
                case 5: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_OUT_OF_SERVICE; break;
                case 6: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_UNITS; break;
                default: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE; break;
            }

            // Legacy single-read route also uses the BACnet 22-bit Device ID range.
            uint deviceId;
            if (!uint.TryParse(txtUnit.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out deviceId) || deviceId > 4194303)
            {
                lblSummary.Text = "Device ID 0..4.194.303 aralığında olmalı.";
                return;
            }

            DateTime start = DateTime.Now;
            try
            {
                string value = _bacnet.ReadProperty(deviceId, objectId, propId, timeoutMs);
                int ms = (int)(DateTime.Now - start).TotalMilliseconds;

                ShowBacnetRead(deviceId, objectId, cmbBacnetProperty.Text, value, ms);
                Log("BACNET OKUMA DevID=" + deviceId + " " + objectId + " " + cmbBacnetProperty.Text +
                    " → " + value + " (" + ms + " ms)");
            }
            catch (Exception ex)
            {
                lblSummary.Text = "Hata: " + ShortMessage(ex);
                lblSummary.ForeColor = UiTheme.ErrorFore;
                Log("BACNET OKUMA HATA: " + ex.Message);
            }
        }

        private void ShowBacnetRead(uint deviceId, string objectId, string propertyName, string value, int ms)
        {
            ShowScanResults(false);
            grid.SuspendLayout();
            grid.Rows.Clear();

            int rowIndex = grid.Rows.Add(new object[] {
                "1",
                objectId,
                value,
                deviceId + " · " + propertyName
            });
            grid.ResumeLayout();

            lblSummary.Text = "1 kayıt · " + ms + " ms · çift tık: yaz · Tanım'a Ctrl+V, Delete: temizle";
            lblSummary.ForeColor = UiTheme.MutedFore;
        }

        private void OnBacnetNode(object sender, EventArgs e)
        {
            using (var dialog = new BacNetNodeDialog())
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    lblSummary.Text = "BACnet Node: ID=" + dialog.DeviceId +
                                      " IP=" + dialog.IpAddress +
                                      " Port=" + dialog.UdpPort;
                    Log("BACnet Node yapılandırıldı: ID=" + dialog.DeviceId +
                        " IP=" + dialog.IpAddress + " Port=" + dialog.UdpPort);
                }
            }
        }

        private void OnBacnetWhoIs(object sender, EventArgs e)
        {
            if (!_bacnet.IsConnected)
            {
                lblSummary.Text = "Önce Bağlan butonuyla BACnet IP bağlantısı kurun.";
                return;
            }

            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 500) timeoutMs = 3000;

            btnBacnetWhoIs.Enabled = false;
            btnBacnetWhoIs.Text = "Aranıyor...";

            System.Threading.Thread worker = new System.Threading.Thread(delegate()
            {
                try
                {
                    var devices = _bacnet.WhoIs(timeoutMs);
                    Ui(delegate()
                    {
                        btnBacnetWhoIs.Enabled = true;
                        btnBacnetWhoIs.Text = "Who-Is";
                        ShowBacnetDevices(devices);
                        lblSummary.Text = "BACnet Who-Is: " + devices.Count + " cihaz bulundu (" + timeoutMs + " ms)";
                        Log("BACnet Who-Is: " + devices.Count + " cihaz bulundu");
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate()
                    {
                        btnBacnetWhoIs.Enabled = true;
                        btnBacnetWhoIs.Text = "Who-Is";
                        lblSummary.Text = "Who-Is hatası: " + ShortMessage(ex);
                        lblSummary.ForeColor = UiTheme.ErrorFore;
                        Log("BACnet Who-Is hatası: " + ex.Message);
                    });
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void ShowBacnetDevices(List<BacNetRemoteDeviceInfo> devices)
        {
            ShowScanResults(false);
            grid.SuspendLayout();
            grid.Rows.Clear();

            for (int i = 0; i < devices.Count; i++)
            {
                var dev = devices[i];
                grid.Rows.Add(new object[] {
                    (i + 1).ToString(),
                    "Dev " + dev.InstanceNumber,
                    dev.VendorId.ToString(),
                    dev.EndPoint.Address.ToString() + ":" + dev.EndPoint.Port
                });
            }

            grid.ResumeLayout();
        }

        private void RefreshBacnetDeviceGrid()
        {
            bacnetDeviceGrid.Rows.Clear();
            for (int i = 0; i < _bacnetDevices.Count; i++)
            {
                var d = _bacnetDevices[i];
                bacnetDeviceGrid.Rows.Add(new object[] {
                    d.Name,
                    d.Ip,
                    d.DeviceId.ToString(),
                    d.ObjectType + ":" + d.ObjectInstance
                });
            }
        }

        private void OnBacnetDeviceAdd(object sender, EventArgs e)
        {
            string name = txtBacnetDeviceName.Text.Trim();
            string ip = txtBacnetDeviceIp.Text.Trim();
            string idText = txtBacnetDeviceId.Text.Trim();
            string objType = txtBacnetDeviceObjType.Text.Trim();
            string objInstText = txtBacnetDeviceObjInst.Text.Trim();
            string prop = txtBacnetDeviceProp.Text.Trim();

            if (name.Length == 0) { lblSummary.Text = "Cihaz adı girin."; return; }
            if (ip.Length == 0) { lblSummary.Text = "IP adresi girin."; return; }
            uint deviceId;
            if (!uint.TryParse(idText, out deviceId)) { lblSummary.Text = "Geçersiz cihaz ID."; return; }
            uint objInst;
            if (!uint.TryParse(objInstText, out objInst)) { lblSummary.Text = "Geçersiz nesne numarası."; return; }

            _bacnetDevices.Add(new BacNetDeviceEntry
            {
                Name = name,
                Ip = ip,
                DeviceId = deviceId,
                ObjectType = objType,
                ObjectInstance = objInst,
                PropertyName = prop
            });
            RefreshBacnetDeviceGrid();
            Log("BACnet cihaz eklendi: " + name + " (" + ip + ")");
        }

        private void OnBacnetDeviceEdit(object sender, EventArgs e)
        {
            if (bacnetDeviceGrid.CurrentCell == null || bacnetDeviceGrid.CurrentCell.RowIndex < 0) return;
            int idx = bacnetDeviceGrid.CurrentCell.RowIndex;
            if (idx < 0 || idx >= _bacnetDevices.Count) return;

            var d = _bacnetDevices[idx];
            d.Name = txtBacnetDeviceName.Text.Trim();
            d.Ip = txtBacnetDeviceIp.Text.Trim();
            uint deviceId;
            if (uint.TryParse(txtBacnetDeviceId.Text.Trim(), out deviceId)) d.DeviceId = deviceId;
            d.ObjectType = txtBacnetDeviceObjType.Text.Trim();
            uint objInst;
            if (uint.TryParse(txtBacnetDeviceObjInst.Text.Trim(), out objInst)) d.ObjectInstance = objInst;
            d.PropertyName = txtBacnetDeviceProp.Text.Trim();

            RefreshBacnetDeviceGrid();
            Log("BACnet cihaz düzenlendi: " + d.Name);
        }

        private void OnBacnetDeviceDelete(object sender, EventArgs e)
        {
            if (bacnetDeviceGrid.CurrentCell == null || bacnetDeviceGrid.CurrentCell.RowIndex < 0) return;
            int idx = bacnetDeviceGrid.CurrentCell.RowIndex;
            if (idx < 0 || idx >= _bacnetDevices.Count) return;

            string name = _bacnetDevices[idx].Name;
            _bacnetDevices.RemoveAt(idx);
            RefreshBacnetDeviceGrid();
            Log("BACnet cihaz silindi: " + name);
        }

        private void OnBacnetDeviceRead(object sender, EventArgs e)
        {
            if (!_bacnet.IsConnected)
            {
                lblSummary.Text = "Önce Bağlan butonuyla BACnet IP bağlantısı kurun.";
                return;
            }

            BacNetDeviceEntry selected = null;
            if (bacnetDeviceGrid.CurrentCell != null && bacnetDeviceGrid.CurrentCell.RowIndex >= 0)
            {
                int idx = bacnetDeviceGrid.CurrentCell.RowIndex;
                if (idx >= 0 && idx < _bacnetDevices.Count) selected = _bacnetDevices[idx];
            }

            if (selected == null)
            {
                // Formdan al
                string name = txtBacnetDeviceName.Text.Trim();
                string ip = txtBacnetDeviceIp.Text.Trim();
                uint deviceId = 1;
                uint objInst = 1;
                string objType = "AI";
                string prop = "Present Value";
                if (!uint.TryParse(txtBacnetDeviceId.Text.Trim(), out deviceId)) deviceId = 1;
                if (!uint.TryParse(txtBacnetDeviceObjInst.Text.Trim(), out objInst)) objInst = 1;
                if (objType.Length == 0) objType = "AI";
                if (prop.Length == 0) prop = "Present Value";
                selected = new BacNetDeviceEntry { Name = name, Ip = ip, DeviceId = deviceId, ObjectType = objType, ObjectInstance = objInst, PropertyName = prop };
            }

            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100) timeoutMs = 2000;

            BacNetEnums.BACNET_PROPERTY_ID propId;
            switch (selected.PropertyName)
            {
                case "Object Name": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_OBJECT_NAME; break;
                case "Status Flags": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_STATUS_FLAGS; break;
                case "Event State": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_EVENT_STATE; break;
                case "Reliability": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_RELIABILITY; break;
                case "Out Of Service": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_OUT_OF_SERVICE; break;
                case "Units": propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_UNITS; break;
                default: propId = BacNetEnums.BACNET_PROPERTY_ID.PROP_PRESENT_VALUE; break;
            }

            string objectId = selected.ObjectType + ":" + selected.ObjectInstance;

            DateTime start = DateTime.Now;
            try
            {
                string value = _bacnet.ReadProperty(selected.DeviceId, objectId, propId, timeoutMs);
                int ms = (int)(DateTime.Now - start).TotalMilliseconds;

                ShowBacnetRead((byte)selected.DeviceId, objectId, selected.PropertyName, value, ms);
                Log("BACNET OKUMA (cihaz listesi) " + selected.Name + " DevID=" + selected.DeviceId + " " + objectId + " " + selected.PropertyName +
                    " → " + value + " (" + ms + " ms)");
            }
            catch (Exception ex)
            {
                lblSummary.Text = "Hata: " + ShortMessage(ex);
                lblSummary.ForeColor = UiTheme.ErrorFore;
                Log("BACNET OKUMA HATA (cihaz listesi): " + ex.Message);
            }
        }

        private void RefreshCommissioningGrid()
        {
            commissioningGrid.Rows.Clear();
            for (int i = 0; i < CommissioningRecorder.Tests.Count; i++)
            {
                var t = CommissioningRecorder.Tests[i];
                commissioningGrid.Rows.Add(new object[] {
                    t.TestName,
                    t.Method,
                    t.Expected,
                    t.Result,
                    t.Passed ? "✓" : "✗"
                });
            }
        }

        private void OnCommissioningAdd(object sender, EventArgs e)
        {
            string testName = txtCommissioningTest.Text.Trim();
            string method = txtCommissioningMethod.Text.Trim();
            string expected = txtCommissioningExpected.Text.Trim();
            string result = txtCommissioningResult.Text.Trim();
            bool passed = chkCommissioningPass.Checked;

            if (testName.Length == 0) { lblSummary.Text = "Test adı girin."; return; }

            _commissioningCounter++;
            CommissioningRecorder.AddTest(_commissioningCounter, testName, method, expected, result, passed);
            RefreshCommissioningGrid();
            Log("Commissioning test eklendi: " + testName);
        }

        private void OnCommissioningSave(object sender, EventArgs e)
        {
            string path = CommissioningPath();
            CommissioningRecorder.Initialize(path);
            CommissioningRecorder.Save();
            lblSummary.Text = "Commissioning kaydı kaydedildi: " + path;
            Log("Commissioning kaydı kaydedildi: " + path);
        }

        private void OnCommissioningClear(object sender, EventArgs e)
        {
            CommissioningRecorder.Clear();
            _commissioningCounter = 0;
            RefreshCommissioningGrid();
            lblSummary.Text = "Commissioning kayıtları temizlendi.";
            Log("Commissioning kayıtları temizlendi.");
        }

        private static string CommissioningPath()
        {
            string over = Environment.GetEnvironmentVariable("MODBUSSCAN_COMMISSIONING");
            if (over != null && over.Trim().Length > 0) return over;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScan");
            return Path.Combine(dir, "commissioning.md");
        }

        /// <summary>Parçalı okuma ilerlemesini durum satırında gösterir; büyük okumalarda pencere donmuş görünmesin.</summary>
        private void ReportReadProgress(int done, int total)
        {
            // Arka plan is parcacigindan cagrilir: UI'a en fazla 10 kez/sn yansit.
            long now = DateTime.Now.Ticks;
            long last = System.Threading.Interlocked.Read(ref _lastReadProgressTicks);
            if (now - last < 1000000L) return;
            if (System.Threading.Interlocked.CompareExchange(ref _lastReadProgressTicks, now, last) != last) return;
            Ui(delegate
            {
                if (!_reading || _readCancelling) return;
                lblSummary.ForeColor = UiTheme.MutedFore;
                lblSummary.Text = UiText.T("Okunuyor: ", "Reading: ") + done + " / " + total +
                    UiText.T(" kayıt", " registers");
            });
        }

        /// <summary>Değer sütununa çift tık: yazma penceresi. Tanım sütununa çift tık: hücreyi düzenle.</summary>
        private void OnGridCellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (grid.Columns[e.ColumnIndex].Name == "colDef")
            {
                grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
                grid.BeginEdit(true);
                return;
            }
            OpenWriteDialog(e.RowIndex);
        }

        private void OpenWriteDialog(int rowIndex)
        {
            if (rowIndex < 0 || _lastRead == null) return;
            if (_reading)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = UiText.T("Okuma sürerken yazılamaz.", "Cannot write while a read is running.");
                return;
            }

            if (Client == null || !Client.IsConnected)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = "Yazmak için önce Bağlan gerekiyor.";
                return;
            }

            RegisterRead read = _lastRead;
            int address = read.StartAddress + rowIndex;
            // Hatalı satırda okunmuş değer yok; yazma penceresi boş mevcut değerle açılır.
            byte[] current = read.Failed(rowIndex) ? new byte[0] : CurrentBytesOfRow(read, rowIndex);

            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100) timeoutMs = 2000;

            using (WriteDialog dialog = new WriteDialog(Client, read.FunctionCode, address,
                                                        current, chkConvention.Checked, timeoutMs))
            {
                dialog.ShowDialog(this);
                if (dialog.WritePerformed)
                {
                    Log("YAZMA FC" + dialog.WrittenFunctionCode.ToString("D2") +
                        " @" + address + " başarılı, tablo tazeleniyor.");
                    OnRead(this, EventArgs.Empty);
                }
            }
        }

        private static byte[] CurrentBytesOfRow(RegisterRead read, int rowIndex)
        {
            if (read.BytesPerItem == 1)
            {
                int byteIndex = rowIndex / 8;
                if (byteIndex >= read.Data.Length) return new byte[0];
                int bit = (read.Data[byteIndex] >> (rowIndex % 8)) & 1;
                return new byte[] { (byte)bit };
            }
            int offset = rowIndex * 2;
            if (offset + 1 >= read.Data.Length) return new byte[0];
            return new byte[] { read.Data[offset], read.Data[offset + 1] };
        }

        private static string ShortMessage(Exception ex)
        {
            string m = ex.Message.Replace("\r", " ").Replace("\n", " ");
            return m.Length > 46 ? m.Substring(0, 46) + "…" : m;
        }

        private void ShowRead(RegisterRead read)
        {
            ShowScanResults(false);
            grid.SuspendLayout();
            grid.Rows.Clear();

            bool bits = read.FunctionCode == 1 || read.FunctionCode == 2;
            int decodeType = cmbDecode.SelectedIndex;
            WordOrder order = (WordOrder)cmbWordOrder.SelectedIndex;

            for (int i = 0; i < read.Quantity; i++)
            {
                int pduAddress = read.StartAddress + i;
                bool failed = read.Failed(i);
                string value = failed ? ErrorCellText(read.ItemErrors[i])
                                      : ValueOf(read, i, bits, decodeType, order);
                int rowIndex = grid.Rows.Add(new object[] {
                    i.ToString(),
                    ModbusTcpClient.DisplayAddress(read.FunctionCode, pduAddress, chkConvention.Checked).ToString(),
                    value,
                    DefinitionOf(read.FunctionCode, pduAddress)
                });
                if (failed)
                {
                    DataGridViewCell cell = grid.Rows[rowIndex].Cells["colValue"];
                    cell.Style.ForeColor = _darkTheme ? Color.Salmon : Color.Firebrick;
                    cell.ToolTipText = read.ItemErrors[i];
                }
            }

            grid.ResumeLayout();
            int errors = read.ErrorCount;
            lblSummary.Text = read.Quantity + " kayıt, " + read.Data.Length + " bayt, " +
                              read.Requests + " istek, " + read.ElapsedMilliseconds + " ms" +
                              (errors > 0 ? " · " + errors + " kayıt hatalı" : "") +
                              " · çift tık: yaz · Tanım'a Ctrl+V, Delete: temizle";
            if (read.StopReason != null)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = read.StopReason;
            }
        }

        /// <summary>Hata metnini Değer sütununa sığacak kısa biçime indirger; tamamı hücre ipucunda kalır.</summary>
        private static string ErrorCellText(string error)
        {
            if (string.IsNullOrEmpty(error)) return "hata";
            int sep = error.IndexOf(" · ");
            return sep > 0 ? error.Substring(0, sep) : error;
        }

        /// <summary>Satırın Değer sütununda görünecek metni, seçili çözümlemeye göre üretir.</summary>
        private static string ValueOf(RegisterRead read, int index, bool bits, int decodeType, WordOrder order)
        {
            int offset = index * (bits ? 1 : 2);

            if (bits)
            {
                if (offset / 8 >= read.Data.Length) return "";
                return (((read.Data[offset / 8] >> (offset % 8)) & 1)).ToString();
            }
            if (offset + 1 >= read.Data.Length) return "";

            if (decodeType == 0) return ModbusTcpClient.UInt16(read.Data, offset).ToString();
            if (decodeType == 1) return ModbusTcpClient.Int16(read.Data, offset).ToString();
            if (decodeType == 2)
            {
                return "0x" + read.Data[offset].ToString("X2") + read.Data[offset + 1].ToString("X2");
            }

            bool wide = offset % 4 == 0 && offset + 3 < read.Data.Length;
            if (!wide) return "";
            switch (decodeType)
            {
                case 3: return ModbusTcpClient.FormatFloat(ModbusTcpClient.Float32(read.Data, offset, order));
                case 4: return ModbusTcpClient.UInt32(read.Data, offset, order).ToString();
                default: return ModbusTcpClient.Int32(read.Data, offset, order).ToString();
            }
        }

        private static string DefinitionKey(byte functionCode, int pduAddress)
        {
            return functionCode.ToString() + ":" + pduAddress.ToString();
        }

        private string DefinitionOf(byte functionCode, int pduAddress)
        {
            string text;
            return _definitions.TryGetValue(DefinitionKey(functionCode, pduAddress), out text) ? text : "";
        }

        private void StoreDefinition(byte functionCode, int pduAddress, string text)
        {
            string key = DefinitionKey(functionCode, pduAddress);
            text = CleanDefinitionText(text);
            if (text.Length == 0) _definitions.Remove(key);
            else _definitions[key] = text;
        }

        private void ApplyDefinition(int rowIndex, string text)
        {
            RegisterRead read = _lastRead;
            if (read == null || rowIndex < 0 || rowIndex >= grid.Rows.Count) return;
            int pduAddress = read.StartAddress + rowIndex;
            StoreDefinition(read.FunctionCode, pduAddress, text);
            grid.Rows[rowIndex].Cells["colDef"].Value = DefinitionOf(read.FunctionCode, pduAddress);
        }

        private void OnDefinitionCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            RegisterRead read = _lastRead;
            if (read == null || e.RowIndex < 0 || e.RowIndex >= read.Quantity) return;
            ApplyDefinition(e.RowIndex, Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value));
            SaveDefinitions();
        }

        /// <summary>Ctrl+V: pano metnini okur ve Tanım sütununa dağıtır.</summary>
        private void PasteDefinitions()
        {
            string clipboard;
            try { clipboard = Clipboard.GetText(); }
            catch (Exception ex) { Log("Pano okunamadı: " + ex.Message); return; }
            ApplyPastedDefinitions(clipboard);
        }

        /// <summary>Excel'de kopyalanan sütunu satır satır, seçili satırdan itibaren Tanım'a yazar.</summary>
        private void ApplyPastedDefinitions(string text)
        {
            RegisterRead read = _lastRead;
            if (read == null || grid.Rows.Count == 0)
            {
                lblSummary.Text = "Tanım yapıştırmak için önce OKU gerekiyor.";
                return;
            }
            if (string.IsNullOrEmpty(text)) { Log("Panoda metin yok."); return; }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int count = lines.Length;
            while (count > 0 && lines[count - 1].Trim().Length == 0) count--;  // Excel sonda boş satır bırakır
            if (count == 0) { Log("Panoda satır yok."); return; }

            int startRow = grid.CurrentCell != null ? grid.CurrentCell.RowIndex : 0;
            int applied = Math.Min(count, grid.Rows.Count - startRow);
            for (int i = 0; i < applied; i++)
            {
                string line = lines[i];
                int tab = line.IndexOf('\t');
                if (tab >= 0) line = line.Substring(0, tab);                            // çok sütunlu kopyada ilk sütun
                ApplyDefinition(startRow + i, line);
            }

            SaveDefinitions();
            Log("Tanım yapıştırıldı: " + applied + " satır (" + (startRow + 1) + ". satırdan itibaren" +
                (applied < count ? ", kalan " + (count - applied) + " satır sığmadı" : "") + ").");
        }

        /// <summary>Delete tuşu: seçili satırın tanım yazısını siler.</summary>
        private void ClearCurrentDefinition()
        {
            if (grid.CurrentCell == null) return;
            ClearDefinitionAt(grid.CurrentCell.RowIndex);
        }

        private void OnClearDefinitionRow(object sender, EventArgs e)
        {
            if (grid.CurrentCell == null) return;
            ClearDefinitionAt(grid.CurrentCell.RowIndex);
        }

        private void ClearDefinitionAt(int rowIndex)
        {
            if (_lastRead == null || grid.Rows.Count == 0)
            {
                lblSummary.Text = "Tanım temizlemek için önce OKU gerekiyor.";
                return;
            }
            if (rowIndex < 0 || rowIndex >= grid.Rows.Count) return;

            string existing = Convert.ToString(grid.Rows[rowIndex].Cells["colDef"].Value);
            if (existing.Length == 0) return;

            ApplyDefinition(rowIndex, "");
            SaveDefinitions();
            Log("Tanım temizlendi (" + (rowIndex + 1) + ". satır): \"" + existing + "\"");
        }

        /// <summary>Sağ tık: tablodaki tüm tanım yazılarını siler; kalıcı dosyaya da yansır.</summary>
        private void OnClearAllDefinitions(object sender, EventArgs e)
        {
            if (_lastRead == null || grid.Rows.Count == 0)
            {
                lblSummary.Text = "Tanım temizlemek için önce OKU gerekiyor.";
                return;
            }
            int filled = FilledDefinitionRows();
            if (filled == 0)
            {
                lblSummary.Text = "Tanım sütunu zaten boş.";
                return;
            }

            DialogResult answer = MessageBox.Show(this,
                "Tablodaki " + filled + " satırın tanım yazısı silinecek ve kalıcı tanım dosyasından da düşürülecek." +
                Environment.NewLine + "Onaylıyor musunuz?",
                "Tanım sütununu temizle", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
            ClearAllDefinitions();
        }

        /// <summary>Tüm tanım yazılarını siler ve kalıcı dosyaya yazar; onay diyaloğu çağırandadır.</summary>
        private void ClearAllDefinitions()
        {
            int filled = FilledDefinitionRows();
            for (int i = 0; i < grid.Rows.Count; i++) ApplyDefinition(i, "");
            SaveDefinitions();
            Log("Tanım sütunu temizlendi: " + filled + " satır.");
            lblSummary.Text = "Tanım sütunu temizlendi: " + filled + " satır.";
        }

        private int FilledDefinitionRows()
        {
            int count = 0;
            for (int i = 0; i < grid.Rows.Count; i++)
            {
                if (Convert.ToString(grid.Rows[i].Cells["colDef"].Value).Length > 0) count++;
            }
            return count;
        }

        /// <summary>Menü seçenekleri yalnızca silinecek yazı varsa etkin olur.</summary>
        private void OnDefinitionMenuOpening(object sender, CancelEventArgs e)
        {
            bool hasRows = _lastRead != null && grid.Rows.Count > 0;
            bool currentHasText = false;
            if (hasRows && grid.CurrentCell != null)
                currentHasText = Convert.ToString(grid.Rows[grid.CurrentCell.RowIndex].Cells["colDef"].Value).Length > 0;
            _definitionMenu.Items[0].Enabled = currentHasText;
            _definitionMenu.Items[1].Enabled = hasRows && FilledDefinitionRows() > 0;
        }

        private static string CleanDefinitionText(string text)
        {
            if (text == null) return "";
            string cleaned = text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            return cleaned.Length > 120 ? cleaned.Substring(0, 120) : cleaned;
        }

        private static string DefinitionPath()
        {
            // GuiTest bu değişkenle geçici bir dosyaya yönlendirir; kullanıcının gerçek tanımlarına dokunmaz.
            string over = Environment.GetEnvironmentVariable("MODBUSSCAN_DEFINITIONS");
            if (over != null && over.Trim().Length > 0) return over;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScan");
            return Path.Combine(dir, "definitions.txt");
        }

        private void LoadDefinitions()
        {
            try
            {
                string path = DefinitionPath();
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Split(new char[] { '\t' }, 3);
                    if (parts.Length < 3) continue;
                    byte fc;
                    int address;
                    if (!byte.TryParse(parts[0], out fc)) continue;
                    if (!int.TryParse(parts[1], out address)) continue;
                    string text = CleanDefinitionText(parts[2]);
                    if (text.Length == 0) continue;
                    _definitions[DefinitionKey(fc, address)] = text;
                }
            }
            catch (Exception)
            {
                // Bozuk ya da okunamayan tanım dosyası boş listeyle devam eder.
            }
        }

        private void SaveDefinitions()
        {
            try
            {
                string path = DefinitionPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in _definitions)
                {
                    if (kv.Value.Length == 0) continue;
                    int sep = kv.Key.IndexOf(':');
                    lines.Add(kv.Key.Substring(0, sep) + "\t" + kv.Key.Substring(sep + 1) + "\t" + kv.Value);
                }
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log("Tanımlar kaydedilemedi: " + ex.Message);
            }
        }



        private RegisterRead _lastRead;

        private static Button MakeToolButton(string text, int x, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, 196, width, 23);
            b.Font = new Font("Segoe UI", 7.5f);
            return b;
        }

        // ---- Ham cerceve kaydi / monitor ----
        private void OnFrameCaptured(ModbusFrame frame)
        {
            if (frame == null) return;
            lock (_frameLogLock)
            {
                _frameLog.Add(frame);
                if (_frameLog.Count > MaxFrameLog) _frameLog.RemoveRange(0, _frameLog.Count - MaxFrameLog);
            }
            if (_frameMonitor != null && !_frameMonitor.IsDisposed)
            {
                Ui(delegate
                {
                    if (_frameMonitor != null && !_frameMonitor.IsDisposed) _frameMonitor.AddFrame(frame);
                });
            }
        }

        private void OnFrameMonitor(object sender, EventArgs e)
        {
            if (_frameMonitor == null || _frameMonitor.IsDisposed)
            {
                List<ModbusFrame> initial;
                lock (_frameLogLock) initial = new List<ModbusFrame>(_frameLog);
                FrameMonitorForm form = new FrameMonitorForm(initial);
                form.FormClosed += delegate { _frameMonitor = null; };
                _frameMonitor = form;
                form.Show(this);
            }
            else
            {
                _frameMonitor.Activate();
            }
        }

        private string ModbusModeName()
        {
            return SelectedIsRtu() ? "RS485" : (SelectedIsRtuOverTcp() ? "RTU/TCP" : "TCP");
        }

        private string ActiveDeviceDescription()
        {
            ModbusClient client = Client;
            if (client != null && client.IsConnected) return client.Description;
            if (SelectedIsRtu()) return cmbSerialPort.Text.Trim() + " " + cmbBaud.Text.Trim() + " " + cmbParity.Text.Trim() + " " + cmbStop.Text.Trim();
            return txtIp.Text.Trim() + ":" + txtPort.Text.Trim();
        }

        // ---- CSV disa/ice aktarma ----
        private void OnCsvMenu(object sender, EventArgs e)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Okuma tablosunu CSV kaydet (Excel uyumlu)...", null, OnExportReadCsv);
            menu.Items.Add("Tarama sonuçlarını CSV kaydet...", null, OnExportScanCsv);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Adres haritasını dışa aktar (CSV)...", null, OnExportDefinitions);
            menu.Items.Add("Adres haritasını içe aktar (CSV)...", null, OnImportDefinitions);
            menu.Items.Add("Örnek adres haritası şablonu kaydet (CSV)...", null, OnExportDefinitionTemplate);
            menu.Show(btnCsvTools, new Point(0, btnCsvTools.Height));
        }

        private void OnExportReadCsv(object sender, EventArgs e)
        {
            if (_lastRead == null)
            {
                MessageBox.Show(this, "Dışa aktarılacak okuma yok. Önce bir okuma yapın.", "CSV dışa aktarma",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV dosyası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_okuma_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string csv = CsvExporter.BuildReadCsv(_lastRead, chkConvention.Checked,
                        cmbDecode.SelectedIndex, (WordOrder)cmbWordOrder.SelectedIndex,
                        ModbusModeName(), ActiveDeviceDescription(), DateTime.Now, _definitions);
                    CsvExporter.WriteFile(dlg.FileName, csv);
                    Log("CSV kaydedildi: " + _lastRead.Quantity + " satır → " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "CSV kaydedilemedi: " + ex.Message, "CSV dışa aktarma",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnExportScanCsv(object sender, EventArgs e)
        {
            if (scanResultGrid.Rows.Count == 0)
            {
                MessageBox.Show(this, "Dışa aktarılacak tarama sonucu yok.", "CSV dışa aktarma",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV dosyası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_tarama_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    List<string[]> rows = new List<string[]>();
                    for (int i = 0; i < scanResultGrid.Rows.Count; i++)
                    {
                        DataGridViewRow r = scanResultGrid.Rows[i];
                        rows.Add(new string[] {
                            CellText(r, "rDevice"), CellText(r, "rAddress"),
                            CellText(r, "rValue"), CellText(r, "rDef")
                        });
                    }
                    string csv = CsvExporter.BuildScanCsv(rows, ModbusModeName(), ActiveDeviceDescription(), DateTime.Now);
                    CsvExporter.WriteFile(dlg.FileName, csv);
                    Log("Tarama CSV kaydedildi: " + rows.Count + " satır → " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "CSV kaydedilemedi: " + ex.Message, "CSV dışa aktarma",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static string CellText(DataGridViewRow row, string columnName)
        {
            object v = row.Cells[columnName].Value;
            return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private void OnExportDefinitions(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV adres haritası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_adres_haritasi_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string csv = CsvExporter.BuildDefinitionsCsv(_definitions);
                    CsvExporter.WriteFile(dlg.FileName, csv);
                    Log("Adres haritası dışa aktarıldı: " + _definitions.Count + " tanım → " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Adres haritası kaydedilemedi: " + ex.Message, "Adres haritası",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnImportDefinitions(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV adres haritası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.Title = "Adres haritası içe aktar (Function,Address,Definition)";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int imported;
                    Dictionary<string, string> parsed = CsvExporter.ParseDefinitionsCsv(
                        File.ReadAllText(dlg.FileName, Encoding.UTF8), out imported);
                    if (imported == 0)
                    {
                        MessageBox.Show(this, "Dosyada geçerli tanım satırı bulunamadı.", "Adres haritası",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    bool replace = true;
                    if (_definitions.Count > 0)
                    {
                        DialogResult answer = MessageBox.Show(this,
                            "Mevcut " + _definitions.Count + " tanımın üzerine yazılsın mı?\n\nEvet: değiştir\nHayır: birleştir",
                            "Adres haritası içe aktar", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (answer == DialogResult.Cancel) return;
                        replace = answer == DialogResult.Yes;
                    }
                    if (replace) _definitions.Clear();
                    foreach (KeyValuePair<string, string> kv in parsed) _definitions[kv.Key] = kv.Value;
                    SaveDefinitions();
                    if (_lastRead != null) ShowRead(_lastRead);
                    Log("Adres haritası içe aktarıldı: " + imported + " tanım → " + dlg.FileName);
                    MessageBox.Show(this, imported + " tanım içe aktarıldı.", "Adres haritası",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Adres haritası içe aktarılamadı: " + ex.Message, "Adres haritası",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnExportDefinitionTemplate(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV adres haritası (*.csv)|*.csv|Tüm dosyalar (*.*)|*.*";
                dlg.FileName = "modbus_adres_sablonu.csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append("Function,Address,Definition\r\n");
                    sb.Append("3,0,\"Örnek: Holding register 40001 (FC03, PDU 0)\"\r\n");
                    sb.Append("3,1,\"Örnek: Holding register 40002 (FC03, PDU 1)\"\r\n");
                    sb.Append("4,0,\"Örnek: Input register 30001 (FC04, PDU 0)\"\r\n");
                    sb.Append("1,0,\"Örnek: Coil 00001 (FC01, PDU 0)\"\r\n");
                    sb.Append("2,0,\"Örnek: Discrete input 10001 (FC02, PDU 0)\"\r\n");
                    CsvExporter.WriteFile(dlg.FileName, sb.ToString());
                    Log("Adres haritası şablonu kaydedildi → " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Şablon kaydedilemedi: " + ex.Message, "Adres haritası",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // ---- Koyu tema ----
        private void OnToggleTheme(object sender, EventArgs e)
        {
            _darkTheme = _themeMenuItem != null && _themeMenuItem.Checked;
            ApplyTheme(_darkTheme);
            UpdateConnectionState(Client != null && Client.IsConnected);
            SaveSettings();
        }

        private void ApplyTheme(bool dark)
        {
            UiTheme.Dark = dark;
            UiTheme.HighContrast = _highContrast;
            BackColor = UiTheme.WindowBack;
            ForeColor = UiTheme.WindowFore;
            UiTheme.Apply(this);
            DataGridView[] grids = new DataGridView[] { grid, scanResultGrid, bacnetDeviceGrid, commissioningGrid };
            for (int i = 0; i < grids.Length; i++) UiTheme.ApplyGrid(grids[i]);
            if (grid != null) grid.Invalidate();
            if (scanResultGrid != null) scanResultGrid.Invalidate();
            UpdateConnectionState(Client != null && Client.IsConnected);
        }

        private void OnToggleHighContrast(object sender, EventArgs e)
        {
            _highContrast = _highContrastMenuItem != null && _highContrastMenuItem.Checked;
            ApplyTheme(_darkTheme);
            SaveSettings();
        }

        private void OnToggleEnglish(object sender, EventArgs e)
        {
            UiText.English = _englishMenuItem != null && _englishMenuItem.Checked;
            ApplyLanguage();
            SaveSettings();
        }

        private void ApplyLanguage()
        {
            if (_englishMenuItem != null) _englishMenuItem.Checked = UiText.English;
            UiLanguage.Apply(this);
            if (_appMenu != null) UiLanguage.ApplyMenu(_appMenu);
            if (_definitionMenu != null) UiLanguage.ApplyMenu(_definitionMenu);
            // 500 px'lik kompakt bağlantı/okuma satırında İngilizce etiketler komşu alanlara taşmasın.
            if (lblBaud != null) lblBaud.Text = UiText.T("Hz", "Bd");
            if (lblParity != null) lblParity.Text = UiText.T("Par", "Par");
            if (lblStop != null) lblStop.Text = UiText.T("Dur", "Stop");
            if (lblAddress != null) lblAddress.Text = UiText.T("Adres", "Addr");
            if (lblQuantity != null) lblQuantity.Text = UiText.T("Adet", "Qty");
            if (lblWords != null) lblWords.Text = UiText.T("Kelime", "Word");
            UpdateConnectionState(Client != null && Client.IsConnected);
            if (btnBacnetDeviceRead != null) btnBacnetDeviceRead.Text = UiText.T("Oku", "Read");
            if (_reading)
                btnRead.Text = UiText.T("Durdur", "Stop");
            else
                btnRead.Text = UiText.T("OKU", "READ");
        }

        // ---- Gelismis yazma / otomatik poll / TCP tarama / profiller ----
        private int CurrentTimeoutMs()
        {
            int timeoutMs;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeoutMs) || timeoutMs < 100) timeoutMs = 2000;
            return timeoutMs;
        }

        private void OnAdvancedWrite(object sender, EventArgs e)
        {
            if (_reading)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = UiText.T("Okuma sürerken bu işlem açılamaz.", "Cannot open this while a read is running.");
                return;
            }
            if (Client == null || !Client.IsConnected)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = "Gelişmiş yazma için önce Bağlan gerekiyor.";
                return;
            }
            using (AdvancedWriteDialog dlg = new AdvancedWriteDialog(Client, chkConvention.Checked, CurrentTimeoutMs(), Log))
            {
                dlg.ShowDialog(this);
                if (dlg.WritePerformed && _lastRead != null) OnRead(this, EventArgs.Empty);
            }
        }

        private void OnAutoPoll(object sender, EventArgs e)
        {
            if (_reading)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = UiText.T("Okuma sürerken bu işlem açılamaz.", "Cannot open this while a read is running.");
                return;
            }
            if (Client == null || !Client.IsConnected)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = "Otomatik poll için önce Bağlan gerekiyor.";
                return;
            }
            if (_autoPoll != null && !_autoPoll.IsDisposed)
            {
                _autoPoll.Activate();
                return;
            }
            int address, quantity;
            if (!int.TryParse(txtAddress.Text.Trim(), out address) || address < 0 || address > 65535 ||
                !int.TryParse(txtQuantity.Text.Trim(), out quantity) || quantity < 1 ||
                address + quantity > 65536)
            {
                lblSummary.ForeColor = UiTheme.ErrorFore;
                lblSummary.Text = "Otomatik poll için geçerli adres ve adet girin.";
                return;
            }
            byte fc = SelectedFunction();
            int timeoutMs = CurrentTimeoutMs();
            bool convention = chkConvention.Checked;
            int decodeType = cmbDecode.SelectedIndex;
            WordOrder order = (WordOrder)cmbWordOrder.SelectedIndex;
            ModbusClient client = Client;
            AutoPollForm form = new AutoPollForm(
                delegate(System.Threading.CancellationToken token)
                {
                    client.CancelToken = token;
                    return client.ReadTolerant(fc, address, quantity, timeoutMs);
                },
                fc, address, quantity, decodeType, order, convention,
                delegate { client.CancelToken = System.Threading.CancellationToken.None; },
                Log);
            form.FormClosed += delegate { _autoPoll = null; };
            _autoPoll = form;
            form.Show(this);
        }

        private void OnTcpScan(object sender, EventArgs e)
        {
            using (TcpScanDialog dlg = new TcpScanDialog(delegate(TcpScanResult hit)
            {
                if (_tcp.IsConnected)
                {
                    Log("TCP tarama bulgusu: " + hit.DeviceDescription + " (bağlantı zaten açık)");
                    return;
                }
                cmbMode.SelectedIndex = 0;
                txtIp.Text = hit.Ip;
                txtPort.Text = hit.Port.ToString();
                txtUnit.Text = hit.UnitId.ToString();
                ApplyMode();
                Log("TCP tarama bulgusu seçildi: " + hit.DeviceDescription);
            }))
            {
                dlg.ShowDialog(this);
            }
        }

        private static string ProfilesPath()
        {
            string over = Environment.GetEnvironmentVariable("MODBUSSCAN_PROFILES");
            if (over != null && over.Trim().Length > 0) return over;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModbusScan");
            return Path.Combine(dir, "profiles.txt");
        }

        private DeviceProfile CaptureProfile(string name)
        {
            DeviceProfile p = new DeviceProfile();
            p.Name = name;
            p.Mode = SelectedIsRtu() ? "RS485" : (SelectedIsRtuOverTcp() ? "RTU/TCP" : "TCP");
            p.Host = txtIp.Text.Trim();
            int port, baud, fn, addr, qty;
            int.TryParse(txtPort.Text.Trim(), out port);
            p.Port = port > 0 ? port : 502;
            byte unit;
            if (byte.TryParse(txtUnit.Text.Trim(), out unit)) p.UnitId = unit;
            p.TimeoutMs = CurrentTimeoutMs();
            p.ComPort = cmbSerialPort.Text.Trim();
            if (int.TryParse(cmbBaud.Text.Trim(), out baud) && baud >= 300) p.Baud = baud;
            p.Parity = UiText.Source(cmbParity.Text.Trim());
            p.Stop = UiText.Source(cmbStop.Text.Trim());
            p.FunctionIndex = cmbFunction.SelectedIndex;
            if (int.TryParse(txtAddress.Text.Trim(), out addr)) p.Address = addr;
            else p.Address = 0;
            if (int.TryParse(txtQuantity.Text.Trim(), out qty) && qty > 0) p.Quantity = qty;
            p.DecodeIndex = cmbDecode.SelectedIndex;
            p.WordOrderIndex = cmbWordOrder.SelectedIndex;
            p.Convention = chkConvention.Checked;
            return p;
        }

        private void ApplyProfile(DeviceProfile p)
        {
            cmbMode.SelectedIndex = p.Mode == "RS485" ? 1 : (p.Mode == "RTU/TCP" ? 3 : 0);
            txtIp.Text = p.Host;
            txtPort.Text = p.Port.ToString(CultureInfo.InvariantCulture);
            txtUnit.Text = p.UnitId.ToString(CultureInfo.InvariantCulture);
            txtTimeout.Text = p.TimeoutMs.ToString(CultureInfo.InvariantCulture);
            if (p.Mode == "RS485")
            {
                RefreshPorts();
                SetComboByText(cmbSerialPort, p.ComPort);
                SetComboByText(cmbBaud, p.Baud.ToString(CultureInfo.InvariantCulture));
                SetComboByText(cmbParity, p.Parity);
                SetComboByText(cmbStop, p.Stop);
            }
            if (p.FunctionIndex >= 0 && p.FunctionIndex < cmbFunction.Items.Count) cmbFunction.SelectedIndex = p.FunctionIndex;
            txtAddress.Text = p.Address.ToString(CultureInfo.InvariantCulture);
            txtQuantity.Text = p.Quantity.ToString(CultureInfo.InvariantCulture);
            if (p.DecodeIndex >= 0 && p.DecodeIndex < cmbDecode.Items.Count) cmbDecode.SelectedIndex = p.DecodeIndex;
            if (p.WordOrderIndex >= 0 && p.WordOrderIndex < cmbWordOrder.Items.Count) cmbWordOrder.SelectedIndex = p.WordOrderIndex;
            chkConvention.Checked = p.Convention;
            ApplyMode();
            UpdateConnectionState(false);
            SaveSettings();
        }

        private void OnProfiles(object sender, EventArgs e)
        {
            using (ProfilesDialog dlg = new ProfilesDialog(ProfilesPath(), !Client.IsConnected,
                CaptureProfile, ApplyProfile, Log))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnSlaveSimulator(object sender, EventArgs e)
        {
            using (SlaveSimulatorForm dlg = new SlaveSimulatorForm(Log))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnMultiDevice(object sender, EventArgs e)
        {
            using (MultiDeviceForm dlg = new MultiDeviceForm(ProfilesPath(), Log))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnRedisplay(object sender, EventArgs e)
        {
            UpdateDecodeControls();
            if (_lastRead != null) ShowRead(_lastRead);
        }

        private void OnClear(object sender, EventArgs e)
        {
            _lastRead = null;
            grid.Rows.Clear();
            scanResultGrid.Rows.Clear();
            ShowScanResults(false);
            txtLog.Clear();
            lblSummary.Text = "—";
        }

        private void Log(string message)
        {
            if (IsHandleCreated && InvokeRequired)
            {
                Ui(delegate { Log(message); });
                return;
            }
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + message + Environment.NewLine);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            updateTimer = new Timer();
            updateTimer.Interval = 60000;
            updateTimer.Tick += OnUpdateTimerTick;
            updateTimer.Start();

            firstCheckTimer = new Timer();
            firstCheckTimer.Interval = 1200;
            firstCheckTimer.Tick += OnFirstCheckTick;
            firstCheckTimer.Start();
        }

        private void OnFirstCheckTick(object sender, EventArgs e)
        {
            firstCheckTimer.Stop();
            StartUpdateCheck(false);
        }

        private void OnUpdateTimerTick(object sender, EventArgs e)
        {
            StartUpdateCheck(false);
        }

        private void OnCheckUpdate(object sender, EventArgs e)
        {
            StartUpdateCheck(true);
        }

        private void StartUpdateCheck(bool manual)
        {
            if (_updateCheckRunning || _updateInstallRunning) return;
            _updateCheckRunning = true;
            btnCheckUpdate.Enabled = false;
            if (manual)
            {
                lblUpdate.Text = "Güncelleme denetleniyor…";
                lblUpdate.ForeColor = UiTheme.MutedFore;
            }

            System.Threading.Thread worker = new System.Threading.Thread(delegate()
            {
                string error;
                UpdateInfo info = Updater.Check(Updater.CurrentVersion, out error);
                Ui(delegate { FinishUpdateCheck(info, error, manual); });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void FinishUpdateCheck(UpdateInfo info, string error, bool manual)
        {
            _updateCheckRunning = false;
            btnCheckUpdate.Enabled = !_updateInstallRunning;

            if (info == null)
            {
                if (manual)
                {
                    lblUpdate.Text = "Denetlenemedi: " + error;
                    lblUpdate.ForeColor = UiTheme.ErrorFore;
                    Log("Güncelleme denetimi başarısız: " + error);
                }
                else if (_updateInfo == null)
                {
                    lblUpdate.Text = "Güncelleme denetlenemedi (" + error + ")";
                    lblUpdate.ForeColor = UiTheme.MutedFore;
                }
                return;
            }

            bool changed = _updateInfo == null || _updateInfo.Tag != info.Tag;
            _updateInfo = info;

            if (info.NewerAvailable)
            {
                btnUpdate.Enabled = !_updateInstallRunning;
                btnUpdate.Text = info.AssetAvailable ? "Güncelle" : "Sayfayı aç";
                lblUpdate.ForeColor = info.AssetAvailable ? Color.FromArgb(0, 128, 0) : Color.DarkOrange;
                lblUpdate.Text = info.AssetAvailable
                    ? "Yüklü v" + Updater.CurrentVersion.ToString(3) + " → Yeni " + info.Tag + " (" + Updater.FormatSize(info.SizeBytes) + ")"
                    : "Yeni " + info.Tag + " var; hazır EXE bulunamadı";
                if (changed || manual) Log("GitHub'da yeni sürüm: " + info.Tag);
            }
            else
            {
                btnUpdate.Enabled = false;
                btnUpdate.Text = "Güncelle";
                lblUpdate.ForeColor = UiTheme.MutedFore;
                lblUpdate.Text = "Güncel: v" + Updater.CurrentVersion.ToString(3) +
                                 " · son kontrol " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                if (manual) Log("Güncelleme yok, en yeni sürüm " + info.Tag);
            }
        }

        private void OnInstallUpdate(object sender, EventArgs e)
        {
            if (_updateInfo == null || _updateInstallRunning) return;

            if (!_updateInfo.AssetAvailable)
            {
                try { Updater.OpenUrl(_updateInfo.ReleasePage); }
                catch (Exception ex) { Log("Tarayıcı açılamadı: " + ex.Message); }
                return;
            }

            _updateInstallRunning = true;
            btnUpdate.Enabled = false;
            btnCheckUpdate.Enabled = false;
            lblUpdate.Text = "Güncelleme hazırlanıyor…";
            lblUpdate.ForeColor = UiTheme.MutedFore;

            UpdateInfo info = _updateInfo;
            string exePath = Application.ExecutablePath;

            System.Threading.Thread worker = new System.Threading.Thread(delegate()
            {
                string error;
                bool ok = Updater.TryInstall(info, exePath,
                    delegate(string status) { Ui(delegate { lblUpdate.Text = status; }); },
                    out error);
                Ui(delegate { FinishInstall(ok, error); });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void FinishInstall(bool ok, string error)
        {
            if (ok)
            {
                lblUpdate.Text = "v" + (_updateInfo == null ? "" : _updateInfo.Tag) + " indirildi, yeniden başlatılıyor…";
                lblUpdate.ForeColor = UiTheme.OkFore;
                Log("Güncelleme indirildi; değişim betiği başlatıldı, program kapanıyor.");
                Close();
                return;
            }

            _updateInstallRunning = false;
            btnCheckUpdate.Enabled = true;
            btnUpdate.Enabled = true;
            lblUpdate.Text = "Güncelleme başarısız: " + error;
            lblUpdate.ForeColor = UiTheme.ErrorFore;
            Log("Güncelleme başarısız: " + error);
        }

        private void Ui(Action action)
        {
            // Arka plan işi ile pencere kapanışı yarısabilir; bu durumda sessizce yoksay.
            try
            {
                if (IsHandleCreated) BeginInvoke(action);
                else action();
            }
            catch (Exception)
            {
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _readCancelling = true;
            System.Threading.CancellationTokenSource cts = _readCts;
            if (cts != null)
            {
                try { cts.Cancel(); }
                catch (Exception) { }
            }
            SaveSettings();
            if (updateTimer != null) updateTimer.Stop();
            if (firstCheckTimer != null) firstCheckTimer.Stop();
            if (_autoPoll != null && !_autoPoll.IsDisposed) _autoPoll.Close();
            if (_frameMonitor != null && !_frameMonitor.IsDisposed) _frameMonitor.Close();
            _tcp.Close();
            _rtu.Close();
            _rtuOverTcp.Close();
            _bacnet.Close();
            base.OnFormClosing(e);
        }

        /// <summary>Ctrl+V'yi tablonun kendi yapıştırmasından önce yakalar; Excel sütunu için kullanılır.</summary>
        private sealed class DefinitionGrid : DataGridView
        {
            public Action PasteDefinitionsHandler { get; set; }
            public Action DeleteDefinitionHandler { get; set; }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == (Keys.Control | Keys.V))
                {
                    Action handler = PasteDefinitionsHandler;
                    if (handler != null)
                    {
                        handler();
                        return true;
                    }
                }
                if (keyData == Keys.Delete)
                {
                    Action handler = DeleteDefinitionHandler;
                    // Hücre düzenleniyorsa Delete normal metin silme davranışı olarak kalsın.
                    if (handler != null && !IsCurrentCellInEditMode)
                    {
                        handler();
                        return true;
                    }
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
        }
    }
}
