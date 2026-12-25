using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RivalCars.Tests
{
    public class RouteTests
    {
        static readonly HumanRoads Human = HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shortcuts.csv"));
        static readonly Vector3 North = new Vector3(0f, 1f, 0f);
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), Human);

        static Vector3[] Points(int count, Func<int, Vector3> at) => Enumerable.Range(0, count).Select(at).ToArray();

        /// <summary>A freeway along +Y from 0 to 3000, with a ramp off to the right at 1000, 12° away; both lead back to its start.</summary>
        static RoadMap Fork(HumanRoads human) => RoadMap.Of(human,
            (Points(51, i => new Vector3(0f, i * 20f, 0f)), new[] { 1, 2 }),
            (Points(101, i => new Vector3(0f, 1000f + i * 20f, 0f)), new[] { 0 }),
            (Points(101, i => new Vector3(i * 4.2f, 1000f + i * 19.6f, 0f)), new[] { 0 }));

        /// <summary>A recorded road along +Y, side m to the right.</summary>
        static HumanRoads Lap(float from, float to, float side)
        {
            int n = (int)((to - from) / 4f);
            float[] Same(float v) => Enumerable.Repeat(v, n).ToArray();
            var human = new HumanRoads();
            human.Add(new Course
            {
                Step = 4f,
                Names = new[] { "lap" },
                Grips = new[] { 20f },
                Points = Points(n, i => new Vector3(side, from + i * 4f, 0f)),
                Ways = Points(n, i => new Vector3(0f, 1f, 0f)),
                Left = Same(-5f),
                Right = Same(5f),
                TwoWay = new bool[n],
                Side = new[] { Same(0f) },
                Speed = new[] { Same(0f) },
                Slide = new[] { Same(0f) },
            });
            return human;
        }

        [Fact]
        public void ShippedMapLoadsInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                RoadMap map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), Human);
                Assert.InRange(map.Roads.Sum(r => r.Length), 85000f, 95000f);
                Assert.All(map.Roads, r => Assert.NotEmpty(r.Next));
            });
        }

        [Fact]
        public void ReadsWhatItCanOfTheFiles()
        {
            RoadData shipped = RoadData.Read(AppDomain.CurrentDomain.BaseDirectory);
            Assert.Equal(Map.Roads.Count, shipped.Map.Roads.Count);
            Assert.Equal(Human.Courses.Count, shipped.Human.Courses.Count);
            Assert.Equal(3, shipped.Events.Count);
            Assert.Equal(GpsMap.Game.Arcs.Count, shipped.Streets.Arcs.Count);
            Assert.Empty(shipped.Unread);
            using (var dir = new TempDir())
            {
                RoadData none = RoadData.Read(dir.Path);
                Assert.Empty(none.Map.Roads);
                Assert.Empty(none.Streets.Arcs);
                Assert.Empty(none.Unread);
                File.WriteAllText(dir.File("roads.csv"), "course,1,8\n");
                File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), dir.File("roadmap.csv"));
                RoadData cut = RoadData.Read(dir.Path);
                Assert.Equal(new[] { "roads.csv or shortcuts.csv" }, cut.Unread);
                Assert.Empty(cut.Human.Courses);
                Assert.Equal(Map.Roads.Count, cut.Map.Roads.Count);
            }
        }

        [Fact]
        public void RecordedRoadsAreOnTheMap()
        {
            foreach (Course c in Human.Courses)
            {
                int on = Enumerable.Range(0, c.Count).Count(i => Map.Find(c.Points[i], c.Ways[i], 20f, out _, out _));
                Assert.True(on > c.Count * 0.98f, $"{on} of {c.Count} places");
            }
        }

        [Fact]
        public void RoutesNeverEndOrJump()
        {
            for (int seed = 0; seed < 12; seed++)
            {
                var plan = new RoutePlan(Map, seed);
                MapRoad start = Map.Roads[seed * 25];
                Vector3 at = start.Nodes[0].Position, way = start.Nodes[0].Direction;
                for (int step = 0; step < 2000; step++)
                {
                    Assert.True(plan.Update(at, way), $"seed {seed}: no route at {at}");
                    Assert.True(plan.Length > 1000f, $"seed {seed}: {plan.Length} m at {at}");
                    List<RoadNode> nodes = plan.Nodes.ToList();
                    for (int i = 1; i < nodes.Count; i++)
                    {
                        Assert.True(nodes[i].Position.DistanceTo(nodes[i - 1].Position) < 75f, $"seed {seed}: gap at {nodes[i].Position}");
                        Assert.True(Vector3.Dot(nodes[i].Direction, nodes[i - 1].Direction) > 0.3f, $"seed {seed}: turn at {nodes[i].Position}");
                    }
                    RoadNode next = nodes.First(n => Vector3.Dot(n.Position - at, n.Direction) > 15f && n.Position.DistanceTo(at) > 15f && n.Position.DistanceTo(at) < 90f);
                    at = next.Position;
                    way = next.Direction;
                }
                Assert.Equal(1, plan.Starts);
            }
        }

        [Fact]
        public void TheRoadStaysTheSameAsTheRouteGrows()
        {
            var plan = new RoutePlan(Map, 5);
            Vector3 at = Map.Roads[40].Nodes[0].Position, way = Map.Roads[40].Nodes[0].Direction;
            var last = new List<RoadNode>();
            for (int step = 0; step < 1500; step++)
            {
                Assert.True(plan.Update(at, way));
                // What the car is about to drive was in the last plan, too.
                foreach (RoadNode node in plan.Nodes.Where(n => n.Position.DistanceTo(at) < 250f))
                {
                    Assert.True(last.Count == 0 || last.Any(n => n.Position.DistanceTo(node.Position) < 0.5f), $"new node at {node.Position}, car at {at}");
                }
                last = plan.Nodes.ToList();
                RoadNode next = last.First(n => Vector3.Dot(n.Position - at, n.Direction) > 15f && n.Position.DistanceTo(at) > 15f && n.Position.DistanceTo(at) < 90f);
                at = next.Position;
                way = next.Direction;
            }
        }

        [Fact]
        public void TakesEitherWayAtAForkAndStraightOnWhenTold()
        {
            RoadMap map = Fork(new HumanRoads());
            var taken = new HashSet<int>();
            for (int seed = 0; seed < 40; seed++)
            {
                var plan = new RoutePlan(map, seed);
                Assert.True(plan.Update(new Vector3(2f, 500f, 0f), new Vector3(0f, 1f, 0f)));
                taken.Add(plan.Roads.SkipWhile(r => r != 0).ElementAt(1));
                var straight = new RoutePlan(map, seed) { Straight = true };
                Assert.True(straight.Update(new Vector3(2f, 500f, 0f), new Vector3(0f, 1f, 0f)));
                Assert.Equal(1, straight.Roads.SkipWhile(r => r != 0).ElementAt(1));
            }
            Assert.Equal(new[] { 1, 2 }, taken.OrderBy(r => r));
        }

        [Fact]
        public void ARampLeavesTheRecordedRoad()
        {
            RoadMap map = Fork(Lap(0f, 3000f, 0f));
            RoutePlan plan = Enumerable.Range(0, 40).Select(seed => new RoutePlan(map, seed))
                .First(p => p.Update(new Vector3(0f, 700f, 0f), new Vector3(0f, 1f, 0f)) && p.Roads.SkipWhile(r => r != 0).ElementAt(1) == 2);
            Assert.All(plan.Nodes.Where(n => n.Position.Y < 900f), n => Assert.NotNull(n.Course));
            List<RoadNode> ramp = plan.Nodes.Where(n => n.Position.Y > 1150f).ToList();
            Assert.NotEmpty(ramp);
            Assert.All(ramp, n => Assert.Null(n.Course));
            Assert.All(ramp, n => Assert.InRange(n.Position.X - (n.Position.Y - 1000f) * 4.2f / 19.6f, -1f, 1f));
        }

        [Fact]
        public void EasesBetweenARecordedRoadAndTheMaps()
        {
            // The laps start 400 m on, 8 m to the right of the map's nodes.
            RoadMap map = Fork(Lap(400f, 900f, 8f));
            var plan = new RoutePlan(map, 1) { Straight = true };
            Assert.True(plan.Update(new Vector3(0f, 300f, 0f), new Vector3(0f, 1f, 0f)));
            List<RoadNode> nodes = plan.Nodes.ToList();
            Assert.Contains(nodes, n => n.Course != null && Math.Abs(n.Position.X - 8f) < 0.1f);
            Assert.Contains(nodes, n => n.Course == null && Math.Abs(n.Position.X) < 0.1f);
            for (int i = 1; i < nodes.Count; i++)
            {
                Assert.True(Math.Abs(nodes[i].Position.X - nodes[i - 1].Position.X) < 2.5f, $"{nodes[i - 1].Position} to {nodes[i].Position}");
            }
            // Lanes stay where they are on the road as its nodes move.
            Assert.All(nodes.Where(n => n.Course == null), n => Assert.Equal(0f, n.Position.X + (n.Lanes.First + n.Lanes.Last) / 2f, 1));
        }

        [Fact]
        public void StartsOverOffTheRouteAndHasNoneOffTheMap()
        {
            var plan = new RoutePlan(Fork(new HumanRoads()), 1);
            Assert.True(plan.Update(new Vector3(0f, 500f, 0f), new Vector3(0f, 1f, 0f)));
            Assert.False(plan.Update(new Vector3(500f, 500f, 0f), new Vector3(0f, 1f, 0f)));
            Assert.Empty(plan.Nodes);
            Assert.False(plan.Update(new Vector3(0f, 500f, 0f), new Vector3(0f, -1f, 0f)));
            Assert.True(plan.Update(new Vector3(0f, 500f, 0f), new Vector3(0f, 1f, 0f)));
            Assert.Equal(2, plan.Starts);
            Assert.False(new RoutePlan(new RoadMap(), 1).Update(Vector3.Zero, new Vector3(0f, 1f, 0f)));
        }

        [Theory]
        [InlineData(700f)]
        [InlineData(985f)]
        [InlineData(1020f)]
        public void TakesTheRoadOfAVehicleItFollows(float from)
        {
            // Before the fork, right at it, and just past it.
            var plan = new RoutePlan(Fork(new HumanRoads()), 1) { Straight = true };
            var at = new Vector3(0f, from, 0f);
            Assert.True(plan.Update(at, North));
            List<RoadNode> before = plan.Nodes.ToList();
            var ahead = new Vector3(21f, 1098f, 0f);
            Detour way = plan.WayTo(ahead, new Vector3(4.2f, 19.6f, 0f), at);
            Assert.NotNull(way);
            plan.Take(way);
            Assert.Contains(2, plan.Roads);
            Assert.DoesNotContain(1, plan.Roads.SkipWhile(r => r != 0).Take(2));
            List<RoadNode> nodes = plan.Nodes.ToList();
            // The road up to the car stays, and there's no corner after it.
            Assert.All(nodes.Where(n => n.Position.Y < from), n => Assert.Contains(before, b => b.Position.DistanceTo(n.Position) < 1f));
            for (int i = 1; i < nodes.Count; i++)
            {
                Assert.True(Vector3.Dot(nodes[i].Direction, nodes[i - 1].Direction) > 0.985f, $"corner at {nodes[i].Position}");
            }
            Assert.Contains(nodes, n => n.Position.Y > 1250f && Math.Abs(n.Position.X - (n.Position.Y - 1000f) * 4.2f / 19.6f) < 1f);
            Assert.Null(plan.WayTo(ahead, new Vector3(4.2f, 19.6f, 0f), at));
        }

        [Fact]
        public void KeepsItsRouteForAVehicleOnItBehindItOrWithNoWayThere()
        {
            var plan = new RoutePlan(Fork(new HumanRoads()), 1) { Straight = true };
            var at = new Vector3(0f, 700f, 0f);
            Assert.True(plan.Update(at, North));
            Assert.Null(plan.WayTo(new Vector3(3f, 1200f, 0f), North, at));
            Assert.Null(plan.WayTo(new Vector3(2f, 400f, 0f), North, at));
            Assert.Null(plan.WayTo(new Vector3(400f, 1200f, 0f), North, at));
            // Well past the fork, the ramp is out of reach.
            at = new Vector3(0f, 1300f, 0f);
            Assert.True(plan.Update(new Vector3(0f, 1000f, 0f), North) && plan.Update(new Vector3(0f, 1200f, 0f), North) && plan.Update(at, North));
            Assert.Null(plan.WayTo(new Vector3(80f, 1372f, 0f), new Vector3(4.2f, 19.6f, 0f), at));
        }

        public static IEnumerable<object[]> Streets => Map.Roads.Where(r => r.Street && r.Before.Any(b => !Map.Roads[b].Street)).Select(r => new object[] { r.Index });

        [Fact]
        public void EachShortcutHasItsLine()
        {
            Assert.Equal(Human.Streets.Count, Streets.Count());
            Assert.All(Human.Streets, line => Assert.True(line.Street && !line.Closed && line.Lines == 1));
            Assert.Empty(Human.Streets.Intersect(Human.Courses));
        }

        [Theory]
        [MemberData(nameof(Streets))]
        public void ShortcutsAreTakenByChanceAndOnTheirOwnLine(int index)
        {
            MapRoad street = Map.Roads[index];
            MapRoad before = Map.Roads[street.Before.First(b => !Map.Roads[b].Street)];
            while (before.Length < 50f)
            {
                before = Map.Roads[before.Before.First(b => !Map.Roads[b].LaneChange)];
            }
            int Taken(float chance, bool straight) => Enumerable.Range(0, 100).Count(seed =>
            {
                var plan = new RoutePlan(Map, seed) { Shortcuts = chance, Straight = straight };
                return plan.Update(before.Nodes[0].Position, before.Nodes[0].Direction) && plan.StreetAhead(2000f);
            });
            Assert.Equal(0, Taken(0f, false));
            Assert.Equal(0, Taken(1f, true));
            Assert.Equal(100, Taken(1f, false));
            Assert.InRange(Taken(0.25f, false), 10, 42);
            var taking = new RoutePlan(Map, 1) { Shortcuts = 1f };
            Assert.True(taking.Update(before.Nodes[0].Position, before.Nodes[0].Direction));
            Assert.Contains(Human.Streets, line => taking.Nodes.Count(n => n.Course == line) > 15);
        }

        /// <summary>From up to 1 km before a shortcut, on every road that leads there, however the freeway forks in between.</summary>
        [Theory]
        [MemberData(nameof(Streets))]
        public void ShortcutsAreReachedFromAfar(int index)
        {
            var open = new Queue<(MapRoad Road, float Far)>();
            open.Enqueue((Map.Roads[index], 0f));
            var known = new HashSet<int> { index };
            int starts = 0, all = 0;
            while (open.Count > 0)
            {
                (MapRoad road, float far) = open.Dequeue();
                foreach (MapRoad before in road.Before.Select(b => Map.Roads[b]).Where(b => !b.Street && !b.LaneChange && known.Add(b.Index)))
                {
                    if (far + before.Length < 1000f)
                    {
                        open.Enqueue((before, far + before.Length));
                    }
                    if (before.Length < 50f)
                    {
                        continue;
                    }
                    starts++;
                    // Partway along, as its first node is on the road before, too.
                    int at = Math.Max(before.Nodes.Length / 2, Array.FindIndex(before.Along, a => before.Length - a < 1000f - far));
                    int taken = Enumerable.Range(0, 40).Count(seed =>
                    {
                        var plan = new RoutePlan(Map, seed) { Shortcuts = 1f };
                        return plan.Update(before.Nodes[at].Position, before.Nodes[at].Direction) && plan.StreetAhead(2500f);
                    });
                    all += taken;
                    Assert.True(taken > 0, $"none from road {before.Index}, {far + before.Length - before.Along[at]:0} m before");
                }
            }
            // Some routes leave the freeway before.
            Assert.True(starts > 0 && all > starts * 20, $"{all} of {starts * 40}");
        }

        [Theory]
        [MemberData(nameof(Streets))]
        public void OffersShortcutsOnceTheChallengeIsOver(int index)
        {
            MapRoad before = Map.Roads[Map.Roads[index].Before.First(b => !Map.Roads[b].Street)];
            while (before.Length < 50f)
            {
                before = Map.Roads[before.Before.First(b => !Map.Roads[b].LaneChange)];
            }
            int Taken(float chance) => Enumerable.Range(0, 100).Count(seed =>
            {
                var plan = new RoutePlan(Map, seed) { Shortcuts = chance, Straight = true };
                Vector3 at = before.Nodes[0].Position, way = before.Nodes[0].Direction;
                Assert.True(plan.Update(at, way) && !plan.StreetAhead(2000f));
                plan.Straight = false;
                Assert.True(plan.Update(at + way * 2f, way));
                bool taken = plan.StreetAhead(2000f);
                // The route has no gap where it changed, and the chance comes once.
                Assert.All(plan.Nodes.Zip(plan.Nodes.Skip(1), (a, b) => a.Position.DistanceTo(b.Position)), gap => Assert.True(gap < 75f, $"{gap:0} m"));
                Assert.True(plan.Update(at + way * 4f, way));
                Assert.Equal(taken, plan.StreetAhead(2000f));
                return taken;
            });
            Assert.Equal(100, Taken(1f));
            Assert.Equal(0, Taken(0f));
            Assert.InRange(Taken(0.25f), 10, 42);
        }

        /// <summary>A freeway car meets one that crosses the road at 12 m/s, seen first 70 m to the side.</summary>
        [Theory]
        [InlineData(1f)]
        [InlineData(-1f)]
        public void AvoidsCrossingVehicles(float way)
        {
            const float Dt = 1f / 60f;
            for (int late = -4; late <= 4; late++)
            {
                var nodes = Points(60, i => new Vector3(0f, i * 20f, 0f)).Select(p => new RoadNode(p, North, RoadNode.HighwayFlag).With(Lanes.OneWay(2))).ToList();
                var driver = new RoadDriver(1f, 2.4f, new CarLimits(), new Style { CarHits = 0f, WallHits = 0f }, new HumanRoads(), 1) { Cap = 35f };
                Vector3 position = new Vector3(0f, 100f, 0f), velocity = North * 35f, forward = North;
                for (int frame = 0; frame * Dt < 9f; frame++)
                {
                    // It's in the middle of the road about when the rival would be there.
                    var other = new Vector3(way * 12f * (frame * Dt - 5f - late * 0.15f), 275f, 0f);
                    if (frame % 6 == 0)
                    {
                        driver.Plan(frame * Dt, nodes, position, velocity, new List<Obstacle> { new Obstacle(1, other, new Vector3(way * 12f, 0f, 0f), 1f, 2.4f, true) }, (p, d, l, s) => new Room(-6f, 6f));
                    }
                    Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                    velocity = m.Velocity;
                    position += velocity * Dt;
                    forward = Flatland.Flat(velocity);
                    Assert.False(Math.Abs(other.X - position.X) < 3.4f && Math.Abs(other.Y - position.Y) < 3.4f, $"hit with the other {late * 0.15f:0.00} s late, at {position}");
                }
                Assert.True(position.Y > 300f, $"stopped at {position}");
            }
        }
    }
}
