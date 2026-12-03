using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>The small pictures the app draws itself (no image files).</summary>
    internal enum Glyph { None, Tick, Dash, Bang, Up, Down, Edit, Remove, Busy, Play, Minimize, Restore, Shut }

    /// <summary>
    /// The app's look: flat greys, one-pixel lines, square corners, a gold title, green
    /// for "ready". Two palettes, dark (the default) and light, and over either one the
    /// colours the user picked for themselves. Every colour, font and
    /// size the windows use comes from here, and every size goes through <see cref="S"/>
    /// so the windows are the right size at any Windows display scale.
    /// </summary>
    internal static class Theme
    {
        public static bool Light { get; private set; }

        public static Color Ground, Sunk, Raised, Field, Btn, BtnHover, Line, Text, Dim,
                            Title, Gold, Ready, ReadyInk, SelWash, SelLine, Rust, Bad;

        public static Font Body, Small, Bold, TitleFont, Mono;

        private static float _scale = 1f;
        private static bool _ready;

        /// <summary>The colours a user can change, in the order the Look page lists them:
        /// the name the settings file uses, then what the page calls it.</summary>
        public static readonly string[][] Choices =
        {
            new[] { "Ground", "Background" },
            new[] { "Sunk", "Side list" },
            new[] { "Raised", "Panels" },
            new[] { "Field", "Boxes" },
            new[] { "Btn", "Buttons" },
            new[] { "Line", "Lines" },
            new[] { "Text", "Text" },
            new[] { "Dim", "Quiet text" },
            new[] { "Title", "Page title" },
            new[] { "Gold", "Headings" },
            new[] { "Ready", "Ready and the main button" },
            new[] { "Rust", "Needs a look" },
            new[] { "Bad", "Problem" }
        };

        private static readonly Dictionary<string, Color> _stock = new Dictionary<string, Color>();
        private static Dictionary<string, Color> _own = new Dictionary<string, Color>();

        /// <summary>Pick the palette. Called once at start and again when the user switches.</summary>
        public static void Use(bool light)
        {
            Use(light, null);
        }

        /// <summary>Pick the palette, with the user's own colours over it. Each look keeps
        /// its own: <paramref name="picks"/> holds "dark.Ground" / "light.Ground" style names.</summary>
        public static void Use(bool light, List<ColourPick> picks)
        {
            Light = light;
            _stock.Clear();
            _own = new Dictionary<string, Color>();
            string mine = light ? "light." : "dark.";
            if (picks != null)
                foreach (var p in picks)
                {
                    Color c;
                    if (p == null || p.Key == null || !p.Key.StartsWith(mine, StringComparison.Ordinal)) continue;
                    if (TryParse(p.Value, out c)) _own[p.Key.Substring(mine.Length)] = c;
                }

            if (!light)
            {
                Ground = P("Ground", 0x1c1c1c); Sunk = P("Sunk", 0x181818); Raised = P("Raised", 0x262626); Field = P("Field", 0x292929);
                Btn = P("Btn", 0x2a2a2a); BtnHover = Hex(0x373737); Line = P("Line", 0x000000);
                Text = P("Text", 0xe6e6e6); Dim = P("Dim", 0x999999);
                Title = P("Title", 0xffd100); Gold = P("Gold", 0xd9a640);
                Ready = P("Ready", 0x80cc80); ReadyInk = Hex(0x1c1c1c); SelWash = Hex(0x263626); SelLine = Hex(0x599e59);
                Rust = P("Rust", 0xff9933); Bad = P("Bad", 0xff4d4d);
            }
            else
            {
                Ground = P("Ground", 0xf2f2f2); Sunk = P("Sunk", 0xe4e4e4); Raised = P("Raised", 0xffffff); Field = P("Field", 0xffffff);
                Btn = P("Btn", 0xfafafa); BtnHover = Hex(0xececec); Line = P("Line", 0xa6a6a6);
                Text = P("Text", 0x1c1c1c); Dim = P("Dim", 0x5c5c5c);
                Title = P("Title", 0x7a5600); Gold = P("Gold", 0x8a6100);
                Ready = P("Ready", 0x2e7d32); ReadyInk = Hex(0xffffff); SelWash = Hex(0xdcefdc); SelLine = Hex(0x3c8a3c);
                Rust = P("Rust", 0xb45309); Bad = P("Bad", 0xc62828);
            }

            // The colours nobody picks follow the ones they belong to, but only once those
            // have been changed: an untouched look is exactly the one above.
            if (_own.ContainsKey("Btn")) BtnHover = Toward(Btn, Bright(Btn) < 128 ? Color.White : Color.Black, 0.10f);
            if (_own.ContainsKey("Ready"))
            {
                ReadyInk = Bright(Ready) < 140 ? Color.White : Hex(0x1c1c1c);
                SelLine = Toward(Ready, Ground, 0.30f);
            }
            if (_own.ContainsKey("Ready") || _own.ContainsKey("Ground")) SelWash = Toward(Ground, Ready, 0.15f);

            Icons.Tint = TintOf;

            if (!_ready)
            {
                _ready = true;
                try
                {
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) _scale = Math.Max(1f, g.DpiX / 96f);
                }
                catch { _scale = 1f; }
                Body = new Font("Segoe UI", 9.75f);
                Small = new Font("Segoe UI", 9f);
                Bold = new Font("Segoe UI", 9.75f, FontStyle.Bold);
                TitleFont = new Font("Segoe UI Semibold", 16.5f);
                Mono = new Font("Consolas", 9f);
            }
        }

        private static Color Hex(int rgb)
        {
            return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        // One colour of the palette: the user's own if they picked one, else the look's.
        private static Color P(string key, int rgb)
        {
            Color stock = Hex(rgb), own;
            _stock[key] = stock;
            return _own.TryGetValue(key, out own) ? own : stock;
        }

        /// <summary>The colour in use for one of <see cref="Choices"/>.</summary>
        public static Color Get(string key)
        {
            Color own;
            if (_own.TryGetValue(key, out own)) return own;
            return _stock.TryGetValue(key, out own) ? own : Color.Empty;
        }

        /// <summary>What that colour is in this look when nobody has changed it.</summary>
        public static Color Stock(string key)
        {
            Color c;
            return _stock.TryGetValue(key, out c) ? c : Color.Empty;
        }

        /// <summary>True when the user has their own colour for it in this look.</summary>
        public static bool IsOwn(string key) { return _own.ContainsKey(key); }

        /// <summary>The name a colour is saved under for the look in use.</summary>
        public static string PickKey(string key) { return (Light ? "light." : "dark.") + key; }

        public static string ToHex(Color c)
        {
            return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2");
        }

        /// <summary>Reads "#rrggbb" or "rrggbb". Anything else is refused.</summary>
        public static bool TryParse(string s, out Color c)
        {
            c = Color.Empty;
            if (s == null) return false;
            s = s.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length != 6) return false;
            int v;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            c = Hex(v);
            return true;
        }

        /// <summary>How light a colour looks, 0 to 255.</summary>
        public static int Bright(Color c)
        {
            return (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
        }

        /// <summary>A colour moved part of the way to another (0 = itself, 1 = the other).</summary>
        public static Color Toward(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>A size in pixels at 100% display scale -> pixels on this display.</summary>
        public static int S(int px)
        {
            return (int)Math.Round(px * _scale);
        }

        // ---- windows ----------------------------------------------------------

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // The app's own icon, taken from the exe itself (the same one Explorer and the
        // taskbar show): once as the window's icon, once at the small title-bar size.
        private static bool _iconTried;
        private static Icon _appIcon;
        private static IntPtr _iconSmall;

        private static void LoadIcon()
        {
            if (_iconTried) return;
            _iconTried = true;
            try
            {
                var large = new IntPtr[1];
                var small = new IntPtr[1];
                ExtractIconEx(AppPaths.ExePath, 0, large, small, 1);
                _iconSmall = small[0];
                if (large[0] != IntPtr.Zero) _appIcon = Icon.FromHandle(large[0]);
            }
            catch { }
            if (_appIcon == null)
            {
                try { _appIcon = Icon.ExtractAssociatedIcon(AppPaths.ExePath); } catch { }
            }
        }

        /// <summary>Give a window the app's ground colour, font, icon and title bar.</summary>
        public static void ApplyWindow(Form f)
        {
            f.BackColor = Ground;
            f.ForeColor = Text;
            f.Font = Body;

            // Without this a window shows the stock Windows Forms icon. Windows Forms sets
            // its own icons just after the window is created, so the sharp small one is
            // put in place once the window has loaded.
            LoadIcon();
            if (_appIcon != null)
            {
                try { f.Icon = _appIcon; } catch { }
            }

            if (f.IsHandleCreated) { Chrome(f); SmallIcon(f); }
            else
            {
                f.HandleCreated += (s, e) => Chrome(f);
                f.Load += (s, e) => SmallIcon(f);
            }
        }

        private static void SmallIcon(Form f)
        {
            if (_iconSmall == IntPtr.Zero) return;
            try { SendMessage(f.Handle, 0x0080, (IntPtr)0, _iconSmall); } catch { }   // WM_SETICON, ICON_SMALL
        }

        /// <summary>Title bar in the app's colours (Windows 11; dark/light on Windows 10).</summary>
        public static void Chrome(Form f)
        {
            try
            {
                int dark = Light ? 0 : 1;
                DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);   // DWMWA_USE_IMMERSIVE_DARK_MODE
                DwmSetWindowAttribute(f.Handle, 19, ref dark, 4);   // the same, older Windows 10 builds
                int caption = ColorRef(Sunk), text = ColorRef(Text), border = ColorRef(Line);
                DwmSetWindowAttribute(f.Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
                DwmSetWindowAttribute(f.Handle, 36, ref text, 4);    // DWMWA_TEXT_COLOR
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4);  // DWMWA_BORDER_COLOR
            }
            catch { }
        }

        private static int ColorRef(Color c)
        {
            return c.R | (c.G << 8) | (c.B << 16);
        }

        // ---- standard controls that are kept -------------------------------------

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        public static void StyleInput(TextBox t)
        {
            t.BackColor = Field; t.ForeColor = Text; t.BorderStyle = BorderStyle.FixedSingle; t.Font = Body;
            Scrollbars(t);
        }

        /// <summary>Scroll bars that match the look (dark ones in dark mode).</summary>
        public static void Scrollbars(Control c)
        {
            EventHandler set = (s, e) =>
            {
                try { SetWindowTheme(c.Handle, Light ? "Explorer" : "DarkMode_Explorer", null); } catch { }
            };
            if (c.IsHandleCreated) set(c, EventArgs.Empty);
            else c.HandleCreated += set;
        }

        public static Label MakeLabel(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, AutoSize = false, UseMnemonic = false };
        }

        // ---- drawing -------------------------------------------------------------

        public static void Fill(Graphics g, Rectangle r, Color c)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
        }

        /// <summary>A one-pixel frame just inside a rectangle.</summary>
        public static void Frame(Graphics g, Rectangle r, Color c)
        {
            using (var p = new Pen(c)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        public static void DrawText(Graphics g, string s, Font f, Rectangle r, Color c, bool right = false, bool center = false)
        {
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            if (right) flags |= TextFormatFlags.Right;
            else if (center) flags |= TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g, s ?? "", f, r, c, flags);
        }

        public static int TextWidth(string s, Font f)
        {
            return TextRenderer.MeasureText(s ?? "", f, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        /// <summary>Draw one of the small pictures, centred in a box (see <see cref="Icons"/>).
        /// The busy mark is the one drawn here: a ring with a quarter of it turning.</summary>
        public static void DrawGlyph(Graphics g, Glyph kind, Rectangle box, Color c, float turn = 0f)
        {
            if (kind == Glyph.None) return;
            if (kind != Glyph.Busy) { Icons.Draw(g, GlyphName(kind), box, c); return; }
            int side = Math.Min(box.Width, box.Height);
            float u = side / 16f;
            float ox = box.X + (box.Width - side) / 2f, oy = box.Y + (box.Height - side) / 2f;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (var p = new Pen(c, Math.Max(1.4f, 1.8f * u)))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    var ring = new RectangleF(ox + 2.5f * u, oy + 2.5f * u, 11 * u, 11 * u);
                    using (var faint = new Pen(Color.FromArgb(80, c), p.Width)) g.DrawEllipse(faint, ring);
                    g.DrawArc(p, ring, turn - 90f, 90f);
                }
            }
            finally { g.SmoothingMode = old; }
        }

        /// <summary>The same picture in its own colours (see <see cref="Icons.DrawOwn"/>);
        /// strength below 1 fades it.</summary>
        public static void DrawGlyphOwn(Graphics g, Glyph kind, Rectangle box, Color ink, float strength)
        {
            if (kind == Glyph.None) return;
            if (kind == Glyph.Busy) { DrawGlyph(g, kind, box, ink); return; }
            Icons.DrawOwn(g, GlyphName(kind), box, ink, strength);
        }

        /// <summary>Which of the window's colours an icon's tint name means.</summary>
        private static Color TintOf(string key)
        {
            switch (key)
            {
                case "good": return Ready;
                case "bad": return Bad;
                case "warn": return Rust;
                case "accent": return Gold;
                case "quiet": return Dim;
                default: return Text;
            }
        }

        private static ToolTip _tips;
        /// <summary>A short note shown when the mouse rests on a control, in the window's colours.</summary>
        public static void Tip(Control c, string text)
        {
            if (c == null) return;
            if (_tips == null)
            {
                _tips = new ToolTip { OwnerDraw = true, InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 12000 };
                _tips.Popup += (s, e) =>
                {
                    string t = _tips.GetToolTip(e.AssociatedControl) ?? "";
                    Size sz = TextRenderer.MeasureText(t, Small, new Size(S(360), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    e.ToolTipSize = new Size(sz.Width + S(14), sz.Height + S(10));
                };
                _tips.Draw += (s, e) =>
                {
                    Fill(e.Graphics, e.Bounds, Raised);
                    Frame(e.Graphics, e.Bounds, Line);
                    var r = e.Bounds; r.Inflate(-S(7), -S(5));
                    TextRenderer.DrawText(e.Graphics, e.ToolTipText, Small, r, Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                };
            }
            _tips.SetToolTip(c, text ?? "");
        }

        private static string GlyphName(Glyph kind)
        {
            switch (kind)
            {
                case Glyph.Tick: return "tick";
                case Glyph.Dash: return "dash";
                case Glyph.Bang: return "warn";
                case Glyph.Up: return "up";
                case Glyph.Down: return "down";
                case Glyph.Edit: return "edit";
                case Glyph.Remove: return "delete";
                case Glyph.Play: return "play";
                case Glyph.Minimize: return "minimize";
                case Glyph.Restore: return "restore";
                case Glyph.Shut: return "shut";
                default: return null;
            }
        }
    }
}
