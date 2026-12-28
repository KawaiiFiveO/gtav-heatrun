using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>Forfeit is by driving the wrong way, Last with everyone else at the goal for a while, and Beaten by the rival of a 1v1 race.</summary>
    enum RaceEnd { None, Finished, Left, Late, Forfeit, Last, Beaten }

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
        readonly List<bool> done;
        /// <summary>The player going the wrong way shows after this long, s; back on their way, it's made up for this many times as fast.</summary>
        const float WarnAfter = 1f, MakeUp = 2f;
        float time, wrong, alone;

        /// <summary>rivals is their number; hot is for a race started during a chase.</summary>
        public Race(HeatConfig config, int rivals, bool hot)
        {
            this.config = config;
            done = new List<bool>(new bool[rivals]);
            Hot = hot;
            Place = 1;
        }

        public bool Hot { get; }

        /// <summary>The player's, 1 for first.</summary>
        public int Place { get; private set; }

        public int Field => done.Count + 1;

        /// <summary>One more rival, last in the order given to Update.</summary>
        public void Join() => done.Add(false);

        /// <summary>Time until the race is forfeited, for a player going the wrong way, s; null while they don't.</summary>
        public float? ForfeitIn => config.RaceForfeit > 0f && wrong > WarnAfter ? Math.Max(0f, config.RaceForfeit - wrong) : (float?)null;

        /// <summary>Time left to get to the goal with everyone else there, s; null before.</summary>
        public float? LastIn => config.RaceLast > 0f && alone > 0f ? Math.Max(0f, config.RaceLast - alone) : (float?)null;

        /// <summary>away is the player's distance from the route, m; rivals are in the same order each time; against is whether the player goes the wrong way.</summary>
        public RaceEnd Update(float dt, Racer player, float away, IReadOnlyList<Racer> rivals, bool against = false)
        {
            time += dt;
            Turn(dt, against);
            int finished = 0, ahead = 0, driving = 0;
            for (int i = 0; i < done.Count; i++)
            {
                done[i] |= !rivals[i].Out && AtGoal(rivals[i]);
                finished += done[i] ? 1 : 0;
                driving += !done[i] && !rivals[i].Out ? 1 : 0;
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
            if (Forfeited)
            {
                return RaceEnd.Forfeit;
            }
            alone = finished > 0 && driving == 0 ? alone + dt : 0f;
            if (config.RaceLast > 0f && alone >= config.RaceLast)
            {
                return RaceEnd.Last;
            }
            return time > config.RaceTimeout ? RaceEnd.Late : RaceEnd.None;
        }

        /// <summary>end is what the duel's own Update gave.</summary>
        public RaceEnd UpdateDuel(float dt, Duel duel, RaceEnd end, bool against)
        {
            Turn(dt, against);
            Place = duel.Lead >= 0f ? 1 : 2;
            return end == RaceEnd.None && Forfeited ? RaceEnd.Forfeit : end;
        }

        bool Forfeited => config.RaceForfeit > 0f && wrong >= config.RaceForfeit;

        void Turn(float dt, bool against) => wrong = against ? wrong + dt : Math.Max(0f, wrong - MakeUp * dt);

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
    }
}
