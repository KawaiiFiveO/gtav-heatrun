using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// The area police search once they've lost the player. The player is somewhere in it, and not at its middle; it follows
    /// them roughly, in steps, and grows. No game calls.
    /// </summary>
    sealed class SearchArea
    {
        /// <summary>Radius at first and at most, m, and growth, m/s.</summary>
        const float Least = 120f, Most = 400f, Growth = 6f;
        /// <summary>Police guess that far along the player's way at first, s and m.</summary>
        const float GuessTime = 4f, GuessMost = 200f;
        const int HintMs = 9000;
        /// <summary>The player's distance from the middle after a hint, as shares of the radius.</summary>
        const float OffLeast = 0.3f, OffMost = 0.8f;
        const int Tries = 16, Remembered = 8;

        readonly Random random;
        readonly List<Vector3> searched = new List<Vector3>();
        int nextHint;

        public SearchArea(Random random)
        {
            this.random = random;
        }

        public Vector3 Middle { get; private set; }

        /// <summary>m.</summary>
        public float Radius { get; private set; }

        /// <summary>From where the player was last seen, and their velocity then.</summary>
        public void Begin(int now, Vector3 lastSeen, Vector3 velocity)
        {
            Vector3 guess = Flatland.Flatten(velocity) * GuessTime;
            float length = guess.Length();
            Middle = lastSeen + (length > GuessMost ? guess * (GuessMost / length) : guess);
            Radius = Least;
            searched.Clear();
            nextHint = now + HintMs;
        }

        public void Update(int now, float dt, Vector3 player)
        {
            Radius = Math.Min(Most, Radius + Growth * dt);
            if (now >= nextHint)
            {
                nextHint = now + HintMs;
                Middle = player + Away(Radius * (OffLeast + (OffMost - OffLeast) * (float)random.NextDouble()));
            }
        }

        /// <summary>A place to search next, far from those of the others and those searched before.</summary>
        public Vector3 Pick(IReadOnlyCollection<Vector3> others)
        {
            Vector3 best = Middle;
            float most = -1f;
            for (int i = 0; i < Tries; i++)
            {
                // The square root spreads places evenly over the area.
                Vector3 place = Middle + Away(Radius * (float)Math.Sqrt(random.NextDouble()));
                float nearest = float.MaxValue;
                foreach (Vector3 other in others)
                {
                    nearest = Math.Min(nearest, other.DistanceTo2D(place));
                }
                foreach (Vector3 other in searched)
                {
                    nearest = Math.Min(nearest, other.DistanceTo2D(place));
                }
                if (nearest > most)
                {
                    most = nearest;
                    best = place;
                }
            }
            return best;
        }

        public void Done(Vector3 place)
        {
            searched.Add(place);
            if (searched.Count > Remembered)
            {
                searched.RemoveAt(0);
            }
        }

        Vector3 Away(float distance)
        {
            double angle = random.NextDouble() * Math.PI * 2.0;
            return new Vector3((float)Math.Cos(angle) * distance, (float)Math.Sin(angle) * distance, 0f);
        }
    }
}
