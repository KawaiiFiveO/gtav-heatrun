using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class RaceRouteTests
    {
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        static readonly HeatConfig Config = HeatSettings.From("");

        /// <summary>Starts all over the freeways, with a route from each.</summary>
        static IEnumerable<(MapRoad Road, RaceRoute Route)> Routes()
        {
            var random = new Random(5);
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                yield return (road, RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, 5000f, random));
            }
        }

        [Fact]
        public void FindsAGoalFromEveryFreeway()
        {
            foreach ((MapRoad road, RaceRoute route) in Routes())
            {
                Assert.True(route != null, "no route from road " + road.Index);
                Assert.InRange(route.Length, 4999f, 7500f);
                Assert.Equal(route.Roads.Count, route.Roads.Distinct().Count());
                for (int i = 1; i < route.Roads.Count; i++)
                {
                    Assert.Contains(route.Roads[i].Index, route.Roads[i - 1].Next);
                    Assert.False(route.Roads[i].Street);
                }
            }
        }

        [Fact]
        public void DistanceLeftFallsToZeroAtTheGoal()
        {
            RaceRoute route = Routes().First().Route;
            float before = float.MaxValue;
            foreach (MapRoad road in route.Roads)
            {
                for (int i = 1; i < road.Nodes.Length - 1; i += 3)
                {
                    float? left = route.Left(road.Nodes[i].Position, road.Nodes[i + 1].Position - road.Nodes[i].Position);
                    Assert.True(left.HasValue && left < before + 30f, $"road {road.Index}, node {i}: {left} after {before}");
                    before = left.Value;
                }
            }
            Assert.True(before < 100f);
            Assert.True(route.Away(route.Goal) < 1f);
            Assert.InRange(route.Away(route.Goal + new Vector3(0f, 0f, 500f)), 0f, 1f);
            Assert.Null(route.Left(new Vector3(9000f, 9000f, 0f), new Vector3(1f, 0f, 0f)));
        }

        [Fact]
        public void ForksComeInOrderWithTheRoadToTake()
        {
            var sides = new HashSet<int>();
            int forks = 0;
            foreach ((MapRoad road, RaceRoute route) in Routes())
            {
                float? before = null;
                for (int i = 1; i < road.Nodes.Length - 1; i++)
                {
                    Fork? fork = route.NextFork(road.Nodes[i].Position, road.Nodes[i].Direction);
                    if (fork.HasValue)
                    {
                        sides.Add(fork.Value.Side);
                        forks++;
                        Assert.InRange(fork.Value.Distance, 0f, route.Length);
                        Assert.True(before == null || fork.Value.Distance < before + 1f, $"road {road.Index}, node {i}: {fork.Value.Distance} after {before}");
                        before = fork.Value.Distance;
                    }
                }
            }
            Assert.True(forks > 100 && sides.Contains(-1) && sides.Contains(1));
        }

        [Fact]
        public void GivesPlacesAheadUpToTheGoal()
        {
            foreach ((MapRoad road, RaceRoute route) in Routes().Take(20))
            {
                Func<float, RoadNode?> ahead = route.Ahead(road.Nodes[1].Position, road.Nodes[1].Direction);
                RoadNode place = ahead(800f).Value;
                float left = route.Left(place.Position, place.Direction).Value;
                Assert.InRange(route.Length - left, 780f, 1000f);
                Assert.Null(ahead(route.Length - 100f));
                Assert.Null(ahead(route.Length + 500f));
            }
            Assert.Null(Routes().First().Route.Ahead(new Vector3(9000f, 9000f, 0f), new Vector3(1f, 0f, 0f)));
        }

        [Fact]
        public void ForkSideIsTheRoadsOwn()
        {
            var human = new HumanRoads();
            // North, then left and right.
            Vector3 start = new Vector3(0f, 0f, 0f), fork = new Vector3(0f, 600f, 0f), left = new Vector3(-6000f, 7000f, 0f), right = new Vector3(6000f, 7000f, 0f);
            RoadMap map = RoadMap.Of(human, (Straight(start, fork), new[] { 1, 2 }), (Straight(fork, left), new[] { 0 }), (Straight(fork, right), new[] { 0 }));
            for (int seed = 1; seed < 12; seed++)
            {
                RaceRoute route = RaceRoute.Make(map, new Vector3(0f, 100f, 0f), new Vector3(0f, 1f, 0f), 3000f, new Random(seed));
                Fork at = route.NextFork(new Vector3(0f, 200f, 0f), new Vector3(0f, 1f, 0f)).Value;
                Assert.Equal(route.Goal.X < 0f ? -1 : 1, at.Side);
                Assert.InRange(at.Distance, 395f, 405f);
                Assert.Null(route.NextFork(new Vector3(9000f, 0f, 0f), new Vector3(0f, 1f, 0f)));
            }
        }

        [Fact]
        public void NoArrowWhereTheRoadSplitsAroundAMedianAndJoinsAgain()
        {
            // North, around a median, and on; the right side has a ramp that leaves for good.
            Vector3 start = new Vector3(0f, 0f, 0f), split = new Vector3(0f, 500f, 0f), join = new Vector3(0f, 640f, 0f), end = new Vector3(0f, 9000f, 0f);
            Vector3[] Side(float x) => new[] { split, new Vector3(x, 530f, 0f), new Vector3(x, 570f, 0f), new Vector3(x, 610f, 0f), join };
            foreach (float apart in new[] { 3f, 7f, 14f })
            {
                RoadMap map = RoadMap.Of(new HumanRoads(), (Straight(start, split), new[] { 1, 2 }), (Side(-apart), new[] { 3 }), (Side(apart), new[] { 3 }), (Straight(join, end), new[] { 0 }));
                for (int seed = 0; seed < 6; seed++)
                {
                    RaceRoute route = RaceRoute.Make(map, new Vector3(0f, 100f, 0f), new Vector3(0f, 1f, 0f), 3000f, new Random(seed));
                    Assert.Null(route.NextFork(new Vector3(0f, 200f, 0f), new Vector3(0f, 1f, 0f)));
                }
            }
        }

        static Vector3[] Straight(Vector3 from, Vector3 to)
        {
            int count = (int)(from.DistanceTo(to) / 30f);
            return Enumerable.Range(0, count + 1).Select(i => from + (to - from) * (i / (float)count)).ToArray();
        }

        [Fact]
        public void PlacesAheadAreThatFar()
        {
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                RoadNode node = Map.NodeAhead(road, 100f, 400f);
                Assert.InRange(node.Position.DistanceTo(Map.PointAhead(road, 500f)), 0f, 170f);
                Assert.InRange(Map.PointAhead(road, 100f).DistanceTo(node.Position), 60f, 620f);
            }
        }

        [Fact]
        public void PlacesBehindLeadBackToTheStart()
        {
            int checkedRoads = 0;
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                float along = road.Length - 20f;
                RoadNode behind = Map.NodeBehind(road, along, 150f);
                Assert.InRange(behind.Position.DistanceTo(Map.PointAhead(road, along)), 60f, 260f);
                Assert.True(Vector3.Dot(Map.PointAhead(road, along) - behind.Position, behind.Direction) > 0f, "road " + road.Index);
                // Far enough back for other roads.
                Assert.True(Map.NodeBehind(road, 100f, 500f).Position.DistanceTo(road.Nodes[0].Position) > 100f, "road " + road.Index);
                checkedRoads++;
            }
            Assert.True(checkedRoads > 50);
        }

        [Fact]
        public void TellsHighwaysFromOtherPlaces()
        {
            MapRoad road = Map.Roads.First(r => r.Highway && !r.Street && r.Length > 800f);
            RoadNode node = road.Nodes[road.Nodes.Length / 2];
            Assert.True(Map.HasHighway(node.Position, 25f));
            Assert.True(Map.HasHighway(node.Position + new Vector3(8f, 8f, 0f), 25f));
            Assert.False(Map.HasHighway(node.Position + new Vector3(0f, 0f, 60f), 25f));
            Assert.False(Map.HasHighway(new Vector3(9000f, 9000f, 0f), 25f));
        }

        [Fact]
        public void LineLeadsFromTheStartToTheGoal()
        {
            foreach ((MapRoad road, RaceRoute route) in Routes())
            {
                List<Vector3> line = route.Line(60);
                Assert.InRange(line.Count, 2, 60);
                Assert.True(line[0].DistanceTo(road.Nodes[1].Position) < 30f, "road " + road.Index);
                Assert.Equal(route.Goal, line.Last());
                Assert.All(line, p => Assert.True(route.Away(p) < 1f));
                float length = line.Zip(line.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
                Assert.InRange(length, route.Length * 0.9f, route.Length * 1.02f);
            }
        }

        [Fact]
        public void AnotherWayLeadsToTheSameGoalAfterAMissedFork()
        {
            int found = 0, missed = 0;
            foreach ((_, RaceRoute route) in Routes())
            {
                for (int i = 1; i < route.Roads.Count - 1; i++)
                {
                    foreach (MapRoad other in route.Roads[i - 1].Next.Select(n => Map.Roads[n]).Where(r => !route.Roads.Contains(r) && !r.Street && r.Nodes.Length > 3))
                    {
                        RoadNode at = other.Nodes[2];
                        missed++;
                        if (!(route.Again(at.Position, at.Direction) is RaceRoute again))
                        {
                            continue;
                        }
                        found++;
                        Assert.Equal(route.Goal, again.Goal);
                        Assert.Equal(again.Length, again.Left(at.Position, at.Direction).Value, 0);
                        Assert.InRange(again.Length, Flatland.Flatten(route.Goal - at.Position).Length() - 1f, Flatland.Flatten(route.Goal - at.Position).Length() + 2501f);
                        for (int r = 1; r < again.Roads.Count; r++)
                        {
                            Assert.Contains(again.Roads[r].Index, again.Roads[r - 1].Next);
                            Assert.False(again.Roads[r].Street);
                        }
                    }
                }
            }
            Assert.True(missed > 50 && found > missed / 4, $"{found} of {missed}");
        }

        [Fact]
        public void NoOtherWayOffTheMap() => Assert.Null(Routes().First().Route.Again(new Vector3(9000f, 9000f, 0f), new Vector3(1f, 0f, 0f)));

        [Fact]
        public void KnowsTheWrongWay()
        {
            foreach ((MapRoad road, RaceRoute route) in Routes().Take(40))
            {
                RoadNode node = road.Nodes[road.Nodes.Length / 2];
                Vector3 right = Flatland.Right(node.Direction);
                Assert.False(route.IsAgainst(node.Position, node.Direction));
                Assert.False(route.IsAgainst(node.Position, right));
                // On the other side of the freeway, too.
                Assert.True(route.IsAgainst(node.Position, -node.Direction), "road " + road.Index);
                Vector3 far = route.Goal + new Vector3(3000f, 0f, 400f);
                Assert.True(route.IsAgainst(far, new Vector3(1f, 0f, 0f)));
                Assert.False(route.IsAgainst(far, new Vector3(-1f, 0f, 0f)));
            }
        }

        [Fact]
        public void NoneOffTheMap() => Assert.Null(RaceRoute.Make(Map, new Vector3(9000f, 9000f, 0f), new Vector3(1f, 0f, 0f), 3000f, new Random(1)));

        [Fact]
        public void RivalsKeepToTheRoute()
        {
            int seed = 0;
            foreach ((MapRoad road, RaceRoute route) in Routes().Where((r, i) => i % 6 == 0))
            {
                var plan = new RoutePlan(Map, ++seed);
                Assert.True(plan.Update(road.Nodes[1].Position, road.Nodes[1].Direction));
                Assert.True(plan.KeepTo(route.Roads));
                int[] wanted = route.Roads.Select(r => r.Index).ToArray(), all = plan.Roads.ToArray();
                int from = Array.IndexOf(all, wanted[0]);
                Assert.Equal(wanted, all.Skip(from).Take(wanted.Length));
                // A second time changes nothing.
                Assert.True(plan.KeepTo(route.Roads));
                Assert.Equal(all, plan.Roads);
            }
        }
    }

    public class WaypointGuideTests
    {
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>Starts all over the freeways.</summary>
        static IEnumerable<RoadNode> Starts() => Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f).Select(r => r.Nodes[1]);

        static readonly StationList Stations = StationList.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv"));

        [Fact]
        public void LeadsToAPlaceOnTheFreewayByEachStation()
        {
            int led = 0, far = 0;
            for (int s = 0; s < Stations.Count; s++)
            {
                Vector3 to = Stations.Middle(s);
                float nearest = Map.Roads.Where(r => !r.Street).SelectMany(r => r.Nodes).Min(n => Vector3.Distance2D(n.Position, to));
                foreach (RoadNode start in Starts().Where((n, i) => i % 7 == s % 7))
                {
                    var guide = new WaypointGuide();
                    guide.Update(1000, Map, start.Position, start.Direction, to);
                    float straight = Vector3.Distance2D(start.Position, to);
                    far += straight > nearest + 500f ? 1 : 0;
                    if (guide.Line.Count == 0)
                    {
                        continue;
                    }
                    led += straight > nearest + 500f ? 1 : 0;
                    Vector3 last = guide.Line[guide.Line.Count - 1];
                    float end = Vector3.Distance2D(last, to), length = guide.Line.Zip(guide.Line.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
                    Assert.True(guide.Line[0].DistanceTo(start.Position) < 60f);
                    // The way is worth getting that much closer.
                    Assert.True(length <= RaceRoute.OffCost * (straight - end) + 60f, $"{length:0} m from {straight:0} m to {end:0} m from station {s + 1}");
                }
            }
            // With none, turning around isn't worth it.
            Assert.True(far > 200 && led > far * 0.75f, $"{led} of {far}");
        }

        [Fact]
        public void HasNoWayWithNoWaypointOrOffTheFreeways()
        {
            RoadNode start = Starts().First();
            Vector3 to = Stations.Middle(3), far = new Vector3(9000f, 9000f, 0f);
            var guide = new WaypointGuide();
            guide.Update(1000, Map, start.Position, start.Direction, null);
            Assert.Empty(guide.Line);
            Assert.Null(guide.NextFork(start.Position, start.Direction));
            guide.Update(1100, Map, start.Position, start.Direction, to);
            Assert.NotEmpty(guide.Line);
            // It stays through short gaps in the map.
            guide.Update(3200, Map, far, start.Direction, to);
            Assert.NotEmpty(guide.Line);
            guide.Update(6300, Map, far, start.Direction, to);
            Assert.Empty(guide.Line);
            guide.Update(7400, Map, start.Position, start.Direction, to);
            Assert.NotEmpty(guide.Line);
            guide.Update(7500, Map, start.Position, start.Direction, null);
            Assert.Empty(guide.Line);
        }

        [Fact]
        public void IsFastEnoughForAFrame()
        {
            List<RoadNode> starts = Starts().ToList();
            starts.ForEach(n => RaceRoute.Toward(Map, n.Position, n.Direction, Stations.Middle(0)));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            starts.ForEach(n => RaceRoute.Toward(Map, n.Position, n.Direction, Stations.Middle(5)));
            Assert.InRange(watch.Elapsed.TotalMilliseconds / starts.Count, 0.0, 8.0);
        }
    }

    public class RaceTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static Racer At(float left, bool isOut = false) => new Racer { Left = left, ToGoal = Math.Abs(left), Out = isOut };

        [Fact]
        public void PlaceCountsRivalsAheadAndNotThoseOut()
        {
            var race = new Race(Config, 3, false);
            Assert.Equal(RaceEnd.None, race.Update(1f, At(1000f), 0f, new[] { At(900f), At(1100f), At(500f, true) }));
            Assert.Equal(2, race.Place);
            Assert.Equal(4, race.Field);
        }

        [Fact]
        public void RivalsAtTheGoalKeepTheirPlace()
        {
            var race = new Race(Config, 2, true);
            race.Update(1f, At(300f), 0f, new[] { At(10f), At(400f) });
            // The first has driven on, and is out by distance later.
            race.Update(1f, At(200f), 0f, new[] { At(-900f, true), At(350f) });
            Assert.Equal(2, race.Place);
            Assert.Equal(RaceEnd.Finished, race.Update(1f, At(5f), 0f, new[] { At(-900f, true), At(100f) }));
            Assert.Equal(2, race.Place);
            Assert.True(race.Hot);
        }

        [Fact]
        public void PassingTheGoalWideCounts() => Assert.Equal(RaceEnd.Finished, new Race(Config, 0, false).Update(1f, new Racer { Left = -3f, ToGoal = 40f }, 0f, Array.Empty<Racer>()));

        [Fact]
        public void LeavingOrTakingTooLongLoses()
        {
            var none = Array.Empty<Racer>();
            Assert.Equal(RaceEnd.None, new Race(Config, 0, false).Update(1f, At(2500f), 900f, none));
            Assert.Equal(RaceEnd.Left, new Race(Config, 0, false).Update(1f, At(2500f), 1100f, none));
            Assert.Equal(RaceEnd.None, new Race(Config, 0, false).Update(1f, At(800f), 1100f, none));
            Assert.Equal(RaceEnd.Late, new Race(Config, 0, false).Update(401f, At(2500f), 0f, none));
        }

        [Theory]
        [InlineData(1, "1st")]
        [InlineData(2, "2nd")]
        [InlineData(3, "3rd")]
        [InlineData(4, "4th")]
        [InlineData(11, "11th")]
        [InlineData(22, "22nd")]
        public void NamesPlaces(int place, string name) => Assert.Equal(name, Race.Ordinal(place));

        [Theory]
        [InlineData(40f, 1f, 150f, true)]
        [InlineData(120f, 1f, 150f, false)]
        [InlineData(40f, -1f, 150f, false)]
        [InlineData(40f, 1f, 30f, false)]
        public void RacesARivalCloseAndGoingTheSameWay(float distance, float way, float kmh, bool meets) => Assert.Equal(meets, Race.Meets(distance, way, kmh));

        [Fact]
        public void RivalsFarAheadEaseOff()
        {
            Assert.Equal(float.MaxValue, Race.CapFor(100f, 70f, 150f));
            Assert.True(Race.CapFor(200f, 70f, 150f) > 70f);
            Assert.True(Race.CapFor(280f, 70f, 150f) < 70f);
            Assert.Equal(25f, Race.CapFor(500f, 0f, 150f));
        }

        [Fact]
        public void GoingTheWrongWayForfeits()
        {
            var race = new Race(Config, 1, false);
            RaceEnd Run(float seconds, bool against)
            {
                var end = RaceEnd.None;
                for (int i = 0; i < (int)Math.Round(seconds * 10f) && end == RaceEnd.None; i++)
                {
                    end = race.Update(0.1f, At(2000f), 0f, new[] { At(1500f) }, against);
                }
                return end;
            }
            Assert.Equal(RaceEnd.None, Run(0.8f, true));
            Assert.Null(race.ForfeitIn);
            Assert.Equal(RaceEnd.None, Run(4.2f, true));
            Assert.Equal(1f, race.ForfeitIn.Value, 1);
            // Turned around in time.
            Assert.Equal(RaceEnd.None, Run(4f, false));
            Assert.Null(race.ForfeitIn);
            Assert.Equal(RaceEnd.None, Run(5f, true));
            Assert.Equal(RaceEnd.Forfeit, Run(1.2f, true));
            var never = new Race(HeatSettings.From("[Race]\nRaceForfeit = 0\n"), 0, false);
            Assert.Equal(RaceEnd.None, never.Update(100f, At(2000f), 0f, Array.Empty<Racer>(), true));
            Assert.Null(never.ForfeitIn);
        }

        [Fact]
        public void EndsAWhileAfterEveryoneElseIsAtTheGoal()
        {
            var race = new Race(Config, 3, false);
            Racer wrecked = At(900f, true);
            // One at the goal, one wrecked, and one still driving.
            Assert.Equal(RaceEnd.None, race.Update(30f, At(2000f), 0f, new[] { At(0f), wrecked, At(400f) }));
            Assert.Null(race.LastIn);
            Assert.Equal(RaceEnd.None, race.Update(1f, At(1900f), 0f, new[] { At(-300f), wrecked, At(0f) }));
            Assert.Equal(19f, race.LastIn.Value, 2);
            Assert.Equal(RaceEnd.None, race.Update(18f, At(500f), 0f, new[] { At(-900f, true), wrecked, At(-300f) }));
            Assert.Equal(RaceEnd.Last, race.Update(1.5f, At(400f), 0f, new[] { At(-900f, true), wrecked, At(-400f) }));
            Assert.Equal(3, race.Place);
        }

        [Fact]
        public void WithEveryRivalWreckedThePlayerHasTheTimeTheyNeed()
        {
            var race = new Race(Config, 1, false);
            Assert.Equal(RaceEnd.None, race.Update(100f, At(2000f), 0f, new[] { At(900f, true) }));
            Assert.Null(race.LastIn);
            Assert.Equal(1, race.Place);
        }
    }

    public class RaceGridTests
    {
        /// <summary>A rival with the given lead, m, and speed, m/s, waits for a player at playerSpeed; its lead after time, s, its speed, and when it was in place.</summary>
        static (float Lead, float Speed, float InPlace) Wait(float lead, float speed, float playerSpeed, float time)
        {
            const float Dt = 0.05f, Brakes = 9f, Accel = 5f;
            float inPlace = float.MaxValue;
            for (float t = 0f; t < time && inPlace == float.MaxValue; t += Dt)
            {
                float wanted = Math.Min(90f, RaceGrid.CapFor(lead, playerSpeed, 0));
                speed += Math.Max(-Brakes * Dt, Math.Min(Accel * Dt, wanted - speed));
                lead += (speed - playerSpeed) * Dt;
                inPlace = RaceGrid.IsInPlace(lead, 0) ? t : inPlace;
            }
            return (lead, speed, inPlace);
        }

        [Theory]
        [InlineData(375f, 55f, 78f)]
        [InlineData(450f, 55f, 78f)]
        [InlineData(375f, 40f, 55f)]
        public void ThePlayerIsWithRivalsSoonAndAtTheirSpeed(float lead, float speed, float playerSpeed)
        {
            (float after, _, _) = Wait(lead, speed, playerSpeed, 9f);
            Assert.InRange(after, 0f, 190f);
            (float close, float at, float inPlace) = Wait(lead, speed, playerSpeed, 60f);
            Assert.InRange(inPlace, 5f, 15f);
            Assert.InRange(close, 20f, 46f);
            Assert.True(at > playerSpeed - 12f, $"{at} m/s");
        }

        [Fact]
        public void WaitsForASlowPlayerAndKeepsPlacesApart()
        {
            Assert.Equal(14f, RaceGrid.CapFor(300f, 5f, 0));
            Assert.Equal(float.MaxValue, RaceGrid.CapFor(-50f, 70f, 0));
            Assert.True(RaceGrid.IsInPlace(-50f, 0));
            Assert.False(RaceGrid.IsInPlace(60f, 0));
            Assert.True(RaceGrid.IsInPlace(60f, 1));
            Assert.True(RaceGrid.CapFor(100f, 70f, 2) > RaceGrid.CapFor(100f, 70f, 0));
        }
    }

    public class RouteLineTests
    {
        [Fact]
        public void KeepsCornersAndLeavesOutTheRest()
        {
            List<Vector3> way = Enumerable.Range(0, 51).Select(i => new Vector3(0f, i * 10f, 0f)).Concat(Enumerable.Range(1, 50).Select(i => new Vector3(i * 10f, 500f, 0f))).ToList();
            Assert.Equal(new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 500f, 0f), new Vector3(500f, 500f, 0f) }, RouteLine.Of(way, 60));
        }

        [Fact]
        public void HasFewPointsOnAWindingRoad()
        {
            List<Vector3> way = Enumerable.Range(0, 1000).Select(i => new Vector3((float)Math.Sin(i * 0.4) * 40f, i * 12f, 0f)).ToList();
            List<Vector3> line = RouteLine.Of(way, 60);
            Assert.InRange(line.Count, 2, 60);
            Assert.Equal(new[] { way.First(), way.Last() }, new[] { line.First(), line.Last() });
            Assert.Empty(RouteLine.Of(new List<Vector3>(), 60));
            Assert.Single(RouteLine.Of(way.Take(1).ToList(), 60));
        }
    }


    public class CompassTests
    {
        [Theory]
        [InlineData(0f, 0f, 100f, 0f)]
        [InlineData(0f, 100f, 0f, 90f)]
        [InlineData(0f, -100f, 0f, -90f)]
        [InlineData(90f, -100f, 0f, 0f)]
        [InlineData(350f, 100f, 100f, 35f)]
        public void BearingIsFromTheViewToTheRight(float heading, float x, float y, float bearing) =>
            Assert.Equal(bearing, Compass.Bearing(Vector3.Zero, heading, new Vector3(x, y, 0f)), 2);

        [Fact]
        public void PlacesBehindStayAtTheirEnd()
        {
            Assert.Equal(0.5f, Compass.Across(45f));
            Assert.Equal(1f, Compass.Across(170f));
            Assert.Equal(-1f, Compass.Across(-120f));
        }

        [Fact]
        public void ShowsShortDistances() => Assert.Equal(new[] { "40 m", "990 m", "1.0 km", "12.3 km" }, new[] { 43f, 992f, 999f, 12340f }.Select(Compass.Distance));
    }

    public class StationStopTests
    {
        static StationList Load() => StationList.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv"));

        [Fact]
        public void FindsTheStationThePlayerIsAt()
        {
            StationList stations = Load();
            Assert.Equal(4, stations.At(stations.Middle(4) + new Vector3(8f, -6f, 0.5f), 16f));
            Assert.Equal(-1, stations.At(stations.Middle(4) + new Vector3(40f, 0f, 0f), 16f));
            Assert.Equal(-1, stations.At(stations.Middle(4) + new Vector3(0f, 0f, 20f), 16f));
        }

        [Fact]
        public void ListsTheNearestFirst()
        {
            StationList stations = Load();
            List<int> near = stations.Nearby(stations.Middle(9), 3);
            Assert.Equal(3, near.Count);
            Assert.Equal(9, near[0]);
        }

        [Fact]
        public void WorksAgainAfterItsCooldown()
        {
            StationList stations = Load();
            Assert.True(stations.IsReady(2, 1000, 180f));
            stations.Use(2, 1000);
            Assert.False(stations.IsReady(2, 180999, 180f));
            Assert.True(stations.IsReady(3, 2000, 180f) && stations.IsReady(2, 181000, 180f));
            stations.Use(2, 181000);
            stations.Reset();
            Assert.True(stations.IsReady(2, 181001, 180f));
        }
    }
}
