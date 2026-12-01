using System;
using System.Drawing;
using System.Windows.Forms;

namespace MultiLauncher
{
    /// <summary>Add / edit a single account.</summary>
    internal sealed class AccountDialog : Form
    {
        private readonly Account _account;
        private readonly bool _hadPassword;
        private readonly bool _emailHidden;   // "Hide emails" is on and there is one to hide

        private TextBox _label;
        private TextBox _email;
        private TextBox _password;
        private TickBox _showPw;
        private TickBox _forgetPw;
        private TickBox _manual;
        private NavButton _methodSaved;
        private NavButton _methodTyped;
        private Label _hint;

        private const int WinW = 496, Pad = 20, FieldX = 150, FieldW = WinW - Pad - FieldX;

        private static int S(int px) { return Theme.S(px); }

        public Account Result { get { return _account; } }

        public AccountDialog(Account account, bool isNew, bool hideEmail)
        {
            _account = account;
            _hadPassword = account.HasPassword;
            _emailHidden = hideEmail && !string.IsNullOrEmpty(account.Email);

            Text = isNew ? "Add account" : "Edit account";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Theme.ApplyWindow(this);

            int y = 20;

            AddLabel("Label (optional)", y);
            _label = AddField(y, account.Label ?? "");
            y += 38;

            // With "Hide emails" on, the saved email is not put on screen here either: the box
            // starts empty and leaving it empty keeps the saved one.
            AddLabel(_emailHidden ? "New email" : "Email", y);
            _email = AddField(y, _emailHidden ? "" : (account.Email ?? ""));
            if (_emailHidden)
            {
                AddNote(y + 28, Redact.Mask(account.Email) + " is saved. Leave empty to keep it.");
                y += 22;
            }
            y += 38;

            // A saved password is never loaded back into this window: the box starts empty
            // and only what is typed here now can be shown. Leaving it empty keeps the saved one.
            AddLabel(_hadPassword ? "New password" : "Password", y);
            _password = AddField(y, "");
            _password.UseSystemPasswordChar = true;
            y += 32;

            _showPw = new TickBox("Show what I type") { Bounds = new Rectangle(S(FieldX), S(y), S(146), S(24)), BackColor = Theme.Ground };
            _showPw.CheckedChanged += (s, e) => _password.UseSystemPasswordChar = !_showPw.Checked;
            Controls.Add(_showPw);

            _forgetPw = new TickBox("Forget the saved one") { Bounds = new Rectangle(S(FieldX + 146), S(y), S(FieldW - 146), S(24)), BackColor = Theme.Ground, Visible = _hadPassword };
            _forgetPw.CheckedChanged += (s, e) => { _password.Enabled = !_forgetPw.Checked; if (_forgetPw.Checked) _password.Text = ""; };
            Controls.Add(_forgetPw);
            y += 26;

            AddNote(y, _hadPassword ? "A password is saved. Leave empty to keep it." : "No password is saved for this account.");
            y += 34;

            var cap = Theme.MakeLabel("How this account signs in", Theme.Small, Theme.Gold);
            cap.Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(18));
            Controls.Add(cap);
            y += 24;

            _methodTyped = new NavButton("Typed: the email and password are filled in for you") { Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(32)), Under = Theme.Btn, Framed = true };
            y += 36;
            _methodSaved = new NavButton("Saved session: no password, if Battle.net remembers the account") { Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(32)), Under = Theme.Btn, Framed = true };
            y += 42;
            _methodSaved.Click += (s, e) => SetMethod(false);
            _methodTyped.Click += (s, e) => SetMethod(true);
            Controls.Add(_methodTyped);
            Controls.Add(_methodSaved);

            _hint = Theme.MakeLabel("", Theme.Small, Theme.Dim);
            _hint.Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(72));
            Controls.Add(_hint);
            y += 78;

            // left out of "Launch all", the shortcut and the run at Windows login
            _manual = new TickBox("Only when I launch it myself (not part of Launch all)")
            {
                Bounds = new Rectangle(S(Pad), S(y), S(WinW - Pad * 2), S(24)), BackColor = Theme.Ground,
                Checked = _account.Manual
            };
            Controls.Add(_manual);
            y += 36;

            var cancel = new ActionButton("Cancel") { DialogResult = DialogResult.Cancel, Bounds = new Rectangle(S(WinW - Pad - 96), S(y), S(96), S(30)) };
            var ok = new ActionButton("Save", true) { DialogResult = DialogResult.OK, Bounds = new Rectangle(S(WinW - Pad - 96 - 8 - 96), S(y), S(96), S(30)) };
            ok.Click += OnOk;
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            ClientSize = new Size(S(WinW), S(y + 30 + 18));
            SetMethod(account.Method != LoginMethod.SavedSession);
        }

        private void AddLabel(string text, int y)
        {
            var l = Theme.MakeLabel(text, Theme.Body, Theme.Text);
            l.Bounds = new Rectangle(S(Pad), S(y + 2), S(FieldX - Pad - 6), S(22));
            Controls.Add(l);
        }

        private void AddNote(int y, string text)
        {
            var l = Theme.MakeLabel(text, Theme.Small, Theme.Dim);
            l.Bounds = new Rectangle(S(FieldX), S(y), S(FieldW), S(18));
            Controls.Add(l);
        }

        private TextBox AddField(int y, string text)
        {
            var t = new TextBox { Bounds = new Rectangle(S(FieldX), S(y), S(FieldW), S(26)), Text = text };
            Theme.StyleInput(t);
            Controls.Add(t);
            return t;
        }

        private bool IsTyped { get { return _methodTyped.Selected; } }

        private void SetMethod(bool typed)
        {
            _methodTyped.Selected = typed;
            _methodSaved.Selected = !typed;
            if (typed)
                _hint.Text = "The login window is opened and filled in for you: it clicks \"Switch account\" " +
                             "if the wrong email is shown, enters this email, then the password, and ticks \"Keep me " +
                             "logged in\". You still approve any two-factor prompt on your phone.";
            else
                _hint.Text = "Uses Blizzard's \"Keep me logged in\" token, and only works while Battle.net itself " +
                             "remembers this account. If it doesn't, the sign-in is typed when a password is saved " +
                             "above; with no password the account is skipped.";
        }

        private void OnOk(object sender, EventArgs e)
        {
            string email = _email.Text.Trim();
            bool keepEmail = _emailHidden && email.Length == 0;
            if (email.Length == 0 && !keepEmail)
            {
                MessageBox.Show(this, "Please enter the account email.", AppPaths.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                return;
            }

            bool willHavePassword = _password.Text.Length > 0 || (_hadPassword && !_forgetPw.Checked);
            if (IsTyped && !willHavePassword)
            {
                var r = MessageBox.Show(this,
                    "This account uses a typed login but has no password. " +
                    "It can't be signed in automatically.\n\nSave anyway?",
                    AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) { DialogResult = DialogResult.None; return; }
            }

            _account.Label = _label.Text.Trim();
            if (!keepEmail) _account.Email = email;
            _account.Method = IsTyped ? LoginMethod.TypeEmailPassword : LoginMethod.SavedSession;
            _account.Manual = _manual.Checked;

            // The stored password is only replaced when a new one was typed, or removed when
            // asked. It is never read back, so one that can't be opened here isn't clobbered.
            if (_forgetPw.Checked) _account.EncryptedPassword = string.Empty;
            else if (_password.Text.Length > 0) _account.SetPassword(_password.Text);
            _password.Text = string.Empty;
        }
    }
}
