using System;
using System.Windows.Forms;

namespace ModbusScan
{
    /// <summary>WinForms kontrollerindeki statik metinleri secili dile cevirir (veri alanlarina dokunmaz).</summary>
    public static class UiLanguage
    {
        public static void Apply(Control root)
        {
            if (root == null) return;
            Traverse(root);
        }

        public static void ApplyMenu(ToolStrip menu)
        {
            if (menu == null) return;
            TranslateMenuItems(menu.Items);
        }

        private static string Tr(string text)
        {
            if (text == null) return null;
            return UiText.T(UiText.Source(text));
        }

        private static void Traverse(Control c)
        {
            if (c == null) return;
            if (c is ComboBox)
            {
                ComboBox cmb = (ComboBox)c;
                int sel = cmb.SelectedIndex;
                for (int i = 0; i < cmb.Items.Count; i++)
                {
                    string raw = Convert.ToString(cmb.Items[i]);
                    string translated = Tr(raw);
                    if (translated != raw) cmb.Items[i] = translated;
                }
                cmb.SelectedIndex = sel;
            }
            else if (!(c is TextBox) && !(c is DataGridView) && !(c is ListBox))
            {
                string t = Tr(c.Text);
                if (t != c.Text) c.Text = t;
            }
            if (c is DataGridView)
            {
                DataGridView g = (DataGridView)c;
                for (int i = 0; i < g.Columns.Count; i++)
                {
                    DataGridViewColumn col = g.Columns[i];
                    string h = Tr(col.HeaderText);
                    if (h != col.HeaderText) col.HeaderText = h;
                    if (!string.IsNullOrEmpty(col.ToolTipText))
                    {
                        string tt = Tr(col.ToolTipText);
                        if (tt != col.ToolTipText) col.ToolTipText = tt;
                    }
                }
                if (g.ContextMenuStrip != null) ApplyMenu(g.ContextMenuStrip);
            }
            if (c.ContextMenuStrip != null) ApplyMenu(c.ContextMenuStrip);
            for (int i = 0; i < c.Controls.Count; i++) Traverse(c.Controls[i]);
            ToolStrip ts = c as ToolStrip;
            if (ts != null) TranslateMenuItems(ts.Items);
        }

        private static void TranslateMenuItems(ToolStripItemCollection items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                ToolStripItem item = items[i];
                string t = Tr(item.Text);
                if (t != item.Text) item.Text = t;
                ToolStripMenuItem mi = item as ToolStripMenuItem;
                if (mi != null && mi.DropDown != null) TranslateMenuItems(mi.DropDownItems);
            }
        }
    }
}
