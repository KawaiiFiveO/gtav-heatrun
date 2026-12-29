using System;

namespace RivalCars.Heat
{
    /// <summary>When a duel is due, for a run in which none came by a challenge. No game calls.</summary>
    sealed class DuelPlan
    {
        /// <summary>After a race, and to the next try after a call, s.</summary>
        const float Rest = 8f, Again = 20f;

        float left, rest;

        /// <summary>For a new run; every is the longest time between duels, s. The first one comes sooner.</summary>
        public void Reset(float every)
        {
            left = every / 2f;
            rest = Rest;
        }

        /// <summary>Call each frame. dueling is for a duel that's on, and racing for any race.</summary>
        public void Update(float dt, bool dueling, bool racing, float every)
        {
            left = dueling ? every : Math.Max(0f, left - dt);
            rest = racing ? Rest : Math.Max(0f, rest - dt);
        }

        public bool Due => TimeUp && rest <= 0f;

        /// <summary>Due, or only held back by a race or the rest after it.</summary>
        public bool TimeUp => left <= 0f;

        /// <summary>A rival was called for one, which may not come.</summary>
        public void Called() => left = Again;
    }
}
