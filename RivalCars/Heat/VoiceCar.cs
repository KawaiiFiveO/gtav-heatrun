using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace RivalCars.Heat
{
    /// <summary>What a car is called: its full name, "" for none, its display name, and its make or the label of it.</summary>
    struct CarNames
    {
        public string Full, Display, Make;
    }

    /// <summary>A car as police lines name it. Model is null where they have only its make, and Like is a more general
    /// name whose lines fit it, too, null for none.</summary>
    sealed class VoiceCar
    {
        public string Model, Like, Make;

        public override string ToString() => Model ?? Make + ", make only";
    }

    /// <summary>
    /// The cars that police lines name, from car_names.csv and car_lines.csv in voices-addon.zip, and which of them a car is.
    /// No game calls.
    /// </summary>
    sealed class VoiceCars
    {
        /// <summary>An entry with this has no lines for the car.</summary>
        const string None = "None";

        /// <summary>Words are sets of words, any of which has to be in a car's name; an empty one fits every car of the make.</summary>
        sealed class Known
        {
            public string Name, Like, Make;
            public string[][] Words;
            /// <summary>Only by an entry in the settings.</summary>
            public bool ByEntry;
        }

        readonly List<Known> models = new List<Known>(), makes = new List<Known>();
        /// <summary>By name of a model or a make.</summary>
        readonly ILookup<string, string> files;

        /// <summary>names has rows of name, make, words, use, and like; and lines, of a file with no extension, and the name in it.</summary>
        public VoiceCars(IEnumerable<string> names, IEnumerable<string> lines)
        {
            foreach (string[] row in names.Skip(1).Select(n => n.Split(',')).Where(r => r.Length == 5))
            {
                var known = new Known { Name = row[0], Make = row[1], Like = row[4].Length > 0 ? row[4] : null, Words = row[2].Split('/').Select(w => w.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToArray(), ByEntry = row[3] == "entry" };
                (row[3] == "make" ? makes : models).Add(known);
            }
            files = lines.Skip(1).Select(l => l.Split(',')).Where(r => r.Length == 2).ToLookup(r => r[1], r => r[0], StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<string> Names => models.Concat(makes).Select(k => k.Name);

        /// <summary>
        /// The car: by entries, of a display name and a name police use; by its full name; or by its display name. null for none.
        /// problem tells of an entry with a name they don't use.
        /// </summary>
        public VoiceCar Find(CarNames car, IEnumerable<KeyValuePair<string, string>> entries, out string problem)
        {
            problem = null;
            string entry = entries.Where(e => e.Key.Equals(car.Display, StringComparison.OrdinalIgnoreCase)).Select(e => e.Value).LastOrDefault();
            if (entry != null)
            {
                if (entry.Equals(None, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                if (models.Find(m => Same(m.Name, entry)) is Known model)
                {
                    return new VoiceCar { Model = model.Name, Like = model.Like, Make = model.Make };
                }
                if (makes.Find(m => Same(m.Name, entry)) is Known own)
                {
                    return new VoiceCar { Make = own.Name };
                }
                problem = "no police lines for " + entry;
            }
            HashSet<string> full = WordsOf(car.Full), display = WordsOf(car.Display);
            // Makes of add-on cars can be wrong, or missing.
            string make = MakeIn(full) ?? MakeIn(WordsOf(car.Make)) ?? MakeIn(display);
            if (make == null)
            {
                return null;
            }
            Known found = ModelIn(full, make) ?? ModelIn(display, make) ?? AnyOf(make);
            return new VoiceCar { Model = found?.Name, Like = found?.Like, Make = make };
        }

        /// <summary>Files of a kind that name the car.</summary>
        public List<string> Files(VoiceCar car, string kind) =>
            new[] { car.Model, car.Like, car.Make }.Where(n => n != null).Distinct().SelectMany(n => files[n]).Where(f => CopVoices.KindOf(f) == kind).ToList();

        string MakeIn(HashSet<string> words) => makes.Find(m => LengthIn(m, words) > 0)?.Name;

        /// <summary>The one with the most letters in the name.</summary>
        Known ModelIn(HashSet<string> words, string make) =>
            models.Where(m => !m.ByEntry && m.Make == make).Select(m => (Known: m, Length: LengthIn(m, words))).Where(m => m.Length > 0).OrderByDescending(m => m.Length).Select(m => m.Known).FirstOrDefault();

        Known AnyOf(string make) => models.Find(m => !m.ByEntry && m.Make == make && m.Words.All(w => w.Length == 0));

        static int LengthIn(Known known, HashSet<string> words) => known.Words.Where(set => set.All(words.Contains)).Select(set => set.Sum(w => w.Length)).DefaultIfEmpty(0).Max();

        static bool Same(string a, string b) => Regex.Replace(a, "[^A-Za-z0-9]", "").Equals(Regex.Replace(b, "[^A-Za-z0-9]", ""), StringComparison.OrdinalIgnoreCase);

        /// <summary>In small letters; one with a hyphen counts whole, as gtr, and in parts. Years are left out.</summary>
        public static HashSet<string> WordsOf(string name)
        {
            var words = new HashSet<string>(StringComparer.Ordinal);
            string text = Regex.Replace(name ?? "", @"'\d\d\b|'?\b(19|20)\d\d\b", " ").ToLowerInvariant();
            foreach (Match word in Regex.Matches(text, "[a-z0-9]+(-[a-z0-9]+)*"))
            {
                words.Add(word.Value.Replace("-", ""));
                words.UnionWith(word.Value.Split('-'));
            }
            return words;
        }
    }
}
