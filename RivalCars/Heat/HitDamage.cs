using System;

namespace RivalCars.Heat
{
    /// <summary>Damage factor of a police car near the player, by who drives into whom. No game calls.</summary>
    static class HitDamage
    {
        /// <summary>The player counts as slow up to Slow, less and less up to Fast, km/h.</summary>
        const float Slow = 30f, Fast = 80f;

        /// <summary>Least closing speed of the player that knocks a police car off its line, m/s.</summary>
        const float KnockSpeed = 4f;

        /// <summary>Time a police car driven by RoadDriver is left to the game's physics after a hit, s; 0 for one of its own.</summary>
        public static float Knock(float playerClosing, float copClosing) =>
            playerClosing < KnockSpeed || playerClosing < copClosing ? 0f : 0.4f + Math.Min(1.1f, playerClosing / 20f);

        /// <summary>
        /// full is the Heat level's factor, and rammed the share of it left for a police car that drives into a slow player.
        /// Closing speeds are each car's toward the other, m/s.
        /// </summary>
        public static float Factor(float full, float rammed, float playerKmh, float playerClosing, float copClosing)
        {
            float player = Math.Max(0f, playerClosing), cop = Math.Max(0f, copClosing);
            if (cop <= 0f)
            {
                return full;
            }
            float slowness = 1f - Math.Max(0f, Math.Min(1f, (playerKmh - Slow) / (Fast - Slow)));
            return full * (1f - slowness * cop / (cop + player) * (1f - rammed));
        }
    }
}
