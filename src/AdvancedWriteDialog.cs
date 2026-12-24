using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>
    /// Gelismis yazma penceresi: FC15 coklu bobin, FC22 maskeli register ve
    /// FC23 oku+yaz. Her yazmadan sonra hedef alan geri okunarak dogrulanir.
    /// </summary>
    public class AdvancedWriteDialog : Form
    {
        private readonly ModbusClient _client;
        private readonly bool _convention;
        private readonly int _timeoutMs;
        private readonly Action<string> _log;

        private ComboBox cmbOp;
        private Panel pnlFc15, pnlFc22, pnlFc23;
        private TextBox txt15Addr, txt15Bits, txt22Addr, txt22And, txt22Or;
        private TextBox txt23ReadAddr, txt23ReadQty, txt23WriteAddr, txt23WriteData;
        private Label lblPreview, lblResult, lblOpHint;
        private Button btnWrite, btnClose, btnReadCurrent;
        private bool _busy, _closeAfterCancel;
        private System.Threading.CancellationTokenSource _cts;

        public bool WritePerformed { get; set; }

        public AdvancedWriteDialog(ModbusClient client, bool convention, int timeoutMs, Action<string> log)
        {
            _client = client;
            _convention = convention;
            _timeoutMs = timeoutMs;
            _log = log;
            BuildUi();
            UiTheme.Apply(this);
            UiLanguage.Apply(this);
            Load += delegate { UiTheme.Apply(this); UiLanguage.Apply(this); };
            UpdateOp();
        }

        private void BuildUi()
        {
            Text = "Gelişmiş Modbus Yazma (FC15 / FC22 / FC23)";
            ClientSize = new Size(560, 440);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 8.25f);

            Label lblOp = MakeLabel("İşlem", 12, 14);
            cmbOp = new ComboBox();
            cmbOp.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbOp.SetBounds(100, 10, 430, 22);
            cmbOp.Items.AddRange(new object[] {
                "FC15 — Write Multiple Coils (çoklu bobin yaz)",
                "FC22 — Mask Write Register (maskeli register yaz)",
                "FC23 — Read/Write Multiple Registers (oku + yaz)"
            });
            cmbOp.SelectedIndex = 0;
            cmbOp.SelectedIndexChanged += delegate { UpdateOp(); };

            lblOpHint = new Label();
            lblOpHint.SetBounds(12, 38, 530, 30);
            lblOpHint.ForeColor = UiTheme.MutedFore;

            BuildFc15Panel();
            BuildFc22Panel();
            BuildFc23Panel();

            lblPreview = new Label();
            lblPreview.SetBounds(12, 256, 536, 44);
            lblPreview.Font = new Font("Consolas", 8.5f);
            lblPreview.Text = "";

            btnWrite = new Button();
            btnWrite.Text = "Yaz ve doğrula";
            btnWrite.SetBounds(12, 306, 130, 30);
            btnWrite.Click += OnWrite;

            btnClose = new Button();
            btnClose.Text = "Kapat";
            btnClose.SetBounds(150, 306, 90, 30);
            btnClose.Click += delegate { Close(); };

            lblResult = new Label();
            lblResult.SetBounds(12, 344, 536, 84);
            lblResult.ForeColor = UiTheme.MutedFore;
            lblResult.Text = "Hazır.";

            Controls.AddRange(new Control[] {
                lblOp, cmbOp, lblOpHint, pnlFc15, pnlFc22, pnlFc23,
                lblPreview, btnWrite, btnClose, lblResult
            });
            AcceptButton = btnWrite;
            CancelButton = btnClose;
        }

        private void BuildFc15Panel()
        {
            pnlFc15 = new Panel();
            pnlFc15.SetBounds(12, 72, 536, 176);

            pnlFc15.Controls.Add(MakeLabel("Başlangıç adresi (PDU)", 0, 8));
            txt15Addr = MakeBox("0", 180, 4, 70);
            txt15Addr.TextChanged += delegate { RefreshPreview(); };
            pnlFc15.Controls.Add(txt15Addr);

            pnlFc15.Controls.Add(MakeLabel("Bobin değerleri (1/0)", 0, 38));
            txt15Bits = MakeBox("1,0,1,1,0,0,0,1", 180, 34, 340);
            txt15Bits.TextChanged += delegate { RefreshPreview(); };
            pnlFc15.Controls.Add(txt15Bits);

            Label l1 = MakeLabel("Örnek: 1,0,1,1,0 veya 10110. İlk değer başlangıç adresine yazılır; bitler LSB önce paketlenir.", 0, 68);
            l1.SetBounds(0, 68, 530, 30);
            l1.ForeColor = UiTheme.MutedFore;
            pnlFc15.Controls.Add(l1);

            Label l2 = MakeLabel("En fazla 1968 bobin tek istekte yazılabilir (adres + adet <= 65536).", 0, 104);
            l2.SetBounds(0, 104, 530, 18);
            l2.ForeColor = UiTheme.MutedFore;
            pnlFc15.Controls.Add(l2);

            Label l3 = MakeLabel("Yazma sonrası bobinler FC01 ile geri okunur ve birebir karşılaştırılır.", 0, 128);
            l3.SetBounds(0, 128, 530, 18);
            l3.ForeColor = UiTheme.MutedFore;
            pnlFc15.Controls.Add(l3);
        }

        private void BuildFc22Panel()
        {
            pnlFc22 = new Panel();
            pnlFc22.SetBounds(12, 72, 536, 176);

            pnlFc22.Controls.Add(MakeLabel("Register adresi (PDU)", 0, 8));
            txt22Addr = MakeBox("0", 180, 4, 70);
            txt22Addr.TextChanged += delegate { RefreshPreview(); };
            pnlFc22.Controls.Add(txt22Addr);

            pnlFc22.Controls.Add(MakeLabel("AND maskesi (hex)", 0, 38));
            txt22And = MakeBox("00FF", 180, 34, 100);
            txt22And.TextChanged += delegate { RefreshPreview(); };
            pnlFc22.Controls.Add(txt22And);

            pnlFc22.Controls.Add(MakeLabel("OR maskesi (hex)", 0, 68));
            txt22Or = MakeBox("5500", 180, 64, 100);
            txt22Or.TextChanged += delegate { RefreshPreview(); };
            pnlFc22.Controls.Add(txt22Or);

            btnReadCurrent = new Button();
            btnReadCurrent.Text = "Mevcut değeri oku ve formülü göster";
            btnReadCurrent.SetBounds(300, 32, 200, 26);
            btnReadCurrent.Click += OnReadCurrent;
            pnlFc22.Controls.Add(btnReadCurrent);

            Label l1 = MakeLabel("Sonuç = (Mevcut AND AND) OR (OR AND (NOT AND)). 16 bit maske; 0x öneki isteğe bağlıdır.", 0, 100);
            l1.SetBounds(0, 100, 530, 30);
            l1.ForeColor = UiTheme.MutedFore;
            pnlFc22.Controls.Add(l1);

            Label l2 = MakeLabel("Yazma sonrası register FC03 ile geri okunur; beklenen sonuçla karşılaştırılır.", 0, 134);
            l2.SetBounds(0, 134, 530, 18);
            l2.ForeColor = UiTheme.MutedFore;
            pnlFc22.Controls.Add(l2);
        }

        private void BuildFc23Panel()
        {
            pnlFc23 = new Panel();
            pnlFc23.SetBounds(12, 72, 536, 176);

            pnlFc23.Controls.Add(MakeLabel("Okunacak adres", 0, 8));
            txt23ReadAddr = MakeBox("0", 120, 4, 64);
            txt23ReadAddr.TextChanged += delegate { RefreshPreview(); };
            pnlFc23.Controls.Add(txt23ReadAddr);

            pnlFc23.Controls.Add(MakeLabel("Adet", 200, 8));
            txt23ReadQty = MakeBox("2", 238, 4, 50);
            txt23ReadQty.TextChanged += delegate { RefreshPreview(); };
            pnlFc23.Controls.Add(txt23ReadQty);

            pnlFc23.Controls.Add(MakeLabel("Yazılacak adres", 0, 40));
            txt23WriteAddr = MakeBox("0", 120, 36, 64);
            txt23WriteAddr.TextChanged += delegate { RefreshPreview(); };
            pnlFc23.Controls.Add(txt23WriteAddr);

            pnlFc23.Controls.Add(MakeLabel("Yazılacak veri (hex)", 0, 72));
            txt23WriteData = MakeBox("1234 5678", 160, 68, 350);
            txt23WriteData.TextChanged += delegate { RefreshPreview(); };
            pnlFc23.Controls.Add(txt23WriteData);

            Label l1 = MakeLabel("Veri 16 bit kelimeler halindedir: \"1234 5678\" = 2 kelime (büyük-endian baytlar). " +
                                 "Cihaz önce yazar, aynı istekte okuma aralığını döndürür.", 0, 104);
            l1.SetBounds(0, 104, 530, 32);
            l1.ForeColor = UiTheme.MutedFore;
            pnlFc23.Controls.Add(l1);

            Label l2 = MakeLabel("Okuma 1..125, yazma 1..121 kelime. Yazılan alan ayrıca FC03 ile geri okunup doğrulanır.", 0, 140);
            l2.SetBounds(0, 140, 530, 18);
            l2.ForeColor = UiTheme.MutedFore;
            pnlFc23.Controls.Add(l2);
        }

        private static Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, 300, 18);
            return l;
        }

        private static TextBox MakeBox(string text, int x, int y, int width)
        {
            TextBox t = new TextBox();
            t.Text = text;
            t.SetBounds(x, y, width, 22);
            return t;
        }

        private void UpdateOp()
        {
            int op = cmbOp.SelectedIndex;
            pnlFc15.Visible = op == 0;
            pnlFc22.Visible = op == 1;
            pnlFc23.Visible = op == 2;
            if (op == 0) lblOpHint.Text = "FC15: bitişik birden fazla bobini tek istekte yazar; her bobinin mevcut değeri korunmaz, gönderilen tüm bitler yazılır.";
            else if (op == 1) lblOpHint.Text = "FC22: bir holding register'ın yalnızca seçili bitlerini AND/OR maskeleriyle değiştirir.";
            else lblOpHint.Text = "FC23: tek Modbus isteğinde hem yazar hem okur (atomik okuma-yazma).";
            lblResult.ForeColor = UiTheme.MutedFore;
            lblResult.Text = "Hazır.";
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            try
            {
                int op = cmbOp.SelectedIndex;
                if (op == 0)
                {
                    bool[] bits;
                    string err;
                    int addr;
                    if (!TryParseAddress(txt15Addr.Text, out addr, out err)) { lblPreview.Text = "Önizleme: " + err; return; }
                    if (!TryParseBits(txt15Bits.Text, out bits, out err)) { lblPreview.Text = "Önizleme: " + err; return; }
                    byte[] packed = ModbusTcpClient.PackBits(bits);
                    lblPreview.Text = "Önizleme: adres " + addr + ", adet " + bits.Length +
                        ", byte count " + packed.Length + " → " + ModbusTcpClient.ToHex(packed);
                }
                else if (op == 1)
                {
                    int addr, andMask, orMask;
                    string err;
                    if (!TryParseAddress(txt22Addr.Text, out addr, out err) ||
                        !TryParseMask(txt22And.Text, out andMask, out err) ||
                        !TryParseMask(txt22Or.Text, out orMask, out err))
                    { lblPreview.Text = "Önizleme: " + err; return; }
                    lblPreview.Text = "Önizleme: adres " + addr + ", AND=0x" + andMask.ToString("X4") +
                        ", OR=0x" + orMask.ToString("X4") + " (16 bit)";
                }
                else
                {
                    int ra, rq, wa;
                    byte[] data;
                    string err;
                    if (!TryParseAddress(txt23ReadAddr.Text, out ra, out err) ||
                        !TryParseQuantity(txt23ReadQty.Text, 1, 125, out rq, out err) ||
                        !TryParseAddress(txt23WriteAddr.Text, out wa, out err) ||
                        !TryParseHexBytes(txt23WriteData.Text, out data, out err))
                    { lblPreview.Text = "Önizleme: " + err; return; }
                    lblPreview.Text = "Önizleme: oku @" + ra + " x" + rq + ", yaz @" + wa + " x" +
                        (data.Length / 2) + " kelime → " + ModbusTcpClient.ToHex(data);
                }
            }
            catch (Exception ex)
            {
                lblPreview.Text = "Önizleme: " + ex.Message;
            }
        }

        private static bool TryParseAddress(string text, out int address, out string error)
        {
            address = 0;
            error = null;
            if (!int.TryParse((text ?? "").Trim(), out address) || address < 0 || address > 65535)
            {
                error = "Adres 0..65535 aralığında olmalı.";
                return false;
            }
            return true;
        }

        private static bool TryParseQuantity(string text, int min, int max, out int qty, out string error)
        {
            qty = 0;
            error = null;
            if (!int.TryParse((text ?? "").Trim(), out qty) || qty < min || qty > max)
            {
                error = "Adet " + min + ".." + max + " aralığında olmalı.";
                return false;
            }
            return true;
        }

        private static bool TryParseBits(string text, out bool[] values, out string error)
        {
            values = null;
            error = null;
            string t = (text ?? "").Trim();
            if (t.Length == 0) { error = "Bobin değerleri boş."; return false; }
            string[] tokens;
            if (t.IndexOfAny(new char[] { ',', ';', ' ', '\t', '|' }) >= 0)
                tokens = t.Split(new char[] { ',', ';', ' ', '\t', '|' }, StringSplitOptions.RemoveEmptyEntries);
            else
            {
                bool allBinary = true;
                for (int i = 0; i < t.Length; i++) if (t[i] != '0' && t[i] != '1') { allBinary = false; break; }
                if (allBinary)
                {
                    tokens = new string[t.Length];
                    for (int i = 0; i < t.Length; i++) tokens[i] = t.Substring(i, 1);
                }
                else
                {
                    error = "Bobin değerleri 1/0 olmalı (örn. 1,0,1,1 veya 1011).";
                    return false;
                }
            }
            if (tokens.Length < 1 || tokens.Length > 1968)
            {
                error = "Bobin adedi 1..1968 olmalı.";
                return false;
            }
            List<bool> list = new List<bool>();
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i].Trim().ToLowerInvariant();
                if (tok == "1" || tok == "true" || tok == "on" || tok == "açık" || tok == "acik") list.Add(true);
                else if (tok == "0" || tok == "false" || tok == "off" || tok == "kapalı" || tok == "kapali") list.Add(false);
                else { error = "Geçersiz bobin değeri: " + tokens[i]; return false; }
            }
            values = list.ToArray();
            return true;
        }

        private static bool TryParseMask(string text, out int mask, out string error)
        {
            mask = 0;
            error = null;
            string t = (text ?? "").Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) t = t.Substring(2);
            if (t.Length == 0 || t.Length > 4)
            {
                error = "Maske 1..4 hex haneli olmalı (örn. 00FF).";
                return false;
            }
            if (!int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mask) ||
                mask < 0 || mask > 0xFFFF)
            {
                error = "Geçersiz hex maske: " + text;
                return false;
            }
            return true;
        }

        private static bool TryParseHexBytes(string text, out byte[] data, out string error)
        {
            data = null;
            error = null;
            string t = (text ?? "").Trim();
            if (t.Length == 0) { error = "Yazılacak veri boş."; return false; }
            StringBuilder clean = new StringBuilder();
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (char.IsWhiteSpace(c) || c == ',' || c == ';' || c == '-' || c == ':') continue;
                if (c == '0' && i + 1 < t.Length && (t[i + 1] == 'x' || t[i + 1] == 'X'))
                {
                    if (clean.Length > 0) { error = "0x önekini yalnızca başta kullanın veya baytları boşlukla ayırın."; return false; }
                    i++;
                    continue;
                }
                if (!Uri.IsHexDigit(c)) { error = "Geçersiz hex karakter: " + c; return false; }
                clean.Append(c);
            }
            if (clean.Length == 0 || clean.Length % 2 != 0)
            {
                error = "Hex veri çift sayıda karakter olmalı (2 karakter = 1 bayt; 4 karakter = 1 kelime).";
                return false;
            }
            int byteCount = clean.Length / 2;
            if (byteCount > 242)
            {
                error = "En fazla 242 bayt (121 kelime) yazılabilir.";
                return false;
            }
            data = new byte[byteCount];
            for (int i = 0; i < byteCount; i++)
                data[i] = byte.Parse(clean.ToString(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return true;
        }

        private static int ParseMaskOrThrow(string text)
        {
            int v; string err;
            if (!TryParseMask(text, out v, out err)) throw new ArgumentException(err);
            return v;
        }

        private void RunBackground(Action work, string busyText)
        {
            if (_busy) return;
            _busy = true;
            _closeAfterCancel = false;
            btnWrite.Enabled = false;
            btnReadCurrent.Enabled = false;
            lblResult.ForeColor = UiTheme.Dark || UiTheme.HighContrast ? Color.Gainsboro : Color.DimGray;
            lblResult.Text = busyText;
            System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource();
            _cts = cts;
            try { _client.CancelToken = cts.Token; }
            catch (Exception) { }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    work();
                }
                catch (OperationCanceledException)
                {
                    ShowResult(UiText.T("İptal edildi.", "Cancelled."), false);
                }
                catch (Exception ex)
                {
                    string msg = Describe(ex);
                    ShowResult("HATA: " + msg, true);
                    if (_log != null)
                    {
                        try { _log("Gelişmiş yazma hatası: " + msg); }
                        catch (Exception) { }
                    }
                }
                Ui(delegate { FinishBackground(cts); });
            });
        }

        private void FinishBackground(System.Threading.CancellationTokenSource cts)
        {
            if (object.ReferenceEquals(_cts, cts))
            {
                _cts = null;
                try { cts.Dispose(); }
                catch (Exception) { }
            }
            try { _client.CancelToken = System.Threading.CancellationToken.None; }
            catch (Exception) { }
            _busy = false;
            btnWrite.Enabled = true;
            btnReadCurrent.Enabled = true;
            if (_closeAfterCancel)
            {
                _closeAfterCancel = false;
                Close();
            }
        }

        private void Ui(Action action)
        {
            try
            {
                if (IsHandleCreated) BeginInvoke(action);
                else action();
            }
            catch (Exception) { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy)
            {
                _closeAfterCancel = true;
                System.Threading.CancellationTokenSource cts = _cts;
                if (cts != null)
                {
                    try { cts.Cancel(); }
                    catch (Exception) { }
                }
                e.Cancel = true;
                lblResult.ForeColor = UiTheme.Dark || UiTheme.HighContrast ? Color.Gainsboro : Color.DimGray;
                lblResult.Text = UiText.T("İptal ediliyor...", "Cancelling...");
                return;
            }
            base.OnFormClosing(e);
        }

        private void OnReadCurrent(object sender, EventArgs e)
        {
            string addrText = txt22Addr.Text;
            string andText = txt22And.Text;
            string orText = txt22Or.Text;
            int timeoutMs = _timeoutMs;
            RunBackground(delegate
            {
                int addr; string err;
                if (!TryParseAddress(addrText, out addr, out err)) { ShowResult(err, true); return; }
                int andMask = ParseMaskOrThrow(andText);
                int orMask = ParseMaskOrThrow(orText);
                RegisterRead r = _client.Read(3, addr, 1, timeoutMs);
                int cur = ModbusTcpClient.UInt16(r.Data, 0);
                int expected = (cur & andMask) | (orMask & (~andMask & 0xFFFF));
                ShowResult(UiText.T("Mevcut: ", "Current: ") + "0x" + cur.ToString("X4") + " (" + cur + ")\n" +
                    UiText.T("Beklenen sonuç: ", "Expected result: ") + "0x" +
                    expected.ToString("X4") + " (" + expected + ")", false);
            }, UiText.T("İşlem sürüyor...", "Operation in progress..."));
        }

        private void OnWrite(object sender, EventArgs e)
        {
            int op = cmbOp.SelectedIndex;
            string opText = Convert.ToString(cmbOp.SelectedItem);
            string a15 = txt15Addr.Text, b15 = txt15Bits.Text;
            string a22 = txt22Addr.Text, and22 = txt22And.Text, or22 = txt22Or.Text;
            string r23 = txt23ReadAddr.Text, q23 = txt23ReadQty.Text;
            string w23 = txt23WriteAddr.Text, d23 = txt23WriteData.Text;
            RunBackground(delegate
            {
                if (op == 0) ExecuteFc15(a15, b15);
                else if (op == 1) ExecuteFc22(a22, and22, or22);
                else ExecuteFc23(r23, q23, w23, d23);
            }, UiText.T("İşlem sürüyor...", "Operation in progress...") + " (" + opText + ")");
        }

        private void ExecuteFc15(string addrText, string bitsText)
        {
            int addr, qty = 0; string err;
            bool[] bits;
            if (!TryParseAddress(addrText, out addr, out err)) throw new ArgumentException(err);
            if (!TryParseBits(bitsText, out bits, out err)) throw new ArgumentException(err);
            qty = bits.Length;
            if (addr + qty > 65536) throw new ArgumentException("Adres alanı aşıldı: @" + addr + " için en fazla " + (65536 - addr) + " bobin.");
            byte[] packed = ModbusTcpClient.PackBits(bits);
            _log("FC15 yazma @" + addr + " x" + qty + " veri=" + ModbusTcpClient.ToHex(packed));
            _client.WriteMultipleCoils(addr, bits, _timeoutMs);
            WritePerformed = true;

            RegisterRead back = _client.Read(1, addr, qty, _timeoutMs);
            int mismatches = 0;
            for (int i = 0; i < qty; i++)
            {
                int byteIndex = i / 8;
                bool actual = byteIndex < back.Data.Length && ((back.Data[byteIndex] >> (i % 8)) & 1) != 0;
                if (actual != bits[i]) mismatches++;
            }
            if (mismatches > 0)
                ShowResult("FC15 yazıldı ancak geri okuma doğrulanamadı: " + mismatches + " bobin farklı.", true);
            else
                ShowResult("FC15 başarılı ve doğrulandı: @" + addr + " x" + qty + " bobin, " +
                    packed.Length + " bayt yazıldı; geri okuma birebir eşleşti.", false);
            _log("FC15 sonuç: @" + addr + " x" + qty + (mismatches == 0 ? " doğrulandı" : " doğrulanamadı (" + mismatches + " fark)"));
        }

        private void ExecuteFc22(string addrText, string andText, string orText)
        {
            int addr, andMask, orMask; string err;
            if (!TryParseAddress(addrText, out addr, out err) ||
                !TryParseMask(andText, out andMask, out err) ||
                !TryParseMask(orText, out orMask, out err)) throw new ArgumentException(err);

            RegisterRead before = _client.Read(3, addr, 1, _timeoutMs);
            int cur = ModbusTcpClient.UInt16(before.Data, 0);
            int expected = (cur & andMask) | (orMask & (~andMask & 0xFFFF));
            _log("FC22 yazma @" + addr + " AND=0x" + andMask.ToString("X4") + " OR=0x" + orMask.ToString("X4") + " mevcut=0x" + cur.ToString("X4"));
            _client.MaskWriteRegister(addr, andMask, orMask, _timeoutMs);
            WritePerformed = true;

            RegisterRead after = _client.Read(3, addr, 1, _timeoutMs);
            int got = ModbusTcpClient.UInt16(after.Data, 0);
            if (got != expected)
                ShowResult("FC22 yazıldı ancak geri okuma beklenenle uyuşmuyor.\nMevcut: 0x" + cur.ToString("X4") +
                    " → beklenen: 0x" + expected.ToString("X4") + ", okunan: 0x" + got.ToString("X4"), true);
            else
                ShowResult("FC22 başarılı ve doğrulandı: @" + addr + " 0x" + cur.ToString("X4") + " → 0x" +
                    got.ToString("X4") + " (" + got + ")", false);
            _log("FC22 sonuç: @" + addr + " okunan=0x" + got.ToString("X4") + (got == expected ? " doğrulandı" : " beklenen 0x" + expected.ToString("X4")));
        }

        private void ExecuteFc23(string readAddrText, string readQtyText, string writeAddrText, string writeDataText)
        {
            int ra, rq, wa; byte[] data; string err;
            if (!TryParseAddress(readAddrText, out ra, out err) ||
                !TryParseQuantity(readQtyText, 1, 125, out rq, out err) ||
                !TryParseAddress(writeAddrText, out wa, out err) ||
                !TryParseHexBytes(writeDataText, out data, out err))
                throw new ArgumentException(err);
            int rqMax = 65536 - ra;
            if (rq > rqMax) throw new ArgumentException("Okuma aralığı 65535'i aşıyor.");
            int wq = data.Length / 2;
            if (wa + wq > 65536) throw new ArgumentException("Yazma aralığı 65535'i aşıyor.");
            if (wq > 121) throw new ArgumentException("En fazla 121 kelime yazılabilir.");

            _log("FC23 oku @" + ra + " x" + rq + ", yaz @" + wa + " x" + wq + " veri=" + ModbusTcpClient.ToHex(data));
            RegisterRead resp = _client.ReadWriteMultipleRegisters(ra, rq, wa, data, _timeoutMs);
            WritePerformed = true;

            StringBuilder sb = new StringBuilder();
            sb.Append("FC23 yanıtı (okunan @" + ra + " x" + rq + "): ");
            int maxWords = Math.Min(rq, 16);
            for (int i = 0; i < maxWords; i++)
            {
                if (i > 0) sb.Append(" ");
                sb.Append("0x").Append(ModbusTcpClient.UInt16(resp.Data, i * 2).ToString("X4"));
            }
            if (rq > maxWords) sb.Append(" …");
            sb.AppendLine();

            RegisterRead back = _client.Read(3, wa, wq, _timeoutMs);
            bool match = back.Data.Length >= data.Length;
            int mismatches = 0;
            for (int i = 0; i < data.Length && match; i++)
                if (back.Data[i] != data[i]) mismatches++;
            if (!match || mismatches > 0)
            {
                sb.Append("Geri okuma doğrulanamadı: yazılan @" + wa + " x" + wq +
                          (match ? " (" + mismatches + " bayt farklı)" : " (eksik veri)"));
                ShowResult(sb.ToString(), true);
                _log("FC23 sonuç: geri okuma doğrulanamadı");
            }
            else
            {
                sb.Append("Yazma doğrulandı: @" + wa + " x" + wq + " = " + ModbusTcpClient.ToHex(data));
                ShowResult(sb.ToString(), false);
                _log("FC23 sonuç: yazma @" + wa + " x" + wq + " doğrulandı");
            }
        }

        private static string Describe(Exception ex)
        {
            ModbusException me = ex as ModbusException;
            if (me != null)
                return "Modbus hata yanıtı FC" + me.FunctionCode.ToString("D2") + ", kod " +
                       me.ExceptionCode.ToString("D2") + " — " + ModbusException.Name(me.ExceptionCode) +
                       " (" + ModbusException.TurkishDescription(me.ExceptionCode) + ")";
            return ex.Message;
        }

        private void ShowResult(string text, bool error)
        {
            if (IsHandleCreated && InvokeRequired)
            {
                Ui(delegate { ShowResult(text, error); });
                return;
            }
            lblResult.ForeColor = error ? UiTheme.ErrorFore : UiTheme.OkFore;
            lblResult.Text = text;
        }
    }
}
