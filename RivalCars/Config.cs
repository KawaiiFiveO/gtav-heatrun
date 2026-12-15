using System;
using RadarDetector;

namespace RivalCars
{
    enum CarChoice { Match, Random }

    /// <summary>Settings from RivalCars.ini.</summary>
    sealed class Config
    {
        /// <summary>Speed of every rival, 1 for as it is.</summary>
        public float Speed;
        /// <summary>Share of a rival's speed taken off in the heaviest rain.</summary>
        public float RainSlowdown;
        public CarChoice CarChoice;
        /// <summary>A profile's name, or empty for a random one.</summary>
        public string Profile;
        public bool TestKeys;

        public static Config Load(string path)
        {
            IniFile ini = IniFile.Load(path);
            string profile = ini.GetValue("Rivals", "Profile", "Random").Trim();
            return new Config
            {
                Speed = Clamp(ini.GetValue("Rivals", "Speed", 100f), 40f, 160f) / 100f,
                RainSlowdown = Clamp(ini.GetValue("Rivals", "RainSlowdown", 10f), 0f, 50f) / 100f,
                CarChoice = ini.GetValue("Rivals", "CarChoice", CarChoice.Match),
                Profile = profile.Equals("Random", StringComparison.OrdinalIgnoreCase) ? "" : profile,
                TestKeys = ini.GetValue("Debug", "TestKeys", true),
            };
        }

        /// <summary>Speed factor at a rain level, 0 to 1.</summary>
        public float InRain(float rain) => 1f - RainSlowdown * Clamp(rain, 0f, 1f);

        static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));
    }
}
