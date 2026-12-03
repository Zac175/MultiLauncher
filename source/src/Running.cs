using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Xml.Serialization;

namespace MultiLauncher
{
    /// <summary>One Battle.net window this app opened: whose it is and which process.</summary>
    public sealed class RunningEntry
    {
        /// <summary>The account's email, encrypted exactly as the settings file keeps it.</summary>
        public string Mail { get; set; }
        public int Pid { get; set; }
        /// <summary>When that process started (UTC ticks): a process number is handed out
        /// again after a while, so the number alone is not proof it is still the same one.</summary>
        public long Started { get; set; }
    }

    public sealed class RunningList
    {
        public List<RunningEntry> Entries { get; set; }
        public RunningList() { Entries = new List<RunningEntry>(); }
    }

    internal enum RunState { None, Open, Minimized, Hidden }

    /// <summary>
    /// Which Battle.net window belongs to which account, so one account's window can be
    /// minimized, brought back or closed from the list. The launch engine notes each window
    /// as it comes up; the note is kept in a small file beside the settings (this app closes
    /// after "Launch all", and the buttons must still work when it is opened again). An
    /// entry is believed only while a Battle.net process with that number AND that start
    /// time exists. Games are never touched: this is about the launcher windows.
    /// </summary>
    internal static class Running
    {
        // ---- what the tests stand in for ---------------------------------------
        /// <summary>Start time (UTC ticks) of the Battle.net process with this number, 0 when there is none.</summary>
        internal static Func<int, long> StartOf = RealStartOf;
        /// <summary>That process's window; Zero when it has none (closed to the tray).</summary>
        internal static Func<int, IntPtr> WindowOf = RealWindowOf;
        /// <summary>Every Battle.net process that has a window.</summary>
        internal static Func<List<int>> Windowed = RealWindowed;
        internal static Func<IntPtr, bool> IsMinimized = Native.IsMinimized;
        internal static Action<IntPtr> MinimizeWindow = Native.Minimize;
        internal static Action<IntPtr> RestoreWindow = Native.Restore;
        /// <summary>Asks the process to close as its own X button would. False when it has no window to ask.</summary>
        internal static Func<int, bool> AskToClose = RealAskToClose;
        internal static Action<int> Kill = RealKill;
        /// <summary>Runs something a little later, off the window's thread (the tests run it at once).</summary>
        internal static Action<int, Action> Later = RealLater;
        internal static string FilePath = null;   // (the tests point it at a file of their own)
        /// <summary>How long a window gets to close by itself before its process is ended.</summary>
        internal const int GraceMs = 5000;

        private static readonly object Gate = new object();
        private static RunningList _list;
        // (the opened emails, so the file is not decrypted on every look)
        private static readonly Dictionary<RunningEntry, string> _plain = new Dictionary<RunningEntry, string>();

        private static string PathNow { get { return FilePath ?? Path.Combine(AppPaths.DataDir, "running.xml"); } }

        /// <summary>Forget what was read (the tests switch files).</summary>
        internal static void Reset() { lock (Gate) { _list = null; _plain.Clear(); } }

