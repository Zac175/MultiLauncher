using System;
using System.Drawing;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>Base for the controls the app paints itself: tracks the pointer and the
    /// keyboard focus, and turns Space / Enter into a click.</summary>
    internal abstract class Painted : Control
    {
        protected bool Hover;

        protected Painted()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            TabStop = true;
            Font = Theme.Body;
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (TabStop && CanFocus) Focus();
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected Rectangle Bounds0 { get { return new Rectangle(0, 0, Width, Height); } }

        /// <summary>True when the keyboard-focus ring should be drawn: focused, and Windows
        /// says focus cues are showing (they appear once the keyboard is used to move around).</summary>
        protected bool Cue { get { return Focused && ShowFocusCues; } }
    }

    /// <summary>A push button. <see cref="Primary"/> is the one filled green.</summary>
    internal sealed class ActionButton : Painted, IButtonControl
    {
        public bool Primary;
        public string Icon;                // a picture before the words (a name from Icons), or none
        private bool _default;

        public ActionButton(string text, bool primary = false)
        {
            Text = text;
            Primary = primary;
            AccessibleRole = AccessibleRole.PushButton;
            Height = Theme.S(30);
        }

        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { _default = value; Invalidate(); }
        public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            // Set first, as a standard button does, so a Click handler can still veto
            // the close by putting the form's DialogResult back to None.
            if (DialogResult != DialogResult.None)
            {
                Form f = FindForm();
                if (f != null) f.DialogResult = DialogResult;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // (a main button that cannot be pressed right now is a plain quiet one: grey
            // writing on the green fill could not be read)
            bool filled = Primary && Enabled;
            Color bg = filled ? Theme.Ready : (Hover && Enabled ? Theme.BtnHover : Theme.Btn);
            Theme.Fill(e.Graphics, Bounds0, bg);
            Theme.Frame(e.Graphics, Bounds0, Cue || (_default && !Primary && ShowFocusCues) || (Hover && filled) ? Theme.Gold : Theme.Line);
            Color ink = !Enabled ? Theme.Dim : Primary ? Theme.ReadyInk : Theme.Text;
            Font font = Primary ? Theme.Bold : Theme.Body;
            if (!Icons.Has(Icon)) { Theme.DrawText(e.Graphics, Text, font, Bounds0, ink, false, true); return; }
            // the picture and the words, centred together (a button with no words: the picture alone)
            bool bare = string.IsNullOrEmpty(Text);
            int pic = Theme.S(20), gap = bare ? 0 : Theme.S(7), words = bare ? 0 : Theme.TextWidth(Text, font);
            int x = Math.Max(Theme.S(6), (Width - pic - gap - words) / 2);
            var box = new Rectangle(x, (Height - pic) / 2, pic, pic);
            // (on the green main button the picture is one colour, the writing's; elsewhere its own)
            if (filled) Icons.Draw(e.Graphics, Icon, box, ink);
            else Icons.DrawOwn(e.Graphics, Icon, box, ink, Enabled ? 1f : 0.4f);
            if (!bare) Theme.DrawText(e.Graphics, Text, font, new Rectangle(x + pic + gap, 0, Width - x - pic - gap - Theme.S(4), Height), ink);
        }
    }

    /// <summary>One entry in the left-hand list of sections (also used for either / or
    /// choices): the selected one is washed green with a green line round it.</summary>
    internal sealed class NavButton : Painted
    {
        private bool _selected;
        public Color Under = Theme.Sunk;   // what it sits on
        public bool Framed;                // a line round it even when it is not the chosen one
        public string Icon;                // a picture before the words (a name from Icons), or none

        public NavButton(string text)
        {
            Text = text;
            AccessibleRole = AccessibleRole.PageTab;
            Height = Theme.S(34);
        }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, Bounds0, _selected ? Theme.SelWash : Hover ? Theme.BtnHover : Under);
            if (_selected) Theme.Frame(e.Graphics, Bounds0, Theme.SelLine);
            else if (Cue) Theme.Frame(e.Graphics, Bounds0, Theme.Gold);
            else if (Framed) Theme.Frame(e.Graphics, Bounds0, Theme.Line);
            Color ink = _selected || Hover ? Theme.Text : Theme.Dim;
            int x = Theme.S(10);
            if (Icons.Has(Icon))
            {
                int pic = Theme.S(22);
                Icons.DrawOwn(e.Graphics, Icon, new Rectangle(x, (Height - pic) / 2, pic, pic), ink, _selected || Hover ? 1f : 0.85f);
                x += pic + Theme.S(8);
            }
            Theme.DrawText(e.Graphics, Text, Theme.Body, new Rectangle(x, 0, Width - x - Theme.S(6), Height), ink);
        }
    }

    /// <summary>A tick box with its label.</summary>
    internal sealed class TickBox : Painted
    {
        private bool _checked;
        public event EventHandler CheckedChanged;

        public TickBox(string text)
        {
            Text = text;
            AccessibleRole = AccessibleRole.CheckButton;
            Height = Theme.S(24);
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                var h = CheckedChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, Bounds0, BackColor);
            int b = Theme.S(16);
            var box = new Rectangle(0, (Height - b) / 2, b, b);
            Theme.Fill(e.Graphics, box, _checked ? Theme.SelWash : Theme.Field);
            Theme.Frame(e.Graphics, box, Cue || Hover ? Theme.Gold : _checked ? Theme.SelLine : Theme.Line);
            if (_checked) Theme.DrawGlyph(e.Graphics, Glyph.Tick, box, Theme.Ready);
            var r = new Rectangle(b + Theme.S(8), 0, Width - b - Theme.S(8), Height);
            Theme.DrawText(e.Graphics, Text, Theme.Body, r, Enabled ? Theme.Text : Theme.Dim);
        }
    }

    /// <summary>A small button that is just a picture (move up, edit, ...).</summary>
    internal sealed class IconButton : Painted
    {
        private Glyph _glyph;
        /// <summary>The picture (it can change: minimize becomes bring back).</summary>
        public Glyph Glyph { get { return _glyph; } set { if (_glyph != value) { _glyph = value; Invalidate(); } } }
        public void SetName(string name) { AccessibleName = name; Theme.Tip(this, name); }
        public Color Under = Theme.Raised;

        public IconButton(Glyph glyph, string name)
        {
            _glyph = glyph;
            AccessibleName = name;
            Theme.Tip(this, name);
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(Theme.S(28), Theme.S(28));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, Bounds0, Hover && Enabled ? Theme.BtnHover : Under);
            if (Cue) Theme.Frame(e.Graphics, Bounds0, Theme.Gold);
            int s = Theme.S(20);
            var box = new Rectangle((Width - s) / 2, (Height - s) / 2, s, s);
            Theme.DrawGlyphOwn(e.Graphics, _glyph, box, Hover ? Theme.Text : Theme.Dim, !Enabled ? 0.3f : Hover ? 1f : 0.88f);
        }
    }

    /// <summary>One account in the list: its place, label, email, how it signs in, and
    /// the buttons to move, edit or remove it.</summary>
    internal sealed class AccountRow : Painted
    {
        public int Index;
        public string Label = "", Mail = "", Method = "";
        /// <summary>Left out of "Launch all": drawn with a "By hand" chip.</summary>
        public bool Manual;
        public event Action<int> MoveUp, MoveDown, Edit, Remove, Launch, Minimize, Shut;

        private readonly IconButton _up, _down, _edit, _remove, _play, _min, _shut;
        private RunState _state = RunState.None;

        /// <summary>Whether this account's Battle.net window is open right now. While it is,
        /// the row shows it and has two more buttons: minimize (or bring back) and close.</summary>
        public RunState State
        {
            get { return _state; }
            set
            {
                if (_state == value) return;
                _state = value;
                bool open = value != RunState.None;
                _min.Visible = open; _shut.Visible = open;
                _min.Enabled = value == RunState.Open || value == RunState.Minimized;
                _min.Glyph = value == RunState.Minimized ? Glyph.Restore : Glyph.Minimize;
                _min.SetName(value == RunState.Minimized ? "Bring this account's Battle.net window back" : "Minimize this account's Battle.net window");
                PerformLayout();
                Invalidate();
            }
        }

        private int ButtonCount { get { return _state == RunState.None ? 5 : 7; } }

        public AccountRow(int index, int count)
        {
            Index = index;
            TabStop = false;
            Height = Theme.S(52);
            _up = new IconButton(Glyph.Up, "Move up") { Enabled = index > 0 };
            _down = new IconButton(Glyph.Down, "Move down") { Enabled = index < count - 1 };
            _edit = new IconButton(Glyph.Edit, "Edit account");
            _remove = new IconButton(Glyph.Remove, "Remove account");
            _play = new IconButton(Glyph.Play, "Launch this account now");
            _min = new IconButton(Glyph.Minimize, "Minimize this account's Battle.net window") { Visible = false };
            _shut = new IconButton(Glyph.Shut, "Close this account's Battle.net window (a game it started keeps running)") { Visible = false };
            _min.Click += (s, e) => Raise(Minimize);
            _shut.Click += (s, e) => Raise(Shut);
            _play.Click += (s, e) => Raise(Launch);
            _up.Click += (s, e) => Raise(MoveUp);
            _down.Click += (s, e) => Raise(MoveDown);
            _edit.Click += (s, e) => Raise(Edit);
            _remove.Click += (s, e) => Raise(Remove);
            Controls.AddRange(new Control[] { _min, _shut, _play, _up, _down, _edit, _remove });
            SetStyle(ControlStyles.StandardDoubleClick, true);
        }

        private void Raise(Action<int> h) { if (h != null) h(Index); }

        protected override void OnDoubleClick(EventArgs e) { Raise(Edit); base.OnDoubleClick(e); }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_remove == null) return;   // sized before its buttons exist
            int b = Theme.S(28), x = Width - Theme.S(8) - b * ButtonCount, y = (Height - b) / 2;
            if (_state != RunState.None)
            {
                _min.Location = new Point(x, y);
                _shut.Location = new Point(x + b, y);
                x += b * 2;
            }
            _play.Location = new Point(x, y);
            _up.Location = new Point(x + b, y);
            _down.Location = new Point(x + b * 2, y);
            _edit.Location = new Point(x + b * 3, y);
            _remove.Location = new Point(x + b * 4, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Fill(g, Bounds0, Theme.Raised);
            Theme.Frame(g, Bounds0, Theme.Line);

            int pad = Theme.S(14);
            Theme.DrawText(g, (Index + 1).ToString(), Theme.Body, new Rectangle(pad, 0, Theme.S(18), Height), Theme.Dim);

            int buttons = Theme.S(8) + Theme.S(28) * ButtonCount;
            int chipW = Theme.TextWidth(Method, Theme.Small) + Theme.S(16), chipH = Theme.S(22);
            var chip = new Rectangle(Width - buttons - Theme.S(12) - chipW, (Height - chipH) / 2, chipW, chipH);
            if (_state != RunState.None)
            {
                // its window is open: said in the chip's place, in the "ready" colour
                string open = _state == RunState.Minimized ? "Minimized" : _state == RunState.Hidden ? "In the tray" : "Open";
                chipW = Theme.TextWidth(open, Theme.Small) + Theme.S(16);
                chip = new Rectangle(Width - buttons - Theme.S(12) - chipW, (Height - chipH) / 2, chipW, chipH);
                Theme.Fill(g, chip, Theme.SelWash);
                Theme.Frame(g, chip, Theme.SelLine);
                Theme.DrawText(g, open, Theme.Small, chip, Theme.Ready, false, true);
            }
            else
            {
                Theme.Fill(g, chip, Theme.Ground);
                Theme.Frame(g, chip, Theme.Line);
                Theme.DrawText(g, Method, Theme.Small, chip, Theme.Dim, false, true);
            }
            if (Manual && _state == RunState.None)
            {
                // a second chip left of the first: this one is not part of "Launch all"
                const string byHand = "By hand";
                int mw = Theme.TextWidth(byHand, Theme.Small) + Theme.S(16);
                var mchip = new Rectangle(chip.Left - Theme.S(6) - mw, chip.Top, mw, chipH);
                Theme.Fill(g, mchip, Theme.Ground);
                Theme.Frame(g, mchip, Theme.Line);
                Theme.DrawText(g, byHand, Theme.Small, mchip, Theme.Dim, false, true);
                chip = Rectangle.Union(chip, mchip);
            }

            int tx = pad + Theme.S(26), tw = chip.Left - Theme.S(12) - tx;
            if (string.IsNullOrEmpty(Label))
            {
                Theme.DrawText(g, Mail, Theme.Bold, new Rectangle(tx, 0, tw, Height), Theme.Text);
            }
            else
            {
                Theme.DrawText(g, Label, Theme.Bold, new Rectangle(tx, Theme.S(7), tw, Theme.S(20)), Theme.Text);
                Theme.DrawText(g, Mail, Theme.Small, new Rectangle(tx, Theme.S(27), tw, Theme.S(18)), Theme.Dim);
            }
        }
    }

    /// <summary>One line of the setup check: a mark and what it means.</summary>
    internal sealed class StatusLine : Painted
    {
        private bool? _ok;

        public StatusLine()
        {
            Height = Theme.S(20);
            Cursor = Cursors.Hand;
        }

        /// <summary>true = fine (tick), false = needs attention, null = nothing to say.</summary>
        public void Set(bool? ok, string text)
        {
            _ok = ok;
            Text = text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, Bounds0, Theme.Sunk);
            int s = Theme.S(14);
            var box = new Rectangle(0, (Height - s) / 2, s, s);
            Glyph gl = _ok == true ? Glyph.Tick : _ok == false ? Glyph.Bang : Glyph.Dash;
            Color c = _ok == true ? Theme.Ready : _ok == false ? Theme.Rust : Theme.Dim;
            Theme.DrawGlyph(e.Graphics, gl, box, c);
            Color ink = _ok == false ? Theme.Rust : Hover || Cue ? Theme.Text : _ok == true ? Theme.Text : Theme.Dim;
            Theme.DrawText(e.Graphics, Text, Theme.Small, new Rectangle(s + Theme.S(6), 0, Width - s - Theme.S(6), Height), ink);
        }
    }

    /// <summary>One account in the launch window: waiting, working, done or not done.</summary>
    internal sealed class LaunchRow : Painted
    {
        public string Label = "";
        private AccountPhase _phase = AccountPhase.Waiting;
        public float Turn;   // spinner angle, driven by the window's timer

        public LaunchRow(string label)
        {
            Label = label;
            TabStop = false;
            Height = Theme.S(40);
        }

        public AccountPhase Phase
        {
            get { return _phase; }
            set { _phase = value; Invalidate(); }
        }

        public bool Busy { get { return _phase == AccountPhase.Opening || _phase == AccountPhase.SigningIn; } }
        public bool Finished { get { return _phase == AccountPhase.Opened || _phase == AccountPhase.SignedIn; } }

        public static string Say(AccountPhase p)
        {
            switch (p)
            {
                case AccountPhase.Opening: return "Opening";
                case AccountPhase.SigningIn: return "Signing in";
                case AccountPhase.Opened: return "Opened";
                case AccountPhase.SignedIn: return "Signed in";
                case AccountPhase.Skipped: return "Skipped - see the log";
                case AccountPhase.Failed: return "Did not finish - see the log";
                default: return "Waiting";
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool bad = _phase == AccountPhase.Skipped || _phase == AccountPhase.Failed;
            Color ink = Finished ? Theme.Ready : Busy ? Theme.Gold : bad ? Theme.Rust : Theme.Dim;
            Theme.Fill(g, Bounds0, Finished ? Theme.SelWash : Theme.Raised);
            Theme.Frame(g, Bounds0, Finished ? Theme.SelLine : Busy ? Theme.Gold : bad ? Theme.Rust : Theme.Line);

            int s = Theme.S(16), pad = Theme.S(14);
            Glyph gl = Finished ? Glyph.Tick : Busy ? Glyph.Busy : bad ? Glyph.Bang : Glyph.Dash;
            Theme.DrawGlyph(g, gl, new Rectangle(pad, (Height - s) / 2, s, s), ink, Turn);

            string say = Say(_phase);
            int sw = Theme.TextWidth(say, Theme.Small);
            Theme.DrawText(g, say, Theme.Small, new Rectangle(Width - pad - sw, 0, sw, Height), ink, true);
            int tx = pad + s + Theme.S(12);
            Theme.DrawText(g, Label, Theme.Bold, new Rectangle(tx, 0, Width - pad - sw - Theme.S(12) - tx, Height), Theme.Text);
        }
    }

    /// <summary>A whole number with up / down buttons (the standard one can't be drawn
    /// in the app's colours).</summary>
    internal sealed class Stepper : Control
    {
        private readonly TextBox _box;
        private readonly IconButton _up, _down;
        private int _value;
        public int Minimum, Maximum = 100;
        public event EventHandler ValueChanged;

        public Stepper()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Field;
            _box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Text, Font = Theme.Body, MaxLength = 4, TextAlign = HorizontalAlignment.Right };
            _up = new IconButton(Glyph.Up, "More") { Under = Theme.Btn, TabStop = false };
            _down = new IconButton(Glyph.Down, "Less") { Under = Theme.Btn, TabStop = false };
            _up.Click += (s, e) => Value = _value + 1;
            _down.Click += (s, e) => Value = _value - 1;
            _box.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            _box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Up) { Value = _value + 1; e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Value = _value - 1; e.Handled = true; }
                else if (e.KeyCode == Keys.Enter) { Commit(); e.Handled = true; e.SuppressKeyPress = true; }
            };
            _box.Leave += (s, e) => Commit();
            Controls.AddRange(new Control[] { _box, _up, _down });
            Size = new Size(Theme.S(84), Theme.S(28));
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(Minimum, Math.Min(Maximum, value));
                bool changed = v != _value;
                _value = v;
                if (_box.Text != v.ToString()) _box.Text = v.ToString();
                if (changed) { var h = ValueChanged; if (h != null) h(this, EventArgs.Empty); }
            }
        }

        /// <summary>Take what was typed (out-of-range or empty text snaps back into range).</summary>
        private void Commit()
        {
            int v;
            if (!int.TryParse(_box.Text.Trim(), out v)) v = _value;
            Value = v;
            _box.Text = _value.ToString();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_down == null) return;
            int b = Height - 2;
            _down.Bounds = new Rectangle(Width - 1 - b, 1, b, b);
            _up.Bounds = new Rectangle(Width - 1 - b * 2, 1, b, b);
            int th = _box.PreferredHeight;
            _box.Bounds = new Rectangle(Theme.S(6), (Height - th) / 2, Width - 1 - b * 2 - Theme.S(12), th);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Fill(e.Graphics, new Rectangle(0, 0, Width, Height), Theme.Field);
            Theme.Frame(e.Graphics, new Rectangle(0, 0, Width, Height), _box.Focused ? Theme.Gold : Theme.Line);
        }
    }

    /// <summary>A plain one-pixel line.</summary>
    internal sealed class Rule : Control
    {
        public Rule()
        {
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            BackColor = Theme.Line;
            Height = 1;
        }
    }
}
