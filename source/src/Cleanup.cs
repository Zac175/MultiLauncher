using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace MultiLauncher
{
    internal enum CleanupKind
    {
        /// <summary>The copy named MultiLauncher.exe in this folder is older than the one running.</summary>
        ReplaceMain,
        /// <summary>The program this app used to be (Battalion.exe).</summary>
        OldProgram,
        /// <summary>Another copy of this app beside the one running.</summary>
        OtherCopy,
        /// <summary>A shortcut to the old program.</summary>
        Shortcut,
        /// <summary>The old version's data folder (it holds emails in readable text).</summary>
        DataFolder,
        /// <summary>The old version's entry in Windows startup.</summary>
        StartupEntry
    }

    internal sealed class CleanupItem
    {
        public CleanupKind Kind;
        public string Path;
        public string Say;
    }

    /// <summary>
    /// Finds and removes what older versions left on this PC: the program this app used to
    /// be (Battalion.exe) and its shortcuts, spare copies of this app beside the one that
    /// is running, the old data folder (whose settings file, logs and Battle.net config
    /// copies hold account emails in readable text) and the old startup entry.
    /// A file is only ever counted as ours when its own version details say so.
    /// Programs and shortcuts go to the Recycle Bin; the old data folder is deleted for good.
    /// </summary>
    internal static class Cleanup
    {
        // ---- finding -----------------------------------------------------------

        public static List<CleanupItem> Find()
        {
            string legacyTarget = null;
            try { legacyTarget = Startup.LegacyTarget(); } catch { }
            bool legacyStartup = false;
            try { legacyStartup = Startup.LegacyEnabled(); } catch { }
            return Find(AppPaths.ExePath, AppPaths.LegacyDataDir,
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), legacyTarget, legacyStartup);
        }

        public static List<CleanupItem> Find(string exePath, string legacyDataDir, string desktopDir, string legacyRunTarget, bool legacyStartup)
        {
            var found = new List<CleanupItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<CleanupKind, string, string> add = (kind, path, say) =>
            {
                if (seen.Add(kind + "|" + path)) found.Add(new CleanupItem { Kind = kind, Path = path, Say = say });
            };

            string self = Full(exePath);
            string dir = Path.GetDirectoryName(self);
            string main = Path.Combine(dir, AppPaths.AppName + ".exe");
            bool selfIsMain = Same(self, main);

            // The copy with the proper name is older than this one: take its place.
            if (!selfIsMain && File.Exists(main) && ProductOf(main) == AppPaths.AppName && Newer(self, main))
                add(CleanupKind.ReplaceMain, main, "Replace the older " + AppPaths.AppName + ".exe in this folder with this newer copy");

            // Other programs of ours beside this one.
            foreach (var f in Files(dir, "*.exe"))
            {
                if (Same(f, self) || Same(f, main)) continue;
                string product = ProductOf(f);
                if (product == AppPaths.AppName)
                    add(CleanupKind.OtherCopy, f, Path.GetFileName(f) + "  (a spare copy of " + AppPaths.AppName + ", in " + dir + ")");
                else if (product == AppPaths.LegacyAppName)
                    add(CleanupKind.OldProgram, f, f + "  (the old program)");
            }

            // The old program's own folder: next to this one, and wherever Windows startup points.
            var oldDirs = new List<string>();
            try { oldDirs.Add(Path.Combine(Path.GetDirectoryName(dir) ?? dir, AppPaths.LegacyAppName)); } catch { }
            if (!string.IsNullOrEmpty(legacyRunTarget))
            {
                try { oldDirs.Add(Path.GetDirectoryName(Full(legacyRunTarget))); } catch { }
            }
            foreach (var d in oldDirs)
            {
                if (string.IsNullOrEmpty(d) || Same(d, dir) || !Directory.Exists(d)) continue;
                foreach (var f in Files(d, "*.exe"))
                    if (ProductOf(f) == AppPaths.LegacyAppName) add(CleanupKind.OldProgram, f, f + "  (the old program)");
                foreach (var f in Files(d, AppPaths.LegacyAppName + "*.lnk"))
                    add(CleanupKind.Shortcut, f, f + "  (shortcut)");
            }

            if (!string.IsNullOrEmpty(desktopDir))
                foreach (var f in Files(desktopDir, AppPaths.LegacyAppName + "*.lnk"))
                    add(CleanupKind.Shortcut, f, "Desktop shortcut \"" + Path.GetFileNameWithoutExtension(f) + "\"");

            if (HasFiles(legacyDataDir))
                add(CleanupKind.DataFolder, legacyDataDir, "The old " + AppPaths.LegacyAppName + " settings folder  (its files hold your account emails in plain text)");

            if (legacyStartup)
                add(CleanupKind.StartupEntry, AppPaths.LegacyAppName, AppPaths.LegacyAppName + "'s entry in Windows startup  (this app takes its place)");

            return found;
        }

        /// <summary>A short fingerprint of a set of finds, so "no" is remembered for exactly
        /// that set and a new leftover is asked about again.</summary>
        public static string Signature(List<CleanupItem> items)
        {
            var parts = new List<string>();
            foreach (var i in items) parts.Add((int)i.Kind + "|" + (i.Path ?? "").ToLowerInvariant());
            parts.Sort(StringComparer.Ordinal);
            using (var sha = SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", parts.ToArray())));
                return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>The product name in a program's version details ("MultiLauncher",
        /// "Battalion"), or null. This is what marks a file as one of ours.</summary>
        public static string ProductOf(string path)
        {
            try
            {
                string p = FileVersionInfo.GetVersionInfo(path).ProductName;
                return string.IsNullOrEmpty(p) ? null : p.Trim();
            }
            catch { return null; }
        }

        private static bool Newer(string a, string b)
        {
            try { return File.GetLastWriteTimeUtc(a) > File.GetLastWriteTimeUtc(b).AddSeconds(2); }
            catch { return false; }
        }

        private static string Full(string p)
        {
            try { return Path.GetFullPath(p); } catch { return p; }
        }

        private static bool Same(string a, string b)
        {
            return string.Equals(Full(a).TrimEnd('\\', '/'), Full(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        private static string[] Files(string dir, string pattern)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : new string[0]; }
            catch { return new string[0]; }
        }

        // ---- removing ----------------------------------------------------------

        /// <summary>Remove what was found. Returns how many things could not be removed.
        /// <paramref name="restartAs"/> is set when this copy took the place of the older
        /// MultiLauncher.exe: the caller starts that file and closes.</summary>
        public static int Remove(List<CleanupItem> items, string exePath, out string restartAs)
        {
            restartAs = null;
            int failed = 0;
            foreach (var i in items)
            {
                try
                {
                    switch (i.Kind)
                    {
                        case CleanupKind.ReplaceMain:
                            File.Copy(exePath, i.Path, true);
                            string cfg = exePath + ".config";
                            if (File.Exists(cfg)) { try { File.Copy(cfg, i.Path + ".config", true); } catch { } }
                            restartAs = i.Path;
                            Startup.ExeOverride = i.Path;   // any startup entry written from here on names that file
                            break;
                        case CleanupKind.OldProgram:
                        case CleanupKind.OtherCopy:
                            if (!Recycle(i.Path)) failed++;
                            else if (File.Exists(i.Path + ".config") && !Same(i.Path + ".config", exePath + ".config")) Recycle(i.Path + ".config");
                            break;
                        case CleanupKind.Shortcut:
                            if (!Recycle(i.Path)) failed++;
                            break;
                        case CleanupKind.DataFolder:
                            failed += RemoveFiles(i.Path);
                            break;
                        case CleanupKind.StartupEntry:
                            // Replaced by an entry for this app, so "runs at Windows login" stays as it was.
                            Startup.Enable();
                            break;
                    }
                }
                catch { failed++; }
            }
            return failed;
        }

        /// <summary>After this copy has taken over as MultiLauncher.exe: put the copy it was
        /// started from in the Recycle Bin. Only a file beside this one that is itself a
        /// copy of this app is ever touched.</summary>
        public static void Tidy(string spare)
        {
            try
            {
                string self = Full(AppPaths.ExePath);
                spare = Full(spare);
                if (Same(spare, self)) return;
                if (!Same(Path.GetDirectoryName(spare), Path.GetDirectoryName(self))) return;
                if (!File.Exists(spare) || ProductOf(spare) != AppPaths.AppName) return;
                for (int n = 0; n < 25; n++)          // it is still closing: give it a few seconds
                {
                    if (Recycle(spare) || !File.Exists(spare)) return;
                    System.Threading.Thread.Sleep(200);
                }
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        /// <summary>Send one file to the Recycle Bin. True if it is gone afterwards.</summary>
        public static bool Recycle(string path)
        {
            if (!File.Exists(path)) return true;
            try
            {
                var op = new SHFILEOPSTRUCT
                {
                    wFunc = 3,                                   // FO_DELETE
                    pFrom = path + "\0\0",
                    fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400   // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
                };
                SHFileOperation(ref op);
            }
            catch (DllNotFoundException) { TryDelete(path); }       // not Windows (the tests)
            catch (EntryPointNotFoundException) { TryDelete(path); }
            catch { }
            return !File.Exists(path);
        }

        private static void TryDelete(string path)
        {
            try { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); } catch { }
        }

        // ---- the old data folder ---------------------------------------------

        public static bool HasFiles(string dir)
        {
            try
            {
                return Directory.Exists(dir) &&
                       Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length > 0;
            }
            catch { return false; }
        }

        /// <summary>Delete every file in a folder for good, then the folder. Returns the
        /// number of files it could not delete.</summary>
        public static int RemoveFiles(string dir)
        {
            int failed = 0;
            if (!Directory.Exists(dir)) return 0;
            string[] files;
            try { files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories); }
            catch { return 1; }
            foreach (var f in files)
            {
                try
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                }
                catch { failed++; }
            }
            if (failed == 0)
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            return failed;
        }
    }
}
