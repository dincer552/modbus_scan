using System;
using System.Drawing;
using System.Net;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>
    /// BACnet/IP cihaz bağlantı bilgilerini girmek için modal diyalog penceresi.
    /// Device ID, IPv4 adresi ve UDP port (varsayılan 47808) bilgilerini toplar.
    /// </summary>
    public class BacNetNodeDialog : Form
    {
        private TextBox txtDeviceId;
        private TextBox txtIpAddress;
        private TextBox txtUdpPort;
        private Button btnOk;
        private Button btnCancel;
        private Label lblResult;

        /// <summary>Seçilen BACnet cihaz ID'si.</summary>
        public uint DeviceId { get; private set; }

        /// <summary>Seçilen IPv4 adresi.</summary>
        public IPAddress IpAddress { get; private set; }

        /// <summary>Seçilen UDP port numarası.</summary>
        public int UdpPort { get; private set; }

        /// <summary>Kullanıcı OK ile onayladıysa true.</summary>
        public bool Confirmed { get; private set; }

        public BacNetNodeDialog()
        {
            BuildUi();
        }

        private void BuildUi()
        {
            Text = "IPv4/Udp Bacnet Node";
            ClientSize = new Size(340, 190);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);

            // Device ID
            var lblDeviceId = MakeLabel("Device ID", 12, 14);
            txtDeviceId = MakeTextBox("1001", 120, 11, 120);
            Controls.Add(lblDeviceId);
            Controls.Add(txtDeviceId);

            // IP Address
            var lblIp = MakeLabel("IP Address", 12, 44);
            txtIpAddress = MakeTextBox("192.168.1.100", 120, 41, 120);
            Controls.Add(lblIp);
            Controls.Add(txtIpAddress);

            // UDP Port
            var lblPort = MakeLabel("UDP Port", 12, 74);
            txtUdpPort = MakeTextBox("47808", 120, 71, 120);
            Controls.Add(lblPort);
            Controls.Add(txtUdpPort);

            // Butonlar
            btnOk = new Button();
            btnOk.Text = "OK";
            btnOk.SetBounds(120, 110, 75, 25);
            btnOk.DialogResult = DialogResult.OK;
            btnOk.Click += OnOk;
            Controls.Add(btnOk);

            btnCancel = new Button();
            btnCancel.Text = "Cancel";
            btnCancel.SetBounds(205, 110, 75, 25);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Click += delegate { Close(); };
            Controls.Add(btnCancel);

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            // Sonuç etiketi (hata mesajları için)
            lblResult = new Label();
            lblResult.SetBounds(12, 145, 316, 16);
            lblResult.ForeColor = Color.Firebrick;
            lblResult.Text = "";
            Controls.Add(lblResult);
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            var l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 100, 16);
            return l;
        }

        private static TextBox MakeTextBox(string text, int x, int y, int width)
        {
            var tb = new TextBox();
            tb.Text = text;
            tb.SetBounds(x, y, width, 21);
            return tb;
        }

        private void OnOk(object sender, EventArgs e)
        {
            lblResult.Text = "";

            // Device ID doğrulama
            uint deviceId;
            if (!uint.TryParse(txtDeviceId.Text.Trim(), out deviceId))
            {
                lblResult.Text = "Geçersiz Device ID (sayı olmalı).";
                txtDeviceId.Focus();
                return;
            }

            // IPv4 adresi doğrulama
            IPAddress ipAddress;
            if (!IPAddress.TryParse(txtIpAddress.Text.Trim(), out ipAddress) ||
                ipAddress.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                lblResult.Text = "Geçersiz IPv4 adresi.";
                txtIpAddress.Focus();
                return;
            }

            // UDP port doğrulama
            int udpPort;
            if (!int.TryParse(txtUdpPort.Text.Trim(), out udpPort) ||
                udpPort < 1 || udpPort > 65535)
            {
                lblResult.Text = "Geçersiz UDP port (1..65535).";
                txtUdpPort.Focus();
                return;
            }

            DeviceId = deviceId;
            IpAddress = ipAddress;
            UdpPort = udpPort;
            Confirmed = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
