using System;
using System.IO;

namespace MultiLauncher
{
    /// <summary>
    /// What the old version (it was called Battalion) left on this PC: a data folder whose
    /// settings file, logs and Battle.net config copies hold account emails in readable
    /// text, a startup entry, and a desktop shortcut. The settings are carried over
    /// automatically (see <see cref="AppConfig.Load()"/>); this class finds and removes
    /// the leftovers once the user says so.
    /// </summary>
    internal static class Legacy
    {
        private static string ShortcutPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    AppPaths.LegacyAppName + " - launch all.lnk");
            }
        }

        /// <summary>True if the old data folder still holds files.</summary>
        public static bool HasFiles()
        {
            return HasFiles(AppPaths.LegacyDataDir);
        }

        public static bool HasFiles(string dir)
        {
            try
            {
                return Directory.Exists(dir) &&
                       Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length > 0;
            }
            catch { return false; }
        }

        /// <summary>Delete the old data folder, startup entry and desktop shortcut.
        /// Returns the number of files it could not delete.</summary>
        public static int Remove()
        {
            int failed = RemoveFiles(AppPaths.LegacyDataDir);
            // The old startup entry is replaced by one for this app, so "runs at Windows
            // login" stays the way it was.
            try { if (Startup.LegacyEnabled()) Startup.Enable(); } catch { }
            try { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); } catch { failed++; }
            return failed;
        }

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
