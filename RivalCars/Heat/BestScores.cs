using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Most winnings of a run in each mode, and most wins in Dogfight, in a file of their own. No game calls.</summary>
    sealed class BestScores
    {
        readonly string path;
        Dictionary<RunMode, int> best = None();
        /// <summary>Some aren't in the file yet.</summary>
        bool unsaved;

        public BestScores(string path)
        {
            this.path = path;
        }

        /// <summary>The file was read, or there is none. Until then, nothing is written.</summary>
        public bool Known { get; private set; }

        public int this[RunMode mode] => best[mode];

        /// <summary>Scores stay as they are if the file can't be read.</summary>
        public void Load()
        {
            Dictionary<RunMode, int> read;
            try
            {
                read = Parse(File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return;
            }
            best = best.ToDictionary(b => b.Key, b => Math.Max(unsaved ? b.Value : 0, read[b.Key]));
            Known = true;
            Save();
        }

        /// <summary>
        /// Keeps winnings that are the most in their mode, and is true for those. saved is false while some score isn't in the file;
        /// the next Load or Beat tries again.
        /// </summary>
        public bool Beat(RunMode mode, int winnings, out bool saved)
        {
            if (!Known)
            {
                Load();
            }
            bool most = winnings > best[mode];
            if (most)
            {
                best[mode] = winnings;
                unsaved = true;
            }
            saved = Save();
            return most && Known;
        }

        bool Save()
        {
            if (!unsaved)
            {
                return true;
            }
            if (!Known)
            {
                return false;
            }
            try
            {
                string text = string.Concat(best.Select(b => RunRules.NameOf(b.Key) + " = " + b.Value.ToString(CultureInfo.InvariantCulture) + "\n"));
                SafeFile.Write(path, new UTF8Encoding(false).GetBytes(text));
                unsaved = false;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
            return true;
        }

        static Dictionary<RunMode, int> None() => Enum.GetValues(typeof(RunMode)).Cast<RunMode>().ToDictionary(m => m, m => 0);

        static Dictionary<RunMode, int> Parse(string[] lines)
        {
            Dictionary<RunMode, int> read = None();
            foreach (string[] parts in lines.Select(l => l.Split('=')).Where(p => p.Length == 2))
            {
                if (Enum.TryParse(parts[0].Trim(), true, out RunMode mode) && read.ContainsKey(mode)
                    && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int score))
                {
                    read[mode] = Math.Max(0, score);
                }
            }
            return read;
        }
    }
}
