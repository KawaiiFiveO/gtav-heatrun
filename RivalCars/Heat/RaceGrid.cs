using System;

namespace RivalCars.Heat
{
    /// <summary>
    /// Rolling start of a race: rivals ahead wait for the player, and speed up in time to be a little ahead of them at the
    /// same speed. No game calls.
    /// </summary>
    static class RaceGrid
    {
        /// <summary>Lead of the closest rival, and more for each one after it, m; one is in place this close to it, m.</summary>
        const float First = 30f, Apart = 20f, Near = 15f;
        /// <summary>Speeding up while the player comes closer, m/s², and lowest speed, m/s.</summary>
        const float Accel = 4f, Least = 14f;

        /// <summary>lead is over the player, m; slot counts from 0, by distance.</summary>
        public static bool IsInPlace(float lead, int slot) => lead <= PlaceOf(slot) + Near;

        /// <summary>Highest speed of a rival until it's in place, m/s; playerSpeed is m/s.</summary>
        public static float CapFor(float lead, float playerSpeed, int slot)
        {
            float over = lead - PlaceOf(slot);
            return over <= 0f ? float.MaxValue : Math.Max(Least, playerSpeed - (float)Math.Sqrt(2f * Accel * over));
        }

        static float PlaceOf(int slot) => First + slot * Apart;
    }
}
