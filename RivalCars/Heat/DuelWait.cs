using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>For logs: what holds back a duel that's due, and for how long. No game calls.</summary>
    sealed class DuelWait
    {
        /// <summary>Between descriptions of a wait that goes on, s.</summary>
        const float DescribeEvery = 60f;

        readonly Dictionary<string, float> times = new Dictionary<string, float>();
        float total, next = DescribeEvery;

        public void Reset()
        {
            times.Clear();
            total = 0f;
            next = DescribeEvery;
        }

        /// <summary>
        /// Call each frame while a duel is due. by is what holds it back, null in the frame a rival is called, which ends the wait.
        /// Describes the wait then, and at times before; otherwise null.
        /// </summary>
        public string Update(float dt, string by)
        {
            if (by == null)
            {
                string over = "duel due, rival called" + (times.Count == 0 ? "" : I($" after {total:0} s: ") + Describe());
                Reset();
                return over;
            }
            times[by] = (times.TryGetValue(by, out float time) ? time : 0f) + dt;
            total += dt;
            if (total < next)
            {
                return null;
            }
            next += DescribeEvery;
            return I($"duel due for {total:0} s, held back by: ") + Describe();
        }

        string Describe() => string.Join(", ", times.OrderByDescending(t => t.Value).Select(t => I($"{t.Key} {t.Value:0} s")));

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
