using System;
using Microsoft.Win32;

namespace MultiLauncher
{
    /// <summary>
    /// Registers the app to run quietly at Windows login via the per-user Run key
    /// (no admin rights needed). The startup command runs the exe with --startup,
    /// which launches all accounts headlessly and exits.
    /// </summary>
    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = AppPaths.AppName;
        private const string LegacyValueName = AppPaths.LegacyAppName;

        public const string StartupArg = "--startup";

        /// <summary>Set when this copy has just taken the place of MultiLauncher.exe and is
        /// about to hand over to it: the startup entry must name that file, not this one.</summary>
        public static string ExeOverride;

        private static string Exe { get { return ExeOverride ?? AppPaths.ExePath; } }

        private static string Command
        {
            get { return "\"" + Exe + "\" " + StartupArg; }
        }

        public static void Enable()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) return;
                key.SetValue(ValueName, Command, RegistryValueKind.String);
                // The old version's entry would open everything a second time.
                if (key.GetValue(LegacyValueName) != null)
                    key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            }
        }

        public static void Disable()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            {
                if (key == null) return;
                if (key.GetValue(ValueName) != null)
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                if (key.GetValue(LegacyValueName) != null)
                    key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
            }
        }

        public static void Set(bool enabled)
        {
            if (enabled) Enable(); else Disable();
        }

        /// <summary>True if a startup entry exists for this app.</summary>
        public static bool IsEnabled()
        {
            return Has(ValueName);
        }

        /// <summary>True if the old version's startup entry is still there.</summary>
        public static bool LegacyEnabled()
        {
            return Has(LegacyValueName);
        }

        /// <summary>The program the old version's startup entry runs, or null.</summary>
        public static string LegacyTarget()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string v = key == null ? null : key.GetValue(LegacyValueName) as string;
                    if (string.IsNullOrEmpty(v)) return null;
                    v = v.Trim();
                    if (v.StartsWith("\"")) { int end = v.IndexOf('"', 1); return end > 1 ? v.Substring(1, end - 1) : null; }
                    int sp = v.IndexOf(" --", StringComparison.Ordinal);
                    return sp > 0 ? v.Substring(0, sp) : v;
                }
            }
            catch { return null; }
        }

        private static bool Has(string name)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    return key != null && key.GetValue(name) as string != null;
                }
            }
            catch { return false; }
        }

        /// <summary>True if the startup entry exists AND points at this exact exe location
        /// (i.e. the exe hasn't been moved since it was registered).</summary>
        public static bool IsCurrent()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                string v = key == null ? null : key.GetValue(ValueName) as string;
                if (string.IsNullOrEmpty(v)) return false;
                return v.IndexOf(Exe, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
    }
}
