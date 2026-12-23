using System;

namespace RivalCars.Heat
{
    /// <summary>When a police car on the freeway spins out: in the first hard curve after a random distance. No game calls.</summary>
    sealed class SpinOuts
    {
        /// <summary>Share of the car's grip used in a hard curve.</summary>
        const float Hard = 0.45f;
        /// <summary>Trucks spin out this much more.</summary>
        const float Heavier = 1f;

        readonly Random random;
        readonly float every;
        float left;

        /// <summary>times is for each 10 km, 0 for never; heavy is 0 for a car to 1 for a truck.</summary>
        public SpinOuts(Random random, float times, float heavy)
        {
            this.random = random;
            every = times > 0f ? 10000f / (times * (1f + Heavier * heavy)) : float.MaxValue;
            left = Next();
        }

        /// <summary>True when it spins out now. moved is m since the last call; grip is the share of the car's in use.</summary>
        public bool Update(float moved, float grip)
        {
            left -= moved;
            if (left > 0f || grip < Hard)
            {
                return false;
            }
            left = Next();
            return true;
        }

        float Next() => every == float.MaxValue ? every : (float)(-Math.Log(1.0 - random.NextDouble())) * every;
    }
}
