using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RivalCars
{
    /// <summary>A rival's name. Everything about how it drives comes from a hash of the name, so it drives the same on every PC.</summary>
    sealed class RivalName
    {
        public readonly string Name;
        /// <summary>Profile or code in the list; empty for the one from the hash.</summary>
        public readonly string Profile;
        /// <summary>Model name of the car it always drives; empty for any.</summary>
        public readonly string Car;
        public readonly CarLook Look;

        public RivalName(string name, string profile, string car = "", CarLook look = null)
        {
            Name = name;
            Profile = profile;
            Car = car;
            Look = look ?? new CarLook();
        }

        /// <summary>For the rival's mix of lines, its drifts, and its mistakes.</summary>
        public int Seed => (int)(Hash(Name, "seed") & 0x7FFFFFFF);

        /// <summary>The listed profile or code; otherwise the Random one with the highest hash, so a new profile takes over only some names.</summary>
        public Style Pick(IEnumerable<Style> styles)
        {
            List<Style> all = styles.ToList();
            return Style.Find(all, Profile)
                ?? Style.AtRandom(all).OrderByDescending(s => Hash(Name, s.Name)).ThenBy(s => s.Name, StringComparer.Ordinal).First();
        }

        /// <summary>
        /// 32-bit FNV-1a over the name and what it's for, in lowercase UTF-8, mixed with MurmurHash3's finalizer. A change
        /// here changes how every name drives.
        /// </summary>
        public static uint Hash(string name, string use)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (byte b in Encoding.UTF8.GetBytes((name + "/" + use).ToLowerInvariant()))
                {
                    h = (h ^ b) * 16777619;
                }
                h = (h ^ (h >> 16)) * 0x85EBCA6B;
                h = (h ^ (h >> 13)) * 0xC2B2AE35;
                return h ^ (h >> 16);
            }
        }

        /// <summary>A number from -1 to 1.</summary>
        public static float Spread(string name, string use) => (float)(Hash(name, use) / (double)uint.MaxValue * 2.0 - 1.0);

        /// <summary>Without characters that names.txt can't have.</summary>
        public static string Clean(string name)
        {
            name = new string(name.Where(c => c != '=' && !char.IsControl(c)).ToArray()).Trim(' ', ';');
            return name.Length > 0 ? name : "Player";
        }

        /// <summary>The name in the list, or a new one with no profile or car.</summary>
        public static RivalName Find(IEnumerable<RivalName> names, string name) =>
            names.FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new RivalName(name, "");

        /// <summary>
        /// Names from a file, one per line, with an optional profile or code, car, paint, and livery:
        /// Keisuke = fast, sultanrs, #F2F2F2, livery 2. Lines starting with ; are comments.
        /// </summary>
        public static List<RivalName> Load(string path) => Parse(File.ReadAllLines(path));

        public static List<RivalName> Parse(IEnumerable<string> lines)
        {
            var names = new List<RivalName>();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines.Select(l => l.Trim()).Where(l => !l.StartsWith(";", StringComparison.Ordinal)))
            {
                string[] parts = line.Split(new[] { '=' }, 2);
                string name = parts[0].Trim();
                if (name.Length > 0 && known.Add(name))
                {
                    string[] values = parts.Length > 1 ? parts[1].Split(',') : new[] { "" };
                    names.Add(new RivalName(name, values[0].Trim(), values.Length > 1 ? values[1].Trim() : "", CarLook.Parse(values.Skip(2))));
                }
            }
            return names;
        }
    }
}
