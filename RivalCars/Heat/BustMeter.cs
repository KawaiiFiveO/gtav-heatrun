using System;

namespace RivalCars.Heat
{
    /// <summary>Fills while the player is slow with police close, and empties at the same rate. No game calls.</summary>
    sealed class BustMeter
    {
        /// <summary>0 to 1.</summary>
        public float Level { get; private set; }

        /// <summary>True when full: busted. nearest is the closest police, m.</summary>
        public bool Update(float dt, float kmh, float nearest, HeatConfig config)
        {
            bool caught = kmh < config.BustSpeed && nearest <= config.BustRange;
            Level = Math.Max(0f, Math.Min(1f, Level + (caught ? dt : -dt) / config.BustTime));
            return caught && Level >= 1f;
        }

        public void Clear() => Level = 0f;
    }
}