        private static RunningList List()
        {
            if (_list != null) return _list;
            _list = new RunningList();
            try
            {
                if (File.Exists(PathNow))
                    using (var fs = File.OpenRead(PathNow))
                        _list = (RunningList)new XmlSerializer(typeof(RunningList)).Deserialize(fs) ?? new RunningList();
            }
            catch { _list = new RunningList(); }
            if (_list.Entries == null) _list.Entries = new List<RunningEntry>();
            return _list;
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathNow));
                string tmp = PathNow + ".tmp";
                using (var fs = File.Create(tmp)) new XmlSerializer(typeof(RunningList)).Serialize(fs, _list);
                if (File.Exists(PathNow)) File.Delete(PathNow);
                File.Move(tmp, PathNow);
            }
            catch { }   // (a note that cannot be written only means the buttons stay off next time)
        }

        private static string Plain(RunningEntry e)
        {
            string s;
            if (_plain.TryGetValue(e, out s)) return s;
            try { s = Crypto.Decrypt(e.Mail) ?? ""; } catch { s = ""; }
            _plain[e] = s;
            return s;
        }

        private static bool Same(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && string.Equals(a.Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The engine: this account's Battle.net window is the one of this process.</summary>
        public static void Note(Account a, int pid)
        {
            if (a == null || pid <= 0 || string.IsNullOrEmpty(a.Email)) return;
            long started = StartOf(pid);
            if (started == 0) return;
            lock (Gate)
            {
                var l = List();
                l.Entries.RemoveAll(e => e.Pid == pid || Same(Plain(e), a.Email));
                var entry = new RunningEntry { Mail = Crypto.Encrypt(a.Email), Pid = pid, Started = started };
                _plain[entry] = a.Email;
                l.Entries.Add(entry);
                Save();
            }
        }

        /// <summary>The process showing this account's Battle.net window, 0 when none is known or it is gone.</summary>
        public static int PidOf(Account a)
        {
            if (a == null || string.IsNullOrEmpty(a.Email)) return 0;
            lock (Gate)
            {
                var l = List();
                RunningEntry hit = null;
                foreach (var e in l.Entries) if (Same(Plain(e), a.Email)) { hit = e; break; }
                if (hit == null) return 0;
                if (StartOf(hit.Pid) == hit.Started) return hit.Pid;
                // gone (or its number now belongs to another process): the note goes too
                l.Entries.Remove(hit);
                _plain.Remove(hit);
                Save();
                return 0;
            }
        }

        public static RunState StateOf(Account a)
        {
            int pid = PidOf(a);
            if (pid == 0) return RunState.None;
            IntPtr w = WindowOf(pid);
            if (w == IntPtr.Zero) return RunState.Hidden;
            return IsMinimized(w) ? RunState.Minimized : RunState.Open;
        }

        /// <summary>Minimize this account's window, or bring it back when it is minimized.
        /// False when there is no window to act on.</summary>
        public static bool Toggle(Account a)
        {
            int pid = PidOf(a);
            if (pid == 0) return false;
            IntPtr w = WindowOf(pid);
            if (w == IntPtr.Zero) return false;
            if (IsMinimized(w)) RestoreWindow(w); else MinimizeWindow(w);
            return true;
        }

        /// <summary>Close this account's Battle.net: asked to close first; if it is still there
        /// after a few seconds (Battle.net can be set to hide in the tray instead of closing)
        /// its process is ended. Games it started keep running.</summary>
        public static bool Close(Account a)
        {
            int pid = PidOf(a);
            if (pid == 0) return false;
            long started = StartOf(pid);
            bool asked = AskToClose(pid);
            Later(asked ? GraceMs : 0, () => { if (StartOf(pid) == started && started != 0) Kill(pid); });
            return true;
        }

        /// <summary>How many Battle.net windows are open (whoever opened them).</summary>
        public static int OpenCount() { return Windowed().Count; }

        /// <summary>True when there are Battle.net windows and every one of them is minimized.</summary>
        public static bool AllMinimized()
        {
            int n = 0;
            foreach (int pid in Windowed())
            {
                IntPtr w = WindowOf(pid);
                if (w == IntPtr.Zero) continue;
                if (!IsMinimized(w)) return false;
                n++;
            }
            return n > 0;
        }

        /// <summary>Minimize every Battle.net window; when every one already is, bring them all back.
        /// Returns how many were acted on.</summary>
        public static int ToggleAll()
        {
            var wins = new List<IntPtr>();
            foreach (int pid in Windowed()) { IntPtr w = WindowOf(pid); if (w != IntPtr.Zero) wins.Add(w); }
            bool allDown = wins.Count > 0;
            foreach (IntPtr w in wins) if (!IsMinimized(w)) allDown = false;
            foreach (IntPtr w in wins)
            {
                if (allDown) RestoreWindow(w);
                else if (!IsMinimized(w)) MinimizeWindow(w);
            }
            return wins.Count;
        }

        /// <summary>Close every Battle.net window (whoever opened it). Games keep running.</summary>
        public static int CloseAll()
        {
            var pids = Windowed();
            var started = new Dictionary<int, long>();
            foreach (int pid in pids) { started[pid] = StartOf(pid); AskToClose(pid); }
            Later(GraceMs, () =>
            {
                foreach (var kv in started) if (kv.Value != 0 && StartOf(kv.Key) == kv.Value) Kill(kv.Key);
            });
            return pids.Count;
        }

        // ---- the real thing ---------------------------------------------------

        private static long RealStartOf(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return 0;
                    if (!string.Equals(p.ProcessName, BattleNet.ProcessName, StringComparison.OrdinalIgnoreCase)) return 0;
                    return p.StartTime.ToUniversalTime().Ticks;
                }
            }
            catch { return 0; }
        }

        private static IntPtr RealWindowOf(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) { p.Refresh(); return p.MainWindowHandle; } }
            catch { return IntPtr.Zero; }
        }

        private static List<int> RealWindowed() { return new List<int>(BattleNet.GetWindowedLauncherPids()); }

        private static bool RealAskToClose(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) return p.CloseMainWindow(); }
            catch { return false; }
        }

        private static void RealKill(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) if (!p.HasExited) p.Kill(); }
            catch { }
        }

        private static void RealLater(int ms, Action what)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { if (ms > 0) Thread.Sleep(ms); what(); } catch { }
            });
        }
    }
}
