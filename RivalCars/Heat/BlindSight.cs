using System;

namespace RivalCars.Heat
{
    /// <summary>How visible the player drives; On is with the headlights off at night.</summary>
    struct BlindRide
    {
        public bool On;
        /// <summary>The brake lights are on, or were a moment ago; and a speed trap just told police where they are.</summary>
        public bool Brakes, Clocked;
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
    /// One cop's sight of the player, whom it notices only after a time in view, longer with the headlights off; getting past it
    /// with them off before that is a Blind Attack. No game calls.
    /// </summary>
    sealed class BlindSight
    {
        float unseen;
        /// <summary>The cop sees the player while they're in view; the way past it counts; they showed a light in view; and it gave points already.</summary>
        bool aware, counts, lit, given;

        /// <summary>In view since the cop last lost the player, s.</summary>
        public float InView { get; private set; }

        /// <summary>The player got past the cop, at the last look.</summary>
        public bool Passed { get; private set; }

        /// <summary>The cop noticed the player, at the last look.</summary>
        public bool Noticed { get; private set; }

        /// <summary>
        /// One look, dt after the last one, s; true with the player seen. view is for a player in view with a clear line, blind for
        /// one with the headlights off, offends for one the cop would go after, behind for a cop that's behind them, and at once
        /// for a cop that notices them with no delay. time is how long it takes otherwise, and memory how long the cop has to have
        /// no view of them to start over, s.
        /// </summary>
        public bool Look(float dt, bool view, bool blind, bool offends, bool behind, bool atOnce, float time, float memory)
        {
            // Looks add up to a little less than a time.
            const float Rounding = 0.01f;
            Passed = Noticed = false;
            if (view)
            {
                unseen = 0f;
                InView += dt;
                Noticed = !aware && (atOnce || InView >= time - Rounding);
                aware |= Noticed;
                lit |= !blind;
                counts |= offends;
                return aware;
            }
            unseen += dt;
            if (behind && counts && !aware && !lit && !given)
            {
                given = Passed = true;
            }
            if (unseen >= memory)
            {
                InView = 0f;
                aware = counts = lit = false;
            }
            return false;
        }
    }
}
