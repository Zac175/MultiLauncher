using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace MultiLauncher
{
    public enum LoginMethod
    {
        /// <summary>Password-free: reorder Blizzard's remembered-accounts list so this
        /// account is first, then a fresh Battle.net instance auto-signs in with its own
        /// "Keep me logged in" token. Nothing is typed. Only possible while Battle.net keeps
        /// that list: an account it doesn't remember is typed in when its password is saved.</summary>
        SavedSession = 0,

        /// <summary>Older name for a typed login; handled the same as
        /// <see cref="TypeEmailPassword"/>. (Value kept at 1 so old settings still load.)</summary>
        TypePassword = 1,

        /// <summary>The app fills in the login window: switches account if the wrong one is
        /// shown, enters the email, then the password.</summary>
        TypeEmailPassword = 2
    }

    /// <summary>One Battle.net account to launch.</summary>
    public sealed class Account
    {
        private string _emailBlob = string.Empty;   // as stored on disk
        private string _email;                      // opened copy, memory only (null = not opened yet)

        /// <summary>Friendly label shown in the UI and the log (optional). e.g. "Main".</summary>
        public string Label { get; set; }

        /// <summary>The account email / login name, encrypted (DPAPI). This is the only
        /// form of it that is ever written to disk.</summary>
        public string EncryptedEmail
        {
            get { return _emailBlob; }
            set { _emailBlob = value ?? string.Empty; _email = null; }
        }

        /// <summary>Reads the plain &lt;Email&gt; element that older versions wrote, so those
        /// settings still load. It is encrypted the moment it is read and is never written
        /// back (see <see cref="ShouldSerializeLegacyEmail"/>).</summary>
        [XmlElement("Email")]
        public string LegacyEmail
        {
            get { return null; }
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                Email = value;
                HadPlainEmail = true;
            }
        }

        public bool ShouldSerializeLegacyEmail() { return false; }

        /// <summary>True if this account was loaded from a file that still held the email
        /// in the clear (the file gets rewritten straight away).</summary>
        [XmlIgnore]
        public bool HadPlainEmail { get; private set; }

        /// <summary>DPAPI-encrypted password blob. Never stored in plaintext.</summary>
        public string EncryptedPassword { get; set; }

        public LoginMethod Method { get; set; }

        /// <summary>Left out of "Launch all", the desktop shortcut and the run at Windows
        /// login: this account only opens when its own Launch button is pressed. (An account
        /// someone else lends you, an alt you rarely play.) Off unless ticked.</summary>
        public bool Manual { get; set; }

        public Account()
        {
            Label = string.Empty;
            EncryptedPassword = string.Empty;
            Method = LoginMethod.SavedSession;
        }

        /// <summary>The account email / login name. Lives in memory only.</summary>
        [XmlIgnore]
        public string Email
        {
            get
            {
                if (_email == null) _email = Crypto.Decrypt(_emailBlob);
                return _email;
            }
            set
            {
                _email = value ?? string.Empty;
                _emailBlob = Crypto.Encrypt(_email);
            }
        }

        [XmlIgnore]
        public bool HasPassword { get { return !string.IsNullOrEmpty(EncryptedPassword); } }

        /// <summary>True if a password is stored and this Windows user can open it.</summary>
        [XmlIgnore]
        public bool PasswordUsable { get { return HasPassword && Crypto.CanDecrypt(EncryptedPassword); } }

        /// <summary>Store a plaintext password (encrypts immediately).</summary>
        public void SetPassword(string plain)
        {
            EncryptedPassword = Crypto.Encrypt(plain ?? string.Empty);
        }

        /// <summary>The password as a character buffer for typing. The caller wipes it
        /// (Array.Clear) as soon as it has been used. Empty if none / undecryptable.</summary>
        public char[] GetPasswordChars()
        {
            return Crypto.DecryptChars(EncryptedPassword);
        }

        /// <summary>What this account is called in the log: its label, or its position in
        /// the list. Never the email.</summary>
        public string LogName(int index)
        {
            string l = (Label ?? string.Empty).Trim();
            return l.Length > 0 ? "\"" + l + "\"" : "account " + (index + 1);
        }
    }

    /// <summary>One colour the user chose for themselves.</summary>
    public sealed class ColourPick
    {
        [XmlAttribute] public string Key { get; set; }
        [XmlAttribute] public string Value { get; set; }
    }

    /// <summary>All of the app's settings, serialized to config.xml.</summary>
    [XmlRoot("Config")]
    public sealed class AppConfig
    {
        // Root element name the old version wrote.
        private const string LegacyRoot = "BattalionConfig";

        public string BattleNetExe { get; set; }

        [XmlArray("Accounts")]
        [XmlArrayItem("Account")]
        public List<Account> Accounts { get; set; }

        /// <summary>The accounts "Launch all" opens: every one not marked
        /// <see cref="Account.Manual"/>, in list order.</summary>
        public List<Account> AutoAccounts()
        {
            var list = new List<Account>();
            if (Accounts != null) foreach (var a in Accounts) if (a != null && !a.Manual) list.Add(a);
            return list;
        }

        /// <summary>These settings with another set of accounts to open (the same Account
        /// objects, nothing copied): what a launch of only some accounts runs on. It is
        /// never saved. <paramref name="aside"/>: one account opened by hand next to
        /// whatever is running, so open launchers are neither closed nor a reason to skip.</summary>
        public AppConfig For(List<Account> accounts, bool aside)
        {
            var c = (AppConfig)MemberwiseClone();
            c.Accounts = accounts ?? new List<Account>();
            if (aside) { c.CloseExistingFirst = false; c.SkipIfRunning = false; }
            return c;
        }

        /// <summary>Seconds to wait after Windows login before starting (startup runs only).</summary>
        public int InitialDelaySeconds { get; set; }

        /// <summary>Seconds to wait between one launcher opening and the next.</summary>
        public int StaggerSeconds { get; set; }

        /// <summary>For typed logins: the longest to wait for a login page to be ready.</summary>
        public int TypeDelaySeconds { get; set; }

        /// <summary>Close any already-open Battle.net launchers before starting.</summary>
        public bool CloseExistingFirst { get; set; }

        /// <summary>If Battle.net is already running and CloseExistingFirst is off, do nothing.</summary>
        public bool SkipIfRunning { get; set; }

        /// <summary>Put your main account back to the front of the remembered list when done.</summary>
        public bool RestoreOrderWhenDone { get; set; }

        /// <summary>Whether the app is registered to run at Windows login.</summary>
        public bool RunAtStartup { get; set; }

        /// <summary>For typed logins, enter the email/password without bringing the window
        /// to the front, so every account can sign in at once.</summary>
        public bool BackgroundInput { get; set; }

        /// <summary>Show shortened emails ("j***@g***.com") in the settings window.</summary>
        public bool HideEmails { get; set; }

        /// <summary>Light windows instead of dark ones. Dark is the default.</summary>
        public bool LightMode { get; set; }

        /// <summary>The user's own colours, over the dark or the light look: "dark.Ground"
        /// = "#202020". Empty until one is picked on the Look page.</summary>
        [XmlArray("Colours")]
        [XmlArrayItem("Colour")]
        public List<ColourPick> Colours { get; set; }

        /// <summary>Keep, change or (value null) drop the user's own colour under one name.</summary>
        public void SetColour(string key, string value)
        {
            if (Colours == null) Colours = new List<ColourPick>();
            Colours.RemoveAll(c => c == null || c.Key == key);
            if (value != null) Colours.Add(new ColourPick { Key = key, Value = value });
        }

        /// <summary>Ask GitHub for a newer version when the window opens. On unless unticked.</summary>
        public bool CheckUpdates { get; set; }

        /// <summary>Fingerprint of the leftovers from older versions the user chose to keep,
        /// so the clean-up question is not asked again until something new turns up.</summary>
        public string CleanupSkipped { get; set; }

        /// <summary>True if loading changed what should be on disk (a plain email or an
        /// old-format password was found), so the file must be rewritten.</summary>
        [XmlIgnore]
        public bool NeedsSave { get; private set; }

        public AppConfig()
        {
            BattleNetExe = string.Empty;
            Accounts = new List<Account>();
            Colours = new List<ColourPick>();
            InitialDelaySeconds = 10;
            StaggerSeconds = 5;
            TypeDelaySeconds = 20;
            CloseExistingFirst = false;
            SkipIfRunning = true;
            RestoreOrderWhenDone = true;
            RunAtStartup = false;
            CheckUpdates = true;
        }

        // ---- persistence ------------------------------------------------------

        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(AppConfig));
        private static XmlSerializer _legacySerializer;   // only built if an old file is met
        private static XmlSerializer LegacySerializer
        {
            get
            {
                if (_legacySerializer == null)
                    _legacySerializer = new XmlSerializer(typeof(AppConfig), new XmlRootAttribute(LegacyRoot));
                return _legacySerializer;
            }
        }

        /// <summary>Load the settings. The first time this version runs it carries the old
        /// version's settings over (encrypting the emails on the way).</summary>
        public static AppConfig Load()
        {
            return Load(AppPaths.ConfigPath, AppPaths.LegacyConfigPath);
        }

        public static AppConfig Load(string path, string legacyPath)
        {
            if (!File.Exists(path) && legacyPath != null && File.Exists(legacyPath))
            {
                AppConfig old;
                if (TryRead(legacyPath, out old))
                {
                    try { old.SaveTo(path); } catch { }
                    return old;
                }
            }

            AppConfig cfg = LoadFrom(path);
            if (cfg.NeedsSave)
            {
                try { cfg.SaveTo(path); } catch { }
            }
            return cfg;
        }

        public static AppConfig LoadFrom(string path)
        {
            if (File.Exists(path))
            {
                AppConfig cfg;
                if (TryRead(path, out cfg)) return cfg;

                // The file exists but couldn't be parsed. Preserve it (rather than let it be
                // silently overwritten by a later save) so the accounts can be recovered.
                try
                {
                    string bad = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                    File.Copy(path, bad, true);
                }
                catch { }
            }
            return new AppConfig();
        }

        private static bool TryRead(string path, out AppConfig cfg)
        {
            cfg = null;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var xr = XmlReader.Create(fs))
                {
                    xr.MoveToContent();
                    var ser = xr.LocalName == LegacyRoot ? LegacySerializer : Serializer;
                    cfg = (AppConfig)ser.Deserialize(xr);
                }
                if (cfg.Accounts == null) cfg.Accounts = new List<Account>();
                if (cfg.Colours == null) cfg.Colours = new List<ColourPick>();
                cfg.Clamp();
                cfg.Upgrade();
                return true;
            }
            catch
            {
                cfg = null;
                return false;
            }
        }

        /// <summary>Bring anything an older version wrote up to the current form.</summary>
        private void Upgrade()
        {
            foreach (var a in Accounts)
            {
                if (a.HadPlainEmail) NeedsSave = true;
                string up = Crypto.Upgrade(a.EncryptedPassword);
                if (up != null) { a.EncryptedPassword = up; NeedsSave = true; }
            }
        }

        public void Save()
        {
            SaveTo(AppPaths.ConfigPath);
        }

        public void SaveTo(string path)
        {
            Clamp();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            // Write to a temp file then swap it in, so a crash can't leave a half-written file.
            string tmp = path + ".tmp";
            var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
            using (var w = XmlWriter.Create(tmp, settings))
            {
                Serializer.Serialize(w, this);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            NeedsSave = false;
        }

        /// <summary>Keep numeric settings inside sane bounds.</summary>
        public void Clamp()
        {
            InitialDelaySeconds = Bound(InitialDelaySeconds, 0, 600);
            StaggerSeconds = Bound(StaggerSeconds, 2, 300);
            TypeDelaySeconds = Bound(TypeDelaySeconds, 2, 120);
        }

        private static int Bound(int v, int lo, int hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
