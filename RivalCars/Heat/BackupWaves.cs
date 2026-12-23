using System;

namespace RivalCars.Heat
{
    /// <summary>Police that join a chase come in waves: several within a short time, then none for a while. No game calls.</summary>
    sealed class BackupWaves
    {
        /// <summary>From the first report of a chase to its first wave, s; and longest time for a wave's cars to come, s.</summary>
        const float First = 10f, Longest = 25f;

        readonly Random random;
        float rest = First, coming;
        bool any;

        public BackupWaves(Random random)
        {
            this.random = random;
        }

        /// <summary>Time to the next wave at least, s; 0 while one comes.</summary>
        public float Rest => Left > 0 ? 0f : rest;

        /// <summary>Cars of this wave still to come.</summary>
        public int Left { get; private set; }

        /// <summary>
        /// Call each frame. chase is one that's on the radio; police is their number now, and most the Heat level's. The next
        /// wave comes from shortest to longest, s, after the last one, once two or more are missing, or one of a few.
        /// </summary>
        public void Update(float dt, bool chase, int police, int most, float shortest, float longest)
        {
            if (!chase)
            {
                Left = 0;
                rest = First;
                return;
            }
            if (Left > 0)
            {
                coming += dt;
                if (coming > Longest || police >= most)
                {
                    End(shortest, longest);
                }
                return;
            }
            rest = Math.Max(0f, rest - dt);
            const int Few = 3;
            int missing = most - police;
            if (rest <= 0f && missing >= (most <= Few ? 1 : 2))
            {
                Left = missing;
                coming = 0f;
                any = false;
            }
        }

        /// <summary>One of the wave is there. True for its first.</summary>
        public bool Came(float shortest, float longest)
        {
            bool first = !any;
            any = true;
            if (--Left <= 0)
            {
                End(shortest, longest);
            }
            return first;
        }

        void End(float shortest, float longest)
        {
            Left = 0;
            rest = Between(random, shortest, longest);
        }

        /// <summary>At random; the limits can be the wrong way around.</summary>
        public static float Between(Random random, float a, float b) => a + (b - a) * (float)random.NextDouble();
    }
}
