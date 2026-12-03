using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace MultiLauncher
{
    /// <summary>Where one account is in a launch run (what the launch window shows).</summary>
    internal enum AccountPhase { Waiting, Opening, SigningIn, Opened, SignedIn, Skipped, Failed }

    /// <summary>Outcome summary for a launch run.</summary>
    internal sealed class LaunchResult
    {
        public int Launched;
        public int Attempted;
        public bool Cancelled;
        public bool Failed;
        public string Error;
    }

    /// <summary>
    /// The heart of the app: opens one Battle.net launcher per configured account,
    /// each signed into its own account, then puts your main account back to the front.
    /// Runs on a background thread; reports progress through the supplied Logger and can
    /// be cancelled at any point via the <paramref name="cancelled"/> callback.
    /// </summary>
    internal sealed class LaunchEngine
    {
        private readonly AppConfig _cfg;
        private readonly Logger _log;
        private readonly Func<bool> _cancelled;

        public LaunchEngine(AppConfig cfg, Logger log, Func<bool> cancelled)
        {
            _cfg = cfg;
            _log = log;
            _cancelled = cancelled ?? (() => false);
        }

        private bool Cancelled { get { try { return _cancelled(); } catch { return false; } } }

        /// <summary>Raised (on the engine's threads) each time an account moves on:
        /// its place in the list, and where it is now.</summary>
        public event Action<int, AccountPhase> Progress;

        private void Tell(int index, AccountPhase phase)
        {
            var h = Progress;
            if (h == null) return;
            try { h(index, phase); } catch { }
        }

        // When several accounts sign in at once, each login runs on its own thread. This
        // per-thread tag prefixes that thread's log lines so the interleaved log stays readable.
        [ThreadStatic] private static string _tag;

        private void L(string message)
        {
            _log.Log(_tag == null ? message : _tag + message);
        }

        private void L(string format, params object[] args)
        {
            L(string.Format(format, args));
        }

        /// <summary>True when logins can safely overlap: no-focus input doesn't steal focus or
        /// fight over the keyboard, so every account can sign in simultaneously.</summary>
        private bool ParallelLogins { get { return _cfg.BackgroundInput; } }

        /// <summary>Windows already assigned to an account, so a later launch never adopts a
        /// window that belongs to an earlier one.</summary>
        private readonly HashSet<int> _claimedPids = new HashSet<int>();

        /// <summary>Run the whole launch. Only one launch runs at a time on this Windows
        /// user: a second one (say a manual launch while the login-time one is still going)
        /// would fight it over Blizzard's config file and the keyboard.</summary>
        public LaunchResult Run(bool respectInitialDelay)
        {
            System.Threading.Mutex runLock = null;
            bool held = false;
            try
            {
                try
                {
                    runLock = new System.Threading.Mutex(false, "Local\\" + AppPaths.AppName + ".launch");
                    try { held = runLock.WaitOne(0); }
                    catch (System.Threading.AbandonedMutexException) { held = true; }
                }
                catch { held = true; runLock = null; }   // can't create the lock: carry on unguarded

                if (!held)
                {
                    _log.Log("Another launch is already running - leaving it to finish.");
                    return new LaunchResult { Failed = true, Error = "Another launch is already running." };
                }
                return RunLocked(respectInitialDelay);
            }
            finally
            {
                if (runLock != null)
                {
                    try { if (held) runLock.ReleaseMutex(); } catch { }
                    try { runLock.Dispose(); } catch { }
                }
            }
        }

        private LaunchResult RunLocked(bool respectInitialDelay)
        {
            var result = new LaunchResult();
            string bnetConfigPath = AppPaths.BattleNetConfigPath;
            string originalRawValue = null;   // exact SavedAccountNames string as found at start
            List<string> originalList = null; // parsed version of the above
            bool restoreAttempted = false;

            try
            {
                _log.Log("===== " + AppPaths.AppName + " starting =====");

                // Nothing that names an account may reach the log (see Redact).
                if (_cfg.Accounts != null)
                    foreach (var a in _cfg.Accounts) Redact.Remember(a.Email);

                // ---- validation ------------------------------------------------
                if (string.IsNullOrEmpty(_cfg.BattleNetExe) || !File.Exists(_cfg.BattleNetExe))
                    throw new Exception("Battle.net.exe not found. Open the settings and set the correct path.");
                if (_cfg.Accounts == null || _cfg.Accounts.Count < 1)
                    throw new Exception("No accounts to open. Add one in the settings, or untick \"Only when I launch it myself\" on one.");
                if (!File.Exists(bnetConfigPath))
                    throw new Exception("Battle.net has never signed in on this PC (no Battle.net.config yet). " +
                                        "Start Battle.net once, sign in with \"Keep me logged in\" checked, then try again.");

                // ---- backups (encrypted: the file lists account names) --------
                try
                {
                    if (!File.Exists(AppPaths.BnetOriginalBackup))
                        BattleNet.BackupConfig(bnetConfigPath, AppPaths.BnetOriginalBackup);
                    BattleNet.BackupConfig(bnetConfigPath, AppPaths.BnetLastRunBackup);
                }
                catch (Exception ex) { _log.Log("Note: could not back up Battle.net.config ({0}) - continuing.", ex.Message); }

                // ---- capture the original remembered-accounts order ------------
                var start = BattleNet.ReadConfig(bnetConfigPath);
                originalList = BattleNet.GetSavedAccounts(start.Text);
                if (originalList != null)
                {
                    // remember the exact substring so a no-typing run restores byte-faithfully
                    var probe = new BattleNet.RawConfig { Text = start.Text, HasBom = start.HasBom };
                    var tmp = BattleNet.GetSavedAccounts(probe.Text);
                    originalRawValue = string.Join(",", tmp.ToArray());
                    foreach (var name in originalList) Redact.Remember(name);
                    _log.Log("Battle.net currently remembers {0} account(s).", originalList.Count);
                }
                else
                {
                    _log.Log("Note: Battle.net's settings file has no remembered-accounts list.");
                    bool anySaved = false;
                    foreach (var a in _cfg.Accounts) if (a.Method == LoginMethod.SavedSession) anySaved = true;
                    if (anySaved)
                        _log.Log("Saved sessions need that list. An account set to a saved session is signed in by typing " +
                                 "instead when a password is saved for it.");
                }

                var mi = BattleNet.DetectMultipleInstances(start.Text);
                if (mi == false)
                    _log.Log("WARNING: \"Allow multiple instances of Battle.net\" looks DISABLED. " +
                             "Only the first launcher will open until you enable it in Battle.net > Settings > App.");

                // ---- initial delay (startup runs) ------------------------------
                if (respectInitialDelay && _cfg.InitialDelaySeconds > 0)
                {
                    _log.Log("Waiting {0}s (initial delay) before starting...", _cfg.InitialDelaySeconds);
                    if (!Sleep(_cfg.InitialDelaySeconds * 1000)) { result.Cancelled = true; return result; }
                }

                // ---- close-existing / skip-if-running --------------------------
                if (_cfg.CloseExistingFirst)
                {
                    CloseAllLaunchers();
                }
                else if (_cfg.SkipIfRunning && BattleNet.GetLauncherCount() > 0)
                {
                    _log.Log("Battle.net is already running - nothing to do (Skip if already running is on).");
                    _log.Log("===== " + AppPaths.AppName + " finished =====");
                    return result;
                }

                // ---- launch each account --------------------------------------
                bool anyTyped = false;
                int n = _cfg.Accounts.Count;
                var loginThreads = new List<System.Threading.Thread>();
                if (ParallelLogins && n > 1)
                    _log.Log("Fast mode: accounts sign in simultaneously (no-focus input).");

                for (int i = 0; i < n; i++)
                {
                    if (Cancelled) { result.Cancelled = true; break; }

                    Account acct = _cfg.Accounts[i];
                    result.Attempted++;
                    string who = acct.LogName(i);
                    Tell(i, AccountPhase.Opening);
                    _log.Log("--- Account {0}/{1}: {2}  [{3}] ---", i + 1, n, who,
                        acct.Method == LoginMethod.SavedSession ? "saved session" : "type login (auto)");

                    if (string.IsNullOrEmpty(acct.Email))
                    {
                        _log.Log("SKIPPING: this account has no email set (or it was saved by another Windows user). Edit it in the settings.");
                        Tell(i, AccountPhase.Skipped);
                        continue;
                    }

                    // Prepare Battle.net.config for this account (fresh read each time,
                    // in case a starting instance rewrote it).
                    var state = BattleNet.ReadConfig(bnetConfigPath);

                    // For a typed account we temporarily blank the remembered list so a fresh
                    // login window appears; we snapshot it here and put it back as soon as the
                    // window is up, so later accounts still work and nothing is dropped.
                    List<string> preBlankList = null;

                    bool wantsSaved = acct.Method == LoginMethod.SavedSession;
                    bool remembered = wantsSaved && BattleNet.SetFirstAccount(state, acct.Email);
                    SignInPlan plan = PlanFor(wantsSaved, remembered, acct.PasswordUsable);

                    if (plan == SignInPlan.SkipNotRemembered)
                    {
                        _log.Log("SKIPPING: {0} isn't in Battle.net's remembered accounts and no password is saved " +
                                 "for it. Edit the account, enter its password and pick the typed sign-in.", who);
                        Tell(i, AccountPhase.Skipped);
                        continue;
                    }
                    if (plan == SignInPlan.SkipNoPassword)
                    {
                        _log.Log("SKIPPING: this account uses a typed login but no password is stored " +
                                 "(or it couldn't be decrypted on this Windows user). Edit it in the settings.");
                        Tell(i, AccountPhase.Skipped);
                        continue;
                    }

                    bool typed = plan != SignInPlan.Saved;
                    if (plan == SignInPlan.Saved)
                    {
                        BattleNet.WriteConfig(bnetConfigPath, state);
                        _log.Log("Set as the auto-login account.");
                    }
                    else
                    {
                        if (plan == SignInPlan.TypedInstead)
                            _log.Log("{0} isn't in Battle.net's remembered accounts, so its saved session can't be used. " +
                                     "A password is saved for it: signing in by typing instead.", who);
                        anyTyped = true;
                        // Blank the remembered list so a fresh login window appears (rather than
                        // the instance auto-signing into whoever is first). Remember what it was.
                        preBlankList = BattleNet.GetSavedAccounts(state.Text);
                        if (preBlankList != null && preBlankList.Count > 0)
                        {
                            if (BattleNet.SetSavedAccounts(state, new string[0]))
                                BattleNet.WriteConfig(bnetConfigPath, state);
                        }
                        _log.Log("Opening a fresh Battle.net login window...");
                    }

                    // Launch a new instance and wait for its window to appear. For typed
                    // logins we pass Chromium's accessibility flag so the app can read the
                    // login page (find the fields and the Switch-account link) reliably.
                    var before = BattleNet.GetWindowedLauncherPids();
                    try
                    {
                        if (typed) Process.Start(_cfg.BattleNetExe, "--force-renderer-accessibility");
                        else Process.Start(_cfg.BattleNetExe);
                    }
                    catch (Exception ex)
                    {
                        _log.Log("ERROR launching Battle.net: {0}", ex.Message);
                        // Undo the blanking so we don't strand later accounts.
                        RestoreBlankedList(bnetConfigPath, preBlankList);
                        Tell(i, AccountPhase.Failed);
                        continue;
                    }

                    IntPtr hWnd; int newPid;
                    bool appeared = WaitForNewLauncherWindow(before, 45, out hWnd, out newPid);
                    if (appeared)
                    {
                        result.Launched++;
                        _claimedPids.Add(newPid);   // so the next account can't adopt this window
                        Running.Note(acct, newPid); // so its row can minimize or close it later
                        _log.Log("Launcher window is up (pid {0}).", newPid);
                    }
                    else
                    {
                        _log.Log("WARNING: didn't see a new Battle.net window within 45s (it may be starting slowly).");
                    }

                    // The new instance has now read the (blanked) config, so put the remembered
                    // list back before anything else launches or before we type.
                    RestoreBlankedList(bnetConfigPath, preBlankList);

                    if (!typed) Tell(i, appeared ? AccountPhase.Opened : AccountPhase.Failed);

                    if (typed)
                    {
                        Tell(i, AccountPhase.SigningIn);
                        if (ParallelLogins)
                        {
                            // Hand this window's login to its own thread and move straight on to
                            // launching the next account - all logins then proceed at once.
                            Account a = acct; IntPtr w = hWnd; int p = newPid; string nm = who; int at = i;
                            string tag = string.Format("[{0}] ", nm);
                            var th = new System.Threading.Thread(() =>
                            {
                                _tag = tag;
                                bool ok = false;
                                try { ok = AutoLogin(a, nm, w, p); }
                                catch (Exception ex) { L("ERROR during login: {0}", ex.Message); }
                                Tell(at, ok ? AccountPhase.SignedIn : AccountPhase.Failed);
                            });
                            th.IsBackground = true;
                            th.SetApartmentState(System.Threading.ApartmentState.STA); // MSAA/clipboard want STA
                            th.Start();
                            loginThreads.Add(th);
                        }
                        else
                        {
                            bool ok = AutoLogin(acct, who, hWnd, newPid);   // one at a time (focus-based typing)
                            Tell(i, ok ? AccountPhase.SignedIn : AccountPhase.Failed);
                        }
                    }

                    // Stagger before the next account.
                    if (i < n - 1)
                    {
                        _log.Log("Waiting {0}s before the next account...", _cfg.StaggerSeconds);
                        if (!Sleep(_cfg.StaggerSeconds * 1000)) { result.Cancelled = true; break; }
                    }
                }

                // ---- wait for any parallel logins to finish -------------------
                if (loginThreads.Count > 0)
                {
                    _log.Log("All accounts launched - waiting for {0} sign-in(s) to finish...", loginThreads.Count);
                    DateTime cap = DateTime.UtcNow.AddMinutes(3);
                    foreach (var th in loginThreads)
                    {
                        int left = (int)Math.Max(0, (cap - DateTime.UtcNow).TotalMilliseconds);
                        try { th.Join(left); } catch { }
                    }
                }

                // ---- restore the user's main account to the front -------------
                if (_cfg.RestoreOrderWhenDone && originalList != null && originalList.Count > 0)
                {
                    restoreAttempted = true;
                    RestoreOrder(bnetConfigPath, originalList, originalRawValue, anyTyped);
                }

                _log.Log("Done: opened {0} of {1} account(s){2}.",
                    result.Launched, result.Attempted, result.Cancelled ? " (cancelled)" : "");
                _log.Log("===== " + AppPaths.AppName + " finished =====");
            }
            catch (Exception ex)
            {
                result.Failed = true;
                result.Error = ex.Message;
                _log.Log("ERROR: {0}", ex.Message);
                // Best-effort restore even after an error.
                if (!restoreAttempted && _cfg.RestoreOrderWhenDone && originalList != null && originalList.Count > 0)
                {
                    try { RestoreOrder(bnetConfigPath, originalList, originalRawValue, true); } catch { }
                }
            }
            return result;
        }

        // ---- helpers ----------------------------------------------------------

        /// <summary>How one account gets signed in on this run.</summary>
        public enum SignInPlan { Saved, Typed, TypedInstead, SkipNotRemembered, SkipNoPassword }

        /// <summary>A saved session only works for an account Battle.net itself remembers.
        /// One it doesn't remember is typed in when its password is saved, so a list
        /// Battle.net has dropped doesn't leave every account unopened.</summary>
        public static SignInPlan PlanFor(bool wantsSaved, bool remembered, bool passwordUsable)
        {
            if (!wantsSaved) return passwordUsable ? SignInPlan.Typed : SignInPlan.SkipNoPassword;
            if (remembered) return SignInPlan.Saved;
            return passwordUsable ? SignInPlan.TypedInstead : SignInPlan.SkipNotRemembered;
        }

        /// <summary>Put a snapshot of the remembered-accounts list back after we blanked it
        /// for a typed login. No-op if we never blanked (list null/empty).</summary>
        private void RestoreBlankedList(string path, List<string> preBlankList)
        {
            if (preBlankList == null || preBlankList.Count == 0) return;
            try
            {
                var st = BattleNet.ReadConfig(path);
                if (BattleNet.SetSavedAccounts(st, preBlankList))
                {
                    BattleNet.WriteConfig(path, st);
                    _log.Log("Restored the remembered-accounts list.");
                }
            }
            catch (Exception ex)
            {
                _log.Log("Note: couldn't restore the remembered list after blanking ({0}).", ex.Message);
            }
        }

        private void RestoreOrder(string path, List<string> originalList, string originalRawValue, bool anyTyped)
        {
            try
            {
                Sleep(4000); // give the last instance a moment to settle
                var state = BattleNet.ReadConfig(path);
                var current = BattleNet.GetSavedAccounts(state.Text);
                if (current == null) return;

                if (!anyTyped && originalRawValue != null)
                {
                    // Pure saved-session run: the list contents are unchanged, so restore
                    // the exact original order.
                    var parts = new List<string>(originalRawValue.Split(','));
                    BattleNet.SetSavedAccounts(state, parts);
                    BattleNet.WriteConfig(path, state);
                    _log.Log("Restored your original account order.");
                }
                else
                {
                    // Typed run may have added accounts to the list; don't drop them.
                    // Just make sure your original main is first again.
                    string main = originalList[0];
                    var ordered = new List<string> { main };
                    foreach (var a in current)
                        if (!string.Equals(a, main, StringComparison.OrdinalIgnoreCase)) ordered.Add(a);
                    BattleNet.SetSavedAccounts(state, ordered);
                    BattleNet.WriteConfig(path, state);
                    _log.Log("Put your main account back to the front.");
                }
            }
            catch (Exception ex)
            {
                _log.Log("Note: could not restore account order ({0}) - harmless.", ex.Message);
            }
        }

        private static readonly string[] SwitchNames = { "switch account", "use another", "different account", "switch" };
        private static readonly int[] LinkRoles = { AccTree.ROLE_LINK, AccTree.ROLE_PUSHBUTTON };
        private static readonly string[] KeepNames = { "keep me logged in", "keep me signed in", "stay signed in", "remember me" };
        private static readonly int[] CheckRoles = { AccTree.ROLE_CHECKBUTTON };

        // Full automatic login. Instead of fixed waits, it POLLS Battle.net's login page
        // through the accessibility tree and acts the instant the field it needs actually
        // appears - so it never types before the page is ready, and never waits longer than
        // it has to. Adapts to whatever shows: a "Welcome back" screen (clicks Switch account
        // if it's the wrong email), an email-first page, or a password page.
        private enum Outcome { Success, Failed, WrongAccount, Cancelled }

        private bool AutoLogin(Account acct, string who, IntPtr hWnd, int newPid)
        {
            int ceilingMs = Math.Max(15, _cfg.TypeDelaySeconds) * 1000;
            const int maxAttempts = 3;

            L("Auto-login for {0} (waits until each page is ready; verifies and retries)...", who);
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (Cancelled) return false;
                if (attempt > 1)
                {
                    L("Login didn't take - retrying (attempt {0} of {1})...", attempt, maxAttempts);
                    if (!Sleep(2000)) return false;
                }

                Outcome oc = RunLoginPass(hWnd, newPid, acct, ceilingMs);
                if (oc == Outcome.Success)
                {
                    L("Login accepted for {0}. (Approve any two-factor prompt on your phone.)", who);
                    return true;
                }
                if (oc == Outcome.WrongAccount) return false;   // can't be fixed by retrying
                if (oc == Outcome.Cancelled) return false;
                // Outcome.Failed -> loop and try again
            }
            L("WARNING: login did not go through for {0} after {1} attempts. The element lists " +
                     "above show what the login page looked like.", who, maxAttempts);
            return false;
        }

        // One end-to-end attempt at the login page. Verifies the email actually landed before
        // submitting, and confirms the password was accepted (page moved on) afterwards.
        private Outcome RunLoginPass(IntPtr hWnd, int newPid, Account acct, int ceilingMs)
        {
            bool switched = false, emailEntered = false;
            string email = acct.Email ?? "";

            for (int step = 1; step <= 14; step++)
            {
                if (Cancelled) return Outcome.Cancelled;
                IntPtr win = ResolveWindow(hWnd, newPid);
                if (win == IntPtr.Zero || !IsLauncherWindow(win)) { L("WARNING: lost the login window."); return Outcome.Failed; }

                // ---- wait (poll) until the page shows the field we need next ----
                List<AccNode> nodes = null;
                AccNode target = null;
                string mode = null;
                DateTime deadline = DateTime.UtcNow.AddMilliseconds(ceilingMs);
                while (true)
                {
                    if (Cancelled) return Outcome.Cancelled;
                    nodes = AccTree.Collect(win);
                    AccNode pwF = AccTree.FindPassword(nodes);
                    AccNode emF = AccTree.FindEmailInput(nodes);
                    AccNode swL = AccTree.FindByName(nodes, SwitchNames, LinkRoles);
                    AccNode shownEmail = AccTree.FindEmailText(nodes);

                    if (pwF != null)
                    {
                        string shown = shownEmail != null ? shownEmail.Name.Trim() : null;
                        bool wrong = !string.IsNullOrEmpty(shown) && !shown.Equals(email, StringComparison.OrdinalIgnoreCase);
                        if (!wrong) { target = pwF; mode = "password"; break; }
                        if (!switched && swL != null) { target = swL; mode = "switch"; break; }
                        if (!switched && swL == null)
                        {
                            LogNodes(nodes, step);
                            L("WARNING: the login page shows a different account than this one and no " +
                                     "'Switch account' control was found - NOT typing (would sign into the wrong account).");
                            return Outcome.WrongAccount;
                        }
                        // wrong && switched: page is still transitioning - keep waiting.
                    }
                    else if (!emailEntered && emF != null) { target = emF; mode = "email"; break; }
                    else if (!emailEntered && !switched && swL != null) { target = swL; mode = "switch"; break; }

                    if (DateTime.UtcNow >= deadline) break;
                    System.Threading.Thread.Sleep(350);
                }

                LogNodes(nodes, step);
                if (target == null)
                {
                    L("Page didn't become ready within {0}s (step {1}).", ceilingMs / 1000, step);
                    return Outcome.Failed;
                }

                // ---- re-locate at current coordinates and act (no-focus mode never foregrounds) ----
                if (!_cfg.BackgroundInput)
                {
                    Native.FocusWindow(win);
                    System.Threading.Thread.Sleep(200);
                }
                var fresh = AccTree.Collect(win);
                AccNode act = Refind(fresh, mode) ?? target;

                if (mode == "switch")
                {
                    L("Activating Switch account...");
                    Activate(win, act);
                    switched = true;
                    continue;
                }
                if (mode == "email")
                {
                    L("Entering the email{0}...", _cfg.BackgroundInput ? " (no-focus)" : "");
                    if (!EnterText(win, act, email.ToCharArray())) return Outcome.Failed;
                    System.Threading.Thread.Sleep(300);
                    if (!VerifyEmailEntered(win, email)) return Outcome.Failed;   // clear + retry
                    if (!Submit(win)) return Outcome.Failed;
                    emailEntered = true;
                    continue;
                }

                // mode == "password"
                AccNode keepChk = AccTree.FindByName(fresh, KeepNames, CheckRoles);
                if (keepChk != null && !keepChk.Checked)
                {
                    L("Ticking 'Keep me logged in'.");
                    Activate(win, keepChk);
                }
                L("Entering password and submitting{0}...", _cfg.BackgroundInput ? " (no-focus)" : "");
                // The password is opened only now, used once, and wiped.
                char[] pw = acct.GetPasswordChars();
                bool entered;
                try { entered = pw.Length > 0 && EnterText(win, act, pw); }
                finally { Array.Clear(pw, 0, pw.Length); }
                if (!entered) return Outcome.Failed;
                if (!Submit(win)) return Outcome.Failed;

                L("Checking the password was accepted...");
                return VerifyPasswordAccepted(win) ? Outcome.Success : Outcome.Failed;
            }
            return Outcome.Failed;
        }

        /// <summary>Read the email field back and confirm it holds the address we meant to
        /// enter (catches dropped/garbled characters before we submit).</summary>
        private bool VerifyEmailEntered(IntPtr win, string email)
        {
            var field = AccTree.FindEmailInput(AccTree.Collect(win));
            string val = field != null ? (field.Value ?? "") : "";
            bool ok = val.IndexOf(email, StringComparison.OrdinalIgnoreCase) >= 0;
            if (!ok) L("The email field doesn't hold what was entered - clearing and retrying.");
            return ok;
        }

        /// <summary>After submitting the password, confirm we actually moved past it (logged in
        /// or a 2FA prompt) rather than being bounced back with an error.</summary>
        private bool VerifyPasswordAccepted(IntPtr win, int timeoutMs = 12000)
        {
            System.Threading.Thread.Sleep(1000);   // let the page react to the submit
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (Cancelled) return false;
                var nodes = AccTree.Collect(win);
                if (HasLoginError(nodes)) { L("Battle.net says the login couldn't be verified."); return false; }
                if (AccTree.FindPassword(nodes) == null) return true;   // advanced past the password step
                System.Threading.Thread.Sleep(600);
            }
            L("Still sitting on the password page after submitting.");
            return false;
        }

        private static readonly string[] ErrorPhrases =
        {
            "incorrect", "could not", "couldn't", "doesn't match", "does not match",
            "try again", "invalid", "too many", "not recognized", "wasn't recognized",
            "unable to", "went wrong"
        };

        private bool HasLoginError(List<AccNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (!n.Visible || n.Role != AccTree.ROLE_STATICTEXT) continue;
                string s = (n.Name ?? "").ToLowerInvariant();
                if (s.Length == 0) continue;
                foreach (var p in ErrorPhrases) if (s.IndexOf(p, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private AccNode Refind(List<AccNode> nodes, string mode)
        {
            if (mode == "password") return AccTree.FindPassword(nodes);
            if (mode == "email") return AccTree.FindEmailInput(nodes);
            if (mode == "switch") return AccTree.FindByName(nodes, SwitchNames, LinkRoles);
            return null;
        }

        /// <summary>Focus the window and activate an accessible element. Buttons and links are
        /// invoked through the accessibility API (no mouse movement at all); text fields are
        /// clicked to focus them (proven to focus Battle.net's web inputs), but the mouse
        /// cursor is put right back where you had it so it never wanders off.</summary>
        private void Click(IntPtr win, AccNode node)
        {
            Native.FocusWindow(win);
            node.TakeFocus();

            // Buttons / links / checkboxes: invoke via accessibility - no cursor movement.
            if (node.Role == AccTree.ROLE_PUSHBUTTON || node.Role == AccTree.ROLE_LINK ||
                node.Role == AccTree.ROLE_CHECKBUTTON)
            {
                node.DoDefaultAction();
                System.Threading.Thread.Sleep(120);
                return;
            }

            // Text fields: a real click reliably gives the web input focus. Save the cursor,
            // click, then restore it so it snaps back to where you were.
            var saved = Native.GetCursor();
            Native.ClickScreen(node.CenterX, node.CenterY);
            Native.SetCursor(saved);
            System.Threading.Thread.Sleep(120);
        }

        /// <summary>Activate a button/link/checkbox - background (no focus) or foreground.</summary>
        private void Activate(IntPtr win, AccNode node)
        {
            if (_cfg.BackgroundInput)
            {
                node.TakeFocus();
                node.DoDefaultAction();
                System.Threading.Thread.Sleep(150);
            }
            else Click(win, node);
        }

        /// <summary>True if the window still exists and belongs to a Battle.net process.
        /// Checked before anything is typed, so text is only ever sent to the launcher.</summary>
        private static bool IsLauncherWindow(IntPtr win)
        {
            int pid = Native.WindowPid(win);
            if (pid == 0) return false;
            try
            {
                using (var p = Process.GetProcessById(pid))
                    return string.Equals(p.ProcessName, BattleNet.ProcessName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>True if keystrokes sent right now would land in this launcher: the window
        /// in front belongs to the same Battle.net process. Pasting and Enter go to whatever
        /// window is in front, so this is checked immediately before each of them.</summary>
        private bool InFront(IntPtr win)
        {
            int pid = Native.WindowPid(win);
            if (pid != 0 && Native.ForegroundPid() == pid) return true;
            L("WARNING: the login window is not in front - NOT typing, so nothing can go into another window.");
            return false;
        }

        /// <summary>Put text into a field. No-focus mode posts the characters straight to the
        /// launcher window (no clipboard, nothing can go elsewhere). Otherwise it clicks the
        /// field and pastes: the text is on the clipboard only for the paste itself, marked
        /// so Windows keeps no history of it, and only while the launcher is confirmed to be
        /// the window in front. Returns false if nothing was entered.</summary>
        private bool EnterText(IntPtr win, AccNode field, char[] text)
        {
            if (!IsLauncherWindow(win))
            {
                L("WARNING: lost the login window - not typing.");
                return false;
            }

            if (_cfg.BackgroundInput)
            {
                field.TakeFocus();
                System.Threading.Thread.Sleep(150);
                Native.ClearFieldBackground(win);       // wipe any stray/previous text
                System.Threading.Thread.Sleep(80);
                Native.TypeTextBackground(win, text);   // post the exact characters (no clipboard)
                System.Threading.Thread.Sleep(150);
                return true;
            }

            Click(win, field);                          // click focuses the web input (cursor restored)
            if (!InFront(win)) return false;
            Native.SelectAll();                         // clear anything already there
            try
            {
                if (!Native.SetClipboardSecret(new string(text)))
                {
                    L("WARNING: couldn't put the text on the clipboard - not typing. (Fast mode doesn't use the clipboard.)");
                    return false;
                }
                if (!InFront(win)) return false;        // again, right before the paste
                Native.Paste();
                System.Threading.Thread.Sleep(250);     // let the page take the paste
                return true;
            }
            finally { Native.ClearClipboard(); }        // never left on the clipboard
        }

        /// <summary>Press Enter in the login window. Returns false (and presses nothing) if
        /// the window is no longer the one in front.</summary>
        private bool Submit(IntPtr win)
        {
            if (!IsLauncherWindow(win)) return false;
            if (_cfg.BackgroundInput) { Native.SubmitBackground(win); return true; }
            if (!InFront(win)) return false;
            Native.TapKey(Native.VK_RETURN);
            return true;
        }

        /// <summary>Log the interesting, visible elements on the current page so we can see
        /// exactly what Battle.net exposed (and tune matching if needed).</summary>
        private void LogNodes(List<AccNode> nodes, int step)
        {
            int shown = 0;
            L("--- login page elements (step {0}) ---", step);
            foreach (var n in nodes)
            {
                if (!n.Visible) continue;
                bool interesting =
                    n.Role == AccTree.ROLE_TEXT || n.Role == AccTree.ROLE_COMBOBOX ||
                    n.Role == AccTree.ROLE_PUSHBUTTON || n.Role == AccTree.ROLE_LINK ||
                    n.Role == AccTree.ROLE_CHECKBUTTON ||
                    (n.Role == AccTree.ROLE_STATICTEXT && n.NameHas("@"));
                if (!interesting) continue;
                if (shown++ >= 40) { L("   ...(more elements omitted)"); break; }
                string flags = (n.Protected ? "pw " : "") + (n.Checked ? "checked " : "") + (n.Unavailable ? "disabled " : "");
                string nm = n.Name ?? "";
                if (nm.Length > 60) nm = nm.Substring(0, 60) + "...";
                L("   [{0}] \"{1}\" {2}@({3},{4} {5}x{6})", n.RoleName, nm, flags, n.Left, n.Top, n.Width, n.Height);
            }
            if (shown == 0) L("   (no interactive elements visible - Chromium accessibility may not be exposed yet)");
        }

        /// <summary>Resolve the newest-known main window handle for the launched instance.</summary>
        private IntPtr ResolveWindow(IntPtr hWnd, int newPid)
        {
            IntPtr target = hWnd;
            if (newPid > 0)
            {
                try
                {
                    using (var p = Process.GetProcessById(newPid))
                    {
                        p.Refresh();
                        if (p.MainWindowHandle != IntPtr.Zero) target = p.MainWindowHandle;
                    }
                }
                catch { }
            }
            return target;
        }

        private bool WaitForNewLauncherWindow(HashSet<int> before, int timeoutSec, out IntPtr hWnd, out int pid)
        {
            hWnd = IntPtr.Zero;
            pid = -1;
            DateTime deadline = DateTime.UtcNow.AddSeconds(timeoutSec);
            while (DateTime.UtcNow < deadline)
            {
                if (Cancelled) return false;
                System.Threading.Thread.Sleep(750);
                foreach (var p in BattleNet.GetLauncherProcesses())
                {
                    try
                    {
                        p.Refresh();
                        if (p.MainWindowHandle != IntPtr.Zero && !before.Contains(p.Id) && !_claimedPids.Contains(p.Id))
                        {
                            hWnd = p.MainWindowHandle;
                            pid = p.Id;
                            return true;
                        }
                    }
                    catch { }
                    finally { try { p.Dispose(); } catch { } }
                }
            }
            return false;
        }

        private void CloseAllLaunchers()
        {
            var procs = BattleNet.GetLauncherProcesses();
            if (procs.Length == 0) return;
            _log.Log("Closing {0} running Battle.net launcher process(es)... (games are not touched)", procs.Length);
            foreach (var p in procs)
            {
                try { p.CloseMainWindow(); } catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            Sleep(5000);
            foreach (var p in BattleNet.GetLauncherProcesses())
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            Sleep(3000);
        }

        /// <summary>Interruptible sleep. Returns false if cancelled during the wait.</summary>
        private bool Sleep(int totalMs)
        {
            const int step = 200;
            int waited = 0;
            while (waited < totalMs)
            {
                if (Cancelled) return false;
                int chunk = Math.Min(step, totalMs - waited);
                System.Threading.Thread.Sleep(chunk);
                waited += chunk;
            }
            return !Cancelled;
        }
    }
}
