using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>Shared compact dark theme for the BACnet multi-step workflow.</summary>
    public static class BacNetUiTheme
    {
        public static readonly Color Background = Color.FromArgb(11, 18, 32);
        public static readonly Color Surface = Color.FromArgb(17, 27, 45);
        public static readonly Color SurfaceRaised = Color.FromArgb(23, 37, 59);
        public static readonly Color Border = Color.FromArgb(43, 60, 83);
        public static readonly Color Text = Color.FromArgb(229, 237, 247);
        public static readonly Color Muted = Color.FromArgb(151, 169, 191);
        public static readonly Color Accent = Color.FromArgb(31, 183, 166);
        public static readonly Color AccentDark = Color.FromArgb(15, 88, 91);

        public static void ApplyCompact(Form form)
        {
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = new Font("Segoe UI", 8.5f);
            StyleChildren(form);
        }

        public static void ApplyStage(Form form, int activeStage, string pageTitle, string description)
        {
            List<Control> oldControls = new List<Control>();
            foreach (Control control in form.Controls)
                oldControls.Add(control);

            form.Controls.Clear();
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = new Font("Segoe UI", 8.5f);

            Panel shell = new Panel();
            shell.Dock = DockStyle.Fill;
            shell.BackColor = Background;

            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Background;

            for (int i = oldControls.Count - 1; i >= 0; i--)
            {
                StyleControlTree(oldControls[i]);
                content.Controls.Add(oldControls[i]);
            }

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 72;
            header.BackColor = Surface;

            Label title = new Label();
            title.Text = pageTitle;
            title.Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
            title.ForeColor = Text;
            title.BackColor = Color.Transparent;
            title.SetBounds(18, 10, 620, 27);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = description;
            subtitle.Font = new Font("Segoe UI", 8.25f);
            subtitle.ForeColor = Muted;
            subtitle.BackColor = Color.Transparent;
            subtitle.SetBounds(19, 39, 720, 20);
            header.Controls.Add(subtitle);

            Panel rail = new Panel();
            rail.Dock = DockStyle.Left;
            rail.Width = 174;
            rail.BackColor = Color.FromArgb(8, 14, 26);

            Label brand = new Label();
            brand.Text = "MODBUSSCAN";
            brand.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            brand.ForeColor = Accent;
            brand.SetBounds(16, 18, 145, 24);
            rail.Controls.Add(brand);

            Label protocol = new Label();
            protocol.Text = "BACnet / IP";
            protocol.Font = new Font("Segoe UI", 8.5f);
            protocol.ForeColor = Muted;
            protocol.SetBounds(16, 44, 145, 20);
            rail.Controls.Add(protocol);

            AddStep(rail, 1, "Bağlantı", activeStage == 1);
            AddStep(rail, 2, "Cihaz tarama", activeStage == 2);
            AddStep(rail, 3, "Nesne özellikleri", activeStage == 3);
            AddStep(rail, 4, "Değer okuma / yazma", activeStage == 4);

            Label footer = new Label();
            footer.Text = "Ayrı pencereler · kontrollü işlem";
            footer.Font = new Font("Segoe UI", 7.5f);
            footer.ForeColor = Muted;
            footer.SetBounds(13, 0, 154, 34);
            footer.Dock = DockStyle.Bottom;
            footer.TextAlign = ContentAlignment.MiddleLeft;
            rail.Controls.Add(footer);

            shell.Controls.Add(content);
            shell.Controls.Add(header);
            shell.Controls.Add(rail);
            form.Controls.Add(shell);
        }

        private static void AddStep(Panel rail, int number, string text, bool active)
        {
            Panel item = new Panel();
            item.SetBounds(9, 94 + (number - 1) * 54, 156, 44);
            item.BackColor = active ? AccentDark : Color.FromArgb(8, 14, 26);

            Label numberLabel = new Label();
            numberLabel.Text = number.ToString("00");
            numberLabel.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
            numberLabel.ForeColor = active ? Accent : Muted;
            numberLabel.SetBounds(9, 10, 28, 22);
            item.Controls.Add(numberLabel);

            Label textLabel = new Label();
            textLabel.Text = text;
            textLabel.Font = new Font("Segoe UI", 8.25f, active ? FontStyle.Bold : FontStyle.Regular);
            textLabel.ForeColor = active ? Text : Muted;
            textLabel.SetBounds(40, 10, 108, 22);
            item.Controls.Add(textLabel);

            rail.Controls.Add(item);
            if (active) item.BringToFront();
        }

        private static void StyleChildren(Control parent)
        {
            foreach (Control control in parent.Controls)
                StyleControlTree(control);
        }

        private static void StyleControlTree(Control control)
        {
            if (control is DataGridView)
            {
                DataGridView grid = (DataGridView)control;
                grid.BackgroundColor = Surface;
                grid.BorderStyle = BorderStyle.None;
                grid.GridColor = Border;
                grid.EnableHeadersVisualStyles = false;
                grid.ColumnHeadersDefaultCellStyle.BackColor = SurfaceRaised;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
                grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = SurfaceRaised;
                grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Bold);
                grid.DefaultCellStyle.BackColor = Surface;
                grid.DefaultCellStyle.ForeColor = Text;
                grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(25, 75, 91);
                grid.DefaultCellStyle.SelectionForeColor = Color.White;
                grid.DefaultCellStyle.Font = new Font("Segoe UI", 8.25f);
                grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(19, 31, 50);
                grid.RowTemplate.Height = 25;
                grid.ColumnHeadersHeight = 30;
            }
            else if (control is Button)
            {
                Button button = (Button)control;
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.MouseOverBackColor = SurfaceRaised;
                button.BackColor = SurfaceRaised;
                button.ForeColor = Text;
                button.Font = new Font("Segoe UI Semibold", 8.25f, FontStyle.Bold);
                if (button.Text.IndexOf("tara", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    button.Text.IndexOf("bağlan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    button.Text == "Yaz" || button.Text.IndexOf("oku", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    button.BackColor = AccentDark;
                    button.FlatAppearance.BorderColor = Accent;
                }
            }
            else if (control is TextBox)
            {
                TextBox box = (TextBox)control;
                box.BackColor = Color.FromArgb(10, 18, 31);
                box.ForeColor = Text;
                box.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (control is ComboBox)
            {
                ComboBox combo = (ComboBox)control;
                combo.BackColor = SurfaceRaised;
                combo.ForeColor = Text;
                combo.FlatStyle = FlatStyle.Flat;
            }
            else if (control is NumericUpDown)
            {
                NumericUpDown number = (NumericUpDown)control;
                number.BackColor = Color.FromArgb(10, 18, 31);
                number.ForeColor = Text;
                number.BorderStyle = BorderStyle.FixedSingle;
                number.Font = new Font("Segoe UI", 8.25f);
            }
            else if (control is Label)
            {
                control.ForeColor = Text;
                control.BackColor = Color.Transparent;
                control.Font = new Font("Segoe UI", 8.25f);
            }
            else if (control is Panel || control is SplitContainer)
            {
                control.BackColor = Surface;
                control.ForeColor = Text;
            }
            else if (control is GroupBox)
            {
                control.BackColor = Surface;
                control.ForeColor = Text;
            }

            foreach (Control child in control.Controls)
                StyleControlTree(child);
        }
    }
}
