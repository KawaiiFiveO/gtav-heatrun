using System;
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

        /// <summary>Gains of the Heat meter, %: 1st to 3rd place in a race, and the other events.</summary>
        public float[] HeatRaces;
        public float HeatTakedown, HeatTrap, HeatTrapPer10, HeatEscape, HeatEscapeTakedown;
        /// <summary>Points added per Heat level, as a share.</summary>
        public float HeatBonus;

        /// <summary>1st to 3rd place in a race.</summary>
        public int[] Races;
        public int Takedown, ComboStep, TrapPerKmh, Escape, EscapePerSecond, RivalWreck;
        /// <summary>s.</summary>
        public float ComboTime;
        /// <summary>Points factor of a race started during a chase.</summary>
        public float HotRace;
        /// <summary>Most points banked in a run; saved by the mod.</summary>
        public int Best;

        /// <summary>km/h.</summary>
        public float TrapSpeed;

        /// <summary>Top left corner of the HUD, 0 to 1 across and down the screen.</summary>
        public float HudX, HudY, HudSize;

        public static HeatConfig Load(string path)
        {
            IniFile ini = IniFile.Load(path);
            return new HeatConfig
            {
                On = ini.GetValue("HeatRun", "On", true),
                Start = KeyName.TryParse(ini.GetValue("HeatRun", "Start", "F8"), out Keys start) ? start : Keys.None,
                HeatRaces = new[] { Percent(ini, "Heat", "HeatRace1", 40f), Percent(ini, "Heat", "HeatRace2", 25f), Percent(ini, "Heat", "HeatRace3", 15f) },
                HeatTakedown = Percent(ini, "Heat", "HeatTakedown", 10f),
                HeatTrap = Percent(ini, "Heat", "HeatTrap", 5f),
                HeatTrapPer10 = Percent(ini, "Heat", "HeatTrapPer10", 1f),
                HeatEscape = Percent(ini, "Heat", "HeatEscape", 20f),
                HeatEscapeTakedown = Percent(ini, "Heat", "HeatEscapeTakedown", 2f),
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
                TrapSpeed = Clamp(ini.GetValue("Police", "TrapSpeed", 200f), 50f, 500f),
                HudX = Percent(ini, "Hud", "X", 2f) / 100f,
                HudY = Percent(ini, "Hud", "Y", 30f) / 100f,
                HudSize = Clamp(ini.GetValue("Hud", "Size", 0.5f), 0.2f, 2f),
            };
        }

        static float Percent(IniFile ini, string section, string name, float percent) => Clamp(ini.GetValue(section, name, percent), 0f, 100f);

        static int Points(IniFile ini, string name, int points) => Math.Max(0, Math.Min(100000, ini.GetValue("Score", name, points)));

        static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));
    }
}
