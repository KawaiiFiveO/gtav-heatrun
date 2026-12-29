using System;

namespace RivalCars.Heat
{
    /// <summary>The player driving with the headlights off at night.</summary>
    struct BlindRide
    {
        public bool On;
        /// <summary>They do something police on patrol start a chase for.</summary>
        public bool Offends;

        /// <summary>By the game's clock: minute is from midnight, and from and to are hours, also over midnight.</summary>
        public static bool IsNight(int minute, float from, float to)
        {
            float hour = minute / 60f;
            return from <= to ? hour >= from && hour < to : hour >= from || hour < to;
        }
    }

    /// <summary>
    /// One cop's sight of a player with the headlights off, whom it sees only after a time in view; getting past it before that is a
    /// Blind Attack. No game calls.
    /// </summary>
    sealed class BlindSight
    {
        float unseen;
        /// <summary>The cop sees the player while they're in view; the way past it counts; and it gave points already.</summary>
        bool aware, counts, given;

        /// <summary>In view since the cop last lost the player, s.</summary>
        public float InView { get; private set; }

        /// <summary>The player got past the cop, at the last look.</summary>
        public bool Passed { get; private set; }

        /// <summary>
        /// One look, dt after the last one, s; true with the player seen. view is for a player in view with a clear line, blind for
        /// one with the headlights off, offends for one the cop would go after, and behind for a cop that's behind them. time is
        /// how long it takes to see them, and memory how long the cop has to have no view of them to start over, s.
        /// </summary>
        public bool Look(float dt, bool view, bool blind, bool offends, bool behind, float time, float memory)
        {
            Passed = false;
            if (view)
            {
                unseen = 0f;
                InView += dt;
                aware |= !blind || InView >= time;
                counts |= offends;
                return aware;
            }
            unseen += dt;
            if (behind && counts && !aware && !given)
            {
                given = Passed = true;
            }
            if (unseen >= memory)
            {
                InView = 0f;
                aware = counts = false;
            }
            return false;
        }
    }
}
