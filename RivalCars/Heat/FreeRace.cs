using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>A race whose first car picks the road at forks: it ends where its length runs out, on whatever roads are picked. No game calls.</summary>
    sealed class FreeRace
    {
        /// <summary>From the last fork that can be picked to the end, at least, m.</summary>
        public const float LastFork = 500f;

        /// <summary>From where the length runs out to the goal, which is on a highway, m.</summary>
        float spare;

        /// <summary>length is the one wanted, m.</summary>
        public FreeRace(RaceRoute route, float length)
        {
            spare = Math.Max(0f, route.Length - length);
        }

        /// <summary>The route has a fork that a car at its start can pick at; speed is m/s, and time the pick's, s.</summary>
        public static bool CanBe(RaceRoute route, float speed, float time) => time > 0f && ChoicesOf(route, route.Length).Any(c => route.Length - c.Left >= ForkPick.Needed(speed, time));

        /// <summary>The forks where a road can be picked, for a car with left to go, m.</summary>
        public static List<ForkChoice> ChoicesOf(RaceRoute route, float left) => route.Choices(left).Where(c => c.Left >= LastFork).ToList();

        /// <summary>The route with another road from a fork on, as long as before; last is what's left for the last car, m. Null where it can't be.</summary>
        public RaceRoute Take(RaceRoute route, ForkChoice fork, MapRoad road, float last, Random random)
        {
            float wanted = Math.Max(last - spare, last - fork.Left + LastFork);
            RaceRoute next = route.Taking(fork, road, last, wanted, random);
            if (next == null || next.Length < wanted - 1f)
            {
                return null;
            }
            spare = next.Length - wanted;
            return next;
        }
    }
}
