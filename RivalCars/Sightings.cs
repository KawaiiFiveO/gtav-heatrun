using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RivalCars
{
    /// <summary>When a rival first saw each vehicle near it, to tell those the game has just put in its way. No game calls.</summary>
    sealed class Sightings
    {
        /// <summary>Looks further apart than this, ms, can miss a vehicle on its way in. One not seen for Forget, ms, is new again.</summary>
        const int Gap = 400, Forget = 5000;
        /// <summary>In the way: reached within Soon, s, and this far to the side at most, m, and more per m ahead.</summary>
        const float Soon = 2.5f, Side = 8f, Widening = 0.15f;

        struct Sighting
        {
            public int First, Last;
            public float Ahead;
        }

        readonly Dictionary<int, Sighting> seen = new Dictionary<int, Sighting>();
        int last = int.MinValue / 2;
        bool steady;

        /// <summary>Call before each look around.</summary>
        public void Begin(int now)
        {
            steady = now - last <= Gap;
            last = now;
            foreach (int id in seen.Where(s => now - s.Value.Last > Forget).Select(s => s.Key).ToList())
            {
                seen.Remove(id);
            }
        }

        /// <summary>
        /// Notes a vehicle ahead m ahead and side m to the side, closing at closing m/s. True for one that's new, and too close
        /// in the way to have come from afar.
        /// </summary>
        public bool Sudden(int id, float ahead, float side, float closing)
        {
            bool known = seen.TryGetValue(id, out Sighting s);
            seen[id] = new Sighting { First = known ? s.First : last, Last = last, Ahead = known ? s.Ahead : ahead };
            return !known && steady && ahead > 0f && closing > 0f && ahead < closing * Soon && side < Side + Widening * ahead && side > -Side - Widening * ahead;
        }

        /// <summary>For the log.</summary>
        public string Of(int id, int now) => seen.TryGetValue(id, out Sighting s)
            ? string.Format(CultureInfo.InvariantCulture, "first seen {0:0.0} s before, {1:0} m ahead", (now - s.First) / 1000f, s.Ahead) : "not seen before";
    }
}
