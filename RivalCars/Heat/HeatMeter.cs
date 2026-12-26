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

        /// <summary>%; full at MaxLevel.</summary>
        public float Meter { get; private set; }

        /// <summary>Gained past a full meter at MaxLevel, %, until it's taken.</summary>
        float excess;

        // Each event returns whether the level went up.

        /// <summary>place is 1 for first.</summary>
        public bool Race(int place) => place >= 1 && place <= config.HeatRaces.Length && Add(config.HeatRaces[place - 1]);

        /// <summary>clean is for a police car that crashed on its own.</summary>
        public bool Takedown(bool clean) => Add(clean ? config.HeatCleanTakedown : config.HeatTakedown);

        public bool Trap(float kmh) => kmh >= config.TrapSpeed && Add(config.HeatTrap + config.HeatTrapPer10 * (kmh - config.TrapSpeed) / 10f);

        /// <summary>takedowns are those in the chase.</summary>
        public bool Escape(int takedowns) => Add(config.HeatEscape + config.HeatEscapeTakedown * takedowns);

        /// <summary>Time in a chase, s.</summary>
        public bool Chase(float seconds) => Add(config.HeatChase * seconds);

        /// <summary>Police saw a first offense: Heat 0 becomes 1.</summary>
        public bool Offend()
        {
            if (Level > 0)
            {
                return false;
            }
            Level = 1;
            Meter = 0f;
            return true;
        }

        /// <summary>What was gained past a full meter at MaxLevel since the last call, %.</summary>
        public float TakeExcess()
        {
            float taken = excess;
            excess = 0f;
            return taken;
        }

        /// <summary>What's over a full meter counts toward the next level, and at MaxLevel, as excess.</summary>
        bool Add(float percent)
        {
            Meter += percent;
            if (Meter < Full || Level == MaxLevel)
            {
                excess += Math.Max(0f, Meter - Full);
                Meter = Math.Min(Full, Meter);
                return false;
            }
            Level++;
            excess += Level == MaxLevel ? Meter - Full : 0f;
            Meter = Level == MaxLevel ? Full : Math.Min(Full, Meter - Full);
            return true;
        }
    }
}
