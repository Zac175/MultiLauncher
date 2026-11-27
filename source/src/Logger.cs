using System;
using System.IO;
using System.Text;

namespace MultiLauncher
{
    /// <summary>
    /// Small append-only logger. Writes to launch.log in the app's data folder, keeping
    /// the previous run as launch.prev.log. Also raises an event so a live progress
    /// window can echo each line as it happens. Account names are removed from every
    /// line before it is written or shown (see <see cref="Redact"/>).
    /// </summary>
    internal sealed class Logger
    {
        private readonly object _gate = new object();
        private readonly string _path;

        /// <summary>Raised for every line written (already timestamped).</summary>
        public event Action<string> LineWritten;

        public Logger(string path)
        {
            _path = path;
        }

        /// <summary>Rotate the current log to *.prev.log so each run starts clean.</summary>
        public void StartNewRun()
        {
            try
            {
                if (File.Exists(_path))
                {
                    string prev = Path.Combine(Path.GetDirectoryName(_path),
                        Path.GetFileNameWithoutExtension(_path) + ".prev" + Path.GetExtension(_path));
                    if (File.Exists(prev)) File.Delete(prev);
                    File.Move(_path, prev);
                }
            }
            catch { /* logging must never throw */ }
        }

        public void Log(string message)
        {
            string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}", DateTime.Now, Redact.Scrub(message));
            lock (_gate)
            {
                try { File.AppendAllText(_path, line + Environment.NewLine, new UTF8Encoding(false)); }
                catch { /* ignore */ }
            }
            var handler = LineWritten;
            if (handler != null)
            {
                try { handler(line); } catch { }
            }
        }

        public void Log(string format, params object[] args)
        {
            Log(string.Format(format, args));
        }
    }
}
