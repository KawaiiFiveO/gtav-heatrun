using System;

namespace RivalCars.Heat
{
    /// <summary>Heat as the HUD shows it: it rises to the meter's at an even speed, level by level, and falls at once. No game calls.</summary>
    sealed class HeatBar
    {
        const float Full = 100f;
        /// <summary>A full meter under the highest level still belongs to its own level.</summary>
        const float Most = 99.9f;

        /// <summary>%, with a full bar for each level.</summary>
        float shown;

        public int Level => Math.Min(HeatMeter.MaxLevel, (int)(shown / Full));

        /// <summary>0 to 1.</summary>
        public float Share => Level == HeatMeter.MaxLevel ? 1f : shown / Full - Level;

        /// <summary>speed is %/s; 0 for at once.</summary>
        public void Update(float dt, HeatMeter heat, float speed)
        {
            float wanted = heat.Level * Full + (heat.Level == HeatMeter.MaxLevel ? 0f : Math.Min(Most, heat.Meter));
            shown = speed <= 0f || wanted <= shown ? wanted : Math.Min(wanted, shown + speed * dt);
        }
    }
}
