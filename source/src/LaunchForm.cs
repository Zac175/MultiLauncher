using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>Live progress window shown during a manual "Launch now" run.</summary>
    internal sealed class LaunchForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly bool _respectInitialDelay;
        private volatile bool _cancel;
        private Thread _worker;

        private TextBox _log;
        private ProgressBar _bar;
        private Label _status;
        private Button _cancelBtn;
        private Button _openLogBtn;
        private System.Windows.Forms.Timer _autoClose;
        private int _secondsLeft;
        private string _doneMessage = "Done.";

        /// <summary>True when the run finished successfully and the whole app should exit
        /// (so the settings window doesn't linger behind the progress window).</summary>
        public bool ExitRequested { get; private set; }

        public LaunchForm(AppConfig cfg, bool respectInitialDelay)
        {
            _cfg = cfg;
            _respectInitialDelay = respectInitialDelay;

            Text = AppPaths.AppName + " - launching";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            ClientSize = new Size(640, 420);
            MinimumSize = new Size(520, 340);
            Font = new Font("Segoe UI", 9f);

            _status = new Label { Left = 12, Top = 12, Width = 616, Height = 20, Text = "Starting...", Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(_status);

            _bar = new ProgressBar { Left = 12, Top = 36, Width = 616, Height = 16, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(_bar);

            _log = new TextBox
            {
                Left = 12, Top = 62, Width = 616, Height = 310,
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = Color.White, Font = new Font("Consolas", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_log);

            _openLogBtn = new Button { Text = "Open log folder", Left = 12, Top = 384, Width = 130, Height = 26, Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            _openLogBtn.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); } catch { } };
            Controls.Add(_openLogBtn);

            _cancelBtn = new Button { Text = "Cancel", Left = 548, Top = 384, Width = 80, Height = 26, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            _cancelBtn.Click += OnCancelOrClose;
            Controls.Add(_cancelBtn);
            CancelButton = _cancelBtn;

            Load += (s, e) => StartWork();
            FormClosing += OnClosing;

            Theme.Apply(this);
        }

        private void StartWork()
        {
            var logger = new Logger(AppPaths.LogPath);
            logger.StartNewRun();
            logger.LineWritten += AppendLine;

            _worker = new Thread(() =>
            {
                var engine = new LaunchEngine(_cfg, logger, () => _cancel);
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
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Maximum = 100;
            _bar.Value = 100;
            _cancelBtn.Enabled = true;
            if (r.Failed)
            {
                _bar.Value = 0;
                _status.Text = "Something went wrong - see the log below."; _status.ForeColor = Theme.BadColor;
                _cancelBtn.Text = "Close";
            }
            else if (r.Cancelled)
            {
                _status.Text = "Cancelled."; _status.ForeColor = Theme.WarnColor;
                _cancelBtn.Text = "Close";
            }
            else
            {
                // Success - auto-close after a short countdown (with an escape hatch).
                _doneMessage = string.Format("Done - opened {0} of {1} account(s).", r.Launched, r.Attempted);
                _status.ForeColor = Theme.OkColor;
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
        }
    }
}
