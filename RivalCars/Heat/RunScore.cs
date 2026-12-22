using System;

namespace RivalCars.Heat
{
    /// <summary>Points of a run: at risk until banked. No game calls.</summary>
    sealed class RunScore
    {
        readonly HeatConfig config;
        int comboEnd;

        public RunScore(HeatConfig config)
        {
            this.config = config;
            Best = config.Best;
        }

        public int AtRisk { get; private set; }

        public int Banked { get; private set; }

        /// <summary>Most banked in a run, this one included.</summary>
        public int Best { get; private set; }

        /// <summary>Takedowns in the last combo.</summary>
        public int Combo { get; private set; }

        /// <summary>Time is the game's, ms.</summary>
        public bool InCombo(int now) => Combo > 0 && now <= comboEnd;

        // Each event returns its points, with the Heat level's bonus.

        /// <summary>place is 1 for first; hot is for a race started during a chase.</summary>
        public int Race(int place, bool hot, int heat) =>
            place >= 1 && place <= config.Races.Length ? Add(config.Races[place - 1] * (hot ? config.HotRace : 1f), heat) : 0;

        public int Takedown(int now, int heat)
        {
            Combo = InCombo(now) ? Combo + 1 : 1;
            comboEnd = now + (int)(config.ComboTime * 1000f);
            return Add(config.Takedown + (Combo - 1) * config.ComboStep, heat);
        }

        public int Trap(float kmh, int heat) => Add(Math.Max(0f, kmh - config.TrapSpeed) * config.TrapPerKmh, heat);

        /// <summary>seconds is the length of the chase.</summary>
        public int Escape(float seconds, int heat) => Add(config.Escape + seconds * config.EscapePerSecond, heat);

        public int RivalWreck(int heat) => Add(config.RivalWreck, heat);

        /// <summary>Returns the points banked.</summary>
        public int Bank()
        {
            int points = AtRisk;
            AtRisk = 0;
            Banked += points;
            Best = Math.Max(Best, Banked);
            return points;
        }

        /// <summary>Returns the points lost.</summary>
        public int Lose()
        {
            int points = AtRisk;
            AtRisk = 0;
            Combo = 0;
            return points;
        }

        int Add(float points, int heat)
        {
            int added = (int)Math.Round(points * (1f + config.HeatBonus * heat));
            AtRisk += added;
            return added;
        }
    }
}
