using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RivalCars.Tests
{
    public class LearnerTests
    {
        const float Dt = 1f / 60f;
        static readonly HumanRoads Human = HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shortcuts.csv"));
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), Human);

        static Room Measure(Vector3 p, Vector3 d, Lanes l, float s) =>
            new Room(l.TwoWay ? l.Middle - l.Count * Lanes.Width - 1f : l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f);

        /// <summary>Learns from a simulated rival on the road map, with no traffic.</summary>
        static Learner Watch(Action<Style> change, int drives = 3, float seconds = 80f, Action<Learner> each = null)
        {
            var style = new Style { CarHits = 0f, WallHits = 0f, Oncoming = 0f };
            change(style);
            var learner = new Learner();
            MapRoad[] starts = Map.Roads.Where(r => r.Length > 1500f && !r.Street).ToArray();
            for (int seed = 0; seed < drives; seed++)
            {
                MapRoad first = starts[seed * 3 % starts.Length];
                var car = new CarLimits();
                var study = new DriveStudy(learner, Map, Human, car, 1f, 2.4f);
                var route = new RoutePlan(Map, seed);
                var driver = new RoadDriver(1f, 2.4f, car, style, Human, seed);
                Vector3 position = first.Nodes[1].Position, forward = first.Nodes[1].Direction, velocity = forward * 50f;
                float throttle = 0f;
                for (int frame = 0; frame * Dt < seconds; frame++)
                {
                    float now = frame * Dt;
                    if (frame % 12 == 0)
                    {
                        Assert.True(route.Update(position, forward));
                    }
                    if (frame % 6 == 0)
                    {
                        driver.Plan(now, route.Nodes, position, velocity, new List<Obstacle>(), Measure, true);
                    }
                    if (frame % 3 == 0)
                    {
                        study.Update(now, position, velocity, forward, throttle, false, () => new List<Obstacle>(), Measure);
                        each?.Invoke(learner);
                    }
                    Motion m = driver.Step(now, Dt, position, velocity, forward, false);
                    velocity = m.Velocity;
                    throttle = m.Accel <= 0f ? 0f : Math.Min(1f, m.Accel / Math.Max(0.1f, car.AccelAt(velocity.Length())));
                    position += velocity * Dt;
                    position.Z = driver.Road.At(driver.Road.Locate(position).Along).Z;
                    float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                    forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                }
            }
            return learner;
        }

        static void Learns(Action<Style, float> set, Func<Style, float> get, float low, float high, float within)
        {
            float a = get(Watch(s => set(s, low)).Style()), b = get(Watch(s => set(s, high)).Style());
            Assert.True(Math.Abs(a - low) < within && Math.Abs(b - high) < within, $"{low} learned as {a:0.00}, {high} as {b:0.00}");
        }

        [Fact]
        public void LearnsPace() => Learns((s, v) => s.Pace = v, s => s.Pace, 0.8f, 0.95f, 0.04f);

        [Fact]
        public void LearnsCornering() => Learns((s, v) => s.Cornering = v, s => s.Cornering, 0.65f, 1f, 0.12f);

        [Fact]
        public void LearnsThrottle() => Learns((s, v) => s.Throttle = v, s => s.Throttle, 0.4f, 1f, 0.15f);

        [Fact]
        public void LearnsLane() => Learns((s, v) => s.Lane = v, s => s.Lane, -0.8f, 0.8f, 0.35f);

        [Fact]
        public void LearnsDrift() => Learns((s, v) => s.Drift = v, s => s.Drift, 0f, 1f, 0.35f);

        [Fact]
        public void LearnsBraking()
        {
            float soft = Watch(s => s.Braking = 0.45f).Style().Braking, hard = Watch(s => s.Braking = 0.9f).Style().Braking;
            Assert.True(soft < 0.6f && hard > soft + 0.15f, $"{soft:0.00} and {hard:0.00}");
        }

        /// <summary>Drives straights at 70 m/s and curves at a share of their cornering speed at the middle, with throttle at that share in them and before.</summary>
        static Learner Curves(int count, float share, float throttle)
        {
            var learner = new Learner();
            var car = new CarLimits { Top = 80f };
            RoadPlace Road(float along) => along % 1000f > 400f && along % 1000f < 600f ? new RoadPlace { Corner = 40f, Bend = 1f / 160f } : new RoadPlace { Corner = 100f };
            for (float along = 0f; along < count * 1000f;)
            {
                bool slow = along % 1000f > 300f && along % 1000f < 600f;
                float speed = Road(along).Corner < 50f ? 40f * (float)Math.Sqrt(share) * (1f + Math.Abs(along % 1000f - 500f) / 1000f) : 70f;
                learner.Add(new DriveSample { Dt = 0.05f, Speed = speed, Along = along, Throttle = slow ? throttle : 1f, ClearFor = 10f }, car, Road);
                along += speed * 0.05f;
            }
            return learner;
        }

        [Fact]
        public void LearnsCurvesDrivenFlatOutAsLowerBounds()
        {
            float lifted = Curves(20, 0.64f, 0.5f).Style().Cornering, flat = Curves(20, 1.44f, 1f).Style().Cornering, slowFlat = Curves(20, 0.36f, 1f).Style().Cornering;
            Assert.True(lifted < 0.75f, $"lifted: {lifted:0.00}");
            Assert.True(flat > 1.15f, $"flat out: {flat:0.00}");
            Assert.True(Math.Abs(slowFlat - 1f) < 0.05f, $"flat out, slow: {slowFlat:0.00}");
        }

        [Theory]
        [InlineData(-1.0, 0.2876)]
        [InlineData(0.0, 0.7979)]
        [InlineData(1.0, 1.5251)]
        [InlineData(3.0, 3.2831)]
        public void FindsTheMeanAboveABound(double at, double mean) => Assert.Equal(mean, Learner.Above(at), 3);

        [Fact]
        public void SettlesWithDistance()
        {
            var at = new List<Style>();
            Watch(s => { s.Pace = 0.85f; s.Cornering = 0.75f; s.Throttle = 0.6f; }, 7, each: l =>
            {
                if (l.Distance > (at.Count + 1) * 1500f)
                {
                    at.Add(l.Style());
                }
            });
            float Moved(int from, int to) => Enumerable.Range(from, to - from).Sum(i => Math.Abs(at[i + 1].Pace - at[i].Pace) + Math.Abs(at[i + 1].Cornering - at[i].Cornering) + Math.Abs(at[i + 1].Throttle - at[i].Throttle)) / (to - from);
            int last = at.Count - 1;
            Assert.True(last >= 18, $"{at.Count} steps");
            Assert.True(Moved(last - 8, last) < 0.4f * Moved(0, 8), $"{Moved(0, 8):0.000}, then {Moved(last - 8, last):0.000} each 1.5 km");
        }

        [Fact]
        public void TellsProgressInSteps()
        {
            Learner learner = Watch(s => { }, 1);
            float km = learner.Distance / 1000f;
            Assert.Equal(new[] { 0, 20, 40, 80, 100, 100 }, new[] { 0.19f, 0.21f, 0.5f, 0.99f, 1.01f, 3f }.Select(part => learner.Percent(km / part)));
        }

        [Fact]
        public void LearnsTheShareOfAlertsSlowedFor()
        {
            var learner = new Learner();
            Assert.Equal(0.5f, learner.Style().Radar, 3);
            for (int i = 0; i < 20; i++)
            {
                learner.Alert(i % 4 != 0);
            }
            Assert.InRange(learner.Style().Radar, 0.7f, 0.78f);
            Assert.Equal(1f, learner.Style().Detector);
        }

        [Fact]
        public void StartsFromTheDefaults()
        {
            Assert.Equal(ProfileCode.Of(new Style { CarHits = 0f, WallHits = 0f, Oncoming = 0f, Drift = 0.0625f, Radar = 0.5f }), ProfileCode.Of(new Learner().Style()));
        }

        [Fact]
        public void CountsHitsAndTheSpaceBesideVehicles()
        {
            float Clearance(float space)
            {
                var learner = new Learner();
                for (int i = 0; i < 400; i++)
                {
                    learner.Pass(space);
                }
                learner.Pass(8f);
                return learner.Style().Clearance;
            }
            Assert.True(Clearance(0.9f) < 0.2f && Clearance(1.3f) > 1.5f, $"{Clearance(0.9f):0.00} and {Clearance(1.3f):0.00}");
            Learner hits = Watch(s => { }, 2);
            hits.Hit(true);
            hits.Hit(true);
            hits.Hit(false);
            Assert.Equal(20000f / hits.Distance, hits.Style().CarHits, 3);
            Assert.Equal(10000f / hits.Distance, hits.Style().WallHits, 3);
        }

        [Fact]
        public void GoesOnAfterARestart()
        {
            Culture.Run("pt-BR", () =>
            {
                using (var dir = new TempDir())
                {
                    Learner learner = Watch(s => s.Cornering = 0.8f, 1);
                    learner.Save(dir.File("learning.txt"));
                    Learner loaded = Learner.Load(dir.File("learning.txt"));
                    Assert.Equal(ProfileCode.Of(learner.Style()), ProfileCode.Of(loaded.Style()));
                    Assert.Equal(learner.Distance, loaded.Distance, 1);
                    Assert.False(loaded.Done || loaded.Again);
                    loaded.Done = true;
                    loaded.Save(dir.File("learning.txt"));
                    Assert.True(Learner.Load(dir.File("learning.txt")).Done);
                    File.WriteAllText(dir.File("bad.txt"), "distance = many\ndistance\n= 4\ncar hits = NaN\n");
                    Assert.Equal(0f, Learner.Load(dir.File("bad.txt")).Distance);
                }
            });
        }

        [Theory]
        [InlineData("Keisuke", "Keisuke")]
        [InlineData(" ; El = Gato ", "El  Gato")]
        [InlineData("", "Player")]
        [InlineData(" = ", "Player")]
        public void PlayerNamesFitTheNameList(string name, string clean)
        {
            Assert.Equal(clean, RivalName.Clean(name));
            Assert.Equal(clean, RivalName.Parse(new[] { clean + " = 6Y6A-8GMG-QYZV-QERZ" }).Single().Name);
        }
    }
}
