using System;
using System.Collections.Generic;
using System.Linq;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Shares which rivals have a detector with Radar Detector, and reads what they pick up, as SharedData. Without Radar
    /// Detector, there are no alerts.
    /// </summary>
    sealed class RadarLink
    {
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
            AppDomain.CurrentDomain.GetData(SharedData.RivalAlerts) is Dictionary<int, int[]> alerts && alerts.TryGetValue(car, out int[] alert) ? alert : null;

        /// <summary>Null without a detector.</summary>
        public static int[] PlayerAlert => AppDomain.CurrentDomain.GetData(SharedData.PlayerAlert) is int[] alert && alert.Length == 3 ? alert : null;

        void Share() => AppDomain.CurrentDomain.SetData(SharedData.RivalDetectors, cars.Count == 0 ? null : new Dictionary<int, bool>(cars));
    }
}
