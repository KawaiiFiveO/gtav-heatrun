using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Velocity of the police helicopter: the game's own tasks fly no faster than 180 km/h. No game calls.</summary>
    static class HeliFlight
    {
        /// <summary>m/s²; up and down, Rise.</summary>
        const float Accel = 30f, Rise = 15f;
        /// <summary>Closes this share of a gap per s, up to Faster, m/s, over the speed of what it follows.</summary>
        const float Approach = 0.7f, Faster = 40f;
        /// <summary>Up and down, m/s.</summary>
        const float Climb = 22f, Sink = 12f;

        /// <summary>
        /// The next velocity, from the one now, m/s. gap is to the place it flies to, m, which moves by moving, m/s; top is its
        /// highest speed over the ground, m/s.
        /// </summary>
        public static Vector3 Next(Vector3 velocity, Vector3 gap, Vector3 moving, float top, float dt)
        {
            Vector3 flat = Flatland.Flatten(gap);
            float far = flat.Length();
            Vector3 wanted = Flatland.Flatten(moving) + (far > 0.1f ? flat * (Math.Min(Faster, far * Approach) / far) : Vector3.Zero);
            float speed = wanted.Length();
            wanted = speed > top ? wanted * (top / speed) : wanted;
            Vector3 now = Flatland.Flatten(velocity), change = wanted - now;
            float most = Accel * dt, by = change.Length();
            now += by > most ? change * (most / by) : change;
            float up = Math.Max(-Sink, Math.Min(Climb, gap.Z * Approach)) - velocity.Z;
            return new Vector3(now.X, now.Y, velocity.Z + Math.Max(-Rise * dt, Math.Min(Rise * dt, up)));
        }
    }
}
