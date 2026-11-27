using System;
using System.Windows.Forms;

namespace MultiLauncher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string mode = null, tidy = null;
            for (int n = 0; n < args.Length; n++)
            {
                // "--tidy <file>": this copy has just taken over from <file> (see Cleanup).
                if (string.Equals((args[n] ?? "").Trim(), "--tidy", StringComparison.OrdinalIgnoreCase) && n + 1 < args.Length) tidy = args[n + 1];
            }
            foreach (var a in args)
            {
                string s = (a ?? "").Trim().ToLowerInvariant();
                if (s == "--startup" || s == "/startup") mode = "startup";
                else if (s == "--launch" || s == "/launch") mode = "launch";
                else if (s == "--help" || s == "/?" || s == "-h") mode = "help";
            }

            if (mode == "help")
            {
                MessageBox.Show(
                    AppPaths.AppName + " - open all your Battle.net accounts at once.\n\n" +
                    "Run with no arguments to open settings.\n" +
                    "  --startup   Launch all accounts silently (used at Windows login).\n" +
                    "  --launch    Close open launchers and reopen every account (shows progress).",
                    AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            if (mode == "startup")
            {
                return RunHeadless();
            }

            if (tidy != null) Cleanup.Tidy(tidy);

            Native.TryEnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (mode == "launch")
            {
                var cfg = AppConfig.Load();
                Theme.Use(cfg.LightMode);
                cfg.CloseExistingFirst = true; // a manual relaunch always refreshes everything
                Application.Run(new LaunchForm(cfg, false));
                return 0;
            }

            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>Silent login-time run: no windows, just do the work and log it.</summary>
        private static int RunHeadless()
        {
            var logger = new Logger(AppPaths.LogPath);
            logger.StartNewRun();
            try
            {
                var cfg = AppConfig.Load();
                var engine = new LaunchEngine(cfg, logger, () => false);
                LaunchResult r = engine.Run(true);
                return r.Failed ? 1 : 0;
            }
            catch (Exception ex)
            {
                logger.Log("FATAL: {0}", ex.Message);
                return 1;
            }
        }
    }
}
