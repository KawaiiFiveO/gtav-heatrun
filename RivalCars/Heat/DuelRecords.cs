using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>1v1 races won and lost against each rival, by name, in a file of their own: "Keisuke = 3 - 1". No game calls.</summary>
    sealed class DuelRecords
    {
        readonly string path;
        Dictionary<string, (int Won, int Lost)> saved = Empty();
        /// <summary>Not in the file yet.</summary>
        readonly Dictionary<string, (int Won, int Lost)> added = Empty();

        public DuelRecords(string path)
        {
            this.path = path;
        }

        static Dictionary<string, (int Won, int Lost)> Empty() => new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The player's wins and losses.</summary>
        public (int Won, int Lost) Against(string name) => Sum(saved, added, name);

        static (int Won, int Lost) Sum(Dictionary<string, (int Won, int Lost)> a, Dictionary<string, (int Won, int Lost)> b, string name)
        {
            a.TryGetValue(name, out (int Won, int Lost) x);
            b.TryGetValue(name, out (int Won, int Lost) y);
            return (x.Won + y.Won, x.Lost + y.Lost);
        }

        /// <summary>Reads the file; the records stay as they are if it can't be read.</summary>
        public void Load() => Read(out _);

        /// <summary>Counts a race. False while it isn't in the file; the next one tries again. A rival with no name has no record.</summary>
        public bool Add(string name, bool won)
        {
            if (name.Length > 0)
            {
                (int Won, int Lost) before = Sum(added, Empty(), name);
                added[name] = won ? (before.Won + 1, before.Lost) : (before.Won, before.Lost + 1);
            }
            if (added.Count == 0)
            {
                return true;
            }
            if (!Read(out List<string> others))
            {
                return false;
            }
            Dictionary<string, (int Won, int Lost)> all = Empty();
            foreach (string each in saved.Keys.Union(added.Keys, StringComparer.OrdinalIgnoreCase))
            {
                all[each] = Against(each);
            }
            try
            {
                string text = string.Concat(others.Concat(all.Select(r => string.Format(CultureInfo.InvariantCulture, "{0} = {1} - {2}", r.Key, r.Value.Won, r.Value.Lost))).Select(l => l + "\n"));
                SafeFile.Write(path, new UTF8Encoding(false).GetBytes(text));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
            saved = all;
            added.Clear();
            return true;
        }

        /// <summary>others are the lines with no record.</summary>
        bool Read(out List<string> others)
        {
            others = new List<string>();
            string[] lines;
            try
            {
                lines = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
            Dictionary<string, (int Won, int Lost)> read = Empty();
            foreach (string line in lines.Where(l => l.Trim().Length > 0))
            {
                if (Parse(line, out string name, out (int, int) record))
                {
                    read[name] = record;
                }
                else
                {
                    others.Add(line);
                }
            }
            saved = read;
            return true;
        }

        static bool Parse(string line, out string name, out (int Won, int Lost) record)
        {
            int at = line.LastIndexOf('=');
            name = at < 0 ? "" : line.Substring(0, at).Trim();
            string[] counts = line.Substring(at + 1).Split('-');
            record = default;
            return name.Length > 0 && counts.Length == 2
                && int.TryParse(counts[0], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out record.Won)
                && int.TryParse(counts[1], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out record.Lost);
        }
    }
}
