using System;

namespace RivalCars.Heat
{
    /// <summary>Heat of a run: a level from 0 to MaxLevel, and a meter that raises it when full. No game calls.</summary>
    sealed class HeatMeter
    {
        public const int MaxLevel = 5;
        const float Full = 100f;

        readonly HeatConfig config;

        public HeatMeter(HeatConfig config)
        {
            this.config = config;
        }

        public int Level { get; private set; }

        /// <summary>%; stays full at MaxLevel.</summary>
        public float Meter { get; private set; }

        // Each event returns whether the level went up.

        /// <summary>place is 1 for first.</summary>
        public bool Race(int place) => place >= 1 && place <= config.HeatRaces.Length && Add(config.HeatRaces[place - 1]);

        public bool Takedown() => Add(config.HeatTakedown);

        public bool Trap(float kmh) => kmh >= config.TrapSpeed && Add(config.HeatTrap + config.HeatTrapPer10 * (kmh - config.TrapSpeed) / 10f);

        /// <summary>takedowns are those in the chase.</summary>
        public bool Escape(int takedowns) => Add(config.HeatEscape + config.HeatEscapeTakedown * takedowns);

        bool Add(float percent)
        {
            Meter = Math.Min(Full, Meter + percent);
            if (Meter < Full || Level == MaxLevel)
            {
                return false;
            }
            Level++;
            Meter = 0f;
            return true;
        }
    }
}
