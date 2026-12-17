using System;

namespace RivalCars
{
    /// <summary>Tells whether the player slows for a radar alert. No game calls.</summary>
    sealed class RadarHabit
    {
        /// <summary>An alert is over after Quiet, and tells nothing when shorter than Least, s.</summary>
        const float Quiet = 3f, Least = 1.5f;
        /// <summary>Least speed over the clocking speed at the start, m/s.</summary>
        const float Over = 10f / 3.6f;

        float time, quiet, slowest, clocked;

        public bool Alerted { get; private set; }

        public void Reset() => Alerted = false;

        /// <summary>alert is from RadarLink.PlayerAlert. At the end of an alert, true when the player slowed, false when not.</summary>
        public bool? Update(float dt, int[] alert, float speed, bool wanted)
        {
            bool heard = alert != null && alert[1] > 0 && RadarBrake.Counts(alert[0], alert[1], Alerted ? float.MaxValue : speed);
            if (!Alerted)
            {
                if (heard && !wanted && speed > alert[2] / 3.6f + Over)
                {
                    Alerted = true;
                    clocked = alert[2] / 3.6f;
                    slowest = speed;
                    time = quiet = 0f;
                }
                return null;
            }
            time += dt;
            quiet = heard ? 0f : quiet + dt;
            slowest = Math.Min(slowest, speed);
            if (quiet < Quiet)
            {
                return null;
            }
            Alerted = false;
            bool slowed = slowest < clocked;
            return slowed || time - quiet >= Least ? slowed : (bool?)null;
        }
    }
}
