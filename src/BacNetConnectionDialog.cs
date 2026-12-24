using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Separate BACnet/IP transport setup window. Selects the local NIC, not a remote device.</summary>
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
        private TextBox txtPort;
        private TextBox txtTimeout;
        private Label lblError;
        private Button btnConnect;
        private Button btnCancel;
        private readonly string _preferredLocalAddress;
        private readonly string _preferredSubnetMask;
        private readonly int _preferredUdpPort;
        private readonly int _preferredTimeoutMs;

        public IPAddress LocalAddress { get; private set; }
        public IPAddress SubnetMask { get; private set; }
        public int UdpPort { get; private set; }
        public int TimeoutMs { get; private set; }

        public BacNetConnectionDialog()
            : this("", "", 47808, 3000)
        {
        }

        public BacNetConnectionDialog(string localAddress, string subnetMask, int udpPort, int timeoutMs)
        {
            _preferredLocalAddress = localAddress ?? "";
            _preferredSubnetMask = subnetMask ?? "";
            _preferredUdpPort = udpPort >= 1 && udpPort <= 65535 ? udpPort : 47808;
            _preferredTimeoutMs = timeoutMs >= 100 && timeoutMs <= 120000 ? timeoutMs : 3000;
            BuildUi();
            LoadInterfaces();
        }

        private void BuildUi()
        {
            Text = "BACnet/IP bağlantı ayarları";
            ClientSize = new Size(560, 230);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9f);

            Label intro = new Label();
            intro.Text = "BACnet ağına bağlı yerel Ethernet/Wi-Fi arayüzünü seçin.";
            intro.SetBounds(16, 14, 520, 22);
            Controls.Add(intro);

            Controls.Add(MakeLabel("Yerel ağ arayüzü", 16, 52, 130));
            cmbInterface = new ComboBox();
            cmbInterface.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbInterface.SetBounds(150, 48, 390, 25);
            Controls.Add(cmbInterface);

            Controls.Add(MakeLabel("UDP port", 16, 91, 130));
            txtPort = new TextBox();
            txtPort.Text = _preferredUdpPort.ToString();
            txtPort.SetBounds(150, 87, 100, 24);
            Controls.Add(txtPort);

            Controls.Add(MakeLabel("Yanıt zaman aşımı (ms)", 276, 91, 150));
            txtTimeout = new TextBox();
            txtTimeout.Text = _preferredTimeoutMs.ToString();
            txtTimeout.SetBounds(430, 87, 110, 24);
            Controls.Add(txtTimeout);

            Label note = new Label();
            note.Text = "Keşif, seçilen arayüzün yerel alt ağ yayınını kullanır. Uzak ağlar için BBMD/Foreign Device desteği bu sürümde yoktur.";
            note.SetBounds(16, 126, 524, 38);
            note.ForeColor = Color.DimGray;
            Controls.Add(note);

            lblError = new Label();
            lblError.SetBounds(16, 168, 330, 20);
            lblError.ForeColor = Color.Firebrick;
            Controls.Add(lblError);

            btnConnect = new Button();
            btnConnect.Text = "Bağlan";
            btnConnect.SetBounds(360, 184, 84, 28);
            btnConnect.Click += OnConnect;
            Controls.Add(btnConnect);

            btnCancel = new Button();
            btnCancel.Text = "Vazgeç";
            btnCancel.SetBounds(450, 184, 90, 28);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnConnect;
            CancelButton = btnCancel;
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

                        InterfaceChoice choice = new InterfaceChoice
                        {
                            Name = nic.Name,
                            Address = unicast.Address,
                            Mask = unicast.IPv4Mask
                        };
                        cmbInterface.Items.Add(choice);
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
                        (_preferredSubnetMask.Length == 0 || String.Equals(choice.Mask.ToString(), _preferredSubnetMask, StringComparison.OrdinalIgnoreCase)))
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

            int port;
            if (!int.TryParse(txtPort.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                lblError.Text = "UDP portu 1..65535 arasında olmalı.";
                txtPort.Focus();
                return;
            }

            int timeout;
            if (!int.TryParse(txtTimeout.Text.Trim(), out timeout) || timeout < 100 || timeout > 120000)
            {
                lblError.Text = "Zaman aşımı 100..120000 ms arasında olmalı.";
                txtTimeout.Focus();
                return;
            }

            LocalAddress = choice.Address;
            SubnetMask = choice.Mask;
            UdpPort = port;
            TimeoutMs = timeout;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}