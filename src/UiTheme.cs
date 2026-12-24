using System;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>
    /// Tum Modbus pencerelerinde ortak koyu tema, yuksek kontrast ve temel erisilebilirlik
    /// (AccessibleName) uygulamasi. Ana pencere ayar degistirdiginde statik bayraklar guncellenir,
    /// yeni acilan dialoglar Load aninda UiTheme.Apply cagirir.
    /// </summary>
    public static class UiTheme
    {
        public static bool Dark;
        public static bool HighContrast;

        public static Color WindowBack
        {
            get { return HighContrast ? Color.Black : (Dark ? Color.FromArgb(32, 32, 32) : SystemColors.Control); }
        }

        public static Color WindowFore
        {
            get { return HighContrast ? Color.White : (Dark ? Color.WhiteSmoke : SystemColors.ControlText); }
        }

        public static Color InputBack
        {
            get { return HighContrast ? Color.Black : (Dark ? Color.FromArgb(45, 45, 48) : Color.White); }
        }

        public static Color InputFore
        {
            get { return HighContrast ? Color.White : (Dark ? Color.WhiteSmoke : Color.Black); }
        }

        public static Color MutedFore
        {
            get { return HighContrast ? Color.White : (Dark ? Color.Gainsboro : Color.DimGray); }
        }

        public static Color ErrorFore
        {
            get { return HighContrast ? Color.Yellow : (Dark ? Color.Salmon : Color.Firebrick); }
        }

        public static Color OkFore
        {
            get { return HighContrast ? Color.Lime : (Dark ? Color.LightGreen : Color.FromArgb(0, 128, 0)); }
        }

        public static void Apply(Control root)
        {
            if (root == null) return;
            bool dark = Dark || HighContrast;
            if (HighContrast)
            {
                root.BackColor = WindowBack;
                root.ForeColor = WindowFore;
            }
            else if (root is Form || root is Panel || root is GroupBox)
            {
                root.BackColor = WindowBack;
                root.ForeColor = WindowFore;
            }
            ApplyControls(root, dark);
            ContextMenuStrip cms = root.ContextMenuStrip;
            if (cms != null) ApplyMenu(cms);
            if (root is Form)
            {
                Form f = (Form)root;
                MenuStrip ms = f.MainMenuStrip;
                if (ms != null) ApplyMenu(ms);
            }
            ApplyAccessibility(root);
        }

        public static void ApplyMenu(ToolStrip menu)
        {
            if (menu == null) return;
            bool dark = Dark || HighContrast;
            if (dark)
            {
                menu.BackColor = HighContrast ? Color.Black : Color.FromArgb(45, 45, 48);
                menu.ForeColor = HighContrast ? Color.White : Color.WhiteSmoke;
            }
            else
            {
                menu.BackColor = SystemColors.Control;
                menu.ForeColor = SystemColors.ControlText;
            }
            ApplyMenuItems(menu.Items, MenuBack, MenuFore);
        }

        private static Color MenuBack
        {
            get { return HighContrast ? Color.Black : (Dark ? Color.FromArgb(45, 45, 48) : SystemColors.Control); }
        }

        private static Color MenuFore
        {
            get { return HighContrast ? Color.White : (Dark ? Color.WhiteSmoke : SystemColors.ControlText); }
        }

        private static void ApplyMenuItems(ToolStripItemCollection items, Color back, Color fore)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                items[i].BackColor = back;
                items[i].ForeColor = fore;
                if (string.IsNullOrEmpty(items[i].AccessibleName) && !string.IsNullOrEmpty(items[i].Text))
                    items[i].AccessibleName = items[i].Text.Replace("&", "");
                ToolStripMenuItem mi = items[i] as ToolStripMenuItem;
                if (mi != null && mi.DropDown != null) ApplyMenuItems(mi.DropDownItems, back, fore);
            }
        }

        private static void ApplyControls(Control parent, bool dark)
        {
            Color windowBack = WindowBack;
            Color windowFore = WindowFore;
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                if (c is DataGridView)
                {
                    ApplyGrid((DataGridView)c);
                    continue;
                }
                if (c is TextBox)
                {
                    TextBox tb = (TextBox)c;
                    tb.BackColor = InputBack;
                    tb.ForeColor = InputFore;
                    if (tb.ReadOnly && !HighContrast)
                        tb.BackColor = Dark ? Color.FromArgb(38, 38, 40) : Color.White;
                    if (!dark && tb.ReadOnly) tb.BackColor = Color.White;
                }
                else if (c is ComboBox || c is ListBox || c is NumericUpDown)
                {
                    c.BackColor = InputBack;
                    c.ForeColor = InputFore;
                }
                else if (c is Button)
                {
                    Button b = (Button)c;
                    if (HighContrast)
                    {
                        b.FlatStyle = FlatStyle.Flat;
                        b.FlatAppearance.BorderColor = Color.White;
                        b.BackColor = Color.Black;
                        b.ForeColor = Color.White;
                    }
                    else if (dark)
                    {
                        if (b.BackColor == SystemColors.Control)
                        {
                            b.FlatStyle = FlatStyle.Flat;
                            b.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 95);
                            b.BackColor = Color.FromArgb(58, 58, 62);
                            b.ForeColor = Color.WhiteSmoke;
                        }
                    }
                    else
                    {
                        if (b.BackColor != Color.FromArgb(0, 128, 0) && b.BackColor != Color.FromArgb(128, 0, 0))
                        {
                            b.FlatStyle = FlatStyle.Standard;
                            b.BackColor = SystemColors.Control;
                            b.ForeColor = SystemColors.ControlText;
                        }
                        else b.ForeColor = Color.White;
                    }
                }
                else if (c is GroupBox || c is Panel)
                {
                    c.BackColor = windowBack;
                    c.ForeColor = windowFore;
                }
                else if (c is Label || c is CheckBox || c is RadioButton)
                {
                    if (HighContrast) c.ForeColor = Color.White;
                    else if (dark)
                    {
                        if (c.ForeColor == Color.DimGray || c.ForeColor == Color.Gray ||
                            c.ForeColor == Color.Firebrick || c.ForeColor == SystemColors.ControlText ||
                            c.ForeColor == Color.Black)
                            c.ForeColor = c.ForeColor == Color.Firebrick ? Color.Salmon : Color.Gainsboro;
                    }
                    else
                    {
                        if (c.ForeColor == Color.Gainsboro || c.ForeColor == Color.WhiteSmoke ||
                            c.ForeColor == Color.White || c.ForeColor == Color.Salmon ||
                            c.ForeColor == Color.LightGreen || c.ForeColor == Color.Firebrick)
                        {
                            if (c.ForeColor == Color.Salmon) c.ForeColor = Color.Firebrick;
                            else if (c.ForeColor == Color.LightGreen) c.ForeColor = Color.FromArgb(0, 128, 0);
                            else if (c.ForeColor == Color.Firebrick) c.ForeColor = Color.Firebrick;
                            else if (c.ForeColor != Color.White) c.ForeColor = SystemColors.ControlText;
                            else c.ForeColor = SystemColors.ControlText;
                        }
                    }
                }
                ApplyControls(c, dark);
            }
        }

        public static void ApplyGrid(DataGridView g)
        {
            if (g == null) return;
            bool dark = Dark || HighContrast;
            if (HighContrast)
            {
                g.EnableHeadersVisualStyles = false;
                g.BackgroundColor = Color.Black;
                g.GridColor = Color.Gray;
                g.DefaultCellStyle.BackColor = Color.Black;
                g.DefaultCellStyle.ForeColor = Color.White;
                g.DefaultCellStyle.SelectionBackColor = Color.White;
                g.DefaultCellStyle.SelectionForeColor = Color.Black;
                g.ColumnHeadersDefaultCellStyle.BackColor = Color.Black;
                g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
                g.RowHeadersDefaultCellStyle.BackColor = Color.Black;
                g.RowHeadersDefaultCellStyle.ForeColor = Color.White;
                g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(20, 20, 20);
                return;
            }
            g.EnableHeadersVisualStyles = !dark;
            g.BackgroundColor = dark ? Color.FromArgb(32, 32, 32) : Color.White;
            g.GridColor = dark ? Color.FromArgb(70, 70, 74) : SystemColors.ControlDark;
            g.DefaultCellStyle.BackColor = dark ? Color.FromArgb(42, 42, 46) : Color.White;
            g.DefaultCellStyle.ForeColor = dark ? Color.WhiteSmoke : Color.Black;
            g.DefaultCellStyle.SelectionBackColor = dark ? Color.FromArgb(0, 110, 170) : SystemColors.Highlight;
            g.DefaultCellStyle.SelectionForeColor = dark ? Color.White : SystemColors.HighlightText;
            g.ColumnHeadersDefaultCellStyle.BackColor = dark ? Color.FromArgb(55, 55, 60) : SystemColors.Control;
            g.ColumnHeadersDefaultCellStyle.ForeColor = dark ? Color.WhiteSmoke : SystemColors.ControlText;
            g.RowHeadersDefaultCellStyle.BackColor = dark ? Color.FromArgb(55, 55, 60) : SystemColors.Control;
            g.RowHeadersDefaultCellStyle.ForeColor = dark ? Color.WhiteSmoke : SystemColors.ControlText;
        }

        /// <summary>Gorunur metni olan kontrollere ekran okuyucu icin AccessibleName verir.</summary>
        public static void ApplyAccessibility(Control root)
        {
            if (root == null) return;
            if (string.IsNullOrEmpty(root.AccessibleName))
            {
                string text = root.Text;
                if (!string.IsNullOrEmpty(text))
                {
                    string clean = text.Replace("&", "").Trim();
                    if (clean.Length > 0 && clean != "—" && clean != "…")
                        root.AccessibleName = clean;
                }
                else if (root is TextBox && !string.IsNullOrEmpty(root.Name))
                {
                    root.AccessibleName = root.Name;
                }
            }
            for (int i = 0; i < root.Controls.Count; i++)
                ApplyAccessibility(root.Controls[i]);
        }
    }
}
