using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace RadarDetector
{
    enum DetectorMode { Realistic, Arcade }

    /// <summary>When the clocked speed readout shows.</summary>
    enum ReadoutMode { Arcade, Always, Never }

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

        public Keys MuteKey, HideKey, PowerKey, MarkKey, UnmarkKey;
        /// <summary>Detector power at load; the Power key saves it.</summary>
        public bool On;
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
        public Placement Placement;
        /// <summary>Speed traps drawn each shift: day, evening, and night.</summary>
        public int[] ShiftTraps;
        /// <summary>Adversarial placement's time constant, s.</summary>
        public float AdversarialTime;
        /// <summary>0 to 1.</summary>
        public float InstantOnChance, RecedingChance, LaserChance, MovingChance;
        /// <summary>Laser on another car is picked up this close to the player, m.</summary>
        public float BackscatterRange;
        /// <summary>Laser gun's shots, and instant-on bursts, at most this often, s.</summary>
        public float LaserInterval, InstantOnInterval;
        public float TrapClockRange, MovingRange, MovingClockRange, MovingCooldown;
        /// <summary>Clocking speed by radar, and by eye within VisualRange, km/h.</summary>
        public float ClockSpeed, VisualSpeed, VisualRange;
        /// <summary>Units clock other vehicles too, and chase them.</summary>
        public bool ClockTraffic;
        /// <summary>A wanted level of 1 from being clocked is dropped after this long, s, at this average speed, km/h; 0 s for off.</summary>
        public float DropWantedAfter, DropWantedSpeed;
        /// <summary>While that wanted level is held, half a star shows in place of the game's; and its place, pixels of a 720-high screen in from the safe zone's top right, and size.</summary>
        public bool HalfStar;
        public float HalfStarX, HalfStarY, HalfStarScale;
        public ReadoutMode Readout;
        public bool LiveSpeed;
        public SpeedUnit Unit;
        public bool OwnCars;
        /// <summary>By class number, 0 to 1.</summary>
        public readonly float[] ClassChance = new float[ClassCount];
        public bool DebugAlwaysDetector, DebugAlwaysAllBogeys, DebugSpotsTransmit, DebugOverlay, DebugLog, DebugTrapBlips, DebugMarkSpots;

        /// <summary>given are values used in place of the INI's, by name; null for none.</summary>
        public static Config Load(string path, IReadOnlyDictionary<string, string> given = null)
        {
            IniFile ini = IniFile.Load(path, given);
            var c = new Config
            {
                MuteKey = GetKey(ini, "Mute", Keys.F6),
                HideKey = GetKey(ini, "Hide", Keys.Shift | Keys.F6),
                PowerKey = GetKey(ini, "Power", Keys.Control | Keys.F6),
                On = ini.GetValue("Detector", "On", true),
                MarkKey = GetKey(ini, "Mark", Keys.F5),
                UnmarkKey = GetKey(ini, "Unmark", Keys.Shift | Keys.F5),
                Mode = Enum.TryParse(ini.GetValue("Detector", "Mode", "Arcade").Trim(), true, out DetectorMode mode) ? mode : DetectorMode.Arcade,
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
                TwoAntennaChance = Clamp(ini.GetValue("Radar", "TwoAntennaChance", 20f), 0f, 100f) / 100f,
                PoliceRange = Math.Max(1f, ini.GetValue("Radar", "PoliceRange", 300f)),
                HelicopterRange = Math.Max(1f, ini.GetValue("Radar", "HelicopterRange", 400f)),
                TrapClockRange = Math.Max(1f, ini.GetValue("Radar", "TrapClockRange", 400f)),
                InstantOnChance = Clamp(ini.GetValue("Radar", "InstantOnChance", 15f), 0f, 100f) / 100f,
                RecedingChance = Clamp(ini.GetValue("Radar", "RecedingChance", 25f), 0f, 100f) / 100f,
                InstantOnInterval = Math.Max(1.5f, ini.GetValue("Radar", "InstantOnInterval", 4f)),
                LaserChance = Clamp(ini.GetValue("Radar", "LaserChance", 5f), 0f, 100f) / 100f,
                BackscatterRange = Math.Max(0f, ini.GetValue("Radar", "BackscatterRange", 60f)),
                LaserInterval = Math.Max(0.5f, ini.GetValue("Radar", "LaserInterval", 4f)),
                MovingRange = Math.Max(1f, ini.GetValue("Radar", "MovingRange", 300f)),
                MovingClockRange = Math.Max(1f, ini.GetValue("Radar", "MovingClockRange", 150f)),
                MovingChance = Clamp(ini.GetValue("Radar", "MovingChance", 40f), 0f, 100f) / 100f,
                MovingCooldown = Math.Max(0f, ini.GetValue("Radar", "MovingCooldown", 120f)),
                ClockSpeed = Math.Max(0f, ini.GetValue("Radar", "ClockSpeed", 150f)),
                VisualSpeed = Math.Max(0f, ini.GetValue("Radar", "VisualSpeed", 200f)),
                VisualRange = Math.Max(0f, ini.GetValue("Radar", "VisualRange", 100f)),
                ClockTraffic = ini.GetValue("Radar", "ClockTraffic", true),
                DropWantedAfter = Clamp(ini.GetValue("Radar", "DropWantedAfter", 30f), 0f, 600f),
                DropWantedSpeed = Clamp(ini.GetValue("Radar", "DropWantedSpeed", 200f), 50f, 400f),
                Placement = Enum.TryParse(ini.GetValue("Traps", "Placement", "Shifts").Trim(), true, out Placement placement) ? placement : Placement.Shifts,
                ShiftTraps = new[]
                {
                    Math.Max(0, ini.GetValue("Traps", "DayTraps", 6)),
                    Math.Max(0, ini.GetValue("Traps", "EveningTraps", 4)),
                    Math.Max(0, ini.GetValue("Traps", "NightTraps", 2)),
                },
                AdversarialTime = Math.Max(1f, ini.GetValue("Traps", "AdversarialTime", 120f)),
                Readout = Enum.TryParse(ini.GetValue("Display", "ClockedSpeed", "Arcade").Trim(), true, out ReadoutMode readout) ? readout : ReadoutMode.Arcade,
                LiveSpeed = ini.GetValue("Display", "LiveSpeed", false),
                HalfStar = ini.GetValue("Display", "HalfStar", true),
                HalfStarX = ini.GetValue("Display", "HalfStarX", 0f),
                HalfStarY = ini.GetValue("Display", "HalfStarY", 0f),
                HalfStarScale = Clamp(ini.GetValue("Display", "HalfStarScale", 1f), 0.25f, 4f),
                Unit = Enum.TryParse(ini.GetValue("Display", "SpeedUnit", "mph").Trim(), true, out SpeedUnit unit) ? unit : SpeedUnit.Mph,
                DebugAlwaysDetector = ini.GetValue("Debug", "AlwaysDetector", false),
                DebugAlwaysAllBogeys = ini.GetValue("Debug", "AlwaysAllBogeys", false),
                DebugSpotsTransmit = ini.GetValue("Debug", "SpotsTransmit", false),
                DebugOverlay = ini.GetValue("Debug", "Overlay", false),
                DebugLog = ini.GetValue("Debug", "Log", false),
                DebugTrapBlips = ini.GetValue("Debug", "TrapBlips", false),
                DebugMarkSpots = ini.GetValue("Debug", "MarkSpots", false),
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
            return KeyName.TryParse(text, out Keys key) ? key : fallback;
        }
    }
}
