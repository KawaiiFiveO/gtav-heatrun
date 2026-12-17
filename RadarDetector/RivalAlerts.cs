using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// What detectors in rivals' cars pick up, for Rival Cars. Data is shared through the script AppDomain, in .NET types
    /// only. Sensitivity isn't applied.
    /// </summary>
    sealed class RivalAlerts
    {
        /// <summary>From Rival Cars: Dictionary of int to bool, each rival's vehicle handle, and whether it has a detector.</summary>
        const string Detectors = "RivalCars.Detectors";
        /// <summary>For Rival Cars: Dictionary of int to int[], vehicle handle, and its strongest alert's Band and segments.</summary>
        const string Alerts = "RadarDetector.RivalAlerts";
        /// <summary>For Rival Cars: int[] of the player's strongest alert's Band and segments, 0 for none, and ClockSpeed, km/h; null with no detector.</summary>
        const string Player = "RadarDetector.PlayerAlert";
        const int CheckMs = 200;

        int nextCheck;
        bool published;
        int[] player;

        /// <summary>Whether a rival's car has a detector; null for any other car.</summary>
        public static bool? DetectorIn(Vehicle car) =>
            AppDomain.CurrentDomain.GetData(Detectors) is Dictionary<int, bool> rivals && rivals.TryGetValue(car.Handle, out bool has) ? has : (bool?)null;

        /// <summary>radar is the speed traps and moving radar transmitting; own is the player's car, or null.</summary>
        public void Update(int now, Vehicle own, ICollection<Source> radar, Config config)
        {
            if (now < nextCheck)
            {
                return;
            }
            nextCheck = now + CheckMs;
            var rivals = AppDomain.CurrentDomain.GetData(Detectors) as Dictionary<int, bool>;
            if (rivals == null || radar.Count == 0)
            {
                ClearRivals();
                return;
            }
            var alerts = new Dictionary<int, int[]>();
            foreach (int handle in rivals.Where(r => r.Value && r.Key != own?.Handle).Select(r => r.Key))
            {
                if (Entity.FromHandle(handle) is Vehicle car && car.Exists() && Strongest(car, radar, config) is int[] alert)
                {
                    alerts[handle] = alert;
                }
            }
            AppDomain.CurrentDomain.SetData(Alerts, alerts);
            published = true;
        }

        public void SharePlayer(int[] alert)
        {
            if (alert == null ? player != null : player == null || !alert.SequenceEqual(player))
            {
                player = alert;
                AppDomain.CurrentDomain.SetData(Player, alert);
            }
        }

        public static int[] PlayerAlert(IReadOnlyList<Bogey> bogeys, float clockSpeed)
        {
            var alert = new[] { 0, 0, (int)clockSpeed };
            foreach (Bogey b in bogeys)
            {
                int segments = Signal.SegmentsFor(b.Margin);
                if (segments > alert[1])
                {
                    alert[0] = (int)b.Band;
                    alert[1] = segments;
                }
            }
            return alert;
        }

        public void Clear()
        {
            SharePlayer(null);
            ClearRivals();
        }

        void ClearRivals()
        {
            if (published)
            {
                published = false;
                AppDomain.CurrentDomain.SetData(Alerts, null);
            }
        }

        /// <summary>Band and segments of the strongest source; null for none.</summary>
        static int[] Strongest(Vehicle car, IEnumerable<Source> radar, Config config)
        {
            Vector3 up = car.UpVector, antenna = car.Position + up * Sources.DetectorHeight, roof = car.Position + up * 1.2f;
            Vector3 forward = Signal.Flat(car.ForwardVector);
            GameApi.Weather(out int weatherFrom, out int weatherTo, out float blend);
            int[] best = null;
            foreach (Source s in radar)
            {
                if (s.Beams == null || (s.Kind == SourceKind.Moving && !s.Vehicle.Exists()))
                {
                    continue;
                }
                Vector3 position = s.Kind == SourceKind.Moving ? s.Vehicle.Position + s.Vehicle.UpVector * Sources.RadarHeight : s.Position;
                Vector3 toCar = antenna - position;
                float distance = toCar.Length(), angle = Signal.Angle(forward, Signal.Flat(-toCar));
                int segments = 0;
                if (s.Band == Band.Laser)
                {
                    segments = Sources.LaserArrow(s, car, antenna, forward, angle, config.BackscatterRange) != null ? Signal.Segments : 0;
                }
                else if (distance <= s.Range)
                {
                    float beam = s.Beams.Length == 0 ? 0f : s.Beams.Min(b => Signal.BeamLoss(b, toCar, s.Band));
                    float antennaLoss = Math.Min(Signal.AntennaLoss(angle), Signal.AntennaLoss(180f - angle));
                    float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, s.Band);
                    float margin = Signal.DetectorMargin(s.Range, distance, beam, antennaLoss, 0f, weather);
                    segments = Signal.SegmentsFor(margin);
                    if (segments > 0 && !Clocker.LineOfSight(position, roof))
                    {
                        segments = Signal.SegmentsFor(margin - Signal.BlockDb);
                    }
                }
                if (segments > (best?[1] ?? 0))
                {
                    best = new[] { (int)s.Band, segments };
                }
            }
            return best;
        }
    }
}
