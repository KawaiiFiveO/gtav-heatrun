using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RivalCars.Tests
{
    public class RoadDriverTests
    {
        const float Dt = 1f / 60f;

        sealed class Vehicle
        {
            public int Id;
            public float Along, Side, Speed;
            public bool Stuck;
        }

        sealed class Drive
        {
            public float Time, Distance, Farthest, Slowest = float.MaxValue, Nearest = float.MaxValue;
            public bool Touched, Nudged;
        }

        /// <summary>Drives a straight one-way road of lanes along +Y, with walls, for a time.</summary>
        static Drive Run(Style style, CarLimits car, int lanes, float left, float right, List<Vehicle> traffic, float seconds, float pacing = 1f, float start = 50f)
        {
            var nodes = Enumerable.Range(0, 400).Select(i => new RoadNode(new Vector3(0f, i * 30f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(lanes))).ToList();
            var driver = new RoadDriver(1f, 2.4f, car, style, new HumanRoads(), 1) { Pacing = pacing };
            Vector3 position = new Vector3(0f, 100f, 0f), velocity = new Vector3(0f, start, 0f), forward = new Vector3(0f, 1f, 0f);
            var result = new Drive();
            for (int frame = 0; frame * Dt < seconds; frame++)
            {
                float now = frame * Dt;
                foreach (Vehicle v in traffic)
                {
                    v.Along += v.Speed * Dt;
                }
                if (frame % 6 == 0)
                {
                    int ahead = (int)(position.Y / 30f) + 1, from = Math.Max(0, ahead - 3);
                    driver.Plan(now, nodes.GetRange(from, 20), position, velocity,
                        traffic.Select(v => new Obstacle(v.Id, new Vector3(v.Side, v.Along, 0f), new Vector3(0f, v.Speed, 0f), 1f, 2.4f, !v.Stuck)).ToList(),
                        (p, d, l, s) => new Room(left, right));
                    foreach (Nudge n in driver.Nudges)
                    {
                        Vehicle v = traffic.First(t => t.Id == n.Id);
                        v.Side = Math.Max(left + 1f, Math.Min(right - 1f, v.Side + n.Side * 0.16f));
                        result.Nudged = true;
                    }
                }
                Motion m = driver.Step(now, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                forward = Flatland.Flat(velocity);
                result.Time = now;
                result.Distance = position.Y - 100f;
                result.Farthest = Math.Max(result.Farthest, Math.Abs(position.X));
                result.Slowest = Math.Min(result.Slowest, velocity.Length());
                foreach (Vehicle v in traffic)
                {
                    result.Touched |= Math.Abs(v.Along - position.Y) < 4.8f && Math.Abs(v.Side - position.X) < 2f;
                }
            }
            return result;
        }

        static Style Fast => new Style { CarHits = 0f, WallHits = 0f };

        [Fact]
        public void ReachesItsCarsTopSpeedAndNoMore()
        {
            Drive d = Run(Fast, new CarLimits { Top = 70f }, 3, -10f, 10f, new List<Vehicle>(), 60f, start: 69f);
            Assert.InRange(d.Distance / d.Time, 66f, 70.5f);
        }

        [Fact]
        public void RainSlowsItByItsShare()
        {
            var car = new CarLimits { Top = 70f };
            float dry = Run(Fast, car, 3, -10f, 10f, new List<Vehicle>(), 40f, start: 63f).Distance;
            float wet = Run(Fast, car, 3, -10f, 10f, new List<Vehicle>(), 40f, pacing: 0.9f, start: 63f * 0.9f).Distance;
            Assert.InRange(wet / dry, 0.89f, 0.91f);
        }

        [Fact]
        public void PassesSlowTrafficWithNoContactAndKeepsItsSpeed()
        {
            var traffic = Enumerable.Range(1, 12).Select(i => new Vehicle { Id = i, Along = 150f + i * 110f, Side = (i % 3 - 1) * Lanes.Width, Speed = 25f }).ToList();
            Drive d = Run(Fast, new CarLimits(), 3, -10f, 10f, traffic, 25f);
            Assert.False(d.Touched);
            Assert.True(d.Slowest > 45f, $"slowed to {d.Slowest}");
        }

        [Fact]
        public void NudgesCarsAsideWhereThereIsNoGap()
        {
            var traffic = new List<Vehicle> { new Vehicle { Id = 1, Along = 320f, Speed = 22f } };
            Drive d = Run(Fast, new CarLimits(), 1, -3.4f, 3.4f, traffic, 10f);
            Assert.True(d.Nudged);
            Assert.True(d.Distance > 350f, $"only {d.Distance} m");
        }

        [Fact]
        public void StaysBetweenTheWalls()
        {
            var traffic = Enumerable.Range(1, 8).Select(i => new Vehicle { Id = i, Along = 200f + i * 90f, Side = i % 2 == 0 ? -1.5f : 1.5f, Speed = 24f }).ToList();
            Drive d = Run(Fast, new CarLimits(), 2, -5f, 5f, traffic, 20f);
            Assert.True(d.Farthest <= 4.05f, $"{d.Farthest} m from the middle");
        }

        [Fact]
        public void NeverStopsForAWallAcrossTheRoad()
        {
            // Wrong road data: no room at all.
            Drive d = Run(Fast, new CarLimits(), 2, 3f, 3.5f, new List<Vehicle>(), 20f);
            Assert.True(d.Slowest >= 8f, $"slowed to {d.Slowest}");
        }
    }

    public class CarLimitsTests
    {
        /// <summary>Handling's top speed, km/h; the game's estimate, km/h; and real top speed, from laps and published tests, km/h.</summary>
        [Theory]
        [InlineData(253f, 291.3f, 325f)]
        [InlineData(240f, 250f, 319f)]
        [InlineData(240f, 239.8f, 291f)]
        [InlineData(255f, 264.1f, 329f)]
        [InlineData(240f, 246.8f, 305f)]
        [InlineData(148f, 134.3f, 163f)]
        [InlineData(176.5f, 186.9f, 214.8f)]
        [InlineData(158f, 190.1f, 202f)]
        [InlineData(155f, 175.4f, 218.9f)]
        public void TopSpeedIsCloseToTheRealOne(float flat, float estimate, float real)
        {
            float top = CarLimits.FromHandling(0.33f, flat / 3.6f, 0.8f, 2.05f, estimate / 3.6f).Top * 3.6f;
            Assert.InRange(top / real, 0.9f, 1.1f);
        }

        [Fact]
        public void BrakesHoldNoMoreThanTheTires()
        {
            CarLimits weak = CarLimits.FromHandling(0.3f, 60f, 0.15f, 2f, 65f), strong = CarLimits.FromHandling(0.3f, 60f, 1.2f, 2f, 65f);
            Assert.True(weak.Brake < strong.Brake);
            Assert.True(strong.Brake < strong.Grip);
        }

        [Fact]
        public void ScaledCarBrakesOverTheSameDistance()
        {
            var car = new CarLimits();
            CarLimits slow = car.Scaled(0.8f);
            Assert.Equal(car.Top * car.Top / car.Brake, slow.Top * slow.Top / slow.Brake, 1);
            Assert.Equal(car.Top * 0.8f, slow.Top, 2);
        }

        [Fact]
        public void AccelerationEndsAtTopSpeed()
        {
            var car = new CarLimits { Top = 80f, Accel = 9f };
            Assert.Equal(9f, car.AccelAt(0f));
            Assert.Equal(4.5f, car.AccelAt(40f), 3);
            Assert.Equal(0f, car.AccelAt(90f));
        }
    }

    public class RacingLineTests
    {
        [Fact]
        public void GoesWideThenInsideThenWide()
        {
            // Straight, a quarter turn to the left of 200 m radius, and straight.
            var nodes = new List<Vector3>();
            for (float s = 0f; s <= 300f; s += 20f)
            {
                nodes.Add(new Vector3(0f, s - 300f, 0f));
            }
            for (float a = 0.1f; a < Math.PI / 2; a += 0.1f)
            {
                nodes.Add(new Vector3(-200f + 200f * (float)Math.Cos(a), 200f * (float)Math.Sin(a), 0f));
            }
            for (float s = 10f; s <= 300f; s += 20f)
            {
                nodes.Add(new Vector3(-200f - s, 200f, 0f));
            }
            var road = new Line(nodes);
            float[] low = Enumerable.Repeat(-5f, road.Points.Length).ToArray(), high = Enumerable.Repeat(5f, road.Points.Length).ToArray();
            float[] side = RacingLine.Solve(road, low, high);
            int middle = road.Locate(new Vector3(-200f + 141f, 141f, 0f)).Index;
            Assert.True(side[middle] < -4f, $"middle {side[middle]}");
            Assert.True(side[middle - 38] > 1f, $"before {side[middle - 38]}");
            Assert.True(side[middle + 38] > 1f, $"after {side[middle + 38]}");
            // The tightest part of a long curve stays as tight; bending is spread out around it.
            Assert.True(RacingLine.Bends(road, side).Sum(b => b * b) < road.Curvature.Sum(b => b * b));
        }
    }

    public class HumanRoadsTests
    {
        static HumanRoads Shipped() => HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv"));

        [Fact]
        public void ShippedRoadsLoadInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                IReadOnlyList<Course> courses = Shipped().Courses;
                Assert.Equal(2, courses.Count);
                foreach (Course c in courses)
                {
                    Assert.True(c.Closed);
                    Assert.InRange(c.Count * c.Step, 20000f, 22000f);
                    Assert.Contains("computed", c.Names);
                    for (int i = 0; i < c.Count; i++)
                    {
                        Assert.True(c.Right[i] - c.Left[i] > 2f, $"place {i} is {c.Right[i] - c.Left[i]} m wide");
                    }
                }
            });
        }

        [Fact]
        public void FindsPlacesOnlyInTheDirectionDriven()
        {
            HumanRoads roads = Shipped();
            Course c = roads.Courses[0];
            Assert.Same(c, roads.Find(c.Points[500], c.Ways[500], out int place));
            Assert.InRange(place, 499, 501);
            Assert.Null(roads.Find(c.Points[500], -c.Ways[500], out _));
            Assert.Null(roads.Find(c.Points[500] + new Vector3(0f, 0f, 30f), c.Ways[500], out _));
        }

        [Fact]
        public void EachRivalHasItsOwnMixAndKeepsIt()
        {
            Course c = Shipped().Courses[0];
            bool differs = false;
            var used = new HashSet<int>();
            for (int i = 0; i < c.Count; i += 20)
            {
                float[] first = new LineMix(1).Shares(c, i), again = new LineMix(1).Shares(c, i), other = new LineMix(2).Shares(c, i);
                Assert.Equal(1f, first.Sum(), 3);
                Assert.Equal(first, again);
                differs |= !first.SequenceEqual(other);
            }
            for (int seed = 0; seed < 40; seed++)
            {
                float[] shares = new LineMix(seed).Shares(c, 10);
                used.UnionWith(Enumerable.Range(0, shares.Length).Where(l => shares[l] > 0.99f));
            }
            Assert.True(differs);
            Assert.Equal(c.Lines, used.Count);
        }

        [Fact]
        public void MixChangesSmoothly()
        {
            Course c = Shipped().Courses[0];
            var mix = new LineMix(3);
            for (int i = 0; i < c.Count; i++)
            {
                float[] a = mix.Shares(c, i), b = mix.Shares(c, c.Wrap(i + 1));
                Assert.True(a.Zip(b, (x, y) => Math.Abs(x - y)).Max() < 0.03f, $"jumps at place {i}");
            }
        }
    }
}
