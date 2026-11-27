using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>The settings window - the main UI.</summary>
    internal sealed class MainForm : Form
    {
        private AppConfig _cfg;

        private TextBox _exePath;
        private ListView _list;
        private NumericUpDown _initialDelay;
        private NumericUpDown _stagger;
        private NumericUpDown _typeDelay;
        private CheckBox _closeExisting;
        private CheckBox _skipIfRunning;
        private CheckBox _restoreOrder;
        private CheckBox _runAtStartup;
        private CheckBox _bgInput;
        private CheckBox _hideEmails;
        private Label _statBnet, _statMulti, _statStartup;

        public MainForm()
        {
            _cfg = AppConfig.Load();
            if (string.IsNullOrEmpty(_cfg.BattleNetExe))
            {
                string found = BattleNet.FindBattleNetExe();
                if (found != null) _cfg.BattleNetExe = found;
            }

            Text = AppPaths.AppName;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            ClientSize = new Size(740, 724);
            MinimumSize = new Size(756, 763);
            Font = new Font("Segoe UI", 9f);

            BuildHeader();
            BuildBattleNetGroup();
            BuildAccountsGroup();
            BuildTimingGroup();
            BuildOptionsGroup();
            BuildStatusGroup();
            BuildBottomButtons();

            Theme.Apply(this);

            LoadIntoControls();
            RefreshList();
            RefreshStatus();

            Shown += (s, e) => OfferLegacyCleanup();
        }

        // ---- layout ----------------------------------------------------------

        private void BuildHeader()
        {
            var title = new Label
            {
                Text = AppPaths.AppName, Left = 16, Top = 12, Width = 300, Height = 32,
                Font = new Font("Segoe UI Semibold", 16f, FontStyle.Bold), ForeColor = Color.FromArgb(30, 70, 150)
            };
            var sub = new Label
            {
                Text = "Open all your Battle.net accounts at once - each in its own signed-in launcher.",
                Left = 18, Top = 46, Width = 700, Height = 20, ForeColor = Color.DimGray
            };
            Controls.Add(title);
            Controls.Add(sub);
        }

        private void BuildBattleNetGroup()
        {
            var gb = new GroupBox { Left = 16, Top = 72, Width = 708, Height = 68, Text = "Battle.net location" };
            _exePath = new TextBox { Left = 12, Top = 28, Width = 520 };
            var browse = new Button { Text = "Browse...", Left = 540, Top = 26, Width = 76, Height = 26 };
            var detect = new Button { Text = "Auto-detect", Left = 620, Top = 26, Width = 80, Height = 26 };
            browse.Click += (s, e) => BrowseExe();
            detect.Click += (s, e) =>
            {
                string f = BattleNet.FindBattleNetExe();
                if (f != null) { _exePath.Text = f; RefreshStatus(); }
                else MessageBox.Show(this, "Couldn't find Battle.net.exe automatically. Use Browse to point at it.",
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            gb.Controls.Add(_exePath);
            gb.Controls.Add(browse);
            gb.Controls.Add(detect);
            Controls.Add(gb);
        }

        private void BuildAccountsGroup()
        {
            var gb = new GroupBox { Left = 16, Top = 148, Width = 708, Height = 250, Text = "Accounts (launched top to bottom; the first one becomes your default)" };

            _list = new ListView
            {
                Left = 12, Top = 24, Width = 552, Height = 214,
                View = View.Details, FullRowSelect = true, HideSelection = false, GridLines = true, MultiSelect = false
            };
            _list.Columns.Add("#", 30);
            _list.Columns.Add("Label", 120);
            _list.Columns.Add("Email", 250);
            _list.Columns.Add("Sign-in", 130);
            _list.DoubleClick += (s, e) => EditSelected();
            _list.SelectedIndexChanged += (s, e) => { };
            gb.Controls.Add(_list);

            int bx = 576, bw = 120, bh = 28;
            AddBtn(gb, "Add...", bx, 24, bw, bh, (s, e) => AddAccount());
            AddBtn(gb, "Edit...", bx, 58, bw, bh, (s, e) => EditSelected());
            AddBtn(gb, "Remove", bx, 92, bw, bh, (s, e) => RemoveSelected());
            AddBtn(gb, "Move up", bx, 134, bw, bh, (s, e) => MoveAccount(-1));
            AddBtn(gb, "Move down", bx, 168, bw, bh, (s, e) => MoveAccount(1));
            AddBtn(gb, "Import from B.net", bx, 210, bw, bh, (s, e) => ImportRemembered());

            Controls.Add(gb);
        }

        private void BuildTimingGroup()
        {
            var gb = new GroupBox { Left = 16, Top = 406, Width = 348, Height = 150, Text = "Timing" };

            gb.Controls.Add(new Label { Text = "Wait after Windows login:", Left = 12, Top = 30, Width = 210, Height = 20 });
            _initialDelay = new NumericUpDown { Left = 228, Top = 27, Width = 70, Minimum = 0, Maximum = 600 };
            gb.Controls.Add(_initialDelay);
            gb.Controls.Add(new Label { Text = "sec", Left = 302, Top = 30, Width = 30, Height = 20 });

            gb.Controls.Add(new Label { Text = "Between each account:", Left = 12, Top = 66, Width = 210, Height = 20 });
            _stagger = new NumericUpDown { Left = 228, Top = 63, Width = 70, Minimum = 2, Maximum = 300 };
            gb.Controls.Add(_stagger);
            gb.Controls.Add(new Label { Text = "sec", Left = 302, Top = 66, Width = 30, Height = 20 });

            gb.Controls.Add(new Label { Text = "Max login-page wait (typed):", Left = 12, Top = 102, Width = 210, Height = 20 });
            _typeDelay = new NumericUpDown { Left = 228, Top = 99, Width = 70, Minimum = 2, Maximum = 120 };
            gb.Controls.Add(_typeDelay);
            gb.Controls.Add(new Label { Text = "sec", Left = 302, Top = 102, Width = 30, Height = 20 });

            Controls.Add(gb);
        }

        private void BuildOptionsGroup()
        {
            var gb = new GroupBox { Left = 376, Top = 406, Width = 348, Height = 150, Text = "Options" };
            _closeExisting = new CheckBox { Left = 12, Top = 20, Width = 330, Height = 20, Text = "Close open launchers before starting" };
            _skipIfRunning = new CheckBox { Left = 12, Top = 41, Width = 330, Height = 20, Text = "Do nothing if Battle.net is already running" };
            _restoreOrder = new CheckBox { Left = 12, Top = 62, Width = 330, Height = 20, Text = "Restore my main account as default when done" };
            _runAtStartup = new CheckBox { Left = 12, Top = 83, Width = 330, Height = 20, Text = "Run at Windows login" };
            _bgInput = new CheckBox { Left = 12, Top = 104, Width = 334, Height = 20, Text = "Fast mode: no-focus login, all accounts at once" };
            _hideEmails = new CheckBox { Left = 12, Top = 125, Width = 330, Height = 20, Text = "Hide emails in this window" };
            _hideEmails.CheckedChanged += (s, e) => { if (_cfg != null) { _cfg.HideEmails = _hideEmails.Checked; RefreshList(); } };
            gb.Controls.Add(_closeExisting);
            gb.Controls.Add(_skipIfRunning);
            gb.Controls.Add(_restoreOrder);
            gb.Controls.Add(_runAtStartup);
            gb.Controls.Add(_bgInput);
            gb.Controls.Add(_hideEmails);
            Controls.Add(gb);
        }

        private void BuildStatusGroup()
        {
            var gb = new GroupBox { Left = 16, Top = 564, Width = 708, Height = 106, Text = "Setup status" };
            _statBnet = new Label { Left = 12, Top = 24, Width = 470, Height = 20 };
            _statMulti = new Label { Left = 12, Top = 46, Width = 470, Height = 20 };
            _statStartup = new Label { Left = 12, Top = 68, Width = 470, Height = 20 };
            gb.Controls.Add(_statBnet);
            gb.Controls.Add(_statMulti);
            gb.Controls.Add(_statStartup);

            AddBtn(gb, "Re-check", 496, 22, 96, 26, (s, e) => RefreshStatus());
            AddBtn(gb, "Open Battle.net", 496, 52, 96, 26, (s, e) => OpenBattleNet());
            AddBtn(gb, "Enable multi-instance help", 598, 22, 100, 56, (s, e) => ShowMultiHelp()).TextAlign = ContentAlignment.MiddleCenter;

            Controls.Add(gb);
        }

        private void BuildBottomButtons()
        {
            var folder = new Button { Text = "Open data / log folder", Left = 16, Top = 682, Width = 160, Height = 30 };
            folder.Click += (s, e) => { try { Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); } catch { } };
            Controls.Add(folder);

            var shortcut = new Button { Text = "Desktop shortcut", Left = 182, Top = 682, Width = 118, Height = 30 };
            shortcut.Click += (s, e) => CreateDesktopShortcut();
            Controls.Add(shortcut);

            var restore = new Button { Text = "Undo B.net changes", Left = 306, Top = 682, Width = 138, Height = 30 };
            restore.Click += (s, e) => RestoreBattleNetConfig();
            Controls.Add(restore);

            var launch = new Button { Text = "Launch now", Left = 452, Top = 682, Width = 110, Height = 30, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            launch.Click += (s, e) => LaunchNow();
            Controls.Add(launch);

            var save = new Button { Text = "Save", Left = 568, Top = 682, Width = 80, Height = 30 };
            save.Click += (s, e) => { if (SaveConfig()) MessageBox.Show(this, "Saved.", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information); };
            Controls.Add(save);

            var close = new Button { Text = "Close", Left = 652, Top = 682, Width = 72, Height = 30 };
            close.Click += (s, e) => Close();
            Controls.Add(close);

            FormClosing += (s, e) => { SaveConfig(); };
        }

        private Button AddBtn(Control parent, string text, int x, int y, int w, int h, EventHandler onClick)
        {
            var b = new Button { Text = text, Left = x, Top = y, Width = w, Height = h };
            b.Click += onClick;
            parent.Controls.Add(b);
            return b;
        }

        // ---- data <-> controls ----------------------------------------------

        private void LoadIntoControls()
        {
            _exePath.Text = _cfg.BattleNetExe ?? "";
            _initialDelay.Value = Clamp(_cfg.InitialDelaySeconds, 0, 600);
            _stagger.Value = Clamp(_cfg.StaggerSeconds, 2, 300);
            _typeDelay.Value = Clamp(_cfg.TypeDelaySeconds, 2, 120);
            _closeExisting.Checked = _cfg.CloseExistingFirst;
            _skipIfRunning.Checked = _cfg.SkipIfRunning;
            _restoreOrder.Checked = _cfg.RestoreOrderWhenDone;
            // An entry left by the old version counts: saving moves it over to this exe.
            _runAtStartup.Checked = Startup.IsEnabled() || Startup.LegacyEnabled();
            _bgInput.Checked = _cfg.BackgroundInput;
            _hideEmails.Checked = _cfg.HideEmails;
        }

        private decimal Clamp(int v, int lo, int hi)
        {
            if (v < lo) v = lo; if (v > hi) v = hi; return v;
        }

        private void GatherFromControls()
        {
            _cfg.BattleNetExe = _exePath.Text.Trim();
            _cfg.InitialDelaySeconds = (int)_initialDelay.Value;
            _cfg.StaggerSeconds = (int)_stagger.Value;
            _cfg.TypeDelaySeconds = (int)_typeDelay.Value;
            _cfg.CloseExistingFirst = _closeExisting.Checked;
            _cfg.SkipIfRunning = _skipIfRunning.Checked;
            _cfg.RestoreOrderWhenDone = _restoreOrder.Checked;
            _cfg.RunAtStartup = _runAtStartup.Checked;
            _cfg.BackgroundInput = _bgInput.Checked;
            _cfg.HideEmails = _hideEmails.Checked;
        }

        private bool SaveConfig()
        {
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
            _list.BeginUpdate();
            _list.Items.Clear();
            for (int i = 0; i < _cfg.Accounts.Count; i++)
            {
                Account a = _cfg.Accounts[i];
                var it = new ListViewItem((i + 1).ToString());
                it.SubItems.Add(a.Label ?? "");
                it.SubItems.Add(_cfg.HideEmails ? Redact.Mask(a.Email) : (a.Email ?? ""));
                it.SubItems.Add(a.Method == LoginMethod.SavedSession ? "Saved session" : "Type (auto)");
                _list.Items.Add(it);
            }
            _list.EndUpdate();
        }

        private int SelectedIndex
        {
            get { return _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1; }
        }

        private void SelectRow(int i)
        {
            if (i >= 0 && i < _list.Items.Count)
            {
                _list.Items[i].Selected = true;
                _list.Items[i].Focused = true;
                _list.EnsureVisible(i);
            }
        }

        private void AddAccount()
        {
            var a = new Account();
            using (var dlg = new AccountDialog(a, true, false))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _cfg.Accounts.Add(a);
                    RefreshList();
                    SelectRow(_cfg.Accounts.Count - 1);
                }
            }
        }

        private void EditSelected()
        {
            int i = SelectedIndex;
            if (i < 0) return;
            using (var dlg = new AccountDialog(_cfg.Accounts[i], false, _cfg.HideEmails))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    RefreshList();
                    SelectRow(i);
                }
            }
        }

        private void RemoveSelected()
        {
            int i = SelectedIndex;
            if (i < 0) return;
            _cfg.Accounts.RemoveAt(i);
            RefreshList();
            SelectRow(Math.Min(i, _cfg.Accounts.Count - 1));
        }

        private void MoveAccount(int delta)
        {
            int i = SelectedIndex;
            if (i < 0) return;
            int j = i + delta;
            if (j < 0 || j >= _cfg.Accounts.Count) return;
            var tmp = _cfg.Accounts[i];
            _cfg.Accounts[i] = _cfg.Accounts[j];
            _cfg.Accounts[j] = tmp;
            RefreshList();
            SelectRow(j);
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
                if (d.ShowDialog(this) == DialogResult.OK) { _exePath.Text = d.FileName; RefreshStatus(); }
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
            if (!SaveConfig()) return;
            if (_cfg.Accounts.Count == 0)
            {
                MessageBox.Show(this, "Add at least one account first.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var lf = new LaunchForm(_cfg, false))
            {
                lf.ShowDialog(this);
                if (lf.ExitRequested) { Close(); return; }   // successful run -> close the whole app
            }
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            // Battle.net found?
            bool exeOk = File.Exists(_exePath.Text.Trim());
            SetStatus(_statBnet, exeOk, exeOk ? "Battle.net found." : "Battle.net.exe not found - set the path above.");

            // Multiple instances?
            string p = AppPaths.BattleNetConfigPath;
            if (!File.Exists(p))
            {
                SetStatus(_statMulti, null, "Battle.net.config not found yet - sign in to Battle.net once.");
            }
            else
            {
                try
                {
                    var raw = BattleNet.ReadConfig(p, 1); // short retry: this runs on the UI thread
                    bool? mi = BattleNet.DetectMultipleInstances(raw.Text);
                    if (mi == true) SetStatus(_statMulti, true, "\"Allow multiple instances\" is enabled.");
                    else if (mi == false) SetStatus(_statMulti, false, "\"Allow multiple instances\" is OFF - enable it (see help).");
                    else SetStatus(_statMulti, null, "Couldn't detect the multiple-instances setting (usually fine).");
                }
                catch { SetStatus(_statMulti, null, "Couldn't read Battle.net.config."); }
            }

            // Startup?
            if (Startup.IsEnabled())
            {
                if (Startup.IsCurrent()) SetStatus(_statStartup, true, "Runs at Windows login (from this exe location).");
                else SetStatus(_statStartup, false, "Startup points at a different/old copy of this exe - re-save to fix.");
            }
            else if (Startup.LegacyEnabled()) SetStatus(_statStartup, false, "Startup still points at the old " + AppPaths.LegacyAppName + " - Save to move it here.");
            else SetStatus(_statStartup, null, "Not set to run at Windows login.");
        }

        private void SetStatus(Label lbl, bool? ok, string text)
        {
            string mark = ok == true ? "OK   " : ok == false ? "!!   " : "-    ";
            lbl.Text = mark + text;
            lbl.ForeColor = ok == true ? Theme.OkColor : ok == false ? Theme.BadColor : Theme.SubText;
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

        /// <summary>The old version kept account emails in readable files. Once its settings
        /// have been carried over, offer to delete what it left behind. Asked each time the
        /// settings window opens until the old files are gone.</summary>
        private void OfferLegacyCleanup()
        {
            if (!Legacy.HasFiles()) return;

            var r = MessageBox.Show(this,
                "Your accounts and settings were brought over from " + AppPaths.LegacyAppName + ".\n\n" +
                "The old " + AppPaths.LegacyAppName + " folder is still on this PC, and its files hold your " +
                "account emails in plain text (settings, logs and copies of Battle.net's settings file).\n\n" +
                "Delete the old files now?\n\n" +
                "Yes  -  delete them, and its startup entry and desktop shortcut\n" +
                "No  -  keep them for now (the old " + AppPaths.LegacyAppName + ".exe keeps working; you'll be asked again)",
                AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;

            int failed = Legacy.Remove();
            RefreshStatus();
            _runAtStartup.Checked = Startup.IsEnabled();
            if (failed > 0)
                MessageBox.Show(this, string.Format("{0} file(s) couldn't be deleted (in use?). They're in:\n{1}", failed, AppPaths.LegacyDataDir),
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void CreateDesktopShortcut()
        {
            try
            {
                if (!SaveConfig()) return;
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = Path.Combine(desktop, AppPaths.AppName + " - launch all.lnk");

                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { AppPaths.ExePath });
                lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { "--launch" });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(AppPaths.ExePath) });
                string icon = File.Exists(_cfg.BattleNetExe) ? (_cfg.BattleNetExe + ",0") : (AppPaths.ExePath + ",0");
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { icon });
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
