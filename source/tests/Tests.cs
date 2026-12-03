using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MultiLauncher;

// Test harness for the app's logic, compiled together with src/*.cs and run with Mono
// (see run.sh). No WinForms; DPAPI is replaced by a stand-in so it runs off Windows.
// Covers the byte-faithful Battle.net.config editing, the settings file (nothing that
// names an account may be readable in it), carrying over the old version's settings,
// the log scrubbing, and the encrypted config copies.
//
//   mono Tests.exe            the quick checks
//   mono Tests.exe --engine   also runs the real launch engine against a fake Battle.net
//                             (about a minute) and checks what it logged
internal static class Tests
{
    static int failures = 0;
    static int checks = 0;

    static void Check(bool cond, string name)
    {
        checks++;
        if (!cond) { failures++; Console.WriteLine("  FAIL: " + name); }
        else Console.WriteLine("  ok:   " + name);
    }

    static void Eq(string a, string b, string name)
    {
        Check(a == b, name + (a == b ? "" : string.Format("  (got=<{0}> want=<{1}>)", a, b)));
    }

    // The update check (Updater): which version a changelog names, when one is newer,
    // which downloaded files are refused, and the hand-over to a downloaded copy.
    // run.sh puts Newer.exe in ML_FIXTURES: a program that says it is this app, 9.9.0.
    // Which way an account is signed in: a saved session only when Battle.net remembers
    // the account; otherwise typed when a password is saved, else skipped.
    static void PlanTests()
    {
        Console.WriteLine("== Sign-in plan ==");
        Check(LaunchEngine.PlanFor(true, true, false) == LaunchEngine.SignInPlan.Saved, "remembered account uses its saved session");
        Check(LaunchEngine.PlanFor(true, true, true) == LaunchEngine.SignInPlan.Saved, "remembered account uses its saved session even with a password saved");
        Check(LaunchEngine.PlanFor(true, false, true) == LaunchEngine.SignInPlan.TypedInstead, "not remembered, password saved: typed instead");
        Check(LaunchEngine.PlanFor(true, false, false) == LaunchEngine.SignInPlan.SkipNotRemembered, "not remembered, no password: skipped");
        Check(LaunchEngine.PlanFor(false, false, true) == LaunchEngine.SignInPlan.Typed, "typed account with a password is typed");
        Check(LaunchEngine.PlanFor(false, false, false) == LaunchEngine.SignInPlan.SkipNoPassword, "typed account without a password is skipped");
    }

