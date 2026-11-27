using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MultiLauncher
{
    /// <summary>
    /// Everything that pokes at Blizzard's Battle.net install and config file.
    ///
    /// The account-reordering trick: Battle.net keeps a comma-separated list of
    /// remembered accounts in Battle.net.config under Client.SavedAccountNames and
    /// auto-signs into whichever is FIRST. We edit only that one value, byte-for-byte
    /// leaving the rest of the file alone (no JSON round-trip), so nothing else in
    /// Blizzard's config can be disturbed.
    /// </summary>
    internal static class BattleNet
    {
        public const string ProcessName = "Battle.net";

        // Matches:  "SavedAccountNames" : "….."   capturing (prefix)(value)(closing quote)
        private static readonly Regex SavedAccountsRx = new Regex(
            "(\"SavedAccountNames\"\\s*:\\s*\")((?:[^\"\\\\]|\\\\.)*)(\")",
            RegexOptions.Compiled);

        // ---- finding Battle.net.exe -------------------------------------------

        /// <summary>Best-effort auto-detect of Battle.net.exe. Returns null if not found.</summary>
        public static string FindBattleNetExe()
        {
            var candidates = new List<string>();

            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (!string.IsNullOrEmpty(pf86))
                candidates.Add(Path.Combine(pf86, "Battle.net", "Battle.net.exe"));

            string pf = Environment.GetEnvironmentVariable("ProgramFiles");
            if (!string.IsNullOrEmpty(pf))
                candidates.Add(Path.Combine(pf, "Battle.net", "Battle.net.exe"));

            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                try
                {
                    using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var key = baseKey.OpenSubKey(
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Battle.net"))
                    {
                        if (key != null)
                        {
                            string icon = key.GetValue("DisplayIcon") as string;
                            if (!string.IsNullOrEmpty(icon))
                                candidates.Add(icon.Trim('"'));
                            string loc = key.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrEmpty(loc))
                                candidates.Add(Path.Combine(loc, "Battle.net.exe"));
                        }
                    }
                }
                catch { /* ignore registry hiccups */ }
            }

            foreach (var c in candidates)
            {
                try { if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c; }
                catch { }
            }
            return null;
        }

        // ---- reading / writing the config file (byte-faithful) ----------------

        public sealed class RawConfig
        {
            public string Text;
            public bool HasBom;
        }

        /// <summary>Read Battle.net.config as text, remembering whether it had a UTF-8 BOM.
        /// Retries briefly in case a starting Battle.net instance is touching the file.</summary>
        public static RawConfig ReadConfig(string path, int retries = 4)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                    string text = new UTF8Encoding(false).GetString(bytes);
                    if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
                    return new RawConfig { Text = text, HasBom = bom };
                }
                catch
                {
                    if (attempt >= retries) throw;
                    System.Threading.Thread.Sleep(1500);
                }
            }
        }

        /// <summary>Suffix of the sibling temp file used while writing.</summary>
        public const string TempSuffix = ".launcher.tmp";

        public static void WriteConfig(string path, RawConfig cfg, int retries = 4)
        {
            var enc = new UTF8Encoding(cfg.HasBom);
            string tmp = path + TempSuffix;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    // Write to a sibling temp file, then swap it in atomically, so a crash or
                    // disk-full mid-write can never leave Blizzard's config truncated/corrupt.
                    File.WriteAllText(tmp, cfg.Text, enc);
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                    return;
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    if (attempt >= retries) throw;
                    System.Threading.Thread.Sleep(1500);
                }
            }
        }

        // ---- encrypted copies of the config ------------------------------------
        // Blizzard's file lists the remembered account names in readable text, so a
        // safety copy of it is only ever kept encrypted.

        /// <summary>Save an encrypted copy of the config file at <paramref name="backupPath"/>.</summary>
        public static void BackupConfig(string configPath, string backupPath)
        {
            byte[] plain = File.ReadAllBytes(configPath);
            try
            {
                string tmp = backupPath + ".tmp";
                File.WriteAllBytes(tmp, Crypto.ProtectBytes(plain));
                if (File.Exists(backupPath)) File.Delete(backupPath);
                File.Move(tmp, backupPath);
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        /// <summary>Put an encrypted copy back as Blizzard's config file.</summary>
        public static void RestoreBackup(string backupPath, string configPath)
        {
            byte[] plain = Crypto.UnprotectBytes(File.ReadAllBytes(backupPath));
            try
            {
                string tmp = configPath + TempSuffix;
                File.WriteAllBytes(tmp, plain);
                if (File.Exists(configPath)) File.Replace(tmp, configPath, null);
                else File.Move(tmp, configPath);
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        /// <summary>Parse the remembered-accounts list. Returns null if the key is absent.</summary>
        public static List<string> GetSavedAccounts(string text)
        {
            Match m = SavedAccountsRx.Match(text);
            if (!m.Success) return null;
            string raw = JsonUnescape(m.Groups[2].Value);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (var item in raw.Split(','))
            {
                string t = item.Trim();
                if (t.Length > 0 && seen.Add(t)) list.Add(t);
            }
            return list;
        }

        /// <summary>Replace the remembered-accounts value, touching nothing else in the file.
        /// Returns false if the key is not present.</summary>
        public static bool SetSavedAccounts(RawConfig cfg, IEnumerable<string> accounts)
        {
            if (!SavedAccountsRx.IsMatch(cfg.Text)) return false;
            string joined = string.Join(",", new List<string>(accounts).ToArray());
            string escaped = JsonEscape(joined);
            bool done = false;
            cfg.Text = SavedAccountsRx.Replace(cfg.Text, m =>
            {
                done = true;
                return m.Groups[1].Value + escaped + m.Groups[3].Value;
            }, 1);
            return done;
        }

        /// <summary>Move <paramref name="email"/> to the front of the remembered list.
        /// Returns false (and leaves the file unchanged) if that account isn't remembered.</summary>
        public static bool SetFirstAccount(RawConfig cfg, string email)
        {
            var accounts = GetSavedAccounts(cfg.Text);
            if (accounts == null) return false;
            string match = null;
            foreach (var a in accounts)
                if (string.Equals(a, email, StringComparison.OrdinalIgnoreCase)) { match = a; break; }
            if (match == null) return false;

            var ordered = new List<string> { match };
            foreach (var a in accounts)
                if (!string.Equals(a, email, StringComparison.OrdinalIgnoreCase)) ordered.Add(a);
            return SetSavedAccounts(cfg, ordered);
        }

        /// <summary>Detect whether "Allow multiple instances of Battle.net" appears enabled.
        /// Returns true/false, or null if the setting can't be found in the file.</summary>
        public static bool? DetectMultipleInstances(string text)
        {
            // The exact key name has drifted across Battle.net versions, so match loosely.
            var rx = new Regex("\"[^\"]*(?:multiple[^\"]*instance|instance[^\"]*multiple)[^\"]*\"\\s*:\\s*\"?(true|false)\"?",
                RegexOptions.IgnoreCase);
            Match m = rx.Match(text);
            if (!m.Success) return null;
            return string.Equals(m.Groups[1].Value, "true", StringComparison.OrdinalIgnoreCase);
        }

        // ---- process helpers --------------------------------------------------

        public static Process[] GetLauncherProcesses()
        {
            try { return Process.GetProcessesByName(ProcessName); }
            catch { return new Process[0]; }
        }

        public static int GetLauncherCount()
        {
            return GetLauncherProcesses().Length;
        }

        /// <summary>PIDs of Battle.net processes that currently own a visible main window.
        /// (CEF spawns several windowless "Battle.net" helper processes per instance, so
        /// counting only windowed ones is how we tell real launcher windows apart.)</summary>
        public static HashSet<int> GetWindowedLauncherPids()
        {
            var set = new HashSet<int>();
            foreach (var p in GetLauncherProcesses())
            {
                try
                {
                    p.Refresh();
                    if (p.MainWindowHandle != IntPtr.Zero) set.Add(p.Id);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            return set;
        }

        // ---- tiny JSON string (un)escaper -------------------------------------

        private static string JsonEscape(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        private static string JsonUnescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                switch (n)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 < s.Length)
                        {
                            int code;
                            if (int.TryParse(s.Substring(i + 1, 4),
                                System.Globalization.NumberStyles.HexNumber,
                                System.Globalization.CultureInfo.InvariantCulture, out code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                        }
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }
    }
}
