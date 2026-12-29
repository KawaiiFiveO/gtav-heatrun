using System;

namespace RivalCars.Heat
{
    /// <summary>A 1v1 race with no goal: a large enough lead wins, or being ahead when its time is up. No game calls.</summary>
    sealed class Duel
    {
        /// <summary>Off the route this long, s, a car counts as behind; and time that a lead has to last to win, s.</summary>
        const float Grace = 1.5f, Hold = 0.5f;

        float off, held;

        /// <summary>win is the lead that wins, m; time is the longest race, s.</summary>
        public Duel(float win, float time)
        {
            Win = win;
            TimeLeft = time;
        }

        public float Win { get; }

        /// <summary>s.</summary>
        public float TimeLeft { get; private set; }

        /// <summary>How far the player is ahead, m; below 0 behind.</summary>
        public float Lead { get; private set; }

        /// <summary>The route ends here.</summary>
        public void Stop() => TimeLeft = 0f;

        /// <summary>
        /// own and other are the player's and the rival's distance left on the route, null off it; place is how far the player is
        /// ahead by where both cars are, m, below 0 behind; gone is for a rival out of the race.
        /// </summary>
        public RaceEnd Update(float dt, float? own, float? other, float place, bool gone)
        {
            if (gone)
            {
                Lead = Win;
                return RaceEnd.Finished;
            }
            TimeLeft = Math.Max(0f, TimeLeft - dt);
            off = own.HasValue && other.HasValue ? 0f : off + dt;
            if (off <= 0f)
            {
                Lead = other.Value - own.Value;
            }
            else if (off > Grace && (own.HasValue || other.HasValue))
            {
                // A rival that left the route can still be in front.
                Lead = own.HasValue ? place : -Math.Abs(place);
            }
            held = Math.Abs(Lead) >= Win ? held + dt : 0f;
            return held < Hold && TimeLeft > 0f ? RaceEnd.None : Lead >= 0f ? RaceEnd.Finished : RaceEnd.Beaten;
        }
    }
}
