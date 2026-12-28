using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RadarDetector;

namespace RivalCars
{
    enum CarChoice { Match, Random }

    /// <summary>Settings from RivalCars.ini.</summary>
    sealed class Config
    {
        /// <summary>Power at load; the Power key saves it.</summary>
        public bool On;
        public Keys Power;

        /// <summary>Rivals at a time.</summary>
        public int MaxRivals;
        /// <summary>Average highway driving time between rivals, s.</summary>
        public float Interval;
        /// <summary>Shares, 0 to 1.</summary>
        public float OncomingChance, GroupChance, ChallengeChance;
        /// <summary>Rivals don't challenge a player faster than this, km/h.</summary>
        public float ChallengeMaxSpeed;
        /// <summary>Speed of a rival that spawned ahead, until the player has caught up, as a share of theirs.</summary>
        public float AheadSpeed;
        /// <summary>Share of rivals with a radar detector, 0 to 1.</summary>
        public float DetectorChance;
        /// <summary>Speed of a rival braking for radar, km/h.</summary>
        public float SlowSpeed;
        /// <summary>A rival this far from the player is removed, m.</summary>
        public float Range;
        /// <summary>Chances of taking the player's road at a fork, and a shortcut, 0 to 1.</summary>
        public float FollowChance, ShortcutChance;

        /// <summary>Rivals are on the map.</summary>
        public bool Blips;
        /// <summary>Distance at which rivals' names show over their cars, m; 0 for not at all.</summary>
        public float NameTags;
        /// <summary>The player's lead over each rival on their road is on the HUD, with its top left corner here, 0 to 1 across and down the screen.</summary>
        public bool Advantage;
        public float AdvantageX, AdvantageY, AdvantageSize;

        /// <summary>Speed of every rival, 1 for as it is.</summary>
        public float Speed;
        /// <summary>Share of a rival's speed taken off in the heaviest rain.</summary>
        public float RainSlowdown;
        /// <summary>A profile's name, or empty for a random one.</summary>
        public string Profile;

        public bool Learn, Relearn;
        /// <summary>km.</summary>
        public float LearnDistance;
        public string PlayerName;

        public CarChoice CarChoice;
        public bool GameCars, AddOnCars;
        /// <summary>Share of add-on and listed cars with a random choice, 0 to 1.</summary>
        public float AddOnShare;
        /// <summary>Model names.</summary>
        public string[] Models, Exclude;

        /// <summary>Key that starts and stops the autopilot, and its profile's name or code.</summary>
        public Keys Autopilot;
        public string AutopilotProfile;

        /// <summary>Debug features.</summary>
        public bool TestKeys, Overlay, Lines, Log;

        /// <summary>given are values used in place of the INI's, by name; null for none.</summary>
        public static Config Load(string path, IReadOnlyDictionary<string, string> given = null)
        {
            IniFile ini = IniFile.Load(path, given);
            string profile = ini.GetValue("Rivals", "Profile", "Random").Trim();
            return new Config
            {
                On = ini.GetValue("Rivals", "On", true),
                Power = KeyName.TryParse(ini.GetValue("Rivals", "Power", ""), out Keys power) ? power : Keys.None,
                MaxRivals = Math.Max(1, Math.Min(6, ini.GetValue("Rivals", "MaxRivals", 3))),
                Interval = Clamp(ini.GetValue("Rivals", "Interval", 60f), 10f, 3600f),
                OncomingChance = Share(ini, "Rivals", "OncomingChance", 10f),
                GroupChance = Share(ini, "Rivals", "GroupChance", 15f),
                ChallengeChance = Share(ini, "Rivals", "ChallengeChance", 75f),
                ChallengeMaxSpeed = Clamp(ini.GetValue("Rivals", "ChallengeMaxSpeed", 200f), 100f, 500f),
                AheadSpeed = Clamp(ini.GetValue("Rivals", "AheadSpeed", 70f), 40f, 95f) / 100f,
                DetectorChance = Share(ini, "Rivals", "DetectorChance", 50f),
                SlowSpeed = Clamp(ini.GetValue("Rivals", "SlowSpeed", 130f), 60f, 250f),
                FollowChance = Share(ini, "Rivals", "FollowChance", 85f),
                ShortcutChance = Share(ini, "Rivals", "ShortcutChance", 25f),
                Range = Clamp(ini.GetValue("Rivals", "Range", 500f), 500f, 1500f),
                Blips = ini.GetValue("Rivals", "Blips", true),
                NameTags = Clamp(ini.GetValue("Rivals", "NameTags", 60f), 0f, 500f),
                Speed = Clamp(ini.GetValue("Rivals", "Speed", 100f), 40f, 160f) / 100f,
                RainSlowdown = Clamp(ini.GetValue("Rivals", "RainSlowdown", 10f), 0f, 50f) / 100f,
                Profile = profile.Equals("Random", StringComparison.OrdinalIgnoreCase) ? "" : profile,
                Learn = ini.GetValue("RivalProfile", "Learn", true),
                LearnDistance = Clamp(ini.GetValue("RivalProfile", "LearnDistance", 50f), 10f, 500f),
                Relearn = ini.GetValue("RivalProfile", "Relearn", false),
                PlayerName = RivalName.Clean(ini.GetValue("RivalProfile", "PlayerName", "")),
                CarChoice = ini.GetValue("Rivals", "CarChoice", CarChoice.Match),
                Advantage = ini.GetValue("Advantage", "Show", true),
                AdvantageX = Share(ini, "Advantage", "X", 2f),
                AdvantageY = Share(ini, "Advantage", "Y", 16f),
                AdvantageSize = Clamp(ini.GetValue("Advantage", "Size", 0.5f), 0.2f, 2f),
                GameCars = ini.GetValue("Cars", "GameCars", true),
                AddOnCars = ini.GetValue("Cars", "AddOnCars", true),
                AddOnShare = Share(ini, "Cars", "AddOnShare", 50f),
                Models = Names(ini, "Models"),
                Exclude = Names(ini, "Exclude"),
                Autopilot = KeyName.TryParse(ini.GetValue("Debug", "Autopilot", ""), out Keys autopilot) ? autopilot : Keys.None,
                AutopilotProfile = ini.GetValue("Debug", "AutopilotProfile", "player").Trim(),
                TestKeys = ini.GetValue("Debug", "TestKeys", false),
                Overlay = ini.GetValue("Debug", "Overlay", false),
                Lines = ini.GetValue("Debug", "Lines", false),
                Log = ini.GetValue("Debug", "Log", false),
            };
        }

        /// <summary>Speed factor in curves at a rain level, 0 to 1.</summary>
        public float InRain(float rain) => 1f - RainSlowdown * Clamp(rain, 0f, 1f);

        /// <summary>A percentage as a share.</summary>
        static float Share(IniFile ini, string section, string name, float percent) => Clamp(ini.GetValue(section, name, percent), 0f, 100f) / 100f;

        static string[] Names(IniFile ini, string name) =>
            ini.GetValue("Cars", name, "").Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();

        static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));
    }
}
