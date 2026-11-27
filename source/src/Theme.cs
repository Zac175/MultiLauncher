using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>Applies a dark colour scheme to a WinForms form and all its controls,
    /// including the title bar (via DWM) and the ListView header (owner-drawn).</summary>
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(32, 32, 34);
        public static readonly Color Surface = Color.FromArgb(45, 45, 48);
        public static readonly Color Text = Color.FromArgb(236, 236, 236);
        public static readonly Color SubText = Color.FromArgb(176, 176, 178);
        public static readonly Color Accent = Color.FromArgb(84, 150, 236);
        public static readonly Color Border = Color.FromArgb(64, 64, 68);
        public static readonly Color OkColor = Color.FromArgb(88, 200, 130);
        public static readonly Color BadColor = Color.FromArgb(240, 110, 110);
        public static readonly Color WarnColor = Color.FromArgb(224, 184, 96);

        private static readonly Color TitleBlue = Color.FromArgb(30, 70, 150); // original header colour

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        public static void Apply(Form f)
        {
            f.BackColor = Back;
            f.ForeColor = Text;
            foreach (Control c in f.Controls) StyleRecursive(c);
            if (f.IsHandleCreated) DarkTitleBar(f);
            f.HandleCreated += (s, e) => DarkTitleBar(f);
        }

        private static void DarkTitleBar(Form f)
        {
            try
            {
                int on = 1;
                // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Win10 20H1+/Win11); 19 = older builds.
                DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
                DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
            }
            catch { }
        }

        private static void StyleRecursive(Control c)
        {
            Style(c);
            foreach (Control k in c.Controls) StyleRecursive(k);
        }

        private static void Style(Control c)
        {
            if (c is TextBox)
            {
                var t = (TextBox)c;
                t.BackColor = Surface; t.ForeColor = Text; t.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (c is NumericUpDown)
            {
                var n = (NumericUpDown)c;
                n.BackColor = Surface; n.ForeColor = Text; n.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (c is Button)
            {
                var b = (Button)c;
                b.BackColor = Surface; b.ForeColor = Text;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = Border;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(60, 60, 66);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(72, 72, 78);
            }
            else if (c is CheckBox || c is RadioButton)
            {
                c.BackColor = Back; c.ForeColor = Text;
            }
            else if (c is GroupBox)
            {
                c.BackColor = Back; c.ForeColor = Text;
                ((GroupBox)c).FlatStyle = FlatStyle.Flat;
            }
            else if (c is Label)
            {
                c.BackColor = Back;
                if (c.ForeColor == TitleBlue) c.ForeColor = Accent;
                else if (c.ForeColor == Color.DimGray || c.ForeColor == SystemColors.GrayText) c.ForeColor = SubText;
                else c.ForeColor = Text;
            }
            else if (c is ListView)
            {
                DarkListView((ListView)c);
            }
            else if (c is ProgressBar)
            {
                // leave the system-themed progress bar; it reads fine on dark.
            }
            else
            {
                c.BackColor = Back; c.ForeColor = Text;
            }
        }

        private static void DarkListView(ListView lv)
        {
            lv.BackColor = Surface;
            lv.ForeColor = Text;
            lv.BorderStyle = BorderStyle.FixedSingle;
            try { SetWindowTheme(lv.Handle, "DarkMode_Explorer", null); } catch { }

            lv.OwnerDraw = true;
            lv.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Surface)) e.Graphics.FillRectangle(b, e.Bounds);
                using (var p = new Pen(Border))
                {
                    e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                    e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }
                TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, e.Bounds, Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.LeftAndRightPadding);
            };
            lv.DrawItem += (s, e) => { e.DrawDefault = false; };
            lv.DrawSubItem += (s, e) =>
            {
                Color bg = e.Item.Selected ? Accent : Surface;
                Color fg = e.Item.Selected ? Color.White : Text;
                using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, e.Bounds, fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.LeftAndRightPadding);
            };
        }
    }
}
