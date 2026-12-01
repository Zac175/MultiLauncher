using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace MultiLauncher
{
    /// <summary>
    /// The update check. A new version is whatever is on the app's GitHub page: the
    /// first heading of CHANGELOG.md there names the newest version, and the exe sits
    /// beside it. So a push is an update, with no release step.
    ///
    /// Nothing is sent but the two requests for those two files, and nothing here ever
    /// reads an account, a setting or the log.
    ///
    /// How a new version takes over (the same hand-over the clean-up uses for a spare
    /// copy): the new exe is downloaded beside this one as MultiLauncher-update.exe and
    /// started with "--replace &lt;this exe&gt; --wait-for &lt;this process&gt;". Once this copy
    /// has closed it copies itself over this exe and starts it with "--tidy", which puts
    /// the downloaded copy in the Recycle Bin. Settings are not touched: they live in
    /// %LOCALAPPDATA%, not beside the program.
    /// </summary>
    internal static class Updater
    {
        public const string Repo = "Zac175/MultiLauncher";
        public const string SpareName = AppPaths.AppName + "-update.exe";
        private const int MinExeBytes = 20000;

        public sealed class Info
        {
            public Version Latest;
            public string Error = "";
            public bool Newer { get { return Error.Length == 0 && Latest != null && Latest > Current; } }
        }

        public static string ChangelogUrl { get { return "https://raw.githubusercontent.com/" + Repo + "/main/CHANGELOG.md"; } }
        public static string ExeUrl { get { return "https://raw.githubusercontent.com/" + Repo + "/main/" + AppPaths.AppName + ".exe"; } }

        public static Version Current { get { return Parse(AppPaths.Version) ?? new Version(0, 0); } }

        /// <summary>"1.2" or "1.2.3" (a leading v allowed) as a version; null for anything else.</summary>
        public static Version Parse(string text)
        {
            if (text == null) return null;
            var m = Regex.Match(text.Trim(), @"^[vV]?(\d{1,5})\.(\d{1,5})(?:\.(\d{1,5}))?(?:\.(\d{1,5}))?$");
            if (!m.Success) return null;
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
            int c = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            int d = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
            return new Version(a, b, c, d);
        }

        /// <summary>The version the changelog's first heading names
        /// ("# MultiLauncher 1.1.0: What is new"); null when it names none.</summary>
        public static Version LatestIn(string changelog)
        {
            if (string.IsNullOrEmpty(changelog)) return null;
            foreach (string raw in changelog.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                var m = Regex.Match(line, @"^#\s+" + Regex.Escape(AppPaths.AppName) + @"\s+[vV]?(\d+(?:\.\d+){1,3})\b");
                return m.Success ? Parse(m.Groups[1].Value) : null;   // the FIRST line with text decides
            }
            return null;
        }

        private static void PrepareTls()
        {
            // GitHub needs TLS 1.2 (3072); 1.3 (12288) where Windows has it
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
        }

        private static WebClient Client()
        {
            var wc = new WebClient();
            wc.Headers["User-Agent"] = AppPaths.AppName + "/" + AppPaths.Version;
            return wc;
        }

        /// <summary>Asks GitHub which version is newest. Never throws.</summary>
        public static Info Check()
        {
            var info = new Info();
            try
            {
                PrepareTls();
                string text;
                using (var wc = Client()) text = wc.DownloadString(ChangelogUrl);
                info.Latest = LatestIn(text);
                if (info.Latest == null) info.Error = "The page did not say which version is newest.";
            }
            catch (Exception ex) { info.Error = ex.Message; }
            return info;
        }

        /// <summary>Why a downloaded file is not the update that was promised, or "" when
        /// it is: a program of this name, newer than the one running.</summary>
        public static string WhyNot(string path, Version atLeast)
        {
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < MinExeBytes) return "The downloaded file is too small to be the program.";
                if (Cleanup.ProductOf(path) != AppPaths.AppName) return "The downloaded file is not " + AppPaths.AppName + ".";
                Version got = Parse(FileVersionInfo.GetVersionInfo(path).FileVersion);
                if (got == null) return "The downloaded file does not say which version it is.";
                if (got <= Current) return "The downloaded file is version " + Show(got) + ", not newer than this one.";
                if (atLeast != null && got < atLeast) return "The downloaded file is version " + Show(got) + ", older than the " + Show(atLeast) + " that was announced.";
                return "";
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>"1.1.0" (no trailing .0 of the fourth part).</summary>
        public static string Show(Version v)
        {
            if (v == null) return "?";
            return v.Revision > 0 ? v.ToString(4) : v.ToString(3);
        }

        /// <summary>Downloads the exe beside this one. Returns "" and the file's path, or
        /// why it failed (and no file is left behind).</summary>
        public static string Download(Version expect, out string spare)
        {
            spare = null;
            string dir = Path.GetDirectoryName(AppPaths.ExePath);
            string tmp = Path.Combine(dir, AppPaths.AppName + "-update.tmp");
            string dest = Path.Combine(dir, SpareName);
            try
            {
                PrepareTls();
                using (var wc = Client()) wc.DownloadFile(ExeUrl, tmp);
                string why = WhyNot(tmp, expect);
                if (why.Length > 0) { TryDelete(tmp); return why; }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                spare = dest;
                return "";
            }
            catch (Exception ex) { TryDelete(tmp); return ex.Message; }
        }

        /// <summary>Starts the downloaded copy, which takes this exe's place once this
        /// process has closed. The caller closes the app right after.</summary>
        public static bool StartTakeOver(string spare)
        {
            try
            {
                Process.Start(spare, "--replace \"" + AppPaths.ExePath + "\" --wait-for " + Process.GetCurrentProcess().Id);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Run by the downloaded copy: wait for the old one to close, become
        /// <paramref name="target"/>, start it. Returns 0 when the new version is running.</summary>
        public static int TakeOver(string target, int waitForPid, string self)
        {
            try
            {
                if (waitForPid > 0)
                {
                    try { Process.GetProcessById(waitForPid).WaitForExit(15000); } catch { }
                }
                // only ever over a program of this name (or where there is none)
                if (File.Exists(target) && Cleanup.ProductOf(target) != AppPaths.AppName) return 2;
                Exception last = null;
                for (int n = 0; n < 25; n++)             // it may still be closing
                {
                    try { File.Copy(self, target, true); last = null; break; }
                    catch (Exception ex) { last = ex; System.Threading.Thread.Sleep(200); }
                }
                if (last != null) return 3;
                Process.Start(target, "--tidy \"" + self + "\"");
                return 0;
            }
            catch { return 1; }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
