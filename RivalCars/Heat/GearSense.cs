using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>Learns each gear's speed at full revs as the player drives, and tells the gear for a speed. No game calls.</summary>
    sealed class GearSense
    {
        /// <summary>Revs, 0 to 1, that tell a gear's speed; and time in a gear first, s.</summary>
        const float LeastRevs = 0.45f, MostRevs = 0.97f, Settle = 0.4f;
        /// <summary>Readings a new one is weighed against at most.</summary>
        const int MostWeight = 120;
        /// <summary>A gear is right up to this share of its speed at full revs.</summary>
        const float Full = 0.9f;
        /// <summary>Revs that show a wrong gear with its speed not known.</summary>
        const float TooHigh = 0.95f, TooLow = 0.35f;

        readonly Dictionary<int, (float Top, int Count)> tops = new Dictionary<int, (float, int)>();
        int gear;
        float held;

        /// <summary>For another car.</summary>
        public void Reset() => tops.Clear();

        /// <summary>Call each frame the player drives, wheels on the road. Speed is m/s; revs are 0 to 1.</summary>
        public void Learn(float dt, int inGear, float speed, float revs)
        {
            held = inGear == gear ? held + dt : 0f;
            gear = inGear;
            if (gear < 1 || held < Settle || speed < 3f || revs < LeastRevs || revs > MostRevs)
            {
                return;
            }
            tops.TryGetValue(gear, out (float Top, int Count) known);
            int count = Math.Min(MostWeight, known.Count + 1);
            tops[gear] = (known.Top + (speed / revs - known.Top) / count, count);
        }

        /// <summary>"Shift to 3", "Shift up", or "Shift down"; null in a gear that fits, or with nothing to tell by. highest is the car's last gear.</summary>
        public string Advice(int inGear, int highest, float speed, float revs)
        {
            const int Enough = 20;
            var known = tops.Where(t => t.Value.Count >= Enough).ToDictionary(t => t.Key, t => t.Value.Top);
            if (inGear >= 1 && known.TryGetValue(inGear, out float top))
            {
                bool over = speed > top * Full && inGear < highest;
                // The lowest gear that's not close to full revs pulls best.
                bool lowerFits = known.TryGetValue(inGear - 1, out float lower) && speed <= lower * Full;
                if (!over && !lowerFits)
                {
                    return null;
                }
                List<int> fits = known.Where(k => speed <= k.Value * Full).Select(k => k.Key).ToList();
                int? best = fits.Count > 0 ? fits.Min() : (int?)null;
                // One between, not known, could fit better.
                bool sure = best.HasValue && (best.Value == 1 || known.ContainsKey(best.Value - 1));
                return sure ? "Shift to " + best.Value : over ? "Shift up" : "Shift down";
            }
            return revs > TooHigh && inGear < highest ? "Shift up" : inGear > 1 && revs < TooLow ? "Shift down" : null;
        }
    }
}
