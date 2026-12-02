using System;
using System.IO;

namespace MultiLauncher
{
    /// <summary>
    /// The app's name and the file-system locations it uses. The name lives here and
    /// nowhere else: every window title, message, file name and registry value reads it
    /// from this class.
    /// Everything user-specific lives under %LOCALAPPDATA%\MultiLauncher so the program
    /// itself can be run from anywhere.
    /// </summary>
    internal static class AppPaths
    {
        public const string AppName = "MultiLauncher";

        /// <summary>Shown in the window. Keep in step with the version in build/app.rc.</summary>
        public const string Version = "1.4.0";

        /// <summary>The name this app had before it was renamed. Only used to find and
        /// carry over (then remove) what the old version left behind.</summary>
        public const string LegacyAppName = "Battalion";

        public static string DataDir
        {
            get
            {
                string dir = DataDirNoCreate;
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string DataDirNoCreate
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppName);
            }
        }

        /// <summary>The old version's data folder. Never created by this app.</summary>
        public static string LegacyDataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    LegacyAppName);
            }
        }

        public static string ConfigPath { get { return Path.Combine(DataDir, "config.xml"); } }
        public static string LegacyConfigPath { get { return Path.Combine(LegacyDataDir, "config.xml"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "launch.log"); } }

        // Encrypted copies of Blizzard's own config (it lists the remembered account
        // names), so nothing we touch is ever unrecoverable and nothing readable is kept.
        public static string BnetOriginalBackup { get { return Path.Combine(DataDir, "bnet-config.original.bin"); } }
        public static string BnetLastRunBackup { get { return Path.Combine(DataDir, "bnet-config.lastrun.bin"); } }

        /// <summary>Full path to the running exe.</summary>
        public static string ExePath
        {
            get
            {
                try { return System.Reflection.Assembly.GetEntryAssembly().Location; }
                catch { return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName; }
            }
        }

        /// <summary>The Battle.net config that Blizzard maintains for the current Windows user.</summary>
        public static string BattleNetConfigPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Battle.net", "Battle.net.config");
            }
        }
    }
}
