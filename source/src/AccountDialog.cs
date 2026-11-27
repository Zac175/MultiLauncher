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
        private CheckBox _showPw;
        private CheckBox _forgetPw;
        private RadioButton _methodSaved;
        private RadioButton _methodTyped;
        private Label _hint;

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
            ClientSize = new Size(444, 368);
            Font = new Font("Segoe UI", 9f);

            int labelX = 16, fieldX = 130, fieldW = 296, y = 18;

            AddLabel("Label (optional):", labelX, y + 3);
            _label = new TextBox { Left = fieldX, Top = y, Width = fieldW, Text = account.Label ?? "" };
            Controls.Add(_label);
            y += 34;

            // With "Hide emails" on, the saved email is not put on screen here either: the box
            // starts empty and leaving it empty keeps the saved one.
            AddLabel(_emailHidden ? "New email:" : "Email:", labelX, y + 3);
            _email = new TextBox { Left = fieldX, Top = y, Width = fieldW, Text = _emailHidden ? "" : (account.Email ?? "") };
            Controls.Add(_email);
            if (_emailHidden)
            {
                y += 24;
                Controls.Add(new Label
                {
                    Left = fieldX, Top = y, Width = fieldW, Height = 18, ForeColor = Color.DimGray,
                    Text = Redact.Mask(account.Email) + " is saved. Leave empty to keep it."
                });
                y += 24;
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + 14);
            }
            else y += 34;

            // A saved password is never loaded back into this window: the box starts empty
            // and only what is typed here now can be shown. Leaving it empty keeps the saved one.
            AddLabel(_hadPassword ? "New password:" : "Password:", labelX, y + 3);
            _password = new TextBox { Left = fieldX, Top = y, Width = fieldW, UseSystemPasswordChar = true };
            Controls.Add(_password);
            y += 30;

            _showPw = new CheckBox { Left = fieldX, Top = y, Width = 130, Text = "Show what I type", Height = 22 };
            _showPw.CheckedChanged += (s, e) => _password.UseSystemPasswordChar = !_showPw.Checked;
            Controls.Add(_showPw);

            _forgetPw = new CheckBox { Left = fieldX + 136, Top = y, Width = fieldW - 136, Text = "Forget the saved one", Height = 22, Visible = _hadPassword };
            _forgetPw.CheckedChanged += (s, e) => { _password.Enabled = !_forgetPw.Checked; if (_forgetPw.Checked) _password.Text = ""; };
            Controls.Add(_forgetPw);
            y += 24;

            Controls.Add(new Label
            {
                Left = fieldX, Top = y, Width = fieldW, Height = 18, ForeColor = Color.DimGray,
                Text = _hadPassword ? "A password is saved. Leave empty to keep it." : "No password is saved for this account."
            });
            y += 34;

            var gb = new GroupBox { Left = labelX, Top = y, Width = 412, Height = 84, Text = "How should this account sign in?" };
            _methodSaved = new RadioButton
            {
                Left = 12, Top = 24, Width = 392, Height = 22,
                Text = "Saved session  -  no password needed (most reliable)"
            };
            _methodTyped = new RadioButton
            {
                Left = 12, Top = 50, Width = 392, Height = 22,
                Text = "Type email && password  -  automatic (clicks Switch account, fills both)"
            };
            _methodSaved.CheckedChanged += (s, e) => UpdateHint();
            _methodTyped.CheckedChanged += (s, e) => UpdateHint();
            gb.Controls.Add(_methodSaved);
            gb.Controls.Add(_methodTyped);
            Controls.Add(gb);
            y += 92;

            _hint = new Label { Left = labelX, Top = y, Width = 412, Height = 52, ForeColor = Color.DimGray };
            Controls.Add(_hint);

            int btnTop = ClientSize.Height - 42;
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 260, Top = btnTop, Width = 80 };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 346, Top = btnTop, Width = 80 };
            ok.Click += OnOk;
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            if (account.Method == LoginMethod.SavedSession) _methodSaved.Checked = true;
            else _methodTyped.Checked = true;
            UpdateHint();

            Theme.Apply(this);
        }

        private void AddLabel(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, Left = x, Top = y, Width = 110, Height = 20 });
        }

        private void UpdateHint()
        {
            if (_methodTyped.Checked)
                _hint.Text = "The login window is opened and filled in for you - it clicks \"Switch account\" " +
                             "if the wrong email is shown, enters this email, then the password, and ticks \"Keep me " +
                             "logged in\". You still approve any two-factor prompt on your phone.";
            else
                _hint.Text = "Uses Blizzard's \"Keep me logged in\" token. Sign this account in once with that box " +
                             "checked; no password is stored or typed. Most reliable for several accounts.";
        }

        private bool IsTyped { get { return _methodTyped.Checked; } }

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
            _account.Method = _methodTyped.Checked ? LoginMethod.TypeEmailPassword : LoginMethod.SavedSession;

            // The stored password is only replaced when a new one was typed, or removed when
            // asked. It is never read back, so one that can't be opened here isn't clobbered.
            if (_forgetPw.Checked) _account.EncryptedPassword = string.Empty;
            else if (_password.Text.Length > 0) _account.SetPassword(_password.Text);
            _password.Text = string.Empty;
        }
    }
}
