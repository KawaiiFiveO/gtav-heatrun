using System;
using System.Collections.Generic;

namespace RadarDetector
{
    /// <summary>
    /// HeatRun, in Rival Cars: whether a run is on, its police cars, and speed traps' readings and officers handed over to it. Data
    /// goes through the script AppDomain, in .NET types only; without HeatRun, no run is on.
    /// </summary>
    static class HeatLink
    {
        /// <summary>From HeatRun: bool.</summary>
        public const string ActiveKey = "HeatRun.Active";
        /// <summary>For HeatRun: Queue of int[], speed, km/h, and the police car's handle, 0 for none.</summary>
        public const string ClocksKey = "RadarDetector.Clocks";
        /// <summary>From HeatRun: int[], the number of police cars chasing the player, then every police car's handle, those first.</summary>
        public const string CopsKey = "HeatRun.Cops";
        /// <summary>From HeatRun: bool, police are on the map.</summary>
        public const string BlipsKey = "HeatRun.Blips";
        /// <summary>From HeatRun: Dictionary of string and string, settings of Radar Detector during the run, by name.</summary>
        public const string SettingsKey = "HeatRun.RadarDetector";

        public static bool Active
        {
            get => AppDomain.CurrentDomain.GetData(ActiveKey) is bool on && on;
            set
            {
                AppDomain.CurrentDomain.SetData(ActiveKey, value);
                AppDomain.CurrentDomain.SetData(ClocksKey, null);
                AppDomain.CurrentDomain.SetData(CopsKey, null);
                AppDomain.CurrentDomain.SetData(BlipsKey, null);
                AppDomain.CurrentDomain.SetData(SettingsKey, null);
            }
        }

        public static bool Blips
        {
            get => AppDomain.CurrentDomain.GetData(BlipsKey) is bool on && on;
            set => AppDomain.CurrentDomain.SetData(BlipsKey, value);
        }

        /// <summary>Null for none.</summary>
        public static Dictionary<string, string> Settings
        {
            get => AppDomain.CurrentDomain.GetData(SettingsKey) as Dictionary<string, string>;
            set => AppDomain.CurrentDomain.SetData(SettingsKey, value);
        }

        /// <summary>chasing is the number of the first cars that chase the player.</summary>
        public static void ShareCops(int chasing, IReadOnlyCollection<int> cars)
        {
            var data = new List<int>(cars.Count + 1) { chasing };
            data.AddRange(cars);
            AppDomain.CurrentDomain.SetData(CopsKey, data.ToArray());
        }

        /// <summary>Handles of HeatRun's police cars, and how many of them chase the player.</summary>
        public static int[] Cops(out int chasing)
        {
            if (!(AppDomain.CurrentDomain.GetData(CopsKey) is int[] data) || data.Length == 0)
            {
                chasing = 0;
                return Array.Empty<int>();
            }
            chasing = data[0];
            var cars = new int[data.Length - 1];
            Array.Copy(data, 1, cars, 0, cars.Length);
            return cars;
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
