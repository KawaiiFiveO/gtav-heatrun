using System;
using System.Collections.Generic;
using System.IO;

namespace RivalCars.Heat
{
    /// <summary>Names of the voice files heard so far, kept in a file for the next runs. No game calls.</summary>
    sealed class HeardVoices
    {
        readonly string path;
        readonly Action<string> log;
        int saved;

        public HeardVoices(string path, Action<string> log)
        {
            this.path = path;
            this.log = log;
            Try(() => Names.UnionWith(File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>()));
            saved = Names.Count;
        }

        public HashSet<string> Names { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Call after each line, with its file.</summary>
        public void Save(string latest)
        {
            // Some start over: the file is written again.
            bool more = Names.Count == saved + 1;
            Try(() =>
            {
                if (more)
                {
                    File.AppendAllText(path, latest + "\n");
                }
                else
                {
                    File.WriteAllText(path, string.Join("\n", Names) + "\n");
                }
            });
            saved = Names.Count;
        }

        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("voices heard: " + e.Message);
            }
        }
    }
}
