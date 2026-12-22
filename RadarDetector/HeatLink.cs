using System;
using System.Collections.Generic;

namespace RadarDetector
{
    /// <summary>
    /// HeatRun, in Rival Cars: whether a run is on, and speed traps' readings and officers handed over to it. Data goes through the
    /// script AppDomain, in .NET types only; without HeatRun, no run is on.
    /// </summary>
    static class HeatLink
    {
        /// <summary>From HeatRun: bool.</summary>
        public const string ActiveKey = "HeatRun.Active";
        /// <summary>For HeatRun: Queue of int[], speed, km/h, and the police car's handle, 0 for none.</summary>
        public const string ClocksKey = "RadarDetector.Clocks";

        public static bool Active
        {
            get => AppDomain.CurrentDomain.GetData(ActiveKey) is bool on && on;
            set
            {
                AppDomain.CurrentDomain.SetData(ActiveKey, value);
                AppDomain.CurrentDomain.SetData(ClocksKey, null);
            }
        }

        public static void Clocked(float kmh, int car)
        {
            if (!(AppDomain.CurrentDomain.GetData(ClocksKey) is Queue<int[]> clocks))
            {
                AppDomain.CurrentDomain.SetData(ClocksKey, clocks = new Queue<int[]>());
            }
            clocks.Enqueue(new[] { (int)Math.Round(kmh), car });
        }

        /// <summary>The next reading; false with none left.</summary>
        public static bool Next(out int kmh, out int car)
        {
            kmh = car = 0;
            if (!(AppDomain.CurrentDomain.GetData(ClocksKey) is Queue<int[]> clocks) || clocks.Count == 0)
            {
                return false;
            }
            int[] clock = clocks.Dequeue();
            kmh = clock[0];
            car = clock[1];
            return true;
        }
    }
}
