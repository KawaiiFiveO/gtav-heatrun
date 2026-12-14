using System;
using System.Windows.Forms;

namespace RadarDetector
{
    enum DetectorMode { Realistic, Arcade }

    /// <summary>Safe zone corner the display is placed from.</summary>
    enum Anchor { TopLeft, TopRight, BottomLeft, BottomRight }

    /// <summary>Settings from RadarDetector.ini.</summary>
    sealed class Config
    {
        /// <summary>Class number, key under [Chance], and default; other classes are 0.</summary>
        static readonly (int Class, string Key, float Percent)[] ChanceKeys =
        {
            (7, "Super", 60f), (6, "Sports", 40f), (5, "SportsClassic", 30f), (4, "Muscle", 15f), (3, "Coupe", 15f),
            (2, "SUV", 15f), (1, "Sedan", 15f), (0, "Compact", 5f), (9, "OffRoad", 5f), (12, "Van", 5f), (8, "Motorcycle", 5f),
        };
        const int ClassCount = 23;

        public Keys MuteKey, HideKey;
        public DetectorMode Mode;
        public bool HidePoliceRealistic;
        public Anchor Anchor;
        /// <summary>Distance from the anchor, pixels of a 720-high screen, and size.</summary>
        public float X, Y, Scale;
        public float Volume, LaserVolume, LaserQuietAfter, LaserQuietVolume;
        /// <summary>Muted alerts' level, 0 to 1 of Volume.</summary>
        public float MutedVolume;
        public float FrontPriorityDb;
        /// <summary>Detector sensitivity, as dB added to every radar and police margin; from Sensitivity, percent of range.</summary>
        public float SensitivityDb;
        public float TrapRange, TwoAntennaChance, PoliceRange, HelicopterRange;
        public bool OwnCars;
        /// <summary>By class number, 0 to 1.</summary>
        public readonly float[] ClassChance = new float[ClassCount];
        public bool DebugAlwaysDetector, DebugSpotsTransmit, DebugOverlay, DebugLog;

        public static Config Load(string path)
        {
            IniFile ini = IniFile.Load(path);
            var c = new Config
            {
                MuteKey = GetKey(ini, "Mute", Keys.F6),
                HideKey = GetKey(ini, "Hide", Keys.Shift | Keys.F6),
                Mode = Enum.TryParse(ini.GetValue("Detector", "Mode", "Realistic").Trim(), true, out DetectorMode mode) ? mode : DetectorMode.Realistic,
                HidePoliceRealistic = ini.GetValue("Detector", "HidePoliceRealistic", false),
                OwnCars = ini.GetValue("Detector", "OwnCars", true),
                FrontPriorityDb = ini.GetValue("Detector", "FrontPriority", 6f),
                SensitivityDb = 20f * (float)Math.Log10(Clamp(ini.GetValue("Detector", "Sensitivity", 100f), 10f, 1000f) / 100f),
                Anchor = Enum.TryParse(ini.GetValue("Display", "Anchor", "TopLeft").Trim(), true, out Anchor anchor) ? anchor : Anchor.TopLeft,
                X = ini.GetValue("Display", "X", 0f),
                Y = ini.GetValue("Display", "Y", 0f),
                Scale = Clamp(ini.GetValue("Display", "Scale", 1f), 0.25f, 4f),
                Volume = Clamp(ini.GetValue("Sound", "Volume", 0.8f), 0f, 1f),
                MutedVolume = Clamp(ini.GetValue("Sound", "MutedVolume", 0f), 0f, 1f),
                LaserVolume = Clamp(ini.GetValue("Sound", "LaserVolume", 0.5f), 0f, 1f),
                LaserQuietAfter = Math.Max(0f, ini.GetValue("Sound", "LaserQuietAfter", 2f)),
                LaserQuietVolume = Clamp(ini.GetValue("Sound", "LaserQuietVolume", 0.2f), 0f, 1f),
                TrapRange = Math.Max(1f, ini.GetValue("Radar", "TrapRange", 1500f)),
                TwoAntennaChance = Clamp(ini.GetValue("Radar", "TwoAntennaChance", 30f), 0f, 100f) / 100f,
                PoliceRange = Math.Max(1f, ini.GetValue("Radar", "PoliceRange", 300f)),
                HelicopterRange = Math.Max(1f, ini.GetValue("Radar", "HelicopterRange", 400f)),
                DebugAlwaysDetector = ini.GetValue("Debug", "AlwaysDetector", false),
                DebugSpotsTransmit = ini.GetValue("Debug", "SpotsTransmit", false),
                DebugOverlay = ini.GetValue("Debug", "Overlay", false),
                DebugLog = ini.GetValue("Debug", "Log", false),
            };
            foreach ((int cls, string key, float percent) in ChanceKeys)
            {
                c.ClassChance[cls] = Clamp(ini.GetValue("Chance", key, percent), 0f, 100f) / 100f;
            }
            return c;
        }

        public float ChanceFor(int vehicleClass) => vehicleClass >= 0 && vehicleClass < ClassCount ? ClassChance[vehicleClass] : 0f;

        static float Clamp(float v, float min, float max) => float.IsNaN(v) ? min : Math.Max(min, Math.Min(max, v));

        static Keys GetKey(IniFile ini, string name, Keys fallback)
        {
            string text = ini.GetValue("Keys", name, "");
            if (text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                return Keys.None;
            }
            return TryParseKey(text, out Keys key) ? key : fallback;
        }

        /// <summary>"F11", "Ctrl+F11", or "Alt+Shift+K", as in KeyEventArgs.KeyData.</summary>
        public static bool TryParseKey(string text, out Keys key)
        {
            key = Keys.None;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            foreach (string raw in text.Split('+'))
            {
                string part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl":
                    case "control":
                        key |= Keys.Control;
                        continue;
                    case "shift":
                        key |= Keys.Shift;
                        continue;
                    case "alt":
                        key |= Keys.Alt;
                        continue;
                }
                if (!Enum.TryParse(part, true, out Keys code))
                {
                    return false;
                }
                key |= code;
            }
            return (key & Keys.KeyCode) != Keys.None;
        }
    }
}
