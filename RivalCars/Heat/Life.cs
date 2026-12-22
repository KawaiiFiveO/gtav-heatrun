using System;

namespace RivalCars.Heat
{
    /// <summary>The player's health in a run, kept apart from the game's, which never runs out. No game calls.</summary>
    sealed class Life
    {
        /// <summary>As the game does: up to half, after a time with no damage, s; share per second.</summary>
        const float RechargeTo = 0.5f, RechargeAfter = 5f, RechargeRate = 0.05f;

        /// <summary>Health points from full to dead.</summary>
        readonly float points;
        float sinceHit;

        public Life(float points)
        {
            this.points = Math.Max(1f, points);
        }

        /// <summary>0 to 1.</summary>
        public float Left { get; private set; } = 1f;

        public bool IsOut => Left <= 0f;

        public void Update(float dt, float lost)
        {
            if (lost > 0f)
            {
                sinceHit = 0f;
                Left = Math.Max(0f, Left - lost / points);
                return;
            }
            sinceHit += dt;
            if (!IsOut && Left < RechargeTo && sinceHit > RechargeAfter)
            {
                Left = Math.Min(RechargeTo, Left + RechargeRate * dt);
            }
        }

        public void Fill() => Left = 1f;
    }
}
