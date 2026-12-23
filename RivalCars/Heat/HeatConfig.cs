using System;
using System.Linq;
using System.Windows.Forms;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Settings from HeatRun.ini.</summary>
    sealed class HeatConfig
    {
        /// <summary>HeatRun's keys work.</summary>
        public bool On;
        public Keys Start;
        /// <summary>Calls rivals for a race.</summary>
        public Keys Race;
        /// <summary>The run car is put back on its wheels after this long on its roof or side, s; 0 for never.</summary>
        public float FlipAfter;

        /// <summary>Gains of the Heat meter, %: 1st to 3rd place in a race, and the other events.</summary>
        public float[] HeatRaces;
        public float HeatTakedown, HeatTrap, HeatTrapPer10, HeatEscape, HeatEscapeTakedown;
        /// <summary>% per second of a chase.</summary>
        public float HeatChase;
        /// <summary>Points added per Heat level, as a share.</summary>
        public float HeatBonus;

        /// <summary>1st to 3rd place in a race.</summary>
        public int[] Races;
        public int Takedown, ComboStep, TrapPerKmh, Escape, EscapePerSecond, RivalWreck;
        /// <summary>s.</summary>
        public float ComboTime;
        /// <summary>Points factor of a race started during a chase.</summary>
        public float HotRace;
        /// <summary>Most winnings of a run; saved by the mod.</summary>
        public int Best;

        // By Heat level.
        /// <summary>Police cars around with no chase, and in one.</summary>
        public int[] Patrols, Cops;
        /// <summary>Model names.</summary>
        public string[][] Cars;
        /// <summary>Damage factor of police cars; power added, and added on top while behind the player, as shares; how far they see, m; time to escape, s.</summary>
        public float[] Damage, CopPower, CatchPower, Sight, EscapeTime;

        /// <summary>At Heat 0, police start a chase over these, on streets and highways, km/h.</summary>
        public float SpeedLimit, HighwayLimit;
        /// <summary>Police cars that can attack at once, and time between a car's attacks, s.</summary>
        public int[] Attackers;
        public float[] AttackEvery;
        /// <summary>Speed over the player's while catching up, km/h per 100 m behind.</summary>
        public float CatchUp;
        /// <summary>Police catch up from farther than this, and hold or attack from closer, m.</summary>
        public float RamRange;
        /// <summary>Names of rivals' profiles police drive with.</summary>
        public string[] CopProfiles;
        /// <summary>km/h.</summary>
        public float TrapSpeed;
        /// <summary>Police lose the player after this long out of sight, s.</summary>
        public float LostAfter;
        /// <summary>A police car this far behind, out of view, is moved closer, and how far behind the player police come from, m.</summary>
        public float LeaveBehind, ComeFrom;
        /// <summary>Share of the damage left for a police car that drives into a slow player.</summary>
        public float RammedDamage;
        /// <summary>Police cars' health shows over them this close, m; 0 for not at all.</summary>
        public float CopHealth;
        /// <summary>A police car with body health under this is disabled, of 1000.</summary>
        public float WreckHealth;
        /// <summary>A takedown counts this long after the player's hit, s.</summary>
        public float TakedownWindow;
        /// <summary>Police cars taken down explode.</summary>
        public bool Explode;
        public bool CopBlips;

        /// <summary>Busted under this speed, km/h, with police this close, m, for this long, s.</summary>
        public float BustSpeed, BustRange, BustTime;
        /// <summary>Damage factor of the run car.</summary>
        public float PlayerDamage;
        /// <summary>The run car's damage doesn't change how it drives.</summary>
        public bool CosmeticDamage;
        /// <summary>With that, dents deeper than this are smoothed out, m.</summary>
        public float MostDent;

        /// <summary>Length of a race, distance that counts as at the goal, and distance from the route that ends it, m; and longest time, s.</summary>
        public float RaceDistance, GoalRadius, RaceLeave, RaceTimeout;
        /// <summary>The map's waypoint is on the goal.</summary>
        public bool Waypoint;

        /// <summary>Highest speed at a gas station to use it, km/h, and time until it can be used again, s.</summary>
        public float StationSpeed, StationCooldown;
        public bool StationBlips;

        /// <summary>Gas stations and the goal on a compass at the top; its middle, 0 to 1 across and down the screen.</summary>
        public bool ShowCompass;
        public float CompassX, CompassY;

        /// <summary>Top left corner of the HUD, 0 to 1 across and down the screen.</summary>
        public float HudX, HudY, HudSize;

        /// <summary>Debug features.</summary>
        public bool Log, Overlay;

        public static HeatConfig Load(string path)
        {
            IniFile ini = IniFile.Load(path);
            return new HeatConfig
            {
                On = ini.GetValue("HeatRun", "On", true),
                Start = KeyName.TryParse(ini.GetValue("HeatRun", "Start", "F8"), out Keys start) ? start : Keys.None,
                Race = KeyName.TryParse(ini.GetValue("HeatRun", "Race", "Shift+F8"), out Keys race) ? race : Keys.None,
                FlipAfter = Clamp(ini.GetValue("HeatRun", "FlipAfter", 1.5f), 0f, 60f),
                HeatRaces = new[] { Percent(ini, "Heat", "HeatRace1", 60f), Percent(ini, "Heat", "HeatRace2", 40f), Percent(ini, "Heat", "HeatRace3", 25f) },
                HeatTakedown = Percent(ini, "Heat", "HeatTakedown", 25f),
                HeatTrap = Percent(ini, "Heat", "HeatTrap", 15f),
                HeatTrapPer10 = Percent(ini, "Heat", "HeatTrapPer10", 2f),
                HeatEscape = Percent(ini, "Heat", "HeatEscape", 40f),
                HeatEscapeTakedown = Percent(ini, "Heat", "HeatEscapeTakedown", 5f),
                HeatChase = Percent(ini, "Heat", "HeatChase", 0.5f),
                HeatBonus = Clamp(ini.GetValue("Heat", "HeatBonus", 50f), 0f, 500f) / 100f,
                Races = new[] { Points(ini, "Race1", 1000), Points(ini, "Race2", 500), Points(ini, "Race3", 250) },
                Takedown = Points(ini, "Takedown", 200),
                ComboStep = Points(ini, "ComboStep", 100),
                ComboTime = Clamp(ini.GetValue("Score", "ComboTime", 10f), 0f, 60f),
                TrapPerKmh = Points(ini, "TrapPerKmh", 10),
                Escape = Points(ini, "Escape", 300),
                EscapePerSecond = Points(ini, "EscapePerSecond", 10),
                RivalWreck = Points(ini, "RivalWreck", 250),
                HotRace = Clamp(ini.GetValue("Score", "HotRace", 1.5f), 1f, 10f),
                Best = Math.Max(0, ini.GetValue("Score", "Best", 0)),
                Patrols = Levels(ini, "Patrols", 0f, 12f, 2, 3, 4, 4, 5, 6).Select(n => (int)n).ToArray(),
                Cops = Levels(ini, "Cops", 1f, 12f, 2, 3, 4, 5, 6, 8).Select(n => (int)n).ToArray(),
                Cars = DefaultCars.Select((cars, level) => Names(ini.GetValue("Police", "Cars" + level, cars))).ToArray(),
                Damage = Levels(ini, "Damage", 0.1f, 20f, 4f, 3.8f, 3.6f, 3.4f, 3.2f, 3f),
                CopPower = Levels(ini, "CopPower", 0f, 200f, 10, 20, 30, 40, 50, 60).Select(p => p / 100f).ToArray(),
                CatchPower = Levels(ini, "CatchPower", 0f, 300f, 30, 40, 50, 65, 80, 100).Select(p => p / 100f).ToArray(),
                Sight = Levels(ini, "Sight", 20f, 500f, 150, 175, 200, 225, 250, 300),
                EscapeTime = Levels(ini, "EscapeTime", 1f, 300f, 6, 6, 6.5f, 7, 7.5f, 8),
                Attackers = Levels(ini, "Attackers", 0f, 12f, 1, 1, 1, 2, 2, 3).Select(n => (int)n).ToArray(),
                AttackEvery = Levels(ini, "AttackEvery", 0.5f, 60f, 8, 7, 6, 5, 4, 3),
                CatchUp = Clamp(ini.GetValue("Police", "CatchUp", 40f), 0f, 200f),
                RamRange = Clamp(ini.GetValue("Police", "RamRange", 50f), 20f, 150f),
                CopProfiles = Names(ini.GetValue("Police", "CopProfiles", "fast, fast-straights, reckless")),
                LostAfter = Clamp(ini.GetValue("Police", "LostAfter", 3f), 0.5f, 30f),
                LeaveBehind = Clamp(ini.GetValue("Police", "LeaveBehind", 250f), 150f, 1000f),
                ComeFrom = Clamp(ini.GetValue("Police", "ComeFrom", 120f), 60f, 140f),
                RammedDamage = Percent(ini, "Police", "RammedDamage", 25f) / 100f,
                CopHealth = Clamp(ini.GetValue("Police", "CopHealth", 80f), 0f, 300f),
                WreckHealth = Clamp(ini.GetValue("Police", "WreckHealth", 400f), 0f, 990f),
                TakedownWindow = Clamp(ini.GetValue("Police", "TakedownWindow", 10f), 0f, 30f),
                Explode = ini.GetValue("Police", "Explode", true),
                SpeedLimit = Clamp(ini.GetValue("Police", "SpeedLimit", 100f), 30f, 500f),
                HighwayLimit = Clamp(ini.GetValue("Police", "HighwayLimit", 150f), 30f, 500f),
                CopBlips = ini.GetValue("Police", "CopBlips", true),
                BustSpeed = Clamp(ini.GetValue("Busted", "BustSpeed", 15f), 1f, 100f),
                BustRange = Clamp(ini.GetValue("Busted", "BustRange", 10f), 3f, 50f),
                BustTime = Clamp(ini.GetValue("Busted", "BustTime", 4f), 0.5f, 60f),
                PlayerDamage = Clamp(ini.GetValue("Busted", "PlayerDamage", 0.6f), 0.1f, 20f),
                CosmeticDamage = ini.GetValue("Busted", "CosmeticDamage", true),
                MostDent = Clamp(ini.GetValue("Busted", "MostDent", 5f), 0f, 100f) / 100f,
                Log = ini.GetValue("Debug", "Log", false),
                Overlay = ini.GetValue("Debug", "Overlay", false),
                TrapSpeed = Clamp(ini.GetValue("Police", "TrapSpeed", 200f), 50f, 500f),
                RaceDistance = Clamp(ini.GetValue("Race", "RaceDistance", 5f), 0.5f, 20f) * 1000f,
                GoalRadius = Clamp(ini.GetValue("Race", "GoalRadius", 25f), 10f, 200f),
                RaceLeave = Clamp(ini.GetValue("Race", "RaceLeave", 1000f), 100f, 10000f),
                RaceTimeout = Clamp(ini.GetValue("Race", "RaceTimeout", 400f), 30f, 3600f),
                Waypoint = ini.GetValue("Race", "Waypoint", true),
                StationSpeed = Clamp(ini.GetValue("Stations", "StationSpeed", 60f), 5f, 300f),
                StationCooldown = Clamp(ini.GetValue("Stations", "StationCooldown", 180f), 0f, 3600f),
                StationBlips = ini.GetValue("Stations", "StationBlips", true),
                ShowCompass = ini.GetValue("Hud", "Compass", true),
                CompassX = Percent(ini, "Hud", "CompassX", 50f) / 100f,
                CompassY = Percent(ini, "Hud", "CompassY", 3f) / 100f,
                HudX = Percent(ini, "Hud", "X", 2f) / 100f,
                HudY = Percent(ini, "Hud", "Y", 30f) / 100f,
                HudSize = Clamp(ini.GetValue("Hud", "Size", 0.5f), 0.2f, 2f),
            };
        }

        static readonly string[] DefaultCars =
        {
            "police, police2, sheriff", "police, police2, police3, sheriff2", "police3, police4, sheriff2", "police3, police4, fbi", "police4, fbi, fbi2", "police4, fbi, fbi2",
        };

        /// <summary>A key per Heat level: name0 to name5.</summary>
        static float[] Levels(IniFile ini, string name, float low, float high, params float[] fallbacks) =>
            fallbacks.Select((f, level) => Clamp(ini.GetValue("Police", name + level, f), low, high)).ToArray();

        static string[] Names(string list) => list.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();

        static float Percent(IniFile ini, string section, string name, float percent) => Clamp(ini.GetValue(section, name, percent), 0f, 100f);

        static int Points(IniFile ini, string name, int points) => Math.Max(0, Math.Min(100000, ini.GetValue("Score", name, points)));

        static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));
    }
}
