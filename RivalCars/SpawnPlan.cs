using System;

namespace RivalCars
{
    enum SpawnKind { Overtaking, Ahead, Oncoming }

    /// <summary>When rivals spawn, how many, and where from. No game calls.</summary>
    sealed class SpawnPlan
    {
        /// <summary>The time to the next rival is the average times a number this far from 1 at most.</summary>
        const double Spread = 0.6;
        /// <summary>Time to the next try after one with no place to spawn, s.</summary>
        const float Retry = 8f;
        /// <summary>A rival overtakes when it's faster than the player by this, km/h.</summary>
        const float Faster = 25f;
        const int LargestGroup = 3;

        readonly Random random;
        float left = -1f, interval;

        public SpawnPlan(Random random)
        {
            this.random = random;
        }

        /// <summary>True when a rival is due, until Done or Failed. driving is on a highway, with nothing in the way of a spawn; average is s.</summary>
        public bool Due(float dt, bool driving, float average)
        {
            if (left < 0f || average != interval)
            {
                interval = average;
                Done();
            }
            if (driving)
            {
                left = Math.Max(0f, left - dt);
            }
            return driving && left <= 0f;
        }

        public void Done() => left = interval * (float)(1.0 + Spread * (2.0 * random.NextDouble() - 1.0));

        public void Failed() => left = Retry;

        /// <summary>oncoming is a share, 0 to 1; speeds are km/h.</summary>
        public SpawnKind Kind(float oncoming, float playerSpeed, float cruise)
        {
            if (random.NextDouble() < oncoming)
            {
                return SpawnKind.Oncoming;
            }
            return cruise > playerSpeed + Faster ? SpawnKind.Overtaking : SpawnKind.Ahead;
        }

        /// <summary>Rivals to spawn together, with room for room of them; chance of a group is a share, 0 to 1.</summary>
        public int Count(float chance, int room)
        {
            int count = random.NextDouble() < chance ? random.Next(2, LargestGroup + 1) : 1;
            return Math.Min(count, room);
        }

        /// <summary>Distance from the player along the road, m.</summary>
        public static (float Least, float Most) Distance(SpawnKind kind) => kind == SpawnKind.Overtaking ? (250f, 350f) : (300f, 450f);
    }
}
