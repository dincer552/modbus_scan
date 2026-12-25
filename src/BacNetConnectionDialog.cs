using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>
    /// BACnet/IP transport setup. The local NIC is used for receive/broadcast;
    /// the optional manual target is a separate remote device IP/UDP endpoint.
    /// </summary>
    public class BacNetConnectionDialog : Form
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

        private ComboBox cmbInterface;
        private TextBox txtLocalPort;
        private TextBox txtTimeout;
        private RadioButton rbDiscovery;
        private RadioButton rbManual;
        private Panel manualPanel;
        private TextBox txtRemoteIp;
        private TextBox txtRemotePort;
        private TextBox txtDeviceId;
        private Label lblError;
        private Button btnConnect;
        private Button btnCancel;

        private readonly string _preferredLocalAddress;
        private readonly string _preferredSubnetMask;
        private readonly int _preferredUdpPort;
        private readonly int _preferredTimeoutMs;
        private readonly bool _preferredManualTarget;
        private readonly string _preferredRemoteIp;
        private readonly int _preferredRemoteUdpPort;
        private readonly uint _preferredDeviceId;

        public IPAddress LocalAddress { get; private set; }
        public IPAddress SubnetMask { get; private set; }
        public int UdpPort { get; private set; }
        public int TimeoutMs { get; private set; }
        public bool ManualTargetEnabled { get; private set; }
        public IPAddress RemoteAddress { get; private set; }
        public int RemoteUdpPort { get; private set; }
        public uint RemoteDeviceId { get; private set; }

        public BacNetConnectionDialog()
            : this("", "", 47808, 3000, false, "192.168.1.100", 47808, 1001)
        {
        }

        public BacNetConnectionDialog(string localAddress, string subnetMask, int udpPort, int timeoutMs)
            : this(localAddress, subnetMask, udpPort, timeoutMs, false, "192.168.1.100", 47808, 1001)
        {
        }

        public BacNetConnectionDialog(string localAddress, string subnetMask, int udpPort, int timeoutMs,
            bool manualTargetEnabled, string remoteIp, int remoteUdpPort, uint deviceId)
        {
            _preferredLocalAddress = localAddress ?? "";
            _preferredSubnetMask = subnetMask ?? "";
            _preferredUdpPort = udpPort >= 1 && udpPort <= 65535 ? udpPort : 47808;
            _preferredTimeoutMs = timeoutMs >= 100 && timeoutMs <= 120000 ? timeoutMs : 3000;
            _preferredManualTarget = manualTargetEnabled;
            _preferredRemoteIp = String.IsNullOrWhiteSpace(remoteIp) ? "192.168.1.100" : remoteIp.Trim();
            _preferredRemoteUdpPort = remoteUdpPort >= 1 && remoteUdpPort <= 65535 ? remoteUdpPort : 47808;
            _preferredDeviceId = deviceId <= 4194303 ? deviceId : 1001;
            BuildUi();
            LoadInterfaces();
        }

        private void BuildUi()
        {
            Text = "BACnet/IP bağlantı ayarları";
            ClientSize = new Size(650, 430);
            MinimumSize = new Size(650, 430);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.5f);

            Label intro = new Label();
            intro.Text = "Önce yerel ağ kartını seçin; ardından ağ keşfi veya manuel cihaz bağlantısını kullanın.";
            intro.SetBounds(16, 12, 610, 24);
            intro.ForeColor = BacNetUiTheme.Muted;
            Controls.Add(intro);

            GroupBox localGroup = new GroupBox();
            localGroup.Text = "Yerel BACnet/IP arayüzü";
            localGroup.SetBounds(12, 42, 610, 108);

            Label localLabel = MakeLabel("Ağ arayüzü", 12, 23, 112);
            localGroup.Controls.Add(localLabel);

            cmbInterface = new ComboBox();
            cmbInterface.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbInterface.SetBounds(130, 21, 458, 25);
            localGroup.Controls.Add(cmbInterface);

            localGroup.Controls.Add(MakeLabel("Yerel UDP port", 12, 65, 112));
            txtLocalPort = MakeTextBox(_preferredUdpPort.ToString(CultureInfo.InvariantCulture), 130, 62, 90);
            localGroup.Controls.Add(txtLocalPort);

            localGroup.Controls.Add(MakeLabel("Yanıt zaman aşımı (ms)", 250, 65, 145));
            txtTimeout = MakeTextBox(_preferredTimeoutMs.ToString(CultureInfo.InvariantCulture), 398, 62, 100);
            localGroup.Controls.Add(txtTimeout);
            Controls.Add(localGroup);

            GroupBox modeGroup = new GroupBox();
            modeGroup.Text = "Cihaz bağlantı yöntemi";
            modeGroup.SetBounds(12, 158, 610, 200);

            rbDiscovery = new RadioButton();
            rbDiscovery.Text = "Ağdan otomatik keşif";
            rbDiscovery.SetBounds(14, 22, 220, 22);
            rbDiscovery.Checked = !_preferredManualTarget;
            rbDiscovery.CheckedChanged += OnConnectionModeChanged;
            modeGroup.Controls.Add(rbDiscovery);

            Label discoveryHint = new Label();
            discoveryHint.Text = "Who-Is yayın isteği gönderir; cevap veren cihazları ve noktalarını listeler.";
            discoveryHint.SetBounds(34, 43, 550, 18);
            discoveryHint.ForeColor = BacNetUiTheme.Muted;
            modeGroup.Controls.Add(discoveryHint);

            rbManual = new RadioButton();
            rbManual.Text = "Manuel IP / UDP port / Device ID ile bağlan";
            rbManual.SetBounds(14, 68, 420, 22);
            rbManual.Checked = _preferredManualTarget;
            rbManual.CheckedChanged += OnConnectionModeChanged;
            modeGroup.Controls.Add(rbManual);

            manualPanel = new Panel();
            manualPanel.SetBounds(30, 94, 560, 86);
            manualPanel.BackColor = BacNetUiTheme.SurfaceRaised;

            Label ipLabel = MakeLabel("Cihaz IPv4", 10, 6, 110);
            manualPanel.Controls.Add(ipLabel);
            txtRemoteIp = MakeTextBox(_preferredRemoteIp, 10, 27, 170);
            manualPanel.Controls.Add(txtRemoteIp);

            Label portLabel = MakeLabel("Uzak UDP port", 202, 6, 115);
            manualPanel.Controls.Add(portLabel);
            txtRemotePort = MakeTextBox(_preferredRemoteUdpPort.ToString(CultureInfo.InvariantCulture), 202, 27, 100);
            manualPanel.Controls.Add(txtRemotePort);

            Label idLabel = MakeLabel("Device ID", 324, 6, 100);
            manualPanel.Controls.Add(idLabel);
            txtDeviceId = MakeTextBox(_preferredDeviceId.ToString(CultureInfo.InvariantCulture), 324, 27, 120);
            manualPanel.Controls.Add(txtDeviceId);

            Label manualHint = new Label();
            manualHint.Text = "Örnek: 192.168.1.50 · 47808 · 1001    |    Device ID aralığı: 0–4.194.303";
            manualHint.SetBounds(10, 58, 540, 18);
            manualHint.ForeColor = BacNetUiTheme.Muted;
            manualPanel.Controls.Add(manualHint);
            modeGroup.Controls.Add(manualPanel);
            Controls.Add(modeGroup);

            Label networkNote = new Label();
            networkNote.Text = "Yerel UDP = dinleme portu · Uzak UDP = cihaz portu · Uzak alt ağlar için BBMD/Foreign Device gerekebilir.";
            networkNote.SetBounds(16, 362, 600, 18);
            networkNote.ForeColor = BacNetUiTheme.Muted;
            Controls.Add(networkNote);

            lblError = new Label();
            lblError.SetBounds(16, 386, 380, 22);
            lblError.ForeColor = Color.Firebrick;
            Controls.Add(lblError);

            btnConnect = new Button();
            btnConnect.Text = "Bağlan";
            btnConnect.SetBounds(430, 382, 88, 30);
            btnConnect.Click += OnConnect;
            Controls.Add(btnConnect);

            btnCancel = new Button();
            btnCancel.Text = "Vazgeç";
            btnCancel.SetBounds(526, 382, 90, 30);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnConnect;
            CancelButton = btnCancel;
            OnConnectionModeChanged(null, EventArgs.Empty);
            BacNetUiTheme.ApplyCompact(this);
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

        private void OnConnectionModeChanged(object sender, EventArgs e)
        {
            if (manualPanel != null)
                manualPanel.Enabled = rbManual != null && rbManual.Checked;
        }

        private void LoadInterfaces()
        {
            cmbInterface.Items.Clear();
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

                        cmbInterface.Items.Add(new InterfaceChoice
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
                lblError.Text = "Ağ arayüzleri okunamadı: " + ex.Message;
            }

            if (cmbInterface.Items.Count > 0)
            {
                int selected = 0;
                for (int i = 0; i < cmbInterface.Items.Count; i++)
                {
                    InterfaceChoice choice = cmbInterface.Items[i] as InterfaceChoice;
                    if (choice != null &&
                        String.Equals(choice.Address.ToString(), _preferredLocalAddress, StringComparison.OrdinalIgnoreCase) &&
                        (_preferredSubnetMask.Length == 0 ||
                         String.Equals(choice.Mask.ToString(), _preferredSubnetMask, StringComparison.OrdinalIgnoreCase)))
                    {
                        selected = i;
                        break;
                    }
                }
                cmbInterface.SelectedIndex = selected;
            }
            else
                lblError.Text = "Etkin IPv4 ağ arayüzü bulunamadı.";
        }

        private void OnConnect(object sender, EventArgs e)
        {
            lblError.Text = "";
            InterfaceChoice choice = cmbInterface.SelectedItem as InterfaceChoice;
            if (choice == null)
            {
                lblError.Text = "Önce yerel ağ arayüzü seçin.";
                return;
            }

            int localPort;
            if (!int.TryParse(txtLocalPort.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out localPort) ||
                localPort < 1 || localPort > 65535)
            {
                lblError.Text = "Yerel UDP portu 1..65535 arasında olmalı.";
                txtLocalPort.Focus();
                return;
            }

            int timeout;
            if (!int.TryParse(txtTimeout.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out timeout) ||
                timeout < 100 || timeout > 120000)
            {
                lblError.Text = "Zaman aşımı 100..120000 ms arasında olmalı.";
                txtTimeout.Focus();
                return;
            }

            ManualTargetEnabled = rbManual.Checked;
            if (ManualTargetEnabled)
            {
                IPAddress remoteIp;
                if (!IPAddress.TryParse(txtRemoteIp.Text.Trim(), out remoteIp) ||
                    remoteIp.AddressFamily != AddressFamily.InterNetwork)
                {
                    lblError.Text = "Geçerli bir cihaz IPv4 adresi girin.";
                    txtRemoteIp.Focus();
                    return;
                }

                int remotePort;
                if (!int.TryParse(txtRemotePort.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out remotePort) ||
                    remotePort < 1 || remotePort > 65535)
                {
                    lblError.Text = "Uzak UDP portu 1..65535 arasında olmalı.";
                    txtRemotePort.Focus();
                    return;
                }

                uint deviceId;
                if (!uint.TryParse(txtDeviceId.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out deviceId) ||
                    deviceId > 4194303)
                {
                    lblError.Text = "Device ID 0..4.194.303 arasında olmalı.";
                    txtDeviceId.Focus();
                    return;
                }

                RemoteAddress = remoteIp;
                RemoteUdpPort = remotePort;
                RemoteDeviceId = deviceId;
            }

            LocalAddress = choice.Address;
            SubnetMask = choice.Mask;
            UdpPort = localPort;
            TimeoutMs = timeout;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
