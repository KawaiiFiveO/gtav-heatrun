using System;
using System.Collections.Generic;
using System.Linq;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Shares which rivals have a detector with Radar Detector, and reads what they pick up. Data goes through the script
    /// AppDomain, in .NET types only; without Radar Detector, there are no alerts.
    /// </summary>
    sealed class RadarLink
    {
        /// <summary>For Radar Detector: Dictionary of int to bool, each rival's vehicle handle, and whether it has a detector.</summary>
        const string Detectors = "RivalCars.Detectors";
        /// <summary>From Radar Detector: Dictionary of int to int[], vehicle handle, and its strongest alert's band and segments.</summary>
        const string Alerts = "RadarDetector.RivalAlerts";
        /// <summary>From Radar Detector: int[] of the player's strongest alert's band and segments, 0 for none, and the clocking speed, km/h.</summary>
        const string Player = "RadarDetector.PlayerAlert";
        const int PruneMs = 1000;

        /// <summary>Rivals' cars, for the car's life: the player can take one.</summary>
        readonly Dictionary<int, bool> cars = new Dictionary<int, bool>();
        int nextPrune;

        public void Add(int car, bool detector)
        {
            cars[car] = detector;
            Share();
        }

        public void Forget(int car)
        {
            if (cars.Remove(car))
            {
                Share();
            }
        }

        public void Prune(int now)
        {
            if (now < nextPrune)
            {
                return;
            }
            nextPrune = now + PruneMs;
            cars.Keys.Where(c => !GameApi.Exists(c)).ToList().ForEach(Forget);
        }

        public void Clear()
        {
            cars.Clear();
            Share();
        }

        /// <summary>The car's strongest alert, band and segments; null for none.</summary>
        public static int[] AlertFor(int car) =>
            AppDomain.CurrentDomain.GetData(Alerts) is Dictionary<int, int[]> alerts && alerts.TryGetValue(car, out int[] alert) ? alert : null;

        /// <summary>Null without a detector.</summary>
        public static int[] PlayerAlert => AppDomain.CurrentDomain.GetData(Player) is int[] alert && alert.Length == 3 ? alert : null;

        void Share() => AppDomain.CurrentDomain.SetData(Detectors, cars.Count == 0 ? null : new Dictionary<int, bool>(cars));
    }
}
