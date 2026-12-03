using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>The settings window - the main UI. A list of sections on the left
    /// (Accounts, Timing, Options, Look, Log) with the setup check under it, and the chosen
    /// section on the right. Every change is saved as it is made.</summary>
    internal sealed class MainForm : Form
    {
        private AppConfig _cfg;
        private bool _loading;      // true while the controls are being filled: nothing is saved
        private int _page;          // which section is showing

        private static readonly string[] PageNames = { "Accounts", "Timing", "Options", "Look", "Log" };
        private static readonly string[] PageIcons = { "people", "timer", "settings", "look", "log" };
        private const int LogPage = 4;
        private NavButton[] _nav;
        private Panel[] _pages;
        private StatusLine _statBnet, _statMulti, _statStartup;
        private bool? _multiOk;

        private Panel _list;
        private ActionButton _launch;
        private ActionButton _minAll, _closeAll;   // every Battle.net window at once
        private Timer _runTimer;
        private bool _runBusy;                     // a look at the Battle.net windows is under way
        private TickBox _hideEmails;

        private Stepper _initialDelay, _stagger, _typeDelay;

        private TextBox _exePath;
        private TickBox _closeExisting, _skipIfRunning, _restoreOrder, _runAtStartup, _bgInput, _checkUpdates;
        private Control _updateBtn;
        private Label _updateNote;
        private bool _checkingUpdates;
        private NavButton _dark, _light;
        private ActionButton _stockColours;

        private TextBox _logBox;

        // Sizes at 100% display scale.
        private const int WinW = 760, WinH = 608, SideW = 172, Pad = 20;
        private const int PageW = WinW - SideW;

        private static int S(int px) { return Theme.S(px); }

        public MainForm()
        {
            _cfg = AppConfig.Load();
            if (string.IsNullOrEmpty(_cfg.BattleNetExe))
            {
                string found = BattleNet.FindBattleNetExe();
                if (found != null) _cfg.BattleNetExe = found;
            }
            Theme.Use(_cfg.LightMode, _cfg.Colours);

            Text = AppPaths.AppName;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            ClientSize = new Size(S(WinW), S(WinH));
            MinimumSize = new Size(Width, Height - S(120));

            BuildUi();

            FormClosing += (s, e) => Persist();
            Shown += (s, e) => OfferCleanup(false);
            // the rows follow the Battle.net windows as they open, minimize and close
            _runTimer = new Timer { Interval = 2000 };
            _runTimer.Tick += (s, e) => { if (Visible && WindowState != FormWindowState.Minimized) RefreshRunning(); };
            _runTimer.Start();
            FormClosed += (s, e) => _runTimer.Dispose();
            Shown += (s, e) => { if (_cfg.CheckUpdates) CheckForUpdates(false); };
        }

        // ---- building the window -----------------------------------------------

        /// <summary>Create every control from scratch (also used to repaint the whole
        /// window when the look is switched between dark and light).</summary>
        private void BuildUi()
        {
            SuspendLayout();
            while (Controls.Count > 0) Controls[0].Dispose();
            Theme.ApplyWindow(this);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Ground };
            _pages = new[] { BuildAccountsPage(), BuildTimingPage(), BuildOptionsPage(), BuildLookPage(), BuildLogPage() };
            foreach (var p in _pages) { p.Dock = DockStyle.Fill; p.Visible = false; content.Controls.Add(p); }

            Controls.Add(content);          // added first, so the side list docks first
            Controls.Add(BuildSide());

            LoadIntoControls();
            RefreshList();
            RefreshStatus();
            ShowPage(_page);
            ResumeLayout(true);
        }

        private Panel BuildSide()
        {
            int h = ClientSize.Height;
            // Full height from the start, so the bottom-anchored setup check lands in place.
            var side = new Panel { Size = new Size(S(SideW), h), Dock = DockStyle.Left, BackColor = Theme.Sunk };
            side.Paint += (s, e) =>
            {
                using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, side.Width - 1, 0, side.Width - 1, side.Height);
            };

            _nav = new NavButton[PageNames.Length];
            for (int i = 0; i < PageNames.Length; i++)
            {
                int at = i;
                var b = new NavButton(PageNames[i]) { Icon = PageIcons[i], Bounds = new Rectangle(S(10), S(12) + i * S(38), S(SideW - 21), S(34)) };
                b.Click += (s, e) => ShowPage(at);
                _nav[i] = b;
                side.Controls.Add(b);
            }

            const AnchorStyles low = AnchorStyles.Left | AnchorStyles.Bottom;
            side.Controls.Add(new Rule { Bounds = new Rectangle(S(10), h - S(106), S(SideW - 21), 1), Anchor = low });
            var head = Theme.MakeLabel("Setup", Theme.Small, Theme.Gold);
            head.Bounds = new Rectangle(S(10), h - S(96), S(SideW - 21), S(18));
            head.Anchor = low;
            side.Controls.Add(head);

            _statBnet = new StatusLine { Bounds = new Rectangle(S(10), h - S(74), S(SideW - 21), S(20)), Anchor = low };
            _statMulti = new StatusLine { Bounds = new Rectangle(S(10), h - S(52), S(SideW - 21), S(20)), Anchor = low };
            _statStartup = new StatusLine { Bounds = new Rectangle(S(10), h - S(30), S(SideW - 21), S(20)), Anchor = low };
            _statBnet.Click += (s, e) => { RefreshStatus(); if (!File.Exists(_cfg.BattleNetExe ?? "")) ShowPage(2); };
            _statMulti.Click += (s, e) => { RefreshStatus(); if (_multiOk != true) ShowMultiHelp(); };
            _statStartup.Click += (s, e) => { RefreshStatus(); ShowPage(2); };
            side.Controls.AddRange(new Control[] { _statBnet, _statMulti, _statStartup });
            return side;
        }

        private Panel NewPage(string title, string sub)
        {
            var p = new Panel { BackColor = Theme.Ground, Size = new Size(S(PageW), S(WinH)) };
            var t = Theme.MakeLabel(title, Theme.TitleFont, Theme.Title);
            t.Bounds = new Rectangle(S(Pad - 2), S(14), S(180), S(38));
            p.Controls.Add(t);
            if (sub != null)
            {
                var l = Theme.MakeLabel(sub, Theme.Body, Theme.Dim);
                l.Bounds = new Rectangle(S(Pad), S(58), S(PageW - Pad * 2), S(22));
                l.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
                p.Controls.Add(l);
            }
            return p;
        }

        private static ActionButton Btn(Control parent, string text, int x, int y, int w, int h, AnchorStyles anchor, EventHandler click, bool primary = false, string icon = null)
        {
            var b = new ActionButton(text, primary) { Bounds = new Rectangle(S(x), S(y), S(w), S(h)), Anchor = anchor, Icon = icon };
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        private Panel BuildAccountsPage()
        {
            const AnchorStyles topRight = AnchorStyles.Top | AnchorStyles.Right;
            const AnchorStyles lowRight = AnchorStyles.Bottom | AnchorStyles.Right;
            var p = NewPage("Accounts", "Launched top to bottom. The first one stays your default.");

            Btn(p, "Add account", PageW - Pad - 130, 20, 130, 30, topRight, (s, e) => AddAccount(), false, "person_add");
            Btn(p, "Import from Battle.net", PageW - Pad - 130 - 8 - 208, 20, 208, 30, topRight, (s, e) => ImportRemembered(), false, "import");

            _list = new Panel
            {
                Bounds = new Rectangle(S(Pad), S(90), S(PageW - Pad * 2), S(WinH - 90 - 68)),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoScroll = true, BackColor = Theme.Ground
            };
            Theme.Scrollbars(_list);
            p.Controls.Add(_list);

            p.Controls.Add(new Rule
            {
                Bounds = new Rectangle(S(Pad), S(WinH - 64), S(PageW - Pad * 2), 1),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            });

            _hideEmails = new TickBox("Hide emails")
            {
                Bounds = new Rectangle(S(Pad), S(WinH - 45), S(130), S(24)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left, BackColor = Theme.Ground
            };
            _hideEmails.CheckedChanged += (s, e) => { if (_loading) return; Persist(); RefreshList(); };
            p.Controls.Add(_hideEmails);

            _launch = Btn(p, "Launch all", PageW - Pad - 150, WinH - 50, 150, 34, lowRight, (s, e) => LaunchNow(), true, "play");
            int shortcutX = PageW - Pad - 150 - 10 - 162;
            Btn(p, "Desktop shortcut", shortcutX, WinH - 50, 162, 34, lowRight, (s, e) => CreateDesktopShortcut(), false, "shortcut");
            // Every Battle.net window at once (they show only while one is open)
            _closeAll = Btn(p, "", shortcutX - 10 - 36, WinH - 50, 36, 34, lowRight, (s, e) => CloseAllWindows(), false, "shut");
            _minAll = Btn(p, "", shortcutX - 10 - 36 - 6 - 36, WinH - 50, 36, 34, lowRight, (s, e) => { Running.ToggleAll(); RefreshRunning(); }, false, "minimize");
            Theme.Tip(_closeAll, "Close every Battle.net window. Games keep running.");
            Theme.Tip(_minAll, "Minimize every Battle.net window. When they all are, this brings them back.");
            _closeAll.Visible = false; _minAll.Visible = false;
            _closeAll.AccessibleName = "Close every Battle.net window";
            _minAll.AccessibleName = "Minimize every Battle.net window";
            return p;
        }

        private Stepper TimingRow(Panel p, int y, string name, string what, int min, int max)
        {
            var l = Theme.MakeLabel(name, Theme.Bold, Theme.Text);
            l.Bounds = new Rectangle(S(Pad), S(y), S(300), S(24));
            p.Controls.Add(l);

            var n = new Stepper { Bounds = new Rectangle(S(PageW - Pad - 130), S(y - 2), S(92), S(28)), Minimum = min, Maximum = max, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            n.ValueChanged += (s, e) => Persist();
            p.Controls.Add(n);

            var sec = Theme.MakeLabel("sec", Theme.Body, Theme.Dim);
            sec.Bounds = new Rectangle(S(PageW - Pad - 32), S(y), S(32), S(24));
            sec.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            p.Controls.Add(sec);

            var d = Theme.MakeLabel(what, Theme.Small, Theme.Dim);
            d.Bounds = new Rectangle(S(Pad), S(y + 26), S(PageW - Pad * 2 - 150), S(38));
            d.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(d);
            return n;
        }

        private Panel BuildTimingPage()
        {
            var p = NewPage("Timing", "How long it waits, in seconds.");
            _initialDelay = TimingRow(p, 100, "Wait after Windows login",
                "Only for the run at Windows login: gives Windows a moment before the launchers open.", 0, 600);
            _stagger = TimingRow(p, 176, "Between each account",
                "The gap between one launcher and the next. Raise it if launchers sign into the wrong account.", 2, 300);
            _typeDelay = TimingRow(p, 252, "Longest wait for a login page",
                "For typed sign-ins. It acts as soon as the page is ready, so this is a limit, not a delay.", 2, 120);
            return p;
        }

        private TickBox Tick(Panel p, int y, string text)
        {
            var t = new TickBox(text)
            {
                Bounds = new Rectangle(S(Pad), S(y), S(PageW - Pad * 2), S(24)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Theme.Ground
            };
            t.CheckedChanged += (s, e) => Persist();
            p.Controls.Add(t);
            return t;
        }

        private static void Caption(Panel p, int y, string text)
        {
            var l = Theme.MakeLabel(text, Theme.Small, Theme.Gold);
            l.Bounds = new Rectangle(S(Pad), S(y), S(PageW - Pad * 2), S(18));
            p.Controls.Add(l);
        }

        private Panel BuildOptionsPage()
        {
            const AnchorStyles topRight = AnchorStyles.Top | AnchorStyles.Right;
            const AnchorStyles topLeft = AnchorStyles.Top | AnchorStyles.Left;
            var p = NewPage("Options", null);

            Caption(p, 62, "Battle.net location");
            _exePath = new TextBox
            {
                Bounds = new Rectangle(S(Pad), S(84), S(PageW - Pad * 2 - 104 - 8 - 130 - 8), S(26)),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Theme.StyleInput(_exePath);
            _exePath.Leave += (s, e) => Persist();
            p.Controls.Add(_exePath);
            Btn(p, "Browse", PageW - Pad - 130 - 8 - 104, 83, 104, 28, topRight, (s, e) => BrowseExe(), false, "folder");
            Btn(p, "Auto-detect", PageW - Pad - 130, 83, 130, 28, topRight, (s, e) =>
            {
                string f = BattleNet.FindBattleNetExe();
                if (f != null) { _exePath.Text = f; Persist(); }
                else MessageBox.Show(this, "Couldn't find Battle.net.exe automatically. Use Browse to point at it.",
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }, false, "search");

            Caption(p, 132, "When it launches");
            _closeExisting = Tick(p, 154, "Close open launchers before starting");
            _skipIfRunning = Tick(p, 182, "Do nothing if Battle.net is already running");
            _restoreOrder = Tick(p, 210, "Restore my main account as default when done");
            _runAtStartup = Tick(p, 238, "Run at Windows login");
            _bgInput = Tick(p, 266, "Fast mode: sign in without bringing windows to the front, all at once");

            Caption(p, 312, "Battle.net");
            Btn(p, "Open Battle.net", Pad, 334, 154, 30, topLeft, (s, e) => OpenBattleNet(), false, "open");
            Btn(p, "Multiple windows help", Pad + 154 + 8, 334, 190, 30, topLeft, (s, e) => ShowMultiHelp(), false, "help");
            Btn(p, "Undo B.net changes", Pad + 154 + 8 + 190 + 8, 334, 178, 30, topLeft, (s, e) => RestoreBattleNetConfig(), false, "undo");

            Caption(p, 386, "This app");
            Btn(p, "Clean up old versions", Pad, 408, 198, 30, topLeft, (s, e) => OfferCleanup(true), false, "clean");
            _updateBtn = Btn(p, "Check for updates", Pad + 198 + 8, 408, 174, 30, topLeft, (s, e) => CheckForUpdates(true), false, "update");
            _updateNote = Theme.MakeLabel("Version " + AppPaths.Version, Theme.Body, Theme.Dim);
            _updateNote.Bounds = new Rectangle(S(Pad + 198 + 8 + 174 + 14), S(412), S(PageW - Pad * 2 - 198 - 8 - 174 - 14), S(22));
            _updateNote.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            p.Controls.Add(_updateNote);
            _checkUpdates = Tick(p, 446, "Check for a new version when this window opens");
            return p;
        }

        /// <summary>Dark or light, and every colour of the window for the user to change.</summary>
        private Panel BuildLookPage()
        {
            const AnchorStyles topLeft = AnchorStyles.Top | AnchorStyles.Left;
            var p = NewPage("Look", "Dark or light, and any colour you want different.");

            Caption(p, 94, "Windows");
            _dark = new NavButton("Dark") { Bounds = new Rectangle(S(Pad), S(116), S(104), S(30)), Under = Theme.Btn, Framed = true, Icon = "moon" };
            _light = new NavButton("Light") { Bounds = new Rectangle(S(Pad + 104 + 6), S(116), S(104), S(30)), Under = Theme.Btn, Framed = true, Icon = "sun" };
            _dark.Click += (s, e) => SetLook(false);
            _light.Click += (s, e) => SetLook(true);
            p.Controls.Add(_dark);
            p.Controls.Add(_light);

            Caption(p, 168, "Colours");
            int rows = (Theme.Choices.Length + 1) / 2, colW = (PageW - Pad * 2) / 2;
            bool any = false;
            for (int i = 0; i < Theme.Choices.Length; i++)
            {
                string key = Theme.Choices[i][0], name = Theme.Choices[i][1];
                int x = Pad + (i / rows) * colW, y = 192 + (i % rows) * 32;
                var sw = new Swatch(name) { Bounds = new Rectangle(S(x), S(y), S(40), S(22)), Colour = Theme.Get(key) };
                sw.Click += (s, e) => PickColour(key, name);
                p.Controls.Add(sw);
                bool own = Theme.IsOwn(key);
                any |= own;
                var l = Theme.MakeLabel(name, Theme.Body, own ? Theme.Text : Theme.Dim);
                l.Bounds = new Rectangle(S(x + 50), S(y), S(colW - 60), S(22));
                l.TextAlign = ContentAlignment.MiddleLeft;
                p.Controls.Add(l);
            }

            int by = 192 + rows * 32 + 12;
            _stockColours = Btn(p, "Back to the look's own colours", Pad, by, 254, 30, topLeft, (s, e) => StockColours(), false, "reset");
            _stockColours.Enabled = any;
            var note = Theme.MakeLabel("Dark and Light each keep their own.", Theme.Small, Theme.Dim);
            note.Bounds = new Rectangle(S(Pad + 254 + 14), S(by + 4), S(PageW - Pad * 2 - 254 - 14), S(22));
            p.Controls.Add(note);
            return p;
        }

        private void PickColour(string key, string name)
        {
            using (var dlg = new ColourDialog(name, Theme.Get(key), Theme.Stock(key)))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!Persist()) return;
                bool stock = dlg.Picked.ToArgb() == Theme.Stock(key).ToArgb();   // (the Default button shows that colour)
                _cfg.SetColour(Theme.PickKey(key), stock ? null : Theme.ToHex(dlg.Picked));
            }
            Recolour();
        }

        private void StockColours()
        {
            if (!Persist()) return;
            foreach (var c in Theme.Choices) _cfg.SetColour(Theme.PickKey(c[0]), null);
            Recolour();
        }

        // Save, take the colours into use and draw the whole window again in them.
        private void Recolour()
        {
            try { _cfg.Save(); } catch { }
            Theme.Use(_cfg.LightMode, _cfg.Colours);
            BuildUi();
        }

        private Panel BuildLogPage()
        {
            const AnchorStyles lowLeft = AnchorStyles.Bottom | AnchorStyles.Left;
            var p = NewPage("Log", "What the last run did. It names no account.");
            _logBox = new TextBox
            {
                Bounds = new Rectangle(S(Pad), S(90), S(PageW - Pad * 2), S(WinH - 90 - 68)),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false
            };
            Theme.StyleInput(_logBox);
            _logBox.Font = Theme.Mono;
            p.Controls.Add(_logBox);
            Btn(p, "Open data / log folder", Pad, WinH - 50, 198, 34, lowLeft,
                (s, e) => { try { Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); } catch { } }, false, "folder");
            Btn(p, "Refresh", Pad + 198 + 10, WinH - 50, 110, 34, lowLeft, (s, e) => LoadLog(), false, "refresh");
            return p;
        }

        private void ShowPage(int page)
        {
            _page = page;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = i == page;
                _nav[i].Selected = i == page;
            }
            if (page == LogPage) LoadLog();
        }

        private void LoadLog()
        {
            string text;
            try { text = File.Exists(AppPaths.LogPath) ? File.ReadAllText(AppPaths.LogPath) : "Nothing has been launched yet."; }
            catch (Exception ex) { text = "Couldn't read the log: " + ex.Message; }
            _logBox.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }

        private void SetLook(bool light)
        {
            if (_cfg.LightMode == light) return;
            if (!Persist()) return;
            _cfg.LightMode = light;
            Recolour();
        }

        // ---- data <-> controls ----------------------------------------------

        private void LoadIntoControls()
        {
            _loading = true;
            try
            {
                _exePath.Text = _cfg.BattleNetExe ?? "";
                _initialDelay.Value = _cfg.InitialDelaySeconds;
                _stagger.Value = _cfg.StaggerSeconds;
                _typeDelay.Value = _cfg.TypeDelaySeconds;
                _closeExisting.Checked = _cfg.CloseExistingFirst;
                _skipIfRunning.Checked = _cfg.SkipIfRunning;
                _restoreOrder.Checked = _cfg.RestoreOrderWhenDone;
                // An entry left by the old version counts: saving moves it over to this exe.
                _runAtStartup.Checked = Startup.IsEnabled() || Startup.LegacyEnabled();
                _bgInput.Checked = _cfg.BackgroundInput;
                _checkUpdates.Checked = _cfg.CheckUpdates;
                _hideEmails.Checked = _cfg.HideEmails;
                _dark.Selected = !_cfg.LightMode;
                _light.Selected = _cfg.LightMode;
            }
            finally { _loading = false; }
        }

        private void GatherFromControls()
        {
            _cfg.BattleNetExe = _exePath.Text.Trim();
            _cfg.InitialDelaySeconds = _initialDelay.Value;
            _cfg.StaggerSeconds = _stagger.Value;
            _cfg.TypeDelaySeconds = _typeDelay.Value;
            _cfg.CloseExistingFirst = _closeExisting.Checked;
            _cfg.SkipIfRunning = _skipIfRunning.Checked;
            _cfg.RestoreOrderWhenDone = _restoreOrder.Checked;
            _cfg.RunAtStartup = _runAtStartup.Checked;
            _cfg.BackgroundInput = _bgInput.Checked;
            _cfg.CheckUpdates = _checkUpdates.Checked;
            _cfg.HideEmails = _hideEmails.Checked;
        }

        /// <summary>Save everything as it stands now. Called after every change.</summary>
        private bool Persist()
        {
            if (_loading || _exePath == null || _exePath.IsDisposed) return true;
            GatherFromControls();
            try
            {
                _cfg.Save();
                Startup.Set(_cfg.RunAtStartup);
                RefreshStatus();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't save settings:\n" + ex.Message, AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        // ---- account list ----------------------------------------------------

        private void RefreshList()
        {
            _list.SuspendLayout();
            while (_list.Controls.Count > 0) _list.Controls[0].Dispose();
            _list.AutoScrollPosition = new Point(0, 0);

            int n = _cfg.Accounts.Count;
            int w = _list.ClientSize.Width - (n * S(58) > _list.ClientSize.Height ? SystemInformation.VerticalScrollBarWidth : 0);
            for (int i = 0; i < n; i++)
            {
                Account a = _cfg.Accounts[i];
                var row = new AccountRow(i, n)
                {
                    Label = (a.Label ?? "").Trim(),
                    Mail = _cfg.HideEmails ? Redact.Mask(a.Email) : (a.Email ?? ""),
                    Method = a.Method == LoginMethod.SavedSession ? "Saved session" : "Typed sign-in",
                    Manual = a.Manual,
                    Bounds = new Rectangle(0, i * S(58), w, S(52)),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                row.MoveUp += at => MoveAccount(at, -1);
                row.MoveDown += at => MoveAccount(at, 1);
                row.Edit += EditAccount;
                row.Remove += RemoveAccount;
                row.Launch += LaunchOne;
                row.Minimize += at => { if (at >= 0 && at < _cfg.Accounts.Count) Running.Toggle(_cfg.Accounts[at]); RefreshRunning(); };
                row.Shut += CloseOne;
                _list.Controls.Add(row);
            }

            if (n == 0)
            {
                var empty = Theme.MakeLabel("No accounts yet. Add one, or import the ones Battle.net already remembers.", Theme.Body, Theme.Dim);
                empty.Bounds = new Rectangle(0, S(4), _list.ClientSize.Width, S(24));
                empty.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _list.Controls.Add(empty);
            }
            _list.ResumeLayout(true);

            // (accounts marked "by hand" are not part of it)
            int auto = _cfg.AutoAccounts().Count;
            _launch.Text = auto > 0 ? "Launch all " + auto : "Launch all";
            _launch.Enabled = auto > 0;
            RefreshRunning();
        }

        /// <summary>Which accounts have their Battle.net window open: each row says so and
        /// gets its minimize and close buttons; the two "all" buttons show while any Battle.net
        /// window is open. Looked at when the list is built and every two seconds after. The
        /// looking (a walk over the Battle.net processes) is done off the window's thread, so
        /// the window never waits for it.</summary>
        private void RefreshRunning()
        {
            if (_list == null || _list.IsDisposed || _runBusy) return;
            var accounts = new List<Account>(_cfg.Accounts);
            _runBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                var states = new List<RunState>();
                bool any = false, allDown = false;
                try
                {
                    foreach (Account a in accounts) states.Add(Running.StateOf(a));
                    any = Running.OpenCount() > 0;
                    allDown = any && Running.AllMinimized();
                }
                catch { }
                try
                {
                    if (IsDisposed || !IsHandleCreated) { _runBusy = false; return; }
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _runBusy = false;
                        if (_list == null || _list.IsDisposed) return;
                        // (the list was changed meanwhile: the next look gets it right)
                        if (accounts.Count != _cfg.Accounts.Count || states.Count != accounts.Count) return;
                        foreach (Control c in _list.Controls)
                        {
                            var row = c as AccountRow;
                            if (row == null || row.Index < 0 || row.Index >= states.Count || _cfg.Accounts[row.Index] != accounts[row.Index]) continue;
                            row.State = states[row.Index];
                        }
                        if (_minAll != null)
                        {
                            _minAll.Visible = any; _closeAll.Visible = any;
                            string pic = allDown ? "restore" : "minimize";
                            if (_minAll.Icon != pic) { _minAll.Icon = pic; _minAll.Invalidate(); }
                        }
                    });
                }
                catch { _runBusy = false; }
            });
        }

        private void CloseOne(int index)
        {
            if (index < 0 || index >= _cfg.Accounts.Count) return;
            Account a = _cfg.Accounts[index];
            string who = string.IsNullOrEmpty((a.Label ?? "").Trim()) ? "this account" : a.Label.Trim();
            if (MessageBox.Show(this, "Close the Battle.net window of " + who + "?\n\nA game it started keeps running.", AppPaths.AppName,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Running.Close(a);
            RefreshRunning();
        }

        private void CloseAllWindows()
        {
            int n = Running.OpenCount();
            if (n == 0) { RefreshRunning(); return; }
            if (MessageBox.Show(this, "Close " + (n == 1 ? "the Battle.net window" : "all " + n + " Battle.net windows") + "?\n\nGames keep running.", AppPaths.AppName,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            Running.CloseAll();
            RefreshRunning();
        }

        private void AddAccount()
        {
            // A new account starts on the typed sign-in: it works whatever Battle.net remembers.
            // (Account's own default stays SavedSession so settings files load as they always did.)
            var a = new Account { Method = LoginMethod.TypeEmailPassword };
            using (var dlg = new AccountDialog(a, true, false))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _cfg.Accounts.Add(a);
                Persist();
                RefreshList();
            }
        }

        private void EditAccount(int i)
        {
            if (i < 0 || i >= _cfg.Accounts.Count) return;
            using (var dlg = new AccountDialog(_cfg.Accounts[i], false, _cfg.HideEmails))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Persist();
                RefreshList();
            }
        }

        private void RemoveAccount(int i)
        {
            if (i < 0 || i >= _cfg.Accounts.Count) return;
            string who = _cfg.Accounts[i].LogName(i);
            var r = MessageBox.Show(this, "Remove " + who + " from the list?\n\nIts saved email and password are forgotten.",
                AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            _cfg.Accounts.RemoveAt(i);
            Persist();
            RefreshList();
        }

        private void MoveAccount(int i, int delta)
        {
            int j = i + delta;
            if (i < 0 || i >= _cfg.Accounts.Count || j < 0 || j >= _cfg.Accounts.Count) return;
            var tmp = _cfg.Accounts[i];
            _cfg.Accounts[i] = _cfg.Accounts[j];
            _cfg.Accounts[j] = tmp;
            Persist();
            RefreshList();
        }

        private void ImportRemembered()
        {
            try
            {
                string p = AppPaths.BattleNetConfigPath;
                if (!File.Exists(p))
                {
                    MessageBox.Show(this, "Battle.net.config wasn't found. Start Battle.net and sign in once first.",
                        AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var raw = BattleNet.ReadConfig(p, 1); // short retry: this runs on the UI thread
                var saved = BattleNet.GetSavedAccounts(raw.Text);
                if (saved == null || saved.Count == 0)
                {
                    MessageBox.Show(this, "Battle.net doesn't remember any accounts yet. Sign in with \"Keep me logged in\" checked.",
                        AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int added = 0;
                foreach (var email in saved)
                {
                    bool exists = false;
                    foreach (var a in _cfg.Accounts)
                        if (string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists)
                    {
                        _cfg.Accounts.Add(new Account { Email = email, Method = LoginMethod.SavedSession });
                        added++;
                    }
                }
                Persist();
                RefreshList();
                MessageBox.Show(this, added == 0 ? "All remembered accounts are already in your list."
                    : string.Format("Added {0} account(s) from Battle.net.", added),
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't import: " + ex.Message, AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---- actions ---------------------------------------------------------

        private void BrowseExe()
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = "Find Battle.net.exe";
                d.Filter = "Battle.net (Battle.net.exe)|Battle.net.exe|Executables (*.exe)|*.exe";
                try { if (File.Exists(_exePath.Text)) d.InitialDirectory = Path.GetDirectoryName(_exePath.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) { _exePath.Text = d.FileName; Persist(); }
            }
        }

        private void OpenBattleNet()
        {
            string exe = _exePath.Text.Trim();
            if (!File.Exists(exe))
            {
                MessageBox.Show(this, "Set a valid Battle.net.exe path first.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try { Process.Start(exe); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private void LaunchNow()
        {
            if (!Persist()) return;
            if (_cfg.Accounts.Count == 0)
            {
                MessageBox.Show(this, "Add at least one account first.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var auto = _cfg.AutoAccounts();
            if (auto.Count == 0)
            {
                MessageBox.Show(this, "Every account is set to open by hand only. Use the play button on an account's row, " +
                    "or untick \"Only when I launch it myself\" on one.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var lf = new LaunchForm(_cfg.For(auto, false), false))
            {
                lf.ShowDialog(this);
                if (lf.ExitRequested) { Close(); return; }   // successful run -> close the whole app
            }
            RefreshStatus();
        }

        /// <summary>One account, now, next to whatever is already open: no launcher is
        /// closed for it and the app stays open afterwards.</summary>
        private void LaunchOne(int index)
        {
            if (!Persist()) return;
            if (index < 0 || index >= _cfg.Accounts.Count) return;
            var one = new List<Account> { _cfg.Accounts[index] };
            using (var lf = new LaunchForm(_cfg.For(one, true), false))
            {
                lf.ShowDialog(this);
            }
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (_statBnet == null || _statBnet.IsDisposed) return;

            bool exeOk = File.Exists((_exePath.Text ?? "").Trim());
            _statBnet.Set(exeOk, exeOk ? "Battle.net found" : "Battle.net not found");

            _multiOk = null;
            string p = AppPaths.BattleNetConfigPath;
            if (!File.Exists(p))
            {
                _statMulti.Set(null, "Sign in to B.net once");
            }
            else
            {
                try
                {
                    var raw = BattleNet.ReadConfig(p, 1); // short retry: this runs on the UI thread
                    _multiOk = BattleNet.DetectMultipleInstances(raw.Text);
                    if (_multiOk == true) _statMulti.Set(true, "Multiple windows on");
                    else if (_multiOk == false) _statMulti.Set(false, "Multiple windows off");
                    else { _multiOk = true; _statMulti.Set(null, "Multiple windows?"); }
                }
                catch { _statMulti.Set(null, "Can't read B.net file"); }
            }

            if (Startup.IsEnabled())
            {
                if (Startup.IsCurrent()) _statStartup.Set(true, "Runs at login");
                else _statStartup.Set(false, "Login entry is stale");
            }
            else if (Startup.LegacyEnabled()) _statStartup.Set(false, "Still " + AppPaths.LegacyAppName + "'s entry");
            else _statStartup.Set(null, "Not run at login");
        }

        private void ShowMultiHelp()
        {
            MessageBox.Show(this,
                "To open more than one launcher at a time, Battle.net's own setting must be on:\n\n" +
                "  1. Open Battle.net\n" +
                "  2. Click the Blizzard logo (top-left) > Settings\n" +
                "  3. Go to the App section\n" +
                "  4. Tick \"Allow multiple instances of Battle.net\"\n\n" +
                "Also UNTICK \"Launch Battle.net when you start your computer\" so this app is the\n" +
                "one thing that opens it at login (otherwise you get one extra window).",
                "Enable multiple instances", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Put Blizzard's config file back from one of the encrypted copies.</summary>
        private void RestoreBattleNetConfig()
        {
            bool haveLast = File.Exists(AppPaths.BnetLastRunBackup);
            bool haveFirst = File.Exists(AppPaths.BnetOriginalBackup);
            if (!haveLast && !haveFirst)
            {
                MessageBox.Show(this, "There is nothing to undo yet. A copy of Battle.net's settings file is taken " +
                    "each time accounts are launched.", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (BattleNet.GetLauncherCount() > 0)
            {
                MessageBox.Show(this, "Close every Battle.net window first. Battle.net rewrites its settings file " +
                    "when it closes, which would undo this.", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var r = MessageBox.Show(this,
                "This puts Battle.net's own settings file (the one that remembers your accounts) back to an earlier copy.\n\n" +
                "Yes  -  how it was just before the last launch\n" +
                "No  -  how it was before this app ever touched it\n" +
                "Cancel  -  leave it alone",
                "Undo changes to Battle.net", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;

            string from = r == DialogResult.Yes ? AppPaths.BnetLastRunBackup : AppPaths.BnetOriginalBackup;
            if (!File.Exists(from))
            {
                MessageBox.Show(this, "That copy doesn't exist yet.", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                BattleNet.RestoreBackup(from, AppPaths.BattleNetConfigPath);
                RefreshStatus();
                MessageBox.Show(this, "Done. Battle.net's settings file was put back.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't put it back:\n" + ex.Message, AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---- updates ------------------------------------------------------------

        /// <summary>Asks GitHub for a newer version, off the window's thread. Asked when
        /// the window opens (unless unticked under Options) it says nothing unless there
        /// is one; from the button it always answers.</summary>
        private void CheckForUpdates(bool asked)
        {
            if (_checkingUpdates) return;
            _checkingUpdates = true;
            _updateBtn.Enabled = false;
            if (asked) _updateNote.Text = "Checking...";
            var worker = new System.ComponentModel.BackgroundWorker();
            worker.DoWork += (s, e) => { e.Result = Updater.Check(); };
            worker.RunWorkerCompleted += (s, e) =>
            {
                _checkingUpdates = false;
                if (IsDisposed) return;
                _updateBtn.Enabled = true;
                var info = e.Result as Updater.Info;
                if (info == null || info.Error.Length > 0)
                {
                    _updateNote.Text = asked ? "Couldn't check: " + (info != null ? info.Error : "no answer")
                                             : "Version " + AppPaths.Version;
                    return;
                }
                if (!info.Newer)
                {
                    _updateNote.Text = "Version " + AppPaths.Version + (asked ? " is the newest" : "");
                    return;
                }
                _updateNote.Text = "Version " + Updater.Show(info.Latest) + " is out (this is " + AppPaths.Version + ")";
                OfferUpdate(info);
            };
            worker.RunWorkerAsync();
        }

        private void OfferUpdate(Updater.Info info)
        {
            var r = MessageBox.Show(this,
                "Version " + Updater.Show(info.Latest) + " is out (you have " + AppPaths.Version + ").\n\n" +
                "Download it and restart into it now?\nYour accounts and settings are kept.",
                AppPaths.AppName + " update", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            _updateBtn.Enabled = false;
            _updateNote.Text = "Downloading version " + Updater.Show(info.Latest) + "...";
            var worker = new System.ComponentModel.BackgroundWorker();
            string spare = null;
            worker.DoWork += (s, e) => { e.Result = Updater.Download(info.Latest, out spare); };
            worker.RunWorkerCompleted += (s, e) =>
            {
                if (IsDisposed) return;
                _updateBtn.Enabled = true;
                string err = e.Result as string;
                if (!string.IsNullOrEmpty(err) || spare == null)
                {
                    _updateNote.Text = "Download failed: " + (err ?? "no file");
                    return;
                }
                if (!Updater.StartTakeOver(spare))
                {
                    _updateNote.Text = "Couldn't start the new version. It is beside this one as " + Updater.SpareName + ".";
                    return;
                }
                Close();
            };
            worker.RunWorkerAsync();
        }

        /// <summary>Older versions leave things behind: the program this app used to be,
        /// spare copies of this app, old shortcuts, the old startup entry, and a settings
        /// folder that holds account emails in readable text. Asked once when the window
        /// opens (again only if something new turns up), and from Options at any time.</summary>
        private void OfferCleanup(bool asked)
        {
            var items = Cleanup.Find();
            if (items.Count == 0)
            {
                if (asked) MessageBox.Show(this, "Nothing from older versions was found.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string sig = Cleanup.Signature(items);
            if (!asked && sig == _cfg.CleanupSkipped) return;

            var list = new System.Text.StringBuilder();
            foreach (var i in items) list.Append("  -  ").Append(i.Say).Append("\n");

            var r = MessageBox.Show(this,
                "Left over from older versions:\n\n" + list + "\n" +
                "Clean these up?\n\n" +
                "Programs and shortcuts go to the Recycle Bin. The old settings folder is deleted for good. " +
                "Your accounts and settings are already in this version.\n\n" +
                "No keeps everything; \"Clean up old versions\" under Options asks again.",
                AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes)
            {
                _cfg.CleanupSkipped = sig;
                Persist();
                return;
            }

            string restartAs;
            int failed = Cleanup.Remove(items, AppPaths.ExePath, out restartAs);
            _cfg.CleanupSkipped = null;
            _loading = true;
            try { _runAtStartup.Checked = Startup.IsEnabled() || Startup.LegacyEnabled(); } finally { _loading = false; }
            Persist();

            if (failed > 0)
                MessageBox.Show(this, string.Format("{0} of these couldn't be removed (still open?). Close the old program and try again from Options.", failed),
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);

            if (restartAs != null)
            {
                // This copy is now also MultiLauncher.exe: carry on as that one, which puts
                // this spare copy in the Recycle Bin once it has closed.
                try
                {
                    Process.Start(restartAs, "--tidy \"" + AppPaths.ExePath + "\"");
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Couldn't start " + restartAs + ":\n" + ex.Message, AppPaths.AppName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void CreateDesktopShortcut()
        {
            try
            {
                if (!Persist()) return;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = Path.Combine(desktop, AppPaths.AppName + " - launch all.lnk");

                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { AppPaths.ExePath });
                lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { "--launch" });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(AppPaths.ExePath) });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { AppPaths.ExePath + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Open all Battle.net accounts (" + AppPaths.AppName + ")" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);

                MessageBox.Show(this, "Created \"" + AppPaths.AppName + " - launch all\" on your desktop.\n" +
                    "Double-click it any time to close and reopen every account.",
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Couldn't create the shortcut:\n" + ex.Message, AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
