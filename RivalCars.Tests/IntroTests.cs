using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class IntroTests
    {
        const float Fastest = 50f, Time = 6.5f, Length = 545f;

        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>From places all over the freeways, in each lane there, with the car off its middle.</summary>
        static IEnumerable<(IntroPath Path, Vector3 Place, RoadNode Node, float Lane)> Paths()
        {
            var random = new Random(5);
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                int i = road.Nodes.Length / 2;
                RoadNode node = road.Nodes[i];
                float along = road.Along[i];
                RaceRoute route = RaceRoute.Make(Map, node.Position, node.Direction, 3000f, random);
                Func<float, RoadNode?> ahead = route?.Ahead(node.Position, node.Direction);
                for (int lane = 0; ahead != null && lane < node.Lanes.Count; lane++)
                {
                    float side = node.Lanes.Offset(lane);
                    Vector3 place = node.Beside(side + 1.5f);
                    yield return (IntroPath.Make(d => d < 0f ? Map.NodeBehind(road, along, -d) : ahead(d), place, Length), place, node, side);
                }
            }
        }

        [Fact]
        public void ThePathIsSmoothAndInTheLaneFromEveryFreeway()
        {
            int count = 0;
            var off = new List<float>();
            var speeds = new List<float>();
            foreach ((IntroPath path, Vector3 place, RoadNode node, float lane) in Paths())
            {
                count++;
                Assert.NotNull(path);
                Assert.True(path.Length - path.Start > Length - 30f, $"{node.Position}: {path.Length - path.Start:0} m");
                off.Add(Vector3.Distance2D(path.At(path.Start), node.Beside(lane)));
                float speed = path.SpeedFor(Fastest, Time, 20f);
                speeds.Add(speed);
                for (float d = path.Start; d < path.Start + 20f + speed * Time; d += 2f)
                {
                    float bend = Math.Abs(Flatland.Turn(path.WayAt(d), path.WayAt(d + 2f))) / 2f;
                    // No kinks: never far over the 0.9 g it's held to.
                    Assert.True(speed * speed * bend < 14f, $"{node.Position} after {d - path.Start:0} m: {speed * speed * bend:0.0} m/s²");
                }
            }
            Assert.True(count > 100, count + " paths");
            speeds.Sort();
            Assert.True(speeds[0] > 18f && speeds[speeds.Count / 2] > 35f, $"{speeds[0]:0.0} m/s at least, {speeds[speeds.Count / 2]:0.0} in half of them");
            // More only where lanes begin or end, or a ramp joins.
            off.Sort();
            Assert.True(off[off.Count * 9 / 10] < 1f && off[off.Count * 97 / 100] < 3f, $"{off[off.Count * 9 / 10]:0.00} m for 90%, {off[off.Count * 97 / 100]:0.00} m for 97%, {off.Last():0.00} m at most");
        }

        [Fact]
        public void BothCarsKeepToThePathAndTheirDistance()
        {
            var random = new Random(8);
            foreach ((IntroPath path, Vector3 place, RoadNode node, _) in Paths().Where((p, i) => i % 5 == 0))
            {
                float speed = path.SpeedFor(Fastest, Time, 20f);
                Vector3[] at = { place, path.At(path.Start + 20f) }, way = { Flatland.Flat(node.Direction), path.WayAt(path.Start + 20f) };
                float[] along = { path.Start, path.Start + 20f };
                float time = 0f, worst = 0f;
                while (time < Time)
                {
                    float dt = 1f / random.Next(30, 120);
                    for (int c = 0; c < 2; c++)
                    {
                        Motion m = path.Step(along[c], speed, dt, at[c], way[c]);
                        if (time > 2.5f)
                        {
                            worst = Math.Max(worst, Vector3.Distance2D(at[c], path.At(along[c])));
                            Assert.True(Vector3.Dot(way[c], path.WayAt(along[c])) > 0.995f, $"{node.Position} after {time:0.0} s");
                        }
                        at[c] += new Vector3(m.Velocity.X, m.Velocity.Y, 0f) * dt;
                        float turn = m.YawRate * dt, cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
                        way[c] = new Vector3(way[c].X * cos - way[c].Y * sin, way[c].X * sin + way[c].Y * cos, 0f);
                        along[c] += speed * dt;
                    }
                    time += dt;
                }
                Assert.True(worst < 0.1f, $"{node.Position}: {worst:0.00} m");
                Assert.InRange(at[0].DistanceTo(at[1]), 17f, 21f);
            }
        }

        [Fact]
        public void CurvesSlowBothCars()
        {
            var nodes = Enumerable.Range(0, 80).Select(i => i * 10f / 100f).Select(a => new RoadNode(new Vector3((float)Math.Sin(a), 1f - (float)Math.Cos(a), 0f) * 100f, new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f), 0)).ToArray();
            IntroPath path = IntroPath.Make(d => d < -40f || d > 700f ? (RoadNode?)null : nodes[(int)(d / 10f) + 5], nodes[5].Position, 400f);
            Assert.InRange(path.SpeedFor(50f, Time, 20f), 28f, 32f);
        }

        [Fact]
        public void NoPathWhereTheRoadEnds() => Assert.Null(IntroPath.Make(d => d > 100f ? (RoadNode?)null : new RoadNode(new Vector3(0f, d, 0f), new Vector3(0f, 1f, 0f), 0), Vector3.Zero, 300f));

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void TheCameraStaysOutOfTheCarAndMovesEvenly(int side)
        {
            var size = new Vector3(2f, 4.6f, 1.2f);
            Vector3 before = IntroCamera.PlaceAt(0f, side, size);
            Assert.True(before.Y > size.Y / 2f + 3f);
            for (float t = 0f; t <= 1f; t += 0.01f)
            {
                Vector3 at = IntroCamera.PlaceAt(t, side, size);
                Assert.True(Math.Abs(at.X) > size.X / 2f + 0.5f || at.Y > size.Y / 2f + 0.8f, $"{t}: {at}");
                Assert.InRange(at.DistanceTo(before), 0f, 0.2f);
                before = at;
            }
            Assert.True(before.X * side > 0f && before.Y < 0f);
            // The other car behind at the end, and this one at the start.
            Assert.Equal(0f, IntroCamera.AimAt(0f, 20f).Y);
            Assert.Equal(-20f, IntroCamera.AimAt(1f, 20f).Y);
        }
    }
}
