using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RivalCars
{
    /// <summary>Tells vehicles that the game has just spawned in a rival's way. No game calls.</summary>
    sealed class Sightings
    {
        /// <summary>Longest time between looks, and until a vehicle counts as new again, ms.</summary>
        const int Gap = 400, Forget = 5000;
        /// <summary>In the way: reached within Soon, s, and this far to the side, m, plus a share of the distance.</summary>
        const float Soon = 2.5f, Side = 8f, Widening = 0.15f;

        struct Sighting
        {
            public int First, Last;
            public float Ahead;
        }

        readonly Dictionary<int, Sighting> seen = new Dictionary<int, Sighting>();
        int last = int.MinValue / 2;
        bool steady;

        public void Begin(int now)
        {
            steady = now - last <= Gap;
            last = now;
            foreach (int id in seen.Where(s => now - s.Value.Last > Forget).Select(s => s.Key).ToList())
            {
                seen.Remove(id);
            }
        }

        /// <summary>True for a new vehicle that's too close to have come from afar. closing is m/s.</summary>
        public bool Sudden(int id, float ahead, float side, float closing)
        {
            bool known = seen.TryGetValue(id, out Sighting s);
            seen[id] = new Sighting { First = known ? s.First : last, Last = last, Ahead = known ? s.Ahead : ahead };
            return !known && steady && ahead > 0f && closing > 0f && ahead < closing * Soon && side < Side + Widening * ahead && side > -Side - Widening * ahead;
        }

        public string Of(int id, int now) => seen.TryGetValue(id, out Sighting s)
            ? string.Format(CultureInfo.InvariantCulture, "first seen {0:0.0} s before, {1:0} m ahead", (now - s.First) / 1000f, s.Ahead) : "not seen before";
    }
}
