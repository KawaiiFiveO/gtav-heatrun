using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>Picks rivals that join a race by driving among the racers. No game calls.</summary>
    sealed class RaceJoin
    {
        /// <summary>Time among the racers, s; and how far outside them still counts, m.</summary>
        const float Time = 2f, Margin = 30f;

        readonly Random random;
        readonly float chance, until;
        /// <summary>By the rival's Id, s.</summary>
        readonly Dictionary<int, float> among = new Dictionary<int, float>();
        readonly HashSet<int> decided = new HashSet<int>();

        /// <summary>For one race; chance is 0 to 1, and counts once for each rival. None join once anyone has until or less left to the goal, m.</summary>
        public RaceJoin(Random random, float chance, float until)
        {
            this.random = random;
            this.chance = chance;
            this.until = until;
        }

        /// <summary>
        /// Call each frame for each rival not in the race; true when it joins. left is its distance to the goal, null off the
        /// route or against it; first and last are those of the racers in front and at the back, m.
        /// </summary>
        public bool Update(int rival, float dt, float? left, float first, float last)
        {
            if (decided.Contains(rival))
            {
                return false;
            }
            if (!(left is float at) || Math.Min(at, first) <= until || at < first - Margin || at > last + Margin)
            {
                among.Remove(rival);
                return false;
            }
            among.TryGetValue(rival, out float time);
            among[rival] = time + dt;
            return time + dt >= Time && decided.Add(rival) && random.NextDouble() < chance;
        }
    }
}
