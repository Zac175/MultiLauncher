using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>A small filled box that shows one colour and is clicked to change it.</summary>
    internal sealed class Swatch : Painted
    {
        private Color _colour;

        public Swatch(string name)
        {
            AccessibleName = name;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
            Size = new Size(Theme.S(40), Theme.S(22));
        }

        public Color Colour
        {
            get { return _colour; }
            set { _colour = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, Bounds0, _colour);
            Theme.Frame(e.Graphics, Bounds0, Hover || Cue ? Theme.Gold : Theme.Line);
        }
    }

    /// <summary>The square and the strip a colour is picked from: across the square is how
    /// strong the colour is, down it how dark, and the strip beside it is which colour.</summary>
    internal sealed class ColourField : Control
    {
        public float Hue, Sat, Val;         // hue 0..360, the other two 0..1
        public event EventHandler Changed;

        private int _drag;                  // 0 = nothing, 1 = the square, 2 = the strip

        public ColourField()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
        }

        private int StripW { get { return Theme.S(22); } }
        private int Gap { get { return Theme.S(10); } }
        private Rectangle Square { get { return new Rectangle(0, 0, Width - StripW - Gap, Height); } }
        private Rectangle Strip { get { return new Rectangle(Width - StripW, 0, StripW, Height); } }

        public Color Colour
        {
            get { return FromHsv(Hue, Sat, Val); }
            set { ToHsv(value, out Hue, out Sat, out Val); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Rectangle sq = Square, st = Strip;

            // the square: white to the full colour across, then down to black
            var inner = new Rectangle(sq.X + 1, sq.Y + 1, sq.Width - 2, sq.Height - 2);
            using (var across = new LinearGradientBrush(new Rectangle(inner.X - 1, inner.Y, inner.Width + 2, inner.Height), Color.White, FromHsv(Hue, 1f, 1f), LinearGradientMode.Horizontal))
                g.FillRectangle(across, inner);
            using (var down = new LinearGradientBrush(new Rectangle(inner.X, inner.Y - 1, inner.Width, inner.Height + 2), Color.FromArgb(0, 0, 0, 0), Color.Black, LinearGradientMode.Vertical))
                g.FillRectangle(down, inner);
            Theme.Frame(g, sq, Theme.Line);

            // the strip: every colour, top to bottom
            var sin = new Rectangle(st.X + 1, st.Y + 1, st.Width - 2, st.Height - 2);
            using (var all = new LinearGradientBrush(new Rectangle(sin.X, sin.Y - 1, sin.Width, sin.Height + 2), Color.Red, Color.Red, LinearGradientMode.Vertical))
            {
                var blend = new ColorBlend(7);
                for (int i = 0; i < 7; i++)
                {
                    blend.Positions[i] = i / 6f;
                    blend.Colors[i] = FromHsv(i * 60f % 360f, 1f, 1f);
                }
                all.InterpolationColors = blend;
                g.FillRectangle(all, sin);
            }
            Theme.Frame(g, st, Theme.Line);

            // where the choice sits
            int hy = sin.Y + (int)Math.Round(Hue / 360f * (sin.Height - 1));
            using (var dark = new Pen(Color.Black))
            using (var lightPen = new Pen(Color.White))
            {
                g.DrawRectangle(dark, st.X - 1, hy - 2, st.Width + 1, 4);
                g.DrawRectangle(lightPen, st.X, hy - 1, st.Width - 1, 2);

                int px = inner.X + (int)Math.Round(Sat * (inner.Width - 1));
                int py = inner.Y + (int)Math.Round((1f - Val) * (inner.Height - 1));
                var old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawEllipse(dark, px - 6, py - 6, 12, 12);
                g.DrawEllipse(lightPen, px - 5, py - 5, 10, 10);
                g.SmoothingMode = old;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _drag = Strip.Contains(e.Location) ? 2 : Square.Contains(e.Location) ? 1 : 0;
            Capture = _drag != 0;
            Take(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e) { if (_drag != 0) Take(e.Location); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = 0; Capture = false; }

        private void Take(Point p)
        {
            if (_drag == 1)
            {
                Rectangle sq = Square;
                Sat = Clamp01((p.X - sq.X - 1) / (float)Math.Max(1, sq.Width - 3));
                Val = 1f - Clamp01((p.Y - sq.Y - 1) / (float)Math.Max(1, sq.Height - 3));
            }
            else if (_drag == 2)
            {
                Rectangle st = Strip;
                Hue = Clamp01((p.Y - st.Y - 1) / (float)Math.Max(1, st.Height - 3)) * 360f;
                if (Hue >= 360f) Hue = 359.9f;
            }
            else return;
            Invalidate();
            var h = Changed; if (h != null) h(this, EventArgs.Empty);
        }

        private static float Clamp01(float v) { return v < 0f ? 0f : v > 1f ? 1f : v; }

        public static Color FromHsv(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            float c = v * s, x = c * (1f - Math.Abs(h / 60f % 2f - 1f)), m = v - c;
            float r, g, b;
            if (h < 60f) { r = c; g = x; b = 0f; }
            else if (h < 120f) { r = x; g = c; b = 0f; }
            else if (h < 180f) { r = 0f; g = c; b = x; }
            else if (h < 240f) { r = 0f; g = x; b = c; }
            else if (h < 300f) { r = x; g = 0f; b = c; }
            else { r = c; g = 0f; b = x; }
            return Color.FromArgb((int)Math.Round((r + m) * 255f), (int)Math.Round((g + m) * 255f), (int)Math.Round((b + m) * 255f));
        }

        public static void ToHsv(Color col, out float h, out float s, out float v)
        {
            float r = col.R / 255f, g = col.G / 255f, b = col.B / 255f;
            float max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            v = max;
            s = max <= 0f ? 0f : d / max;
            if (d <= 0f) h = 0f;
            else if (max == r) h = 60f * (((g - b) / d + 6f) % 6f);
            else if (max == g) h = 60f * ((b - r) / d + 2f);
            else h = 60f * ((r - g) / d + 4f);
        }
    }

    /// <summary>Pick one colour: drag in the square and the strip, or type its code.</summary>
    internal sealed class ColourDialog : Form
    {
        private readonly ColourField _field;
        private readonly Swatch _new, _was;
        private readonly TextBox _hex;
        private readonly Color _stock;
        private bool _typing;

        private static int S(int px) { return Theme.S(px); }

        /// <summary>The colour chosen (when the dialog answers OK).</summary>
        public Color Picked { get { return _field.Colour; } }

        public ColourDialog(string name, Color now, Color stock)
        {
            _stock = stock;
            Text = name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Theme.ApplyWindow(this);

            const int pad = 16, fieldW = 252, fieldH = 180, sideW = 96;
            int sx = pad + fieldW + 14;

            _field = new ColourField { Bounds = new Rectangle(S(pad), S(pad), S(fieldW), S(fieldH)), Colour = now };
            Controls.Add(_field);

            Controls.Add(Lbl("New", sx, pad - 2, sideW));
            _new = new Swatch("New colour") { Bounds = new Rectangle(S(sx), S(pad + 18), S(sideW), S(34)), Colour = now, TabStop = false, Cursor = Cursors.Default };
            Controls.Add(_new);
            Controls.Add(Lbl("Now", sx, pad + 60, sideW));
            _was = new Swatch("The colour in use: click to go back to it") { Bounds = new Rectangle(S(sx), S(pad + 80), S(sideW), S(34)), Colour = now, TabStop = false };
            _was.Click += (s, e) => Show(now);
            Controls.Add(_was);

            Controls.Add(Lbl("Code", sx, pad + 124, sideW));
            _hex = new TextBox { Bounds = new Rectangle(S(sx), S(pad + 144), S(sideW), S(26)), MaxLength = 7, Text = Theme.ToHex(now) };
            Theme.StyleInput(_hex);
            _hex.Font = Theme.Mono;
            _hex.TextChanged += (s, e) =>
            {
                Color c;
                if (_typing || !Theme.TryParse(_hex.Text, out c)) return;
                _typing = true;
                _field.Colour = c; _new.Colour = c;
                _typing = false;
            };
            Controls.Add(_hex);

            _field.Changed += (s, e) =>
            {
                _new.Colour = _field.Colour;
                _typing = true;
                _hex.Text = Theme.ToHex(_field.Colour);
                _typing = false;
            };

            int by = pad + fieldH + 16, w = sx + sideW + pad;
            var back = new ActionButton("Default") { Bounds = new Rectangle(S(pad), S(by), S(88), S(30)) };
            back.Click += (s, e) => Show(_stock);
            var cancel = new ActionButton("Cancel") { Bounds = new Rectangle(S(w - pad - 88 - 8 - 88), S(by), S(88), S(30)), DialogResult = DialogResult.Cancel };
            var use = new ActionButton("Use", true) { Bounds = new Rectangle(S(w - pad - 88), S(by), S(88), S(30)), DialogResult = DialogResult.OK };
            Controls.AddRange(new Control[] { back, cancel, use });
            AcceptButton = use;
            CancelButton = cancel;

            ClientSize = new Size(S(w), S(by + 30 + pad));
        }

        private void Show(Color c)
        {
            _field.Colour = c; _new.Colour = c;
            _typing = true;
            _hex.Text = Theme.ToHex(c);
            _typing = false;
        }

        private static Label Lbl(string text, int x, int y, int w)
        {
            var l = Theme.MakeLabel(text, Theme.Small, Theme.Dim);
            l.Bounds = new Rectangle(S(x), S(y), S(w), S(18));
            return l;
        }
    }
}
