using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>The window shown while accounts are launched: one row per account that
    /// ticks off as its launcher comes up, like a ready check. The log is one click away.</summary>
    internal sealed class LaunchForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly bool _respectInitialDelay;
        private volatile bool _cancel;
        private Thread _worker;

        private readonly List<LaunchRow> _rows = new List<LaunchRow>();
        private Panel _list;
        private TextBox _log;
        private Label _count, _status;
        private ActionButton _cancelBtn, _logBtn;
        private System.Windows.Forms.Timer _spin, _autoClose;
        private int _secondsLeft;
        private string _doneMessage = "Done.";
        private bool _logShown;

        private const int WinW = 640, Pad = 20, LogH = 190;

        private static int S(int px) { return Theme.S(px); }

        /// <summary>True when the run finished successfully and the whole app should exit
        /// (so the settings window doesn't linger behind this one).</summary>
        public bool ExitRequested { get; private set; }

        public LaunchForm(AppConfig cfg, bool respectInitialDelay)
        {
            _cfg = cfg;
            _respectInitialDelay = respectInitialDelay;
            if (Theme.Body == null) Theme.Use(cfg.LightMode, cfg.Colours);

            int n = cfg.Accounts.Count;
            int shown = Math.Max(1, Math.Min(n, 8));
            int listH = shown * 44 - 4;
            int winH = 70 + listH + 16 + 22 + 14 + 30 + 16;

            Text = AppPaths.AppName;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(S(WinW), S(winH));
            Theme.ApplyWindow(this);

            var title = Theme.MakeLabel("Ready check", Theme.TitleFont, Theme.Title);
            title.Bounds = new Rectangle(S(Pad - 2), S(14), S(300), S(38));
            Controls.Add(title);

            _count = Theme.MakeLabel("", Theme.Body, Theme.Dim);
            _count.TextAlign = ContentAlignment.MiddleRight;
            _count.Bounds = new Rectangle(S(WinW - Pad - 220), S(24), S(220), S(24));
            Controls.Add(_count);

            _list = new Panel { Bounds = new Rectangle(S(Pad), S(70), S(WinW - Pad * 2), S(listH)), AutoScroll = n > shown, BackColor = Theme.Ground };
            int rowW = _list.ClientSize.Width - (n > shown ? SystemInformation.VerticalScrollBarWidth : 0);
            for (int i = 0; i < n; i++)
            {
                var a = cfg.Accounts[i];
                string name = (a.Label ?? "").Trim();
                if (name.Length == 0) name = cfg.HideEmails ? Redact.Mask(a.Email) : (a.Email ?? "");
                if (name.Length == 0) name = "Account " + (i + 1);
                var row = new LaunchRow(name) { Bounds = new Rectangle(0, i * S(44), rowW, S(40)) };
                _rows.Add(row);
                _list.Controls.Add(row);
            }
            Controls.Add(_list);

            int y = 70 + listH + 16;
            _status = Theme.MakeLabel("Approve any authenticator prompt on your phone.", Theme.Small, Theme.Dim);
            _status.Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(22));
            Controls.Add(_status);

            y += 22 + 14;
            _log = new TextBox
            {
                Bounds = new Rectangle(S(Pad), S(y + 30 + 14), S(WinW - Pad * 2), S(LogH - 14)),
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, Visible = false
            };
            Theme.StyleInput(_log);
            _log.Font = Theme.Mono;
            Controls.Add(_log);

            _cancelBtn = new ActionButton("Cancel") { Bounds = new Rectangle(S(WinW - Pad - 110), S(y), S(110), S(30)) };
            _cancelBtn.Click += OnCancelOrClose;
            Controls.Add(_cancelBtn);
            CancelButton = _cancelBtn;

            _logBtn = new ActionButton("Show log") { Bounds = new Rectangle(S(WinW - Pad - 110 - 8 - 100), S(y), S(100), S(30)) };
            _logBtn.Click += (s, e) => ToggleLog();
            Controls.Add(_logBtn);

            _spin = new System.Windows.Forms.Timer { Interval = 60 };
            _spin.Tick += (s, e) =>
            {
                foreach (var r in _rows)
                    if (r.Busy) { r.Turn = (r.Turn + 24f) % 360f; r.Invalidate(); }
            };

            UpdateCount();
            Load += (s, e) => StartWork();
            FormClosing += OnClosing;
        }

        private void ToggleLog()
        {
            _logShown = !_logShown;
            _log.Visible = _logShown;
            _logBtn.Text = _logShown ? "Hide log" : "Show log";
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + (_logShown ? S(LogH) : -S(LogH)));
            if (_logShown) { _log.SelectionStart = _log.TextLength; _log.ScrollToCaret(); }
        }

        private void UpdateCount()
        {
            int done = 0;
            foreach (var r in _rows) if (r.Finished) done++;
            _count.Text = string.Format("{0} of {1} ready", done, _rows.Count);
        }

        private void StartWork()
        {
            var logger = new Logger(AppPaths.LogPath);
            logger.StartNewRun();
            logger.LineWritten += AppendLine;
            _spin.Start();

            _worker = new Thread(() =>
            {
                var engine = new LaunchEngine(_cfg, logger, () => _cancel);
                engine.Progress += OnProgress;
                LaunchResult r = engine.Run(_respectInitialDelay);
                try
                {
                    if (!IsDisposed) BeginInvoke((Action)(() => Finish(r)));
                }
                catch { /* form already closed - nothing to update */ }
            });
            _worker.IsBackground = true;
            _worker.SetApartmentState(ApartmentState.STA);
            _worker.Start();
        }

        private void OnProgress(int index, AccountPhase phase)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) { BeginInvoke((Action<int, AccountPhase>)OnProgress, index, phase); return; }
                if (index < 0 || index >= _rows.Count) return;
                _rows[index].Phase = phase;
                _list.ScrollControlIntoView(_rows[index]);
                UpdateCount();
            }
            catch { }
        }

        private void AppendLine(string line)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) { BeginInvoke((Action<string>)AppendLine, line); return; }
                _log.AppendText(line + Environment.NewLine);
            }
            catch { }
        }

        private void Finish(LaunchResult r)
        {
            _spin.Stop();
            // Anything still marked as working never finished.
            foreach (var row in _rows) if (row.Busy) row.Phase = r.Cancelled ? AccountPhase.Waiting : AccountPhase.Failed;
            UpdateCount();
            _cancelBtn.Enabled = true;

            bool trouble = false;
            foreach (var row in _rows) if (row.Phase == AccountPhase.Failed || row.Phase == AccountPhase.Skipped) trouble = true;

            if (r.Failed)
            {
                _status.Text = string.IsNullOrEmpty(r.Error) ? "Something went wrong. The log has the details." : r.Error;
                _status.ForeColor = Theme.Bad;
                _cancelBtn.Text = "Close";
                if (!_logShown) ToggleLog();
            }
            else if (r.Cancelled)
            {
                _status.Text = "Cancelled."; _status.ForeColor = Theme.Rust;
                _cancelBtn.Text = "Close";
            }
            else if (trouble)
            {
                // Not everything came up: stay open so it can be read.
                _status.Text = string.Format("Opened {0} of {1}. The log says what happened to the rest.", r.Launched, r.Attempted);
                _status.ForeColor = Theme.Rust;
                _cancelBtn.Text = "Close";
            }
            else
            {
                // All good - close after a short countdown (with an escape hatch).
                _doneMessage = string.Format("Done - opened {0} of {1}.", r.Launched, r.Attempted);
                _status.ForeColor = Theme.Ready;
                StartAutoClose();
            }
        }

        private void StartAutoClose()
        {
            _secondsLeft = 3;
            _status.Text = string.Format("{0} Closing in {1}s...", _doneMessage, _secondsLeft);
            _cancelBtn.Text = "Keep open";
            _autoClose = new System.Windows.Forms.Timer { Interval = 1000 };
            _autoClose.Tick += (s, e) =>
            {
                _secondsLeft--;
                if (_secondsLeft <= 0) { _autoClose.Stop(); ExitRequested = true; Close(); }
                else _status.Text = string.Format("{0} Closing in {1}s...", _doneMessage, _secondsLeft);
            };
            _autoClose.Start();
        }

        private void OnCancelOrClose(object sender, EventArgs e)
        {
            // If we're counting down to auto-close, this button cancels the countdown.
            if (_autoClose != null && _autoClose.Enabled)
            {
                _autoClose.Stop();
                _status.Text = _doneMessage;
                _cancelBtn.Text = "Close";
                return;
            }

            if (_worker != null && _worker.IsAlive)
            {
                _cancel = true;
                _cancelBtn.Enabled = false;
                _cancelBtn.Text = "Cancelling...";
                _status.Text = "Cancelling after the current step...";
            }
            else
            {
                Close();
            }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (_worker != null && _worker.IsAlive)
            {
                // Ask the engine to stop; don't hard-kill mid-config-write.
                _cancel = true;
                _status.Text = "Finishing the current step before closing...";
                e.Cancel = true;
                var t = new System.Windows.Forms.Timer { Interval = 400 };
                t.Tick += (s2, e2) => { if (_worker == null || !_worker.IsAlive) { t.Stop(); Close(); } };
                t.Start();
            }
            else if (_spin != null) _spin.Stop();
        }
    }
}
