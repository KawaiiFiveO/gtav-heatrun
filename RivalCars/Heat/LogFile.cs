using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace RivalCars.Heat
{
    /// <summary>
    /// A log, opened at its first line. After one that can't be written, lines are left out until Retry: a log never ends a run.
    /// No game calls.
    /// </summary>
    sealed class LogFile : IDisposable
    {
        readonly string dir, name, header;
        StreamWriter writer;
        bool failed;

        /// <summary>header is the first line; null for none.</summary>
        public LogFile(string dir, string name, string header)
        {
            this.dir = dir;
            this.name = name;
            this.header = header;
        }

        public void Write(string line)
        {
            if (failed)
            {
                return;
            }
            try
            {
                if (writer == null)
                {
                    Open();
                }
                writer.WriteLine(line);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                failed = true;
                Dispose();
            }
        }

        public void Retry() => failed = false;

        public void Dispose()
        {
            try
            {
                writer?.Dispose();
            }
            catch (IOException)
            {
                // The last line, again.
            }
            writer = null;
        }

        void Open()
        {
            string path = Path.Combine(dir, name);
            if (header != null && File.Exists(path) && File.ReadLines(path).FirstOrDefault() != header)
            {
                // It has other columns.
                string time = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                File.Move(path, Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + "-" + time + Path.GetExtension(name)));
            }
            bool fresh = !File.Exists(path) || new FileInfo(path).Length == 0;
            writer = new StreamWriter(path, true, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (fresh && header != null)
            {
                writer.WriteLine(header);
            }
        }
    }
}
