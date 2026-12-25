using System;

namespace RivalCars.Heat
{
    /// <summary>When the car's health shows with CarHealth at Hurt: for a time after damage, and while it's low. No game calls.</summary>
    sealed class HurtWatch
    {
        /// <summary>Least damage that counts, as a share of full health; and time to fade out, ms.</summary>
        const float Least = 0.002f, Fade = 500f;

        float last = float.NaN;
        int until;

        /// <summary>0 for hidden to 1.</summary>
        public float Shown { get; private set; }

        public void Reset()
        {
            last = float.NaN;
            Shown = 0f;
        }

        /// <summary>health is 0 to 1; time is how long it shows, s.</summary>
        public void Update(int now, float health, float time)
        {
            bool first = float.IsNaN(last);
            if (health < HeatHud.LowHealth || last - health >= Least)
            {
                until = now + (int)(time * 1000f);
                Shown = 1f;
            }
            else if (Shown > 0f)
            {
                Shown = Math.Max(0f, Math.Min(1f, 1f - (now - until) / Fade));
            }
            // Smaller damage adds up.
            if (first || health > last || last - health >= Least)
            {
                last = health;
            }
        }
    }
}
