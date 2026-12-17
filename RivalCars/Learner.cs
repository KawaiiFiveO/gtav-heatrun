using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace RivalCars
{
    struct DriveSample
    {
        public float Dt;
        /// <summary>m/s, m/s², and m to the right of and along the road's line.</summary>
        public float Speed, Accel, Side, Along;
        /// <summary>0 to 1, and deg.</summary>
        public float Throttle, Slide;
        /// <summary>Time with no traffic in the way, s.</summary>
        public float ClearFor;
        /// <summary>A rival close behind.</summary>
        public bool Pressed;
    }

    /// <summary>Learns a Style from a drive, compared with a plain driver on the same road. Values are averages over the whole distance, so they settle. No game calls.</summary>
    sealed class Learner
    {
        /// <summary>Clear road needed for a sample, and for one of a curve and of the line, s.</summary>
        const float Clear = 0.7f, ClearCurve = 1.2f, Settled = 1.5f;
        const float Slowest = 20f;
        const float FullThrottle = 0.92f;
        /// <summary>Least distance between curve samples; each is at the slowest point within Around, m.</summary>
        const float CurveGap = 80f, Around = 60f;
        /// <summary>Shifts of the line tried for TurnIn: count each way, and m apart.</summary>
        const int Shifts = 5;
        const float Shift = 5f, TurnInReach = 25f;
        const float LaneReach = 3.5f, ThrottleRun = 250f;
        /// <summary>Regression terms: cornering, side, fastness, and pressure.</summary>
        const int Terms = 4;
        /// <summary>Histogram of speed at full throttle, as shares of top speed.</summary>
        const float Bin = 0.02f;
        const int Bins = 70;

        /// <summary>Sums, and their weights with " w" added to the name.</summary>
        readonly Dictionary<string, double> sums = new Dictionary<string, double>();

        // Not saved.
        float afterCurve = 1e6f, sinceLift = 1e6f, sinceCurveSample, drift, driftLength, driftBend, driftLap, slowOff;
        bool slowOffKnown, driftTraffic;

        public float Distance => (float)Sum("distance");

        /// <summary>Percent of the distance needed, km, in steps of 20.</summary>
        public int Percent(float needed) => Math.Min(100, (int)(Distance / (needed * 1000f) * 5f) * 20);

        public bool Done
        {
            get => Sum("done") > 0.0;
            set => sums["done"] = value ? 1.0 : 0.0;
        }

        /// <summary>An older profile is in use until this one is done.</summary>
        public bool Again
        {
            get => Sum("again") > 0.0;
            set => sums["again"] = value ? 1.0 : 0.0;
        }

        double Sum(string name) => sums.TryGetValue(name, out double value) ? value : 0.0;

        void Add(string name, double value) => sums[name] = Sum(name) + value;

        /// <summary>Weighted average; start counts for weight.</summary>
        float Mean(string name, double start, double weight) => (float)((Sum(name) + start * weight) / (Sum(name + " w") + weight));

        void Count(string name, double value, double weight)
        {
            Add(name, value * weight);
            Add(name + " w", weight);
        }

        /// <summary>Call after a gap in the drive.</summary>
        public void Break()
        {
            afterCurve = sinceLift = 1e6f;
            driftLength = drift = 0f;
            slowOffKnown = false;
        }

        public void Hit(bool vehicle) => Add(vehicle ? "car hits" : "wall hits", 1.0);

        public void Pass(float space)
        {
            if (space < MostSpace)
            {
                Count("space", Math.Max(0f, space), 1.0);
            }
        }

        public void Alert(bool slowed) => Count("radar", slowed ? 1.0 : 0.0, 1.0);

        /// <summary>Wider passes say nothing about Clearance, m.</summary>
        const float MostSpace = 2.5f;

        public void Add(DriveSample s, CarLimits car, Func<float, RoadPlace> road)
        {
            Add("distance", s.Speed * s.Dt);
            RoadPlace here = road(s.Along);
            float moved = s.Speed * s.Dt;
            afterCurve = here.Corner < car.Top ? 0f : afterCurve + moved;
            sinceLift = s.Throttle < FullThrottle ? 0f : sinceLift + s.Dt;
            sinceCurveSample += moved;
            if (s.Speed < Slowest)
            {
                return;
            }
            float most = Pace() * car.Top, ahead = float.MaxValue;
            for (float d = 0f; d < s.Speed * 4f; d += 20f)
            {
                ahead = Math.Min(ahead, road(s.Along + d).Corner);
            }
            bool clear = s.ClearFor > Clear, straight = ahead > s.Speed * 1.1f, wrongSide = here.OncomingFree && s.Side < here.Middle - 1f;
            if (clear && straight)
            {
                LearnPace(s, car, most);
            }
            if (clear && !straight && s.Accel < -0.25f * car.Brake)
            {
                Count("braking", -s.Accel / car.Brake, s.Dt);
            }
            if (s.ClearFor > ClearCurve)
            {
                LearnCurve(s, here, road, most);
            }
            LearnDrift(s, here, moved);
            if (here.OncomingFree && s.ClearFor > Clear)
            {
                Count("oncoming", wrongSide ? 1.0 : 0.0, s.Dt);
            }
            if (s.ClearFor > Settled && !wrongSide)
            {
                LearnLine(s, here, road);
            }
            else
            {
                slowOffKnown = false;
            }
        }

        void LearnPace(DriveSample s, CarLimits car, float most)
        {
            float share = s.Speed / car.Top;
            if (s.Throttle >= FullThrottle)
            {
                Add("full " + Math.Max(0, Math.Min(Bins - 1, (int)(share / Bin))).ToString(CultureInfo.InvariantCulture), s.Dt);
            }
            else if (Math.Abs(s.Accel) < 1f)
            {
                Count("holding", share, s.Dt);
            }
            float eased = afterCurve / ThrottleRun;
            if (eased < 0.6f && s.Speed < 0.92f * most)
            {
                Count("throttle", (s.Throttle - eased) / (1f - eased), (1f - eased) * s.Dt);
            }
        }

        /// <summary>Curves driven flat out are left out: the car could have gone faster.</summary>
        void LearnCurve(DriveSample s, RoadPlace here, Func<float, RoadPlace> road, float most)
        {
            if (here.Corner > 0.95f * most || sinceCurveSample < CurveGap || Math.Abs(s.Accel) > 3.5f)
            {
                return;
            }
            for (float d = -Around; d <= Around; d += 10f)
            {
                if (road(s.Along + d).Corner < here.Corner * 0.995f)
                {
                    return;
                }
            }
            sinceCurveSample = 0f;
            float share = s.Speed * s.Speed / (here.Corner * here.Corner);
            if (share < 0.3f || (share < 1f && sinceLift > 2.5f))
            {
                return;
            }
            var x = new[] { 1.0, here.Bend > 0f ? 0.5 : -0.5, RoadDriver.Fastness(Math.Abs(here.Bend)), s.Pressed ? 0.1 : 0.0 };
            double y = Math.Log(share);
            for (int i = 0; i < Terms; i++)
            {
                Add("curve y" + i.ToString(CultureInfo.InvariantCulture), x[i] * y);
                for (int j = i; j < Terms; j++)
                {
                    Add("curve " + i.ToString(CultureInfo.InvariantCulture) + j.ToString(CultureInfo.InvariantCulture), x[i] * x[j]);
                }
            }
            Add("curve yy", y * y);
        }

        void LearnDrift(DriveSample s, RoadPlace here, float moved)
        {
            float bend = Math.Abs(here.Bend);
            if (bend > 1f / 400f && s.Speed > Slowest)
            {
                driftLength += moved;
                driftTraffic |= s.ClearFor <= Clear;
                drift = Math.Max(drift, Math.Abs(s.Slide));
                driftBend = Math.Max(driftBend, bend);
                driftLap = Math.Max(driftLap, Math.Abs(here.Slide));
                return;
            }
            if (driftLength > 40f && !driftTraffic)
            {
                // Share of such curves in which a rival with Drift at 1 slides.
                double full = driftLap >= 12f ? 1.1 : driftBend > 1f / 250f ? 0.8 : 0.25;
                Add("drift", drift > 10f ? 1.0 : 0.0);
                Add("drift w", full);
            }
            driftLength = drift = driftBend = driftLap = 0f;
            driftTraffic = false;
        }

        void LearnLine(DriveSample s, RoadPlace here, Func<float, RoadPlace> road)
        {
            float off = s.Side - here.Line, toRacing = here.Racing - here.Line;
            Count("off", off, s.Dt);
            Count("right", Math.Max(0f, Math.Min(LaneReach, here.High - here.Line)), s.Dt);
            Count("left", Math.Max(0f, Math.Min(LaneReach, here.Low - here.Line > 0f ? 0f : here.Line - here.Low)), s.Dt);
            float mean = Mean("off", 0.0, 5.0), own = off - mean;
            Add("racing", own * toRacing * s.Dt);
            Add("racing w", toRacing * toRacing * s.Dt);
            float bend = 0f;
            for (float d = -100f; d <= 100f; d += 20f)
            {
                bend = Math.Max(bend, Math.Abs(road(s.Along + d).Bend));
            }
            if (bend > 1f / 500f)
            {
                for (int k = -Shifts; k <= Shifts; k++)
                {
                    float gap = s.Side - mean - road(s.Along + k * Shift).Line;
                    Add("turn in " + k.ToString(CultureInfo.InvariantCulture), gap * gap * s.Dt);
                }
            }
            else if (!here.Recorded)
            {
                // Recorded lines differ too much between laps.
                slowOff = slowOffKnown ? slowOff + (off - slowOff) * Math.Min(1f, s.Dt / 8f) : off;
                slowOffKnown = true;
                Count("wander", (off - slowOff) * (off - slowOff), s.Dt);
            }
        }

        public Style Style()
        {
            var defaults = new Style();
            double[] curve = Curves(out double noise);
            float off = Mean("off", 0.0, 5.0), space = Mean("space", LeastSpace + (defaults.Clearance - 0.2f) / PerSpace, 20.0), km = Math.Max(5f, Distance / 1000f);
            return new Style
            {
                Name = "player",
                Random = 0f,
                Pace = Within(Pace(), 0.3f, 1.1f),
                Cornering = Within((float)Math.Exp(curve[0]), 0.3f, 1.5f),
                LeftCurves = Within(1f + (float)curve[1] / 2f, 0.5f, 1.3f),
                RightCurves = Within(1f - (float)curve[1] / 2f, 0.5f, 1.3f),
                FastCurves = Within((float)Math.Exp(curve[2]), 0.5f, 1.5f),
                Pressure = Within((float)curve[3], -1f, 1f),
                Consistency = Within(1f - ((float)noise - EvenNoise) / UnevenNoise, 0f, 1f),
                Braking = Within(Mean("braking", defaults.Braking, 2.0), 0.3f, 1.2f),
                Throttle = Within(Mean("throttle", defaults.Throttle, 5.0), 0.2f, 1f),
                Clearance = Within(0.2f + (space - LeastSpace) * PerSpace, 0.1f, 2.5f),
                Radar = Within(Mean("radar", 0.5, 1.0), 0f, 1f),
                Detector = 1f,
                Oncoming = Within(Mean("oncoming", 0.0, 5.0) / MostOncoming, 0f, 1f),
                Drift = Within((float)((Sum("drift") + 0.1) / (Sum("drift w") + 2.0)) / DriftShown, 0f, 1f),
                CarHits = Within((float)Sum("car hits") * 10f / km, 0f, 20f),
                WallHits = Within((float)Sum("wall hits") * 10f / km, 0f, 20f),
                Lane = Within(off / Math.Max(0.5f, Mean(off > 0f ? "right" : "left", LaneReach, 1.0)) / LaneShown, -1f, 1f),
                TurnIn = TurnIn(),
                RacingLine = Within(((float)(Sum("racing") / (Sum("racing w") + 30.0)) - 0.12f) / 0.42f, 0f, 1f),
                Wander = Within(((float)Math.Sqrt(Mean("wander", (LeastWander + PerWander) * (LeastWander + PerWander), 15.0)) - LeastWander) / PerWander, 0f, 2f),
            };
        }

        // Fitted to simulated rivals with known profiles: rival-sim learn.
        const float EvenNoise = 0.15f, UnevenNoise = 0.35f, LeastWander = 0.9f, PerWander = 0.33f, LeastSpace = 0.99f, PerSpace = 4.5f, MostOncoming = 0.3f, LaneShown = 0.7f, DriftShown = 0.8f;

        static float Within(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));

        /// <summary>Average speed held; full throttle above it counts as top speed.</summary>
        float Pace()
        {
            float held = Mean("holding", 1.0, 3.0);
            double time = Sum("holding w") + 3.0, sum = held * time;
            for (int i = (int)(held / Bin) + 1; i < Bins; i++)
            {
                double full = Sum("full " + i.ToString(CultureInfo.InvariantCulture));
                time += full;
                sum += full * Math.Max(1.0, (i + 0.5) * Bin);
            }
            return (float)(sum / time);
        }

        /// <summary>Solves the regression; results are logs.</summary>
        double[] Curves(out double noise)
        {
            // Weight of the defaults, in curves.
            double[] start = { 1.0, 2.0, 3.0, 0.3 };
            var a = new double[Terms, Terms + 1];
            for (int i = 0; i < Terms; i++)
            {
                for (int j = 0; j < Terms; j++)
                {
                    a[i, j] = Sum("curve " + Math.Min(i, j).ToString(CultureInfo.InvariantCulture) + Math.Max(i, j).ToString(CultureInfo.InvariantCulture)) + (i == j ? start[i] : 0.0);
                }
                a[i, Terms] = Sum("curve y" + i.ToString(CultureInfo.InvariantCulture));
            }
            for (int i = 0; i < Terms; i++)
            {
                for (int k = 0; k < Terms; k++)
                {
                    double part = k == i ? 0.0 : a[k, i] / a[i, i];
                    for (int j = i; part != 0.0 && j <= Terms; j++)
                    {
                        a[k, j] -= part * a[i, j];
                    }
                }
            }
            double[] found = Enumerable.Range(0, Terms).Select(i => a[i, Terms] / a[i, i]).ToArray();
            double left = Sum("curve yy") - Enumerable.Range(0, Terms).Sum(i => found[i] * Sum("curve y" + i.ToString(CultureInfo.InvariantCulture)));
            noise = Math.Sqrt(Math.Max(0.0, left) / (Sum("curve 00") + 5.0));
            return found;
        }

        /// <summary>Shift at which the plain line fits best.</summary>
        float TurnIn()
        {
            double[] gaps = Enumerable.Range(-Shifts, 2 * Shifts + 1).Select(k => Sum("turn in " + k.ToString(CultureInfo.InvariantCulture))).ToArray();
            int best = Array.IndexOf(gaps, gaps.Min());
            if (gaps[Shifts] <= 0.0)
            {
                return 0f;
            }
            double at = best - Shifts, gain = 1.0 - gaps[best] / gaps[Shifts];
            if (best > 0 && best < 2 * Shifts)
            {
                double curve = gaps[best - 1] - 2.0 * gaps[best] + gaps[best + 1];
                at += curve > 0.0 ? 0.5 * (gaps[best - 1] - gaps[best + 1]) / curve : 0.0;
            }
            // Near 0 when the fit is hardly better than with no shift.
            return Within((float)(at * Shift / TurnInReach * gain / (gain + 0.02)), -1f, 1f);
        }

        double Noise()
        {
            Curves(out double noise);
            return noise;
        }

        public void Save(string path)
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, double> sum in sums.OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                text.Append(sum.Key).Append(" = ").Append(sum.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        public static Learner Load(string path)
        {
            var learner = new Learner();
            foreach (string[] parts in File.ReadAllLines(path).Select(l => l.Split('=')).Where(p => p.Length == 2))
            {
                if (double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && !double.IsNaN(value) && !double.IsInfinity(value))
                {
                    learner.sums[parts[0].Trim()] = value;
                }
            }
            return learner;
        }

        /// <summary>For the log.</summary>
        public string Evidence() => string.Format(CultureInfo.InvariantCulture,
            "{0:0.0} km, held {1:0} s, {2:0} curves, braking {3:0} s, out of curves {4:0} s, line {5:0} s, {6:0} passes, oncoming free {7:0} s, {8:0} alerts", Distance / 1000f,
            Sum("holding w"), Sum("curve 00"), Sum("braking w"), Sum("throttle w"), Sum("off w"), Sum("space w"), Sum("oncoming w"), Sum("radar w"))
            + string.Format(CultureInfo.InvariantCulture, "; raw: noise {0:0.000}, wander {1:0.000} m, space {2:0.00} m, oncoming {3:0.000}", Noise(),
                Math.Sqrt(Sum("wander") / Math.Max(1.0, Sum("wander w"))), Sum("space") / Math.Max(1.0, Sum("space w")), Sum("oncoming") / Math.Max(1.0, Sum("oncoming w")));
    }
}
