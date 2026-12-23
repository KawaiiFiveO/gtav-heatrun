using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    enum RaceEnd { None, Finished, Left, Late }

    /// <summary>Where someone in a race is, m: to the goal along the route, and straight.</summary>
    struct Racer
    {
        public float Left, ToGoal;
        /// <summary>Wrecked, or too far behind.</summary>
        public bool Out;
    }

    /// <summary>Standings of a race, and how it ends. No game calls.</summary>
    sealed class Race
    {
        readonly HeatConfig config;
        readonly bool[] done;
        float time;

        /// <summary>rivals is their number; hot is for a race started during a chase.</summary>
        public Race(HeatConfig config, int rivals, bool hot)
        {
            this.config = config;
            done = new bool[rivals];
            Hot = hot;
            Place = 1;
            Field = rivals + 1;
        }

        public bool Hot { get; }

        /// <summary>The player's, 1 for first.</summary>
        public int Place { get; private set; }

        public int Field { get; }

        /// <summary>away is the player's distance from the route, m; rivals are in the same order each time.</summary>
        public RaceEnd Update(float dt, Racer player, float away, IReadOnlyList<Racer> rivals)
        {
            time += dt;
            int finished = 0, ahead = 0;
            for (int i = 0; i < done.Length; i++)
            {
                done[i] |= !rivals[i].Out && AtGoal(rivals[i]);
                finished += done[i] ? 1 : 0;
                ahead += !done[i] && !rivals[i].Out && rivals[i].Left < player.Left ? 1 : 0;
            }
            if (AtGoal(player))
            {
                // Those crossing in the same frame count as behind.
                return RaceEnd.Finished;
            }
            Place = 1 + finished + ahead;
            if (Math.Min(player.ToGoal, away) > config.RaceLeave)
            {
                return RaceEnd.Left;
            }
            return time > config.RaceTimeout ? RaceEnd.Late : RaceEnd.None;
        }

        /// <summary>A rival got to the goal, by its number in the order given to Update.</summary>
        public bool IsDone(int rival) => done[rival];

        bool AtGoal(Racer racer) => racer.ToGoal <= config.GoalRadius || racer.Left <= 0f;

        /// <summary>"1st".</summary>
        public static string Ordinal(int place)
        {
            string[] ends = { "th", "st", "nd", "rd" };
            return place + (place % 100 / 10 != 1 && place % 10 < ends.Length ? ends[place % 10] : ends[0]);
        }

        /// <summary>
        /// Whether a rival with no challenge going on is close enough to race, by the distance, m, the cosine between both
        /// ways, and the player's speed, km/h.
        /// </summary>
        public static bool Meets(float distance, float sameWay, float playerKmh)
        {
            const float Near = 70f, SameWay = 0.7f, Slowest = 60f;
            return distance < Near && sameWay > SameWay && playerKmh > Slowest;
        }

        /// <summary>
        /// Highest speed of a rival by its lead over the player, m, and the player's speed, m/s: one far ahead eases off, as
        /// the game doesn't load roads that far from the player. It starts at from, m, and is in full at twice that.
        /// </summary>
        public static float CapFor(float lead, float playerSpeed, float from)
        {
            const float Faster = 15f, Slower = 10f, Least = 25f;
            if (lead < from)
            {
                return float.MaxValue;
            }
            float part = Math.Min(1f, (lead - from) / from);
            return Math.Max(Least, playerSpeed + Faster - (Faster + Slower) * part);
        }
    }
}
