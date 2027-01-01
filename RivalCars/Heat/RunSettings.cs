using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>
    /// Settings of Rival Cars or Radar Detector for during a run, from a section of HeatRun.ini named after the mod. They take the
    /// place of those in the mod's own INI, whose names are each in one section only. No game calls.
    /// </summary>
    sealed class RunSettings
    {
        /// <summary>Settings a run doesn't change: on and off, keys, and the player's learned profile.</summary>
        static readonly string[] RivalCarsOwn = { "On", "Power", "TestKeys", "Autopilot", "AutopilotProfile", "Learn", "LearnDistance", "Relearn", "PlayerName" };
        static readonly string[] RadarDetectorOwn = { "On", "Power", "Mute", "Hide", "Mark", "Unmark", "MarkSpots" };

        RunSettings()
        {
        }

        /// <summary>By name.</summary>
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>For the log.</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>heat and own are the text of HeatRun.ini and RivalCars.ini.</summary>
        public static RunSettings ForRivalCars(string heat, string own) => Read(heat, "RivalCars", own, RivalCarsOwn);

        /// <summary>heat and own are the text of HeatRun.ini and RadarDetector.ini; noPolice leaves out speed traps.</summary>
        public static RunSettings ForRadarDetector(string heat, string own, bool noPolice = false)
        {
            RunSettings settings = Read(heat, "RadarDetector", own, RadarDetectorOwn);
            if (noPolice)
            {
                settings.Values["Placement"] = "None";
            }
            return settings;
        }

        static RunSettings Read(string heat, string mod, string own, string[] kept)
        {
            var settings = new RunSettings();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((_, string name, _) in Lines(own))
            {
                known.Add(name);
            }
            foreach ((string section, string name, string value) in Lines(heat))
            {
                if (!section.Equals(mod, StringComparison.OrdinalIgnoreCase) || value.Length == 0)
                {
                    continue;
                }
                if (Array.Exists(kept, k => k.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    settings.Problems.Add(name + " can't be set for a run; it's as in " + mod + ".ini");
                    continue;
                }
                if (!known.Contains(name))
                {
                    settings.Problems.Add(name + " isn't in " + mod + ".ini");
                }
                settings.Values[name] = value;
            }
            return settings;
        }

        /// <summary>Every setting of an INI's text, with its section.</summary>
        public static IEnumerable<(string Section, string Name, string Value)> Lines(string text)
        {
            string section = "";
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                int equals = line.IndexOf('=');
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                {
                    section = line.Substring(1, line.Length - 2).Trim();
                }
                else if (equals > 0 && line[0] != ';' && line[0] != '#')
                {
                    yield return (section, line.Substring(0, equals).Trim(), line.Substring(equals + 1).Trim());
                }
            }
        }
    }
}
