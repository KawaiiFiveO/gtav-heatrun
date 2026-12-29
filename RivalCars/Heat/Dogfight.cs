using System;

namespace RivalCars.Heat
{
    /// <summary>When the next rival of a Dogfight run is due. No game calls.</summary>
    sealed class Dogfight
    {
        /// <summary>To the next try after a call, s.</summary>
        const float Again = 5f;

        float left;
        bool told;

        /// <summary>For a new run, whose first rival is due at once.</summary>
        public void Reset() => Rest(0f);

        /// <summary>After a win; time is until the next rival, s.</summary>
        public void Rest(float time)
        {
            left = time;
            told = false;
        }

        /// <summary>Call each frame; busy is for a duel that's on, or with its rival on the way.</summary>
        public void Update(float dt, bool busy) => left = busy ? Math.Max(left, Again) : Math.Max(0f, left - dt);

        public bool Due => left <= 0f;

        /// <summary>A rival was called, who may not come. True for the first call since the last duel.</summary>
        public bool Called()
        {
            bool first = !told;
            left = Again;
            told = true;
            return first;
        }

        /// <summary>
        /// Speed of a police car near a start animation in the next frame, m/s: from behind, it's kept under the cars' speed; ahead,
        /// it's kept over it, so that it's gone at the end; and one that comes the other way stops.
        /// </summary>
        public static float Held(float dt, float now, float speed, bool ahead, bool coming)
        {
            const float Apart = 4f, Change = 15f, Parked = 5f;
            float over = speed + Apart, under = coming ? 0f : Math.Max(0f, speed - Apart);
            return !coming && ahead ? now < Parked ? now : Math.Max(now, Math.Min(over, now + Change * dt)) : Math.Min(now, Math.Max(under, now - Change * dt));
        }
    }
}