    // The user's own colours: saved per look, laid over the look's own, dropped again
    // when put back, and an untouched look is exactly what it always was.
    static void ColourTests()
    {
        Console.WriteLine("== Your own colours ==");
        var none = new System.Collections.Generic.List<ColourPick>();
        Theme.Use(false, none);
        Eq(Theme.ToHex(Theme.Ground), "#1c1c1c", "dark, nothing picked: the background as ever");
        Eq(Theme.ToHex(Theme.Ready), "#80cc80", "dark, nothing picked: the green as ever");
        Eq(Theme.ToHex(Theme.SelWash), "#263626", "dark, nothing picked: the chosen-row wash as ever");
        Eq(Theme.ToHex(Theme.BtnHover), "#373737", "dark, nothing picked: the button under the pointer as ever");
        Check(!Theme.IsOwn("Ready"), "nothing counts as picked");
        Theme.Use(true, none);
        Eq(Theme.ToHex(Theme.Ground), "#f2f2f2", "light, nothing picked: the background as ever");
        Eq(Theme.ToHex(Theme.SelLine), "#3c8a3c", "light, nothing picked: the chosen-row line as ever");

        var cfg = new AppConfig();
        Check(cfg.Colours != null && cfg.Colours.Count == 0, "new settings have no picked colours");
        cfg.SetColour("dark.Ready", "#3366ff");
        cfg.SetColour("dark.Ground", "#101418");
        cfg.SetColour("light.Title", "#aa0000");
        cfg.SetColour("dark.Ready", "#2255ee");
        Check(cfg.Colours.Count == 3, "picking the same colour again replaces it");

        Theme.Use(false, cfg.Colours);
        Eq(Theme.ToHex(Theme.Ready), "#2255ee", "dark: the picked green replacement is in use");
        Eq(Theme.ToHex(Theme.Ground), "#101418", "dark: the picked background is in use");
        Eq(Theme.ToHex(Theme.Title), "#ffd100", "dark: a colour picked for light is not used");
        Check(Theme.IsOwn("Ready") && !Theme.IsOwn("Title"), "dark: knows which ones are picked");
        Eq(Theme.ToHex(Theme.Stock("Ready")), "#80cc80", "the look's own colour is still known");
        Eq(Theme.ToHex(Theme.ReadyInk), "#ffffff", "writing on a dark main button turns white");
        Check(Theme.SelWash != Color.FromArgb(0x26, 0x36, 0x26), "the chosen-row wash follows the picked colour");
        Eq(Theme.PickKey("Ready"), "dark.Ready", "saved under the look's name");
        Theme.Use(true, cfg.Colours);
        Eq(Theme.ToHex(Theme.Title), "#aa0000", "light: its own picked colour is in use");
        Eq(Theme.ToHex(Theme.Ready), "#2e7d32", "light: a colour picked for dark is not used");
        Eq(Theme.PickKey("Ready"), "light.Ready", "light saves under its own name");

        string dir = Path.Combine(Path.GetTempPath(), "ml-colours-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "config.xml");
            cfg.SaveTo(path);
            var back = AppConfig.LoadFrom(path);
            Check(back.Colours.Count == 3, "picked colours come back from the file");
            Theme.Use(false, back.Colours);
            Eq(Theme.ToHex(Theme.Ready), "#2255ee", "...with their values");
            back.SetColour("dark.Ready", null);
            back.SetColour("dark.Ground", null);
            Check(back.Colours.Count == 1, "putting a colour back drops it");
            Theme.Use(false, back.Colours);
            Eq(Theme.ToHex(Theme.Ready), "#80cc80", "...and the look's own is in use again");
            Eq(Theme.ToHex(Theme.SelWash), "#263626", "...the wash too");

            File.WriteAllText(path, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Config>\n  <StaggerSeconds>7</StaggerSeconds>\n</Config>\n");
            var older = AppConfig.LoadFrom(path);
            Check(older.Colours != null && older.Colours.Count == 0 && older.StaggerSeconds == 7, "a settings file from before colours loads with none picked");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        var junk = new System.Collections.Generic.List<ColourPick>
        {
            new ColourPick { Key = "dark.Ready", Value = "green" },
            new ColourPick { Key = "dark.Nothing", Value = "#123456" },
            new ColourPick { Key = null, Value = "#123456" },
            null
        };
        Theme.Use(false, junk);
        Eq(Theme.ToHex(Theme.Ready), "#80cc80", "a value that is not a colour is ignored");
        Color c;
        Check(Theme.TryParse("#A0b1C2", out c) && c == Color.FromArgb(0xa0, 0xb1, 0xc2), "a colour code reads with or without capitals");
        Check(Theme.TryParse("a0b1c2", out c), "...and without the #");
        Check(!Theme.TryParse("#abc", out c) && !Theme.TryParse("", out c) && !Theme.TryParse(null, out c) && !Theme.TryParse("#gggggg", out c), "short, empty or wrong codes are refused");
        float h, s, v;
        ColourField.ToHsv(Color.FromArgb(0x80, 0xcc, 0x80), out h, out s, out v);
        Check(ColourField.FromHsv(h, s, v) == Color.FromArgb(0x80, 0xcc, 0x80), "the picker gives back the colour it was shown");
        ColourField.ToHsv(Color.FromArgb(0, 0, 0), out h, out s, out v);
        Check(ColourField.FromHsv(h, s, v) == Color.FromArgb(0, 0, 0), "...black too");
        Check(ColourField.FromHsv(0f, 1f, 1f) == Color.FromArgb(255, 0, 0) && ColourField.FromHsv(240f, 1f, 1f) == Color.FromArgb(0, 0, 255), "the strip's colours are the right ones");
        Theme.Use(false, null);
    }

    // An account marked "by hand" is left out of Launch all (and the shortcut and the run
    // at Windows login), keeps its place in the list, and is saved with its mark.
    static void ManualTests()
    {
        Console.WriteLine("== Accounts opened by hand only ==");
        var cfg = new AppConfig();
        cfg.CloseExistingFirst = true; cfg.SkipIfRunning = true;
        var a = new Account { Label = "A", Email = "a@example.com" };
        var b = new Account { Label = "B", Email = "b@example.com", Manual = true };
        var c = new Account { Label = "C", Email = "c@example.com" };
        cfg.Accounts.Add(a); cfg.Accounts.Add(b); cfg.Accounts.Add(c);
        Check(!a.Manual, "an account is not by hand unless marked");
        var auto = cfg.AutoAccounts();
        Check(auto.Count == 2 && auto[0] == a && auto[1] == c, "Launch all gets the others, in list order");

        var all = cfg.For(auto, false);
        Check(all != cfg && all.Accounts.Count == 2 && cfg.Accounts.Count == 3, "the run's settings have their own list; the saved list is untouched");
        Check(all.CloseExistingFirst && all.SkipIfRunning, "a Launch all keeps the close and skip settings");
        Check(all.BattleNetExe == cfg.BattleNetExe && all.StaggerSeconds == cfg.StaggerSeconds, "...and every other setting");

        var one = cfg.For(new List<Account> { b }, true);
        Check(one.Accounts.Count == 1 && one.Accounts[0] == b, "one account by hand: just that one");
        Check(!one.CloseExistingFirst && !one.SkipIfRunning, "...next to what is open: nothing is closed, open launchers are no reason to skip");
        Check(cfg.CloseExistingFirst && cfg.SkipIfRunning, "...and the saved settings are not changed by it");

        string path = Path.Combine(Path.GetTempPath(), "ml-manual-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            cfg.SaveTo(path);
            string xml = File.ReadAllText(path);
            Check(xml.Contains("<Manual>true</Manual>"), "the mark is saved");
            var back = AppConfig.LoadFrom(path);
            Check(back.Accounts.Count == 3 && !back.Accounts[0].Manual && back.Accounts[1].Manual && !back.Accounts[2].Manual, "...and read back on the right account");
            // settings from before the mark existed
            File.WriteAllText(path, xml.Replace("<Manual>true</Manual>", "").Replace("<Manual>false</Manual>", ""));
            var old = AppConfig.LoadFrom(path);
            Check(old.Accounts.Count == 3 && old.AutoAccounts().Count == 3, "settings saved before this existed: every account is part of Launch all");
        }
        finally { try { File.Delete(path); } catch { } }

        var none = new AppConfig();
        none.Accounts.Add(new Account { Label = "Only", Email = "o@example.com", Manual = true });
        Check(none.AutoAccounts().Count == 0, "every account by hand: Launch all has nothing to open");
    }

    static void RunningTests()
    {
        Console.WriteLine("== Minimize and close an account's Battle.net window ==");
        string dir = Path.Combine(Path.GetTempPath(), "ml-running-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        // a make-believe machine: processes (number -> start time), their windows, which are minimized
        var procs = new Dictionary<int, long>();
        var wins = new Dictionary<int, IntPtr>();
        var down = new HashSet<IntPtr>();
        var asked = new List<int>(); var killed = new List<int>(); var later = new List<Action>(); var waits = new List<int>();
        bool closesWhenAsked = true;
        Running.FilePath = Path.Combine(dir, "running.xml");
        Running.StartOf = pid => procs.ContainsKey(pid) ? procs[pid] : 0;
        Running.WindowOf = pid => wins.ContainsKey(pid) && procs.ContainsKey(pid) ? wins[pid] : IntPtr.Zero;
        Running.Windowed = () => { var l = new List<int>(); foreach (var kv in wins) if (procs.ContainsKey(kv.Key) && kv.Value != IntPtr.Zero) l.Add(kv.Key); l.Sort(); return l; };
        Running.IsMinimized = w => down.Contains(w);
        Running.MinimizeWindow = w => down.Add(w);
        Running.RestoreWindow = w => down.Remove(w);
        Running.AskToClose = pid => { asked.Add(pid); if (!wins.ContainsKey(pid) || wins[pid] == IntPtr.Zero) return false; if (closesWhenAsked) procs.Remove(pid); return true; };
        Running.Kill = pid => { killed.Add(pid); procs.Remove(pid); };
        Running.Later = (ms, what) => { waits.Add(ms); later.Add(what); };
        Running.Reset();
        try
        {
            var a = new Account { Label = "A", Email = "a@example.com" };
            var b = new Account { Label = "B", Email = "b@example.com" };
            var c = new Account { Label = "C", Email = "c@example.com" };
            Check(Running.PidOf(a) == 0 && Running.StateOf(a) == RunState.None, "nothing noted: no window is known");
            Check(!Running.Toggle(a) && !Running.Close(a), "...and there is nothing to minimize or close");
            Check(!File.Exists(Running.FilePath), "...and no file is written");

            procs[100] = 5000; wins[100] = new IntPtr(1);
            procs[200] = 6000; wins[200] = new IntPtr(2);
            Running.Note(a, 100);
            Running.Note(b, 200);
            Running.Note(c, 999);       // no such process
            Check(Running.PidOf(a) == 100 && Running.PidOf(b) == 200, "the engine's notes are kept");
            Check(Running.PidOf(c) == 0, "a process that is not there is not noted");
            Check(Running.StateOf(a) == RunState.Open, "its window is open");
            string xml = File.ReadAllText(Running.FilePath);
            Check(!xml.Contains("example.com"), "the file holds no readable email");
            Check(xml.Contains("<Pid>100</Pid>"), "...it holds the process");

            Running.Reset();            // the app closed and was opened again
            Check(Running.PidOf(a) == 100 && Running.PidOf(b) == 200, "the notes are still there after the app is opened again");
            Check(Running.PidOf(new Account { Email = "A@Example.com " }) == 100, "the same email in other capitals is the same account");

            Check(Running.Toggle(a) && down.Contains(new IntPtr(1)), "minimize: its window goes down");
            Check(Running.StateOf(a) == RunState.Minimized && Running.StateOf(b) == RunState.Open, "...only its own");
            Check(Running.Toggle(a) && !down.Contains(new IntPtr(1)), "again: it comes back");

            // closed to the tray: no window
            wins[200] = IntPtr.Zero;
            Check(Running.StateOf(b) == RunState.Hidden && !Running.Toggle(b), "no window (in the tray): nothing to minimize");
            wins[200] = new IntPtr(2);

            // the process is gone, and its number is used again by something that started later
            procs[100] = 7777;
            Check(Running.PidOf(a) == 0, "the same number with another start time is not this account's window");
            Running.Reset();
            Check(Running.PidOf(a) == 0 && Running.PidOf(b) == 200, "...and the note is gone from the file; the other stays");

            // noting an account again replaces its note; a process belongs to one account
            procs[300] = 8000; wins[300] = new IntPtr(3);
            Running.Note(a, 300);
            Running.Note(b, 300);
            Check(Running.PidOf(b) == 300 && Running.PidOf(a) == 0, "a process is noted for one account only: the last one told");
            Running.Note(a, 100);
            Check(Running.PidOf(a) == 100, "an account noted again has its new window");

            // close: asked first; ended only if still there after the wait
            asked.Clear(); killed.Clear(); later.Clear(); waits.Clear();
            Check(Running.Close(a), "close: there is a window to close");
            Check(asked.Count == 1 && asked[0] == 100 && killed.Count == 0, "it is asked to close, nothing is ended yet");
            Check(waits.Count == 1 && waits[0] == Running.GraceMs, "the wait is the few seconds");
            later[0]();
            Check(killed.Count == 0, "it closed by itself: nothing is ended");
            Check(Running.PidOf(a) == 0, "...and its row has no window any more");

            closesWhenAsked = false;    // Battle.net set to hide in the tray instead of closing
            asked.Clear(); killed.Clear(); later.Clear(); waits.Clear();
            Check(Running.Close(b), "close, on a Battle.net that only hides");
            Check(procs.ContainsKey(300) && killed.Count == 0, "still there right after asking");
            later[0]();
            Check(killed.Count == 1 && killed[0] == 300, "still there after the wait: its process is ended");

            // the number was given to something else during the wait: left alone
            procs[400] = 9000; wins[400] = new IntPtr(4);
            Running.Note(c, 400);
            asked.Clear(); killed.Clear(); later.Clear();
            Running.Close(c);
            procs[400] = 9999;
            later[0]();
            Check(killed.Count == 0, "a process that is no longer the same one is never ended");
            procs.Remove(400); wins.Remove(400);

            // all at once (whoever opened them)
            procs.Clear(); wins.Clear(); down.Clear();
            procs[1] = 11; wins[1] = new IntPtr(11);
            procs[2] = 22; wins[2] = new IntPtr(22);
            procs[3] = 33; wins[3] = IntPtr.Zero;   // a helper with no window
            Check(Running.OpenCount() == 2, "two Battle.net windows are open");
            down.Add(new IntPtr(11));
            Check(!Running.AllMinimized(), "one is still up: not all minimized");
            Check(Running.ToggleAll() == 2 && down.Count == 2, "minimize all: the one still up goes down, the other stays down");
            Check(Running.AllMinimized(), "now they all are");
            Check(Running.ToggleAll() == 2 && down.Count == 0, "all down already: they all come back");
            closesWhenAsked = true;
            asked.Clear(); killed.Clear(); later.Clear();
            Check(Running.CloseAll() == 2 && asked.Count == 2, "close all: both are asked");
            later[0]();
            Check(killed.Count == 0 && procs.ContainsKey(3), "they closed by themselves; the one without a window was not touched");
            Check(Running.OpenCount() == 0 && Running.CloseAll() == 0, "nothing open: nothing to close");
        }
        finally
        {
            Running.FilePath = null; Running.Reset();
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static void UpdateTests()
    {
        Console.WriteLine("== Updater: versions ==");
        Eq(Updater.Show(Updater.Parse("1.2")), "1.2.0", "1.2 is a version");
        Eq(Updater.Show(Updater.Parse("v1.2.3")), "1.2.3", "a leading v is allowed");
        Eq(Updater.Show(Updater.Parse("1.2.3.4")), "1.2.3.4", "four parts");
        Check(Updater.Parse("1") == null && Updater.Parse("") == null && Updater.Parse(null) == null
            && Updater.Parse("1.2beta") == null && Updater.Parse("<html>") == null, "anything else is not a version");
        Eq(Updater.Show(Updater.Current), AppPaths.Version, "this build knows its own version");

        Console.WriteLine("== Updater: the changelog's first heading ==");
        Eq(Updater.Show(Updater.LatestIn("# MultiLauncher 1.4.0: Update check\n2026-12-01\n\n## Added\n- x\n\n# MultiLauncher 1.0.0: First release\n")), "1.4.0", "the top heading names the newest");
        Eq(Updater.Show(Updater.LatestIn("\r\n\r\n# MultiLauncher 2.0: Big\r\n")), "2.0.0", "blank lines and Windows line ends before it");
        Check(Updater.LatestIn("# Something else 9.9.9\n# MultiLauncher 1.4.0\n") == null, "a first heading that is not this app's: no version (a later one is not trusted)");
        Check(Updater.LatestIn("<!DOCTYPE html><html>404</html>") == null, "an error page: no version");
        Check(Updater.LatestIn("") == null && Updater.LatestIn(null) == null, "nothing: no version");
        Check(Updater.LatestIn("# MultiLauncherPro 3.0.0\n") == null, "another program whose name starts the same: no version");

        Console.WriteLine("== Updater: newer or not ==");
        var same = new Updater.Info { Latest = Updater.Current };
        var older = new Updater.Info { Latest = new Version(0, 9, 0, 0) };
        var newer = new Updater.Info { Latest = new Version(Updater.Current.Major, Updater.Current.Minor + 1, 0, 0) };
        var failed = new Updater.Info { Latest = new Version(99, 0, 0, 0), Error = "no network" };
        Check(!same.Newer, "the same version is not an update");
        Check(!older.Newer, "an older one is not");
        Check(newer.Newer, "a newer one is");
        Check(!failed.Newer, "a failed check never is");
        Check(!new Updater.Info().Newer, "no answer never is");
        Check(Updater.ChangelogUrl.StartsWith("https://raw.githubusercontent.com/Zac175/MultiLauncher/") && Updater.ExeUrl.StartsWith("https://raw.githubusercontent.com/Zac175/MultiLauncher/"), "both addresses are https and this app's own page");

        string fix = Environment.GetEnvironmentVariable("ML_FIXTURES");
        string newerExe = fix == null ? null : Path.Combine(fix, "Newer.exe");
        if (newerExe == null || !File.Exists(newerExe)) { Console.WriteLine("  (no fixtures: the file checks are skipped)"); return; }

        Console.WriteLine("== Updater: what a downloaded file must be ==");
        string dir = Path.Combine(fix, "upd");
        Directory.CreateDirectory(dir);
        Eq(Updater.WhyNot(newerExe, new Version(9, 9, 0, 0)), "", "this app, newer, the version announced: accepted");
        Check(Updater.WhyNot(newerExe, new Version(9, 9, 1, 0)).Contains("older than"), "older than what was announced: refused");
        Check(Updater.WhyNot(Path.Combine(fix, "MultiLauncher.exe"), null).Contains("not newer"), "this very version again: refused");
        Check(Updater.WhyNot(Path.Combine(fix, "Battalion.exe"), null).Length > 0, "another program: refused");
        string tiny = Path.Combine(dir, "tiny.exe");
        File.WriteAllText(tiny, "<html>Not Found</html>");
        Check(Updater.WhyNot(tiny, null).Contains("too small"), "an error page saved as the exe: refused");
        Check(Updater.WhyNot(Path.Combine(dir, "missing.exe"), null).Length > 0, "no file: refused");

        Console.WriteLine("== Updater: the hand-over ==");
        string other = Path.Combine(dir, "Other.exe");
        File.Copy(Path.Combine(fix, "Battalion.exe"), other, true);
        byte[] before = File.ReadAllBytes(other);
        Eq(Updater.TakeOver(other, 0, newerExe).ToString(), "2", "it never takes the place of another program");
        Check(File.ReadAllBytes(other).Length == before.Length, "...which is left as it was");
        string target = Path.Combine(dir, "MultiLauncher.exe");
        File.Copy(Path.Combine(fix, "MultiLauncher.exe"), target, true);
        Updater.TakeOver(target, 0, newerExe);
        Check(File.ReadAllBytes(target).Length == File.ReadAllBytes(newerExe).Length, "over this app's own exe: the new copy is in its place");
        Eq(Updater.WhyNot(target, null), "", "...and it is the newer version");
        string fresh = Path.Combine(dir, "Fresh.exe");
        Updater.TakeOver(fresh, 999999, newerExe);
        Check(File.Exists(fresh), "a process that is already gone does not hold it up");
    }

    // A realistic-looking Battle.net.config (indented JSON, extra keys, a decoy key).
    const string Sample =
"{\n" +
"    \"Client\": {\n" +
"        \"Install\": { \"Path\": \"C:\\\\ProgramData\\\\Battle.net\" },\n" +
"        \"SavedAccountNames\": \"alice@example.com,bob@example.com,carol@example.com\",\n" +
"        \"SavedAccountNamesBackup\": \"decoy@example.com\",\n" +
"        \"AllowMultipleInstances\": \"true\",\n" +
"        \"Sound\": { \"Enabled\": \"true\" }\n" +
"    },\n" +
"    \"User\": { \"Region\": \"US\" }\n" +
"}\n";

    // Everything in Sample except the SavedAccountNames *value*, so we can prove
    // an edit touched nothing else.
    static string Skeleton(string text)
    {
        var rx = new System.Text.RegularExpressions.Regex("(\"SavedAccountNames\"\\s*:\\s*\")((?:[^\"\\\\]|\\\\.)*)(\")");
        return rx.Replace(text, m => m.Groups[1].Value + "<<>>" + m.Groups[3].Value, 1);
    }

    // Stand-in for DPAPI: reversible, tied to the entropy (a blob made with one entropy
    // can't be opened with another), and the output never contains the input.
    sealed class FakeProtector : IProtector
    {
        static byte[] Key(byte[] entropy)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return sha.ComputeHash(entropy);
        }
        public byte[] Protect(byte[] data, byte[] entropy)
        {
            byte[] k = Key(entropy);
            var o = new byte[data.Length + 4];
            Array.Copy(k, 0, o, 0, 4);
            for (int i = 0; i < data.Length; i++) o[i + 4] = (byte)(data[i] ^ k[4 + (i % 28)] ^ 0xA5);
            return o;
        }
        public byte[] Unprotect(byte[] data, byte[] entropy)
        {
            byte[] k = Key(entropy);
            if (data.Length < 4) throw new System.Security.Cryptography.CryptographicException("bad blob");
            for (int i = 0; i < 4; i++)
                if (data[i] != k[i]) throw new System.Security.Cryptography.CryptographicException("wrong key");
            var o = new byte[data.Length - 4];
            for (int i = 0; i < o.Length; i++) o[i] = (byte)(data[i + 4] ^ k[4 + (i % 28)] ^ 0xA5);
            return o;
        }
    }

    // A password blob exactly as the old version wrote it.
    static string LegacyBlob(string plain)
    {
        return Convert.ToBase64String(Crypto.Protector.Protect(
            Encoding.UTF8.GetBytes(plain), Encoding.UTF8.GetBytes("Battalion::bnet-multilaunch::v1")));
    }

    static string TempDir(string tag)
    {
        string d = Path.Combine(Path.GetTempPath(), "ml_" + tag + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    static void Main(string[] args)
    {
        Crypto.Protector = new FakeProtector();

        PlanTests();
        ManualTests();
        RunningTests();
        ColourTests();
        UpdateTests();
        // --net: the two real requests (needs the internet; not part of a normal run)
        if (Array.IndexOf(args, "--net") >= 0)
        {
            Console.WriteLine("== Updater: against the real page ==");
            var live = Updater.Check();
            Check(live.Error.Length == 0 && live.Latest != null, "the page answers with a version: " + (live.Latest != null ? Updater.Show(live.Latest) : live.Error));
            string got;
            string why = Updater.Download(live.Latest, out got);
            Console.WriteLine("  download says: " + (why.Length == 0 ? "accepted -> " + got : why));
            Check(why.Length == 0 ? (got != null && File.Exists(got)) : why.Contains("not newer"), "the program downloads, and is accepted only when it is newer than this build");
            if (got != null && File.Exists(got)) File.Delete(got);
            Check(!File.Exists(Path.Combine(Path.GetDirectoryName(AppPaths.ExePath), AppPaths.AppName + "-update.tmp")), "no half-downloaded file is left behind");
        }

        Console.WriteLine("== BattleNet.GetSavedAccounts ==");
        var list = BattleNet.GetSavedAccounts(Sample);
        Check(list != null && list.Count == 3, "parsed 3 accounts");
        Eq(list[0], "alice@example.com", "first is alice");
        Eq(list[2], "carol@example.com", "third is carol");

        Console.WriteLine("== SetFirstAccount (found) ==");
        var cfg = new BattleNet.RawConfig { Text = Sample, HasBom = false };
        string skelBefore = Skeleton(cfg.Text);
        bool found = BattleNet.SetFirstAccount(cfg, "bob@example.com");
        Check(found, "bob found");
        var after = BattleNet.GetSavedAccounts(cfg.Text);
        Eq(string.Join(",", after.ToArray()), "bob@example.com,alice@example.com,carol@example.com", "bob moved to front, order preserved");
        Eq(Skeleton(cfg.Text), skelBefore, "only SavedAccountNames value changed (rest byte-identical)");
        // decoy + multi-instance keys untouched
        Check(cfg.Text.Contains("\"SavedAccountNamesBackup\": \"decoy@example.com\""), "decoy key intact");
        Check(cfg.Text.Contains("\"AllowMultipleInstances\": \"true\""), "multi-instance key intact");

        Console.WriteLine("== SetFirstAccount (case-insensitive) ==");
        var cfg2 = new BattleNet.RawConfig { Text = Sample, HasBom = false };
        Check(BattleNet.SetFirstAccount(cfg2, "CAROL@example.com"), "carol found case-insensitively");
        Eq(BattleNet.GetSavedAccounts(cfg2.Text)[0], "carol@example.com", "carol now first (original casing kept)");

        Console.WriteLine("== SetFirstAccount (not found) ==");
        var cfg3 = new BattleNet.RawConfig { Text = Sample, HasBom = false };
        bool nf = BattleNet.SetFirstAccount(cfg3, "nobody@example.com");
        Check(!nf, "unknown account returns false");
        Eq(cfg3.Text, Sample, "text unchanged when account not found");

        Console.WriteLine("== Blank then restore (round-trip) ==");
        var cfg4 = new BattleNet.RawConfig { Text = Sample, HasBom = false };
        Check(BattleNet.SetSavedAccounts(cfg4, new string[0]), "blanking succeeds");
        var blanked = BattleNet.GetSavedAccounts(cfg4.Text);
        Check(blanked != null && blanked.Count == 0, "blanked list is empty (not null)");
        Check(BattleNet.SetSavedAccounts(cfg4, list), "restore list");
        Eq(BattleNet.GetSavedAccounts(cfg4.Text)[0], "alice@example.com", "restored original order");
        Eq(Skeleton(cfg4.Text), Skeleton(Sample), "round-trip left rest of file identical");

        Console.WriteLine("== Key absent ==");
        string noKey = "{ \"Client\": { \"Sound\": { \"Enabled\": \"true\" } } }";
        Check(BattleNet.GetSavedAccounts(noKey) == null, "absent key -> null");
        var cfg5 = new BattleNet.RawConfig { Text = noKey, HasBom = false };
        Check(!BattleNet.SetSavedAccounts(cfg5, new[] { "x@y.com" }), "SetSavedAccounts on absent key -> false");
        Check(!BattleNet.SetFirstAccount(cfg5, "x@y.com"), "SetFirstAccount on absent key -> false");

        Console.WriteLine("== DetectMultipleInstances ==");
        Check(BattleNet.DetectMultipleInstances(Sample) == true, "detects enabled");
        Check(BattleNet.DetectMultipleInstances(Sample.Replace("\"AllowMultipleInstances\": \"true\"", "\"AllowMultipleInstances\": \"false\"")) == false, "detects disabled");
        Check(BattleNet.DetectMultipleInstances(noKey) == null, "absent -> null");

        Console.WriteLine("== JSON escaping robustness ==");
        var cfg6 = new BattleNet.RawConfig { Text = Sample, HasBom = false };
        // an odd value containing a quote and backslash must survive a set->get round trip
        BattleNet.SetSavedAccounts(cfg6, new[] { "we\\ird\"name@x.com", "b@x.com" });
        var odd = BattleNet.GetSavedAccounts(cfg6.Text);
        Eq(odd[0], "we\\ird\"name@x.com", "escaped value round-trips");
        Eq(odd[1], "b@x.com", "second value intact");

        Console.WriteLine("== BOM preservation via file I/O ==");
        string tmp = Path.GetTempFileName();
        byte[] withBom = Encoding.UTF8.GetPreamble();
        var full = new List<byte>(withBom);
        full.AddRange(new UTF8Encoding(false).GetBytes(Sample));
        File.WriteAllBytes(tmp, full.ToArray());
        var read = BattleNet.ReadConfig(tmp);
        Check(read.HasBom, "BOM detected on read");
        BattleNet.SetFirstAccount(read, "bob@example.com");
        BattleNet.WriteConfig(tmp, read);
        byte[] back = File.ReadAllBytes(tmp);
        Check(back.Length >= 3 && back[0] == 0xEF && back[1] == 0xBB && back[2] == 0xBF, "BOM preserved on write");
        Eq(BattleNet.GetSavedAccounts(new UTF8Encoding(false).GetString(back))[0], "bob@example.com", "value written correctly with BOM");
        File.Delete(tmp);

        Console.WriteLine("== No-BOM stays no-BOM ==");
        string tmp2 = Path.GetTempFileName();
        File.WriteAllBytes(tmp2, new UTF8Encoding(false).GetBytes(Sample));
        var read2 = BattleNet.ReadConfig(tmp2);
        Check(!read2.HasBom, "no BOM detected");
        BattleNet.WriteConfig(tmp2, read2);
        byte[] back2 = File.ReadAllBytes(tmp2);
        Check(!(back2.Length >= 3 && back2[0] == 0xEF && back2[1] == 0xBB && back2[2] == 0xBF), "no BOM added");
        File.Delete(tmp2);

        Console.WriteLine("== Config XML round-trip ==");
        var c = new AppConfig();
        c.BattleNetExe = "C:\\Program Files (x86)\\Battle.net\\Battle.net.exe";
        c.Accounts.Add(new Account { Label = "Main", Email = "alice@example.com", Method = LoginMethod.SavedSession, EncryptedPassword = "" });
        c.Accounts.Add(new Account { Label = "Alt", Email = "bob@example.com", Method = LoginMethod.TypePassword, EncryptedPassword = "QUJD" });
        c.Accounts.Add(new Account { Label = "Third", Email = "carol@example.com", Method = LoginMethod.TypeEmailPassword, EncryptedPassword = "" });
        c.StaggerSeconds = 30; c.InitialDelaySeconds = 15; c.TypeDelaySeconds = 8;
        c.CloseExistingFirst = true; c.RunAtStartup = true;
        string cfgTmp = Path.GetTempFileName();
        c.SaveTo(cfgTmp);
        var loaded = AppConfig.LoadFrom(cfgTmp);
        Check(loaded.Accounts.Count == 3, "3 accounts round-tripped");
        Eq(loaded.Accounts[0].Email, "alice@example.com", "account0 email");
        Check(loaded.Accounts[1].Method == LoginMethod.TypePassword, "account1 method = TypePassword");
        Check(loaded.Accounts[2].Method == LoginMethod.TypeEmailPassword, "account2 method = TypeEmailPassword");
        Eq(loaded.Accounts[1].EncryptedPassword, "QUJD", "encrypted blob round-trips verbatim");
        Check(loaded.StaggerSeconds == 30 && loaded.InitialDelaySeconds == 15, "timing round-trips");
        Check(loaded.CloseExistingFirst && loaded.RunAtStartup, "bools round-trip");
        File.Delete(cfgTmp);

        Console.WriteLine("== Clamp bounds ==");
        var cc = new AppConfig();
        cc.StaggerSeconds = 1; cc.InitialDelaySeconds = 99999; cc.TypeDelaySeconds = 0;
        cc.Clamp();
        Check(cc.StaggerSeconds == 2, "stagger clamped up to 2");
        Check(cc.InitialDelaySeconds == 600, "initial delay clamped to 600");
        Check(cc.TypeDelaySeconds == 2, "type delay clamped up to 2");

        Console.WriteLine("== Corrupt config is preserved, not silently lost ==");
        string badDir = TempDir("bad");
        string badCfg = Path.Combine(badDir, "config.xml");
        File.WriteAllText(badCfg, "<<< this is not valid xml >>>");
        var recovered = AppConfig.LoadFrom(badCfg);
        Check(recovered.Accounts.Count == 0, "unparseable config -> empty config (no crash)");
        var backups = Directory.GetFiles(badDir, "config.xml.corrupt-*.bak");
        Check(backups.Length == 1, "corrupt config was backed up, not destroyed");
        try { Directory.Delete(badDir, true); } catch { }

        Console.WriteLine("== Atomic write leaves no temp file behind ==");
        string awPath = Path.GetTempFileName();
        File.WriteAllText(awPath, Sample);
        var aw = BattleNet.ReadConfig(awPath);
        BattleNet.SetFirstAccount(aw, "carol@example.com");
        BattleNet.WriteConfig(awPath, aw);
        Check(!File.Exists(awPath + BattleNet.TempSuffix), "no leftover temp file after write");
        Eq(BattleNet.GetSavedAccounts(File.ReadAllText(awPath))[0], "carol@example.com", "atomic write applied the change");
        File.Delete(awPath);

        SecurityTests();
        CleanupTests();
        NoListTest();
        if (Array.IndexOf(args, "--engine") >= 0) EngineTest();

        Console.WriteLine();
        Console.WriteLine(string.Format("{0} checks, {1} failure(s).", checks, failures));
        Environment.Exit(failures == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------------------------
    // Nothing that names an account may be readable on disk.
    // ---------------------------------------------------------------------------------
    static void SecurityTests()
    {
        Console.WriteLine("== Settings file holds no readable email or password ==");
        string dir = TempDir("sec");
        string path = Path.Combine(dir, "config.xml");
        var c = new AppConfig();
        c.Accounts.Add(new Account { Label = "Main", Email = "alice@example.com", Method = LoginMethod.SavedSession });
        var typed = new Account { Label = "", Email = "Bob.Smith+wow@mail.example.org", Method = LoginMethod.TypeEmailPassword };
        typed.SetPassword("hunter2!Pw");
        c.Accounts.Add(typed);
        c.Accounts.Add(new Account { Label = "Phone login", Email = "+15551234567", Method = LoginMethod.SavedSession });
        c.SaveTo(path);
        string text = File.ReadAllText(path);
        Check(text.IndexOf("alice", StringComparison.OrdinalIgnoreCase) < 0, "no 'alice' in the file");
        Check(text.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "no email domain in the file");
        Check(text.IndexOf("Bob.Smith", StringComparison.OrdinalIgnoreCase) < 0, "no second email in the file");
        Check(text.IndexOf("5551234567", StringComparison.Ordinal) < 0, "no phone login in the file");
        Check(text.IndexOf("hunter2", StringComparison.Ordinal) < 0, "no password in the file");
        Check(text.IndexOf('@') < 0, "no '@' anywhere in the file");
        Check(text.Contains("<EncryptedEmail>v2:"), "email stored as an encrypted blob");
        Check(text.Contains("<EncryptedPassword>v2:"), "password stored as an encrypted blob");
        Check(!text.Contains("<Email>") && !text.Contains("<LegacyEmail>"), "no plain <Email> element written");
        Check(text.Contains("<Config"), "root element is <Config>");

        var back = AppConfig.LoadFrom(path);
        Check(back.Accounts.Count == 3, "3 accounts read back");
        Eq(back.Accounts[0].Email, "alice@example.com", "email 1 reads back");
        Eq(back.Accounts[1].Email, "Bob.Smith+wow@mail.example.org", "email 2 reads back");
        Eq(back.Accounts[2].Email, "+15551234567", "phone login reads back");
        Eq(new string(back.Accounts[1].GetPasswordChars()), "hunter2!Pw", "password reads back");
        Check(back.Accounts[1].PasswordUsable && !back.Accounts[0].PasswordUsable, "PasswordUsable is right");
        Check(!back.NeedsSave, "a current file needs no rewrite");

        Console.WriteLine("== Old version's settings are carried over and encrypted ==");
        string oldDir = TempDir("old"), newDir = TempDir("new");
        string oldPath = Path.Combine(oldDir, "config.xml"), newPath = Path.Combine(newDir, "config.xml");
        string legacyXml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<BattalionConfig xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">\n" +
            "  <BattleNetExe>C:\\Program Files (x86)\\Battle.net\\Battle.net.exe</BattleNetExe>\n" +
            "  <Accounts>\n" +
            "    <Account>\n      <Label>Main</Label>\n      <Email>alice@example.com</Email>\n      <EncryptedPassword />\n      <Method>SavedSession</Method>\n    </Account>\n" +
            "    <Account>\n      <Label />\n      <Email>bob@example.com</Email>\n      <EncryptedPassword>" + LegacyBlob("s3cret-old") + "</EncryptedPassword>\n      <Method>TypeEmailPassword</Method>\n    </Account>\n" +
            "    <Account>\n      <Label>Alt</Label>\n      <Email>carol@example.com</Email>\n      <EncryptedPassword>" + LegacyBlob("pw3") + "</EncryptedPassword>\n      <Method>TypePassword</Method>\n    </Account>\n" +
            "  </Accounts>\n" +
            "  <InitialDelaySeconds>15</InitialDelaySeconds>\n  <StaggerSeconds>30</StaggerSeconds>\n  <TypeDelaySeconds>8</TypeDelaySeconds>\n" +
            "  <CloseExistingFirst>true</CloseExistingFirst>\n  <SkipIfRunning>false</SkipIfRunning>\n  <RestoreOrderWhenDone>true</RestoreOrderWhenDone>\n" +
            "  <RunAtStartup>true</RunAtStartup>\n  <BackgroundInput>true</BackgroundInput>\n" +
            "</BattalionConfig>\n";
        File.WriteAllText(oldPath, legacyXml);
        var moved = AppConfig.Load(newPath, oldPath);
        Check(moved.Accounts.Count == 3, "all 3 accounts carried over");
        Eq(moved.Accounts[0].Email, "alice@example.com", "email carried over");
        Eq(moved.Accounts[0].Label, "Main", "label carried over");
        Eq(new string(moved.Accounts[1].GetPasswordChars()), "s3cret-old", "old password still opens");
        Check(moved.Accounts[1].EncryptedPassword.StartsWith("v2:"), "old password re-protected in the current form");
        Check(moved.Accounts[2].Method == LoginMethod.TypePassword, "method carried over");
        Check(moved.StaggerSeconds == 30 && moved.InitialDelaySeconds == 15 && moved.TypeDelaySeconds == 8, "timing carried over");
        Check(moved.CloseExistingFirst && !moved.SkipIfRunning && moved.RunAtStartup && moved.BackgroundInput, "options carried over");
        Check(!moved.HideEmails, "new option starts off");
        Check(File.Exists(newPath), "new settings file written");
        string newText = File.ReadAllText(newPath);
        Check(newText.IndexOf('@') < 0 && newText.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "new file has no readable email");
        Check(newText.IndexOf("s3cret", StringComparison.Ordinal) < 0, "new file has no readable password");
        Eq(File.ReadAllText(oldPath), legacyXml, "old file left exactly as it was");
        var again = AppConfig.Load(newPath, oldPath);
        Eq(again.Accounts[1].Email, "bob@example.com", "second load reads the new file");
        Eq(new string(again.Accounts[2].GetPasswordChars()), "pw3", "second load: password opens");

        Console.WriteLine("== A plain email found in the current file is rewritten at once ==");
        string inDir = TempDir("inplace");
        string inPath = Path.Combine(inDir, "config.xml");
        File.WriteAllText(inPath, legacyXml.Replace("BattalionConfig", "Config"));
        var fixedUp = AppConfig.Load(inPath, null);
        Eq(fixedUp.Accounts[2].Email, "carol@example.com", "email read from the plain element");
        string inText = File.ReadAllText(inPath);
        Check(inText.IndexOf('@') < 0, "file rewritten without the plain emails");
        Check(inText.Contains("<EncryptedEmail>v2:"), "file now holds encrypted emails");

        Console.WriteLine("== Blobs this user can't open are kept, not destroyed ==");
        string fDir = TempDir("foreign");
        string fPath = Path.Combine(fDir, "config.xml");
        string foreignEmail = "v2:" + Convert.ToBase64String(new byte[] { 9, 9, 9, 9, 1, 2, 3 });
        string foreignPw = Convert.ToBase64String(new byte[] { 7, 7, 7, 7, 4, 5, 6 });
        File.WriteAllText(fPath, "<Config><Accounts><Account><Label>X</Label><EncryptedEmail>" + foreignEmail +
            "</EncryptedEmail><EncryptedPassword>" + foreignPw + "</EncryptedPassword><Method>TypeEmailPassword</Method></Account></Accounts></Config>");
        var foreign = AppConfig.LoadFrom(fPath);
        Check(foreign.Accounts.Count == 1, "file from another user loads");
        Eq(foreign.Accounts[0].Email, "", "unreadable email shows as empty");
        Check(foreign.Accounts[0].GetPasswordChars().Length == 0 && !foreign.Accounts[0].PasswordUsable, "unreadable password is not usable");
        foreign.SaveTo(fPath);
        string fText = File.ReadAllText(fPath);
        Check(fText.Contains(foreignEmail) && fText.Contains(foreignPw), "both blobs survive a save untouched");

        Console.WriteLine("== Redact.Scrub ==");
        Redact.Forget();
        Eq(Redact.Scrub("Entering email 'jane.doe+x@mail.example.co.uk' now"), "Entering email '<email>' now", "email removed");
        Eq(Redact.Scrub("[text] \"JANE@EXAMPLE.COM \" @(1,2 3x4)"), "[text] \"<email> \" @(1,2 3x4)", "email in an element name removed, geometry kept");
        Eq(Redact.Scrub("button \"Zacky#12345\" here"), "button \"<battletag>\" here", "BattleTag removed");
        Eq(Redact.Scrub("[role#12] \"Log In\" @(5,6 7x8)"), "[role#12] \"Log In\" @(5,6 7x8)", "role numbers and plain names untouched");
        Eq(Redact.Scrub("Launcher window is up (pid 12345)."), "Launcher window is up (pid 12345).", "ordinary line untouched");
        Redact.Remember("+15551234567");
        Redact.Remember("SomeLoginName");
        Eq(Redact.Scrub("shows +15551234567 and someloginname"), "shows <account> and <account>", "registered login names removed, any case");
        Redact.Remember("ab");
        Eq(Redact.Scrub("cab abba"), "cab abba", "names under 3 characters are not registered");
        Redact.Forget();

        Console.WriteLine("== Redact.Mask ==");
        Eq(Redact.Mask("alice@example.com"), "a***@e***.com", "email masked");
        Eq(Redact.Mask("+15551234567"), "+1***", "non-email masked");
        Eq(Redact.Mask(""), "", "empty stays empty");
        Check(Redact.Mask("bob@mail.example.org").IndexOf("ob") < 0 && Redact.Mask("bob@mail.example.org").IndexOf("mail") < 0, "mask shows neither name nor domain");

        Console.WriteLine("== Logger never writes an account name ==");
        string logDir = TempDir("log");
        string logPath = Path.Combine(logDir, "launch.log");
        var logger = new Logger(logPath);
        var seen = new List<string>();
        logger.LineWritten += seen.Add;
        Redact.Remember("alice@example.com");
        logger.Log("--- Account 1/2: {0} ---", "alice@example.com");
        logger.Log("Battle.net currently remembers: alice@example.com, bob@example.com");
        logger.Log("   [text] \"" + "ALICE@example.com " + "\" @(10,20 30x40)");
        string logText = File.ReadAllText(logPath);
        Check(logText.IndexOf('@') == logText.IndexOf("@(") && logText.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "log file holds no email");
        Check(seen.Count == 3 && string.Join("\n", seen.ToArray()).IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "progress window lines hold no email");
        logger.StartNewRun();
        Check(File.Exists(Path.Combine(logDir, "launch.prev.log")) && !File.Exists(logPath), "previous run kept as launch.prev.log");
        Redact.Forget();

        Console.WriteLine("== Copies of Battle.net's config are encrypted and restore exactly ==");
        string bDir = TempDir("bak");
        string bnetCfg = Path.Combine(bDir, "Battle.net.config");
        string bak = Path.Combine(bDir, "bnet-config.lastrun.bin");
        var withBom2 = new List<byte>(Encoding.UTF8.GetPreamble());
        withBom2.AddRange(new UTF8Encoding(false).GetBytes(Sample));
        File.WriteAllBytes(bnetCfg, withBom2.ToArray());
        BattleNet.BackupConfig(bnetCfg, bak);
        string bakText = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(bak));
        Check(bakText.IndexOf("alice", StringComparison.OrdinalIgnoreCase) < 0 && bakText.IndexOf("example.com", StringComparison.OrdinalIgnoreCase) < 0
              && bakText.IndexOf("SavedAccountNames", StringComparison.Ordinal) < 0, "copy holds nothing readable");
        Check(!File.Exists(bak + ".tmp"), "no temp file left beside the copy");
        File.WriteAllText(bnetCfg, "{ \"broken\": true }");
        BattleNet.RestoreBackup(bak, bnetCfg);
        byte[] restored = File.ReadAllBytes(bnetCfg);
        bool same = restored.Length == withBom2.Count;
        for (int i = 0; same && i < restored.Length; i++) same = restored[i] == withBom2[i];
        Check(same, "restore gives back the file byte for byte (BOM included)");
        Check(!File.Exists(bnetCfg + BattleNet.TempSuffix), "no temp file left beside Blizzard's config");

        Console.WriteLine("== Old version's leftovers can be removed ==");
        string lDir = TempDir("legacy");
        File.WriteAllText(Path.Combine(lDir, "config.xml"), legacyXml);
        File.WriteAllText(Path.Combine(lDir, "battalion.log"), "Account 1/2: alice@example.com");
        File.WriteAllText(Path.Combine(lDir, "Battle.net.config.original.bak"), Sample);
        File.SetAttributes(Path.Combine(lDir, "battalion.log"), FileAttributes.ReadOnly);
        Check(Cleanup.HasFiles(lDir), "leftovers detected");
        Check(Cleanup.RemoveFiles(lDir) == 0, "all leftovers deleted");
        Check(!Cleanup.HasFiles(lDir) && !Directory.Exists(lDir), "old folder is gone");
        Check(!Cleanup.HasFiles(Path.Combine(lDir, "nope")), "missing folder -> nothing to remove");

        foreach (var d in new[] { dir, oldDir, newDir, inDir, fDir, logDir, bDir })
            try { Directory.Delete(d, true); } catch { }
    }

    // ---------------------------------------------------------------------------------
    // Cleaning up after older versions. run.sh puts two real programs in ML_FIXTURES:
    // MultiLauncher.exe (this app, as built) and Battalion.exe (a stand-in whose version
    // details say "Battalion", like the old program's).
    // ---------------------------------------------------------------------------------
    static void CleanupTests()
    {
        Console.WriteLine("== Cleaning up after older versions ==");
        string fix = Environment.GetEnvironmentVariable("ML_FIXTURES");
        if (string.IsNullOrEmpty(fix) || !File.Exists(Path.Combine(fix, "MultiLauncher.exe")) || !File.Exists(Path.Combine(fix, "Battalion.exe")))
        {
            Console.WriteLine("  (skipped: no built programs to test with - run build/build.sh first)");
            return;
        }
        string ours = Path.Combine(fix, "MultiLauncher.exe"), old = Path.Combine(fix, "Battalion.exe");
        Eq(Cleanup.ProductOf(ours), "MultiLauncher", "this app's version details name it");
        Eq(Cleanup.ProductOf(old), "Battalion", "the old program's version details name it");

        string root = TempDir("cleanup");
        string app = Path.Combine(root, "E", "MultiLauncher"), bat = Path.Combine(root, "E", "Battalion");
        string desk = Path.Combine(root, "Desktop"), data = Path.Combine(root, "AppData", "Battalion");
        foreach (var d in new[] { app, bat, Path.Combine(bat, "source"), desk, data }) Directory.CreateDirectory(d);

        string main = Path.Combine(app, "MultiLauncher.exe"), spare = Path.Combine(app, "MultiLauncher-new.exe");
        File.Copy(ours, main); File.WriteAllBytes(main, Concat(File.ReadAllBytes(main), new byte[] { 0 }));   // an older, different build
        File.SetLastWriteTimeUtc(main, DateTime.UtcNow.AddHours(-1));
        File.Copy(ours, spare);
        File.WriteAllText(Path.Combine(app, "MultiLauncher.exe.config"), "<configuration />");
        File.WriteAllText(Path.Combine(app, "notours.exe"), "not a program of ours");
        File.WriteAllText(Path.Combine(app, "MultiLauncher.exe.lnk"), "the user's own shortcut");
        string oldExe = Path.Combine(bat, "Battalion.exe");
        File.Copy(old, oldExe);
        File.WriteAllText(oldExe + ".config", "<configuration />");
        File.WriteAllText(Path.Combine(bat, "Battalion.lnk"), "shortcut");
        File.WriteAllText(Path.Combine(bat, "README.md"), "kept");
        File.WriteAllText(Path.Combine(bat, "source", "Program.cs"), "kept");
        File.WriteAllText(Path.Combine(desk, "Battalion - launch all.lnk"), "shortcut");
        File.WriteAllText(Path.Combine(desk, "Other.lnk"), "someone else's");
        File.WriteAllText(Path.Combine(data, "config.xml"), "<Email>alice@example.com</Email>");
        File.WriteAllText(Path.Combine(data, "battalion.log"), "alice@example.com");

        // Running as the spare, newer copy.
        var found = Cleanup.Find(spare, data, desk, oldExe, true);
        var kinds = new List<string>();
        foreach (var i in found) kinds.Add(i.Kind + ":" + Path.GetFileName(i.Path));
        kinds.Sort(StringComparer.Ordinal);
        Eq(string.Join(" ", kinds.ToArray()),
            "DataFolder:Battalion OldProgram:Battalion.exe ReplaceMain:MultiLauncher.exe Shortcut:Battalion - launch all.lnk Shortcut:Battalion.lnk StartupEntry:Battalion",
            "finds the old program, its shortcuts, its data and startup entry, and the older main copy - nothing else");
        string sig = Cleanup.Signature(found);
        Eq(Cleanup.Signature(Cleanup.Find(spare, data, desk, oldExe, true)), sig, "the same leftovers give the same fingerprint");
        Check(Cleanup.Signature(Cleanup.Find(spare, data, desk, oldExe, false)) != sig, "different leftovers give a different one");
        foreach (var i in found) Check(i.Say.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "what is shown names no account (" + i.Kind + ")");

        string restartAs;
        int failed = Cleanup.Remove(found, spare, out restartAs);
        Check(failed == 0, "everything was removed");
        Eq(restartAs, main, "the app is told to carry on as MultiLauncher.exe");
        Check(File.ReadAllBytes(main).Length == File.ReadAllBytes(spare).Length, "MultiLauncher.exe is now this newer copy");
        Check(!File.Exists(oldExe) && !File.Exists(oldExe + ".config") && !File.Exists(Path.Combine(bat, "Battalion.lnk")), "the old program, its config and its shortcut are gone");
        Check(File.Exists(Path.Combine(bat, "README.md")) && File.Exists(Path.Combine(bat, "source", "Program.cs")), "the old folder's other files are left alone");
        Check(!File.Exists(Path.Combine(desk, "Battalion - launch all.lnk")) && File.Exists(Path.Combine(desk, "Other.lnk")), "only the old desktop shortcut is gone");
        Check(!Directory.Exists(data), "the old settings folder is gone");
        Check(File.Exists(Path.Combine(app, "notours.exe")) && File.Exists(Path.Combine(app, "MultiLauncher.exe.lnk")) && File.Exists(spare), "files that are not leftovers are untouched");
        Check(Startup.IsEnabled() && Startup.IsCurrent(), "the startup entry now names MultiLauncher.exe, not the spare copy");
        Startup.ExeOverride = null;
        Startup.Disable();

        // Carrying on as MultiLauncher.exe: the spare copy is the only leftover.
        var second = Cleanup.Find(main, data, desk, null, false);
        Check(second.Count == 1 && second[0].Kind == CleanupKind.OtherCopy && Path.GetFileName(second[0].Path) == "MultiLauncher-new.exe", "then only the spare copy is left to tidy");
        Check(Cleanup.Remove(second, main, out restartAs) == 0 && restartAs == null && !File.Exists(spare), "and it goes");
        Check(File.Exists(main) && File.Exists(Path.Combine(app, "MultiLauncher.exe.config")), "the main copy and its config stay");
        Check(Cleanup.Find(main, data, desk, null, false).Count == 0, "nothing left to clean up");

        // A spare copy that is OLDER than MultiLauncher.exe never replaces it.
        File.Copy(ours, spare);
        File.SetLastWriteTimeUtc(spare, DateTime.UtcNow.AddHours(-3));
        var third = Cleanup.Find(spare, data, desk, null, false);
        Check(third.Count == 0, "an older spare copy offers nothing (it never replaces or removes the main one)");
        try { Directory.Delete(root, true); } catch { }
    }

    static byte[] Concat(byte[] a, byte[] b)
    {
        var o = new byte[a.Length + b.Length];
        Array.Copy(a, o, a.Length); Array.Copy(b, 0, o, a.Length, b.Length);
        return o;
    }

    // ---------------------------------------------------------------------------------
    // The real launch engine, run against a fake Battle.net (a program that exits at
    // once, so no launcher window ever appears), with a Battle.net.config in a temp HOME.
    // It walks the saved-session path, the "not remembered" skip and the "no password"
    // skip, then everything it logged is checked for account names.
    // ---------------------------------------------------------------------------------
    // Battle.net's settings file without any remembered-accounts list (seen on a real PC
    // with four accounts signed in): the log says so in plain words, and an account with
    // no saved password is skipped with what to do about it. Nothing is launched.
    static void NoListTest()
    {
        Console.WriteLine("== Launch engine: Battle.net keeps no remembered-accounts list ==");
        string bnetCfg = AppPaths.BattleNetConfigPath;
        Directory.CreateDirectory(Path.GetDirectoryName(bnetCfg));
        string noList = Sample.Replace("        \"SavedAccountNames\": \"alice@example.com,bob@example.com,carol@example.com\",\n", "");
        Check(BattleNet.GetSavedAccounts(noList) == null, "the sample without the list has no list");
        File.WriteAllText(bnetCfg, noList);

        var cfg = new AppConfig();
        cfg.BattleNetExe = "/bin/true";
        cfg.SkipIfRunning = false; cfg.RestoreOrderWhenDone = true;
        cfg.Accounts.Add(new Account { Label = "One", Email = "alice@example.com", Method = LoginMethod.SavedSession });
        cfg.Accounts.Add(new Account { Label = "Two", Email = "bob@example.com", Method = LoginMethod.SavedSession });

        var logger = new Logger(AppPaths.LogPath);
        logger.StartNewRun();
        var phases = new List<string>();
        var engine = new LaunchEngine(cfg, logger, () => false);
        engine.Progress += (i, p) => { lock (phases) phases.Add(i + ":" + p); };
        var result = engine.Run(false);

        string log = File.ReadAllText(AppPaths.LogPath);
        Check(!result.Failed && result.Launched == 0, "nothing was launched and nothing failed");
        Eq(string.Join(" ", phases.ToArray()), "0:Opening 0:Skipped 1:Opening 1:Skipped", "both accounts are shown as skipped");
        Check(log.Contains("has no remembered-accounts list"), "the log says Battle.net keeps no list");
        Check(log.Contains("signed in by typing"), "the log says what happens to saved-session accounts");
        Check(log.Contains("no password is saved"), "the skip says a password is what is missing");
        Check(log.IndexOf('@') < 0 && log.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "no account name in the log");
        Eq(File.ReadAllText(bnetCfg), noList, "Battle.net's settings file was left exactly as it was");
    }

    static void EngineTest()
    {
        Console.WriteLine("== Launch engine: nothing that names an account is logged (takes about a minute) ==");
        string bnetCfg = AppPaths.BattleNetConfigPath;
        Directory.CreateDirectory(Path.GetDirectoryName(bnetCfg));
        File.WriteAllText(bnetCfg, Sample);

        var cfg = new AppConfig();
        cfg.BattleNetExe = "/bin/true";
        cfg.StaggerSeconds = 2; cfg.SkipIfRunning = false; cfg.RestoreOrderWhenDone = true;
        cfg.Accounts.Add(new Account { Label = "", Email = "bob@example.com", Method = LoginMethod.SavedSession });
        cfg.Accounts.Add(new Account { Label = "dave@example.com", Email = "dave@example.com", Method = LoginMethod.SavedSession });
        cfg.Accounts.Add(new Account { Label = "Typed", Email = "carol@example.com", Method = LoginMethod.TypeEmailPassword });

        string logPath = AppPaths.LogPath;
        var logger = new Logger(logPath);
        logger.StartNewRun();
        var lines = new List<string>();
        logger.LineWritten += lines.Add;
        var phases = new List<string>();
        var engine = new LaunchEngine(cfg, logger, () => false);
        engine.Progress += (i, p) => { lock (phases) phases.Add(i + ":" + p); };
        var result = engine.Run(false);

        string log = File.ReadAllText(logPath);
        Console.WriteLine(log);
        Check(!result.Failed, "run finished without an error");
        Eq(string.Join(" ", phases.ToArray()), "0:Opening 0:Failed 1:Opening 1:Skipped 2:Opening 2:Skipped",
            "the launch window is told where each account is (no window, not remembered, no password)");
        Check(result.Attempted == 3, "all three accounts were attempted");
        Check(log.IndexOf('@') < 0, "no '@' anywhere in the log");
        foreach (var w in new[] { "alice", "bob", "carol", "dave", "example" })
            Check(log.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0, "log has no '" + w + "'");
        Check(log.Contains("remembers 3 account(s)"), "remembered accounts are counted, not listed");
        Check(log.Contains("Account 1/3: account 1"), "an unlabelled account is named by its position");
        Check(log.Contains("Account 2/3: \"<account>\""), "a label that is the email is scrubbed too");
        Check(log.Contains("isn't in Battle.net's remembered accounts"), "not-remembered account was skipped");
        Check(log.Contains("no password is stored"), "typed account without a password was skipped");
        Check(string.Join("\n", lines.ToArray()).IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "progress window lines are clean too");

        var after = BattleNet.GetSavedAccounts(File.ReadAllText(bnetCfg));
        Eq(string.Join(",", after.ToArray()), "alice@example.com,bob@example.com,carol@example.com", "Battle.net's list is back in its original order");
        Check(File.Exists(AppPaths.BnetOriginalBackup) && File.Exists(AppPaths.BnetLastRunBackup), "both config copies were taken");
        string copy = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(AppPaths.BnetLastRunBackup));
        Check(copy.IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0, "config copy holds nothing readable");
        foreach (var f in Directory.GetFiles(AppPaths.DataDir))
            Check(Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(f)).IndexOf("example", StringComparison.OrdinalIgnoreCase) < 0,
                "nothing readable in " + Path.GetFileName(f));
    }
}
