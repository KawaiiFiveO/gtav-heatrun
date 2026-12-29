using System;
using System.Collections.Generic;
using System.Globalization;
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
        public void TurnsOfTheGpsAreTheForks()
        {
            int named = 0, all = 0;
            foreach ((MapRoad road, RaceRoute route) in Routes())
            {
                RoadNode at = road.Nodes[road.Nodes.Length / 2];
                List<GpsTurn> turns = route.Turns(at.Position, at.Direction, 50);
                Fork? next = route.NextFork(at.Position, at.Direction);
                Assert.Equal(next?.Distance, turns.Count > 0 ? turns[0].Distance : (float?)null);
                Assert.All(turns, t => Assert.True(t.IsFork));
                Assert.All(turns, t => Assert.Equal(route.Left(at.Position, at.Direction).Value, t.Distance + t.Left, 0));
                all += turns.Count;
                named += turns.Count(t => t.Street != 0);
                Assert.Null(route.Turns(new Vector3(9000f, 9000f, 0f), at.Direction, 4));
            }
            Assert.True(all > 50 && named > all * 0.9f, $"{named} of {all}");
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

    public class DuelRouteTests
    {
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>Drives a race's route from every freeway, and makes it longer on the way.</summary>
        [Fact]
        public void RoutesGoOnFromEveryFreeway()
        {
            const float Least = 3000f, Wanted = 5000f, Far = 20000f;
            var random = new Random(3);
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f).Where((r, i) => i % 3 == 0))
            {
                RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, Wanted, random);
                var plan = new RoutePlan(Map, 1);
                Assert.True(plan.Update(road.Nodes[1].Position, road.Nodes[1].Direction));
                for (float driven = 0f; driven < Far; driven += route.Length - Least)
                {
                    RaceRoute next = route.Extended(Least, Wanted, random);
                    Assert.True(next.Length > Wanted - 1f, $"road {road.Index}: {next.Length:0} m after {driven:0} m");
                    MapRoad[] after = route.Roads.Skip(route.Roads.ToList().IndexOf(next.Roads[0])).ToArray();
                    Assert.Equal(after, next.Roads.Take(after.Length));
                    for (int i = 1; i < next.Roads.Count; i++)
                    {
                        Assert.Contains(next.Roads[i].Index, next.Roads[i - 1].Next);
                    }
                    route = next;
                }
            }
        }

        [Fact]
        public void BothCarsKeepTheirDistanceAsTheRouteGetsLonger()
        {
            MapRoad road = Map.Roads.First(r => r.Highway && !r.Street && r.Length > 600f);
            RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, 5000f, new Random(3));
            RoadNode last = route.Ahead(road.Nodes[1].Position, road.Nodes[1].Direction)(2500f).Value, first = route.Ahead(road.Nodes[1].Position, road.Nodes[1].Direction)(2650f).Value;
            float? Apart(RaceRoute r) => r.LeftFor(last.Position, last.Direction) - r.LeftFor(first.Position, first.Direction);
            RaceRoute longer = route.Extended(route.LeftFor(last.Position, last.Direction).Value, 5000f, new Random(4));
            Assert.InRange(Apart(route).Value, 100f, 200f);
            Assert.Equal(Apart(route).Value, Apart(longer).Value, 1);
            // A car that spun has the same place.
            Assert.Null(route.Left(last.Position, -last.Direction));
            Assert.Equal(route.LeftFor(last.Position, last.Direction).Value, route.LeftFor(last.Position, -last.Direction).Value, 1);
        }

        [Fact]
        public void ACarHasItsPlaceFacingAnyWay()
        {
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f).Where((r, i) => i % 4 == 0))
            {
                RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, 5000f, new Random(3));
                Func<float, RoadNode?> ahead = route.Ahead(road.Nodes[1].Position, road.Nodes[1].Direction);
                foreach (float distance in new[] { 200f, 900f, 2000f, 3500f })
                {
                    RoadNode at = ahead(distance).Value, front = ahead(distance + 60f).Value;
                    float left = route.Left(at.Position, at.Direction).Value;
                    for (int turn = 0; turn < 360; turn += 30)
                    {
                        double a = turn * Math.PI / 180.0;
                        var way = new Vector3((float)(at.Direction.X * Math.Cos(a) - at.Direction.Y * Math.Sin(a)), (float)(at.Direction.X * Math.Sin(a) + at.Direction.Y * Math.Cos(a)), 0f);
                        float? found = route.LeftFor(at.Position, way, left);
                        Assert.True(found.HasValue && Math.Abs(found.Value - left) < 16f, $"road {road.Index}, {distance:0} m, turned {turn}: {found} of {left}");
                    }
                    Assert.False(route.IsAhead(at.Position, at.Direction, front.Position));
                    Assert.True(route.IsAhead(front.Position, front.Direction, at.Position));
                }
            }
        }

        /// <summary>Where a freeway splits into two sides, a rival whose own way is over the other one gets on the race's.</summary>
        [Fact]
        public void ARivalBesideTheRouteChangesToIt()
        {
            int changed = 0;
            foreach (MapRoad from in Map.Roads.Where(r => r.Highway && !r.Street))
            {
                List<MapRoad> next = from.Next.Select(n => Map.Roads[n]).Where(r => !r.LaneChange && !r.Street).ToList();
                foreach ((MapRoad own, MapRoad race) in next.SelectMany(a => next.Where(b => b != a).Select(b => (a, b))))
                {
                    RoadNode at = own.Nodes[1];
                    if (!Map.Find(at.Position, at.Direction, 4f, out _, out _, out _, r => r == race) || own.Along[1] < 5f)
                    {
                        continue;
                    }
                    RaceRoute route = RaceRoute.Make(Map, race.Nodes[1].Position, race.Nodes[1].Direction, 3000f, new Random(2));
                    if (route == null || route.Roads.Contains(own) || !route.Roads.Contains(race))
                    {
                        continue;
                    }
                    var plan = new RoutePlan(Map, 5);
                    Assert.True(plan.Update(at.Position, at.Direction));
                    if (plan.ChangeTo(route.Roads, at.Position, at.Direction))
                    {
                        changed++;
                        Assert.True(plan.Ready && plan.Length > 1000f);
                    }
                    Assert.True(plan.KeepTo(route.Roads));
                    Assert.Contains(race.Index, plan.Roads);
                    Assert.False(plan.ChangeTo(route.Roads, at.Position, at.Direction));
                }
            }
            Assert.True(changed > 3, changed + " changed");
            // Not with the route farther off.
            MapRoad far = Map.Roads.First(r => r.Highway && !r.Street && r.Length > 600f);
            var other = new RoutePlan(Map, 5);
            Assert.True(other.Update(far.Nodes[2].Position, far.Nodes[2].Direction));
            Assert.False(other.ChangeTo(new List<MapRoad>(), far.Nodes[2].Position, far.Nodes[2].Direction));
        }

        [Fact]
        public void RivalsKeepToTheLongerRoute()
        {
            MapRoad road = Map.Roads.First(r => r.Highway && !r.Street && r.Length > 600f);
            RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, 5000f, new Random(3));
            var plan = new RoutePlan(Map, 7);
            Assert.True(plan.Update(road.Nodes[1].Position, road.Nodes[1].Direction));
            Assert.True(plan.KeepTo(route.Roads));
            RaceRoute longer = route.Extended(route.Length, 9000f, new Random(4));
            Assert.True(plan.KeepTo(longer.Roads));
            int[] wanted = longer.Roads.Select(r => r.Index).ToArray(), all = plan.Roads.ToArray();
            Assert.Equal(wanted, all.Skip(Array.IndexOf(all, wanted[0])).Take(wanted.Length));
        }
    }

    public class ForkChoiceTests
    {
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>A route from every freeway, with the forks on it.</summary>
        static IEnumerable<(RaceRoute Route, List<ForkChoice> Forks)> Routes()
        {
            var random = new Random(9);
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, 5000f, random);
                yield return (route, route.Choices(route.Length));
            }
        }

        static float To(ForkChoice fork, float left) => left - fork.Left;

        [Fact]
        public void EachForkHasTheRoutesRoadAndAnotherThatIsNoStreet()
        {
            var from = new HashSet<int>();
            foreach ((RaceRoute route, List<ForkChoice> forks) in Routes())
            {
                Assert.Equal(forks.OrderByDescending(f => f.Left).Select(f => f.Left), forks.Select(f => f.Left));
                foreach (ForkChoice fork in forks)
                {
                    from.Add(fork.From.Index);
                    Assert.NotEqual(fork.LeftRoad, fork.RightRoad);
                    Assert.False(fork.LeftRoad.Street || fork.RightRoad.Street);
                    Assert.Contains(fork.LeftRoad.Index, fork.From.Next);
                    Assert.Contains(fork.RightRoad.Index, fork.From.Next);
                    Assert.Equal(route.Roads[route.Roads.ToList().IndexOf(fork.From) + 1], fork.Side < 0 ? fork.LeftRoad : fork.RightRoad);
                }
            }
            Assert.InRange(from.Count, 20, 40);
        }

        [Fact]
        public void TakingTheOtherRoadKeepsTheWayToTheForkAndBothCarsPlaces()
        {
            int taken = 0;
            foreach ((RaceRoute route, List<ForkChoice> forks) in Routes().Where(r => r.Forks.Count > 0))
            {
                ForkChoice fork = forks[0];
                MapRoad other = fork.Side < 0 ? fork.RightRoad : fork.LeftRoad;
                RaceRoute next = route.Taking(fork, other, route.Length, 5000f, new Random(2));
                if (next == null)
                {
                    continue;
                }
                taken++;
                Assert.True(next.Length > 4999f, $"{next.Length:0} m from road {fork.From.Index} to {other.Index}");
                int at = next.Roads.ToList().IndexOf(fork.From);
                Assert.Equal(other, next.Roads[at + 1]);
                Assert.Equal(route.Roads.Take(at + 1), next.Roads.Take(at + 1));
                ForkChoice same = next.Choices(next.Length).First();
                Assert.Equal((fork.From, -fork.Side), (same.From, same.Side));
                Assert.Equal(route.Length - fork.Left, next.Length - same.Left, 0);
                // A rival on the old route changes to it.
                var plan = new RoutePlan(Map, 3);
                RoadNode start = route.Roads[0].Nodes[1];
                Assert.True(plan.Update(start.Position, start.Direction) && plan.KeepTo(route.Roads) && plan.KeepTo(next.Roads));
                Assert.Contains(other.Index, plan.Roads);
            }
            Assert.True(taken > 20);
        }

        [Fact]
        public void TheWayShowsUpToTheForkThatIsNotPicked()
        {
            foreach ((RaceRoute route, List<ForkChoice> forks) in Routes().Where(r => r.Forks.Count > 1))
            {
                RoadNode start = route.Roads[0].Nodes[1];
                Vector3 end = forks[1].From.Nodes[forks[1].From.Nodes.Length - 1].Position;
                Assert.True(route.Line(250, forks[1].From).Last().DistanceTo(end) < 1f);
                Assert.True(route.Line(250).Last().DistanceTo(route.Goal) < 1f);
                Assert.All(route.Turns(start.Position, start.Direction, 20, forks[1].From), t => Assert.True(t.Left > forks[1].Left + 1f));
                Assert.Null(route.NextFork(start.Position, start.Direction, route.Roads[0]));
            }
        }

        [Fact]
        public void TheSideIsFromTheMiddleOfTheRoad()
        {
            RaceRoute route = Routes().First().Route;
            RoadNode place = route.Roads[0].Nodes[2];
            Vector3 way = Flatland.Flat(place.Position - route.Roads[0].Nodes[1].Position);
            Assert.InRange(route.SideAt(place.Position + Flatland.Right(way) * 4f, way).Value, 3f, 5f);
            Assert.InRange(route.SideAt(place.Position - Flatland.Right(way) * 4f, way).Value, -5f, -3f);
            Assert.Null(route.SideAt(new Vector3(9000f, 9000f, 0f), way));
        }

        static readonly MapRoad One = new MapRoad { Index = 1 }, Two = new MapRoad { Index = 2 }, Three = new MapRoad { Index = 3 };

        /// <summary>With one rival at most, and both at the same speed.</summary>
        static int? Update(ForkPick pick, List<ForkChoice> forks, float? own, float? other, float speed, float beside) =>
            pick.Update(forks, own, speed, beside, other.HasValue ? new[] { (other.Value, speed) } : Array.Empty<(float, float)>());

        static ForkChoice At(MapRoad from, float left, int side = 1) => new ForkChoice { From = from, Left = left, Side = side };

        /// <summary>Both cars drive at 50 m/s from own and other, m to the goal. Gives what's picked, and the first car's distance to the fork then, m.</summary>
        static (int? Side, float Far) Drive(ForkPick pick, List<ForkChoice> forks, float own, float other, float beside, float speed = 50f)
        {
            for (float driven = 0f; driven < 3000f; driven += speed * 0.02f)
            {
                float a = own - driven, b = other - driven, first = Math.Min(a, b);
                List<ForkChoice> ahead = forks.Where(f => f.Left < first).ToList();
                if (ahead.Count == 0)
                {
                    return (null, 0f);
                }
                if (Update(pick, forks.Where(f => f.Left < Math.Max(a, b)).ToList(), a, b, speed, beside) is int side)
                {
                    return (side, To(ahead[0], first));
                }
            }
            return (null, 0f);
        }

        [Theory]
        [InlineData(3000f, 3040f, -4f, -1)]
        [InlineData(3000f, 3040f, 4f, 1)]
        // In the middle, the route's own road; the rival, ahead, takes it too.
        [InlineData(3000f, 3040f, 0f, 1)]
        [InlineData(3040f, 3000f, -4f, 1)]
        public void TheFirstCarPicksAtTheLine(float own, float other, float beside, int side)
        {
            var pick = new ForkPick(4f);
            (int? picked, float far) = Drive(pick, new List<ForkChoice> { At(One, 2000f) }, own, other, beside);
            Assert.Equal(side, picked);
            Assert.InRange(far, 198f, 200f);
            Assert.Equal(own < other, pick.Mine);
            Assert.Null(pick.Open);
        }

        [Fact]
        public void TheLineIsNeverTooClose() => Assert.InRange(Drive(new ForkPick(3f), new List<ForkChoice> { At(One, 2000f) }, 3000f, 3100f, 4f, 30f).Far, 149f, 150f);

        [Fact]
        public void ACarOffTheRouteDoesNotPick()
        {
            var pick = new ForkPick(3f);
            var forks = new List<ForkChoice> { At(One, 2000f) };
            Assert.Null(Update(pick, forks, null, 2600f, 50f, -4f));
            Assert.False(pick.Mine);
            Assert.Null(Update(pick, forks, null, null, 50f, -4f));
            Assert.Equal(1, Update(pick, forks, null, 2140f, 50f, -4f));
        }

        [Fact]
        public void ForksTooCloseToChooseAtAreGiven()
        {
            var pick = new ForkPick(3f);
            // 150 m to the line and 100 m to choose are needed.
            Assert.Null(Drive(pick, new List<ForkChoice> { At(One, 2000f) }, 2240f, 2300f, -4f).Side);
            Assert.Null(pick.Open);
            pick = new ForkPick(3f);
            var forks = new List<ForkChoice> { At(One, 2000f), At(Two, 1800f), At(Three, 1000f) };
            Assert.Null(Update(pick, forks, 2600f, 2700f, 50f, -4f));
            Assert.Equal(One, pick.FirstOpen(forks, 2600f));
            Assert.Equal(-1, Update(pick, forks, 2150f, 2250f, 50f, -4f));
            Update(pick, forks, 2149f, 2249f, 50f, -4f);
            Assert.Equal(Three, pick.FirstOpen(forks, 2149f));
            Assert.Null(Update(pick, forks.Skip(1).ToList(), 1990f, 2090f, 50f, -4f));
            Assert.Null(pick.Open);
            Update(pick, forks.Skip(2).ToList(), 1790f, 1890f, 50f, -4f);
            Assert.Equal(Three, pick.Open.Value.From);
        }

        [Fact]
        public void TheFirstOfAllCarsPicks()
        {
            var pick = new ForkPick(3f);
            var forks = new List<ForkChoice> { At(One, 2000f) };
            Assert.Null(pick.Update(forks, 2700f, 50f, -4f, new[] { (2800f, 50f), (2650f, 70f), (2660f, 50f) }));
            Assert.Equal((1, false), (pick.First, pick.Mine));
            // By its own speed, 210 m before the fork.
            Assert.Null(pick.Update(forks, 2260f, 50f, -4f, new[] { (2360f, 50f), (2215f, 70f), (2220f, 50f) }));
            Assert.Equal(1, pick.Update(forks, 2250f, 50f, -4f, new[] { (2350f, 50f), (2205f, 70f), (2210f, 50f) }));
            Assert.Equal(One, pick.Picked.From);
        }

        [Fact]
        public void APickedForkStaysSoWithTheFirstCarOffTheRoute()
        {
            var pick = new ForkPick(3f);
            var forks = new List<ForkChoice> { At(One, 2000f), At(Two, 1000f) };
            Assert.Null(Update(pick, forks, 2600f, 3000f, 50f, -4f));
            Assert.Equal(-1, Update(pick, forks, 2149f, 2549f, 50f, -4f));
            Assert.Null(Update(pick, forks, 1900f, 2300f, 50f, -4f));
            Assert.Equal(Two, pick.Open.Value.From);
            Assert.Null(Update(pick, forks, null, 2290f, 50f, -4f));
            Assert.Null(pick.Open);
            Assert.Equal(Two, pick.FirstOpen(forks, 2290f));
            Assert.Null(Update(pick, forks, null, 2100f, 50f, -4f));
        }

        [Fact]
        public void ZeroGivesNoChoice()
        {
            var pick = new ForkPick(0f);
            var forks = new List<ForkChoice> { At(One, 2000f) };
            Assert.Null(Drive(pick, forks, 3000f, 3100f, -4f).Side);
            Assert.Null(pick.FirstOpen(forks, 3000f));
        }

        [Fact]
        public void SignsNameWhatTheRoadsDoNotShare()
        {
            Vector3 north = new Vector3(0f, 1f, 0f), east = new Vector3(1f, 0f, 0f), northeast = new Vector3(0.5f, 0.8f, 0f);
            (string, string) Of(uint[] left, uint[] right, Vector3 a, Vector3 b) => ForkSign.NamesOf(left, right, a, b, n => "Road " + n);
            Assert.Equal(("Road 1", "Road 2"), Of(new uint[] { 1 }, new uint[] { 2, 1 }, north, east));
            Assert.Equal(("Road 1", "Road 3"), Of(new uint[] { 1, 2 }, new uint[] { 1, 3, 2 }, north, east));
            Assert.Equal(("Road 1 North", "Road 1 East"), Of(new uint[] { 1, 2 }, new uint[] { 1, 2 }, north, east));
            Assert.Equal(("Road 1 North", "Road 1 Northeast"), Of(new uint[] { 1 }, new uint[] { 1 }, north, northeast));
            Assert.Equal(("Road 1 Left", "Road 1 Right"), Of(new uint[] { 1 }, new uint[] { 1 }, north, north));
            Assert.Equal(("Left", "Road 2"), Of(Array.Empty<uint>(), new uint[] { 2 }, north, east));
            Assert.Equal(("Left", "Right"), Of(Array.Empty<uint>(), Array.Empty<uint>(), north, north));
        }

        [Fact]
        public void EachForkSoundsOnceAsItComesUpAndAsItIsPicked()
        {
            var sounds = new ForkSounds();
            ForkSign Sign(MapRoad from, bool picked) => new ForkSign { From = from, Picked = picked };
            var signs = new ForkSign?[] { null, Sign(One, false), Sign(One, false), null, Sign(One, false), Sign(One, true), null, Sign(One, true), Sign(Two, true), Sign(Three, false) };
            Assert.Equal(new[] { RunSound.None, RunSound.Fork, RunSound.None, RunSound.None, RunSound.None, RunSound.ForkPicked, RunSound.None, RunSound.None, RunSound.ForkPicked, RunSound.Fork }, signs.Select(sounds.Next));
            sounds.Clear();
            Assert.Equal(RunSound.Fork, sounds.Next(Sign(Three, false)));
        }

        /// <summary>At every fork of the map, both signs say something else.</summary>
        [Fact]
        public void SignsOfTheMapsForksDiffer()
        {
            var same = new List<int>();
            foreach (ForkChoice fork in Routes().SelectMany(r => r.Forks).GroupBy(f => f.From).Select(g => g.First()))
            {
                (string left, string right) = ForkSign.NamesOf(Map.NamesAhead(fork.LeftRoad, 4000f), Map.NamesAhead(fork.RightRoad, 4000f),
                    Map.WayOf(fork.LeftRoad.Index, 600f, false), Map.WayOf(fork.RightRoad.Index, 600f, false), n => n.ToString("x8", CultureInfo.InvariantCulture));
                if (left == right)
                {
                    same.Add(fork.From.Index);
                }
            }
            Assert.True(same.Count == 0, "the same at the end of roads " + string.Join(", ", same));
        }
    }

    public class FreeRaceTests
    {
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>From every freeway, with the other road picked at every fork: the race stays as long as it was, and ends on a highway.</summary>
        [Fact]
        public void EveryPickKeepsTheLength()
        {
            const float Wanted = 7000f, Behind = 300f;
            var random = new Random(4);
            int races = 0, picks = 0, most = 0;
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                RaceRoute route = RaceRoute.Make(Map, road.Nodes[1].Position, road.Nodes[1].Direction, Wanted, random);
                if (!FreeRace.CanBe(route, 50f, 3f))
                {
                    continue;
                }
                races++;
                var race = new FreeRace(route, Wanted);
                int taken = 0;
                // What the first car has driven, and the last car's distance left.
                float driven = 0f, last = route.Length;
                while (FreeRace.ChoicesOf(route, last - (driven > 0f ? Behind : 0f)) is List<ForkChoice> forks && forks.Count > 0)
                {
                    ForkChoice fork = forks[0];
                    float first = fork.Left + 150f, back = Math.Min(first + Behind, last);
                    driven += last - (driven > 0f ? Behind : 0f) - first;
                    RaceRoute next = race.Take(route, fork, fork.Side < 0 ? fork.RightRoad : fork.LeftRoad, back, random);
                    if (next != null)
                    {
                        taken++;
                        route = next;
                        last = route.Length;
                        Assert.InRange(driven + last - (back - first), Wanted - 1f, Wanted + 400f);
                        // Past this fork.
                        first = last - (back - first);
                    }
                    last = first - 200f + Behind;
                    driven += 200f;
                }
                picks += taken;
                most = Math.Max(most, taken);
                Assert.True(route.Roads.Any(r => r.Highway && r.Nodes.Any(n => n.Position == route.Goal)));
            }
            Assert.InRange(races, 20, 200);
            Assert.True(picks > races / 2 && most > 1, $"{races} races, {picks} picks, {most} at most");
        }

        [Fact]
        public void OnlyWithAForkFarEnoughFromBothEnds()
        {
            // A fork after 600 m.
            Vector3[] Line(Vector3 from, Vector3 to) => Enumerable.Range(0, 101).Select(i => from + (to - from) * (i / 100f)).ToArray();
            Vector3 fork = new Vector3(0f, 600f, 0f);
            RoadMap map = RoadMap.Of(new HumanRoads(), (Line(Vector3.Zero, fork), new[] { 1, 2 }), (Line(fork, new Vector3(-6000f, 7000f, 0f)), new[] { 0 }), (Line(fork, new Vector3(6000f, 7000f, 0f)), new[] { 0 }));
            RaceRoute From(float y, float length) => RaceRoute.Make(map, new Vector3(0f, y, 0f), new Vector3(0f, 1f, 0f), length, new Random(1));
            Assert.True(FreeRace.CanBe(From(50f, 3000f), 50f, 3f));
            Assert.False(FreeRace.CanBe(From(50f, 3000f), 50f, 0f));
            // 250 m are needed at 50 m/s.
            Assert.False(FreeRace.CanBe(From(400f, 3000f), 50f, 3f));
            // Under 500 m from the fork to the goal.
            Assert.False(FreeRace.CanBe(From(50f, 800f), 50f, 3f));
        }
    }

    public class DuelTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static Duel Make() => new Duel(200f, 120f);

        /// <summary>The player leads by lead, m, for a time, s.</summary>
        static RaceEnd Run(Duel duel, float lead, float time)
        {
            RaceEnd end = RaceEnd.None;
            for (float t = 0f; t < time && end == RaceEnd.None; t += 0.1f)
            {
                end = duel.Update(0.1f, 1000f, 1000f + lead, Math.Abs(lead), false);
            }
            return end;
        }

        [Theory]
        [InlineData(210f, (int)RaceEnd.Finished)]
        [InlineData(-210f, (int)RaceEnd.Beaten)]
        [InlineData(190f, (int)RaceEnd.None)]
        [InlineData(-190f, (int)RaceEnd.None)]
        public void ALargeEnoughLeadWins(float lead, int end) => Assert.Equal((RaceEnd)end, Run(Make(), lead, 2f));

        [Fact]
        public void ALeadForAMomentDoesNot()
        {
            Duel duel = Make();
            Assert.Equal(RaceEnd.None, Run(duel, 250f, 0.3f));
            Assert.Equal(RaceEnd.None, Run(duel, 100f, 0.1f));
            Assert.Equal(RaceEnd.None, Run(duel, 250f, 0.3f));
        }

        [Theory]
        [InlineData(20f, (int)RaceEnd.Finished)]
        [InlineData(-20f, (int)RaceEnd.Beaten)]
        public void WhoeverIsAheadWinsWhenTheTimeIsUp(float lead, int end)
        {
            Duel duel = Make();
            Assert.Equal(RaceEnd.None, Run(duel, lead, 119f));
            Assert.Equal((RaceEnd)end, Run(duel, lead, 3f));
            duel = Make();
            duel.Stop();
            Assert.Equal((RaceEnd)end, Run(duel, lead, 0.1f));
        }

        [Fact]
        public void LeavingTheRouteDoesNotWin()
        {
            Duel duel = Make();
            Run(duel, 150f, 1f);
            // For a moment, the lead stays.
            Assert.Equal(RaceEnd.None, duel.Update(1f, null, 1000f, 160f, false));
            Assert.Equal(150f, duel.Lead, 1);
            Assert.Equal(RaceEnd.None, duel.Update(1f, null, 1000f, 180f, false));
            Assert.Equal(-180f, duel.Lead);
            Assert.Equal(RaceEnd.Beaten, duel.Update(1f, null, 1000f, 240f, false));
            duel = Make();
            duel.Update(2f, 1000f, null, 120f, false);
            Assert.Equal(120f, duel.Lead);
        }

        [Fact]
        public void ARivalInFrontIsAheadAlsoOffTheRoute()
        {
            // The player crashed, and the rival drove on over another road.
            Duel duel = Make();
            Run(duel, -37f, 1f);
            Assert.Equal(RaceEnd.None, duel.Update(1f, 1000f, null, -150f, false));
            Assert.Equal(-37f, duel.Lead, 1);
            Assert.Equal(RaceEnd.Beaten, duel.Update(1f, 1000f, null, -225f, false));
            Assert.Equal(-225f, duel.Lead);
        }

        [Fact]
        public void TheLeadStaysWithBothOffTheRoute()
        {
            Duel duel = Make();
            Run(duel, -37f, 1f);
            Assert.Equal(RaceEnd.None, duel.Update(3f, null, null, 225f, false));
            Assert.Equal(-37f, duel.Lead, 1);
        }

        [Fact]
        public void ARivalThatIsOutLoses()
        {
            Duel duel = Make();
            Run(duel, -150f, 1f);
            Assert.Equal(RaceEnd.Finished, duel.Update(0.1f, 1000f, null, 0f, true));
        }

        [Fact]
        public void PlaceAndForfeitAreTheRaces()
        {
            var race = new Race(Config, 1, false);
            Duel duel = Make();
            Run(duel, -50f, 1f);
            Assert.Equal(RaceEnd.None, race.UpdateDuel(1f, duel, RaceEnd.None, false));
            Assert.Equal(2, race.Place);
            Assert.Equal(RaceEnd.None, race.UpdateDuel(3f, duel, RaceEnd.None, true));
            Assert.Equal(3f, race.ForfeitIn.Value, 2);
            Assert.Equal(RaceEnd.Forfeit, race.UpdateDuel(3f, duel, RaceEnd.None, true));
            Assert.Equal(RaceEnd.Finished, race.UpdateDuel(0.1f, duel, RaceEnd.Finished, true));
        }

        [Fact]
        public void SettingsStayInRange()
        {
            Assert.Equal(new[] { 0f, 1f }, new[] { "0", "150" }.Select(c => HeatSettings.From("[Race]\nDuelChance = " + c + "\n").DuelChance));
            Assert.Equal(new[] { 50f, 20f }, new[] { HeatSettings.From("[Race]\nDuelLead = 10\n").DuelLead, HeatSettings.From("[Race]\nDuelTime = 1\n").DuelTime });
            Assert.Equal(400f, HeatSettings.From("[Race]\nDuelLead = 900\n").DuelLead);
        }
    }

    public class DuelPlanTests
    {
        const float Every = 300f;

        static float UntilDue(DuelPlan plan, bool racing = false)
        {
            float time = 0f;
            for (; !plan.Due && time < 1000f; time += 0.5f)
            {
                plan.Update(0.5f, false, racing, Every);
            }
            return time;
        }

        [Fact]
        public void ADuelIsDueAfterALongTimeWithNone()
        {
            var plan = new DuelPlan();
            plan.Reset(Every);
            Assert.InRange(UntilDue(plan), 149f, 151f);
            plan.Update(1f, true, true, Every);
            Assert.InRange(UntilDue(plan), 299f, 301f);
        }

        [Fact]
        public void NoneDuringARaceNorRightAfter()
        {
            var plan = new DuelPlan();
            plan.Reset(Every);
            Assert.Equal(1000f, UntilDue(plan, true));
            Assert.InRange(UntilDue(plan), 7f, 9f);
        }

        [Fact]
        public void OneThatDidNotComeIsCalledAgain()
        {
            var plan = new DuelPlan();
            plan.Reset(Every);
            UntilDue(plan);
            plan.Called();
            Assert.False(plan.Due);
            Assert.InRange(UntilDue(plan), 19f, 21f);
        }

        [Fact]
        public void TimeIsUpAlsoDuringARace()
        {
            var plan = new DuelPlan();
            plan.Reset(Every);
            Assert.False(plan.TimeUp);
            UntilDue(plan, true);
            Assert.True(plan.TimeUp);
            Assert.False(plan.Due);
        }
    }

    public class DuelWaitTests
    {
        /// <summary>What's logged while something holds the duel back for a time, s.</summary>
        static List<string> Hold(DuelWait wait, string by, int time) => Enumerable.Range(0, time * 2).Select(_ => wait.Update(0.5f, by)).Where(t => t != null).ToList();

        [Fact]
        public void ACallTellsWhatHeldItBackLongestFirst()
        {
            var wait = new DuelWait();
            Assert.Empty(Hold(wait, "race", 10));
            Assert.Empty(Hold(wait, "chase", 30));
            Assert.Empty(Hold(wait, "race", 5));
            Assert.Equal("duel due, rival called after 45 s: chase 30 s, race 15 s", wait.Update(0.5f, null));
        }

        [Fact]
        public void EachWaitIsItsOwn()
        {
            var wait = new DuelWait();
            Assert.Equal("duel due, rival called", wait.Update(0.5f, null));
            Hold(wait, "race", 10);
            wait.Update(0.5f, null);
            Assert.Equal("duel due, rival called", wait.Update(0.5f, null));
            Hold(wait, "race", 50);
            wait.Reset();
            Assert.Empty(Hold(wait, "slow", 50));
        }

        [Fact]
        public void ALongWaitIsLoggedEachMinute()
        {
            Assert.Equal(new[] { "duel due for 60 s, held back by: slow 60 s", "duel due for 120 s, held back by: slow 120 s" }, Hold(new DuelWait(), "slow", 150));
        }
    }

    public class RaceJoinTests
    {
        /// <summary>Whether a rival at left, m, joins within a time, s, racers from 4000 to 4100 m.</summary>
        static bool Joins(RaceJoin join, float? left, float time = 3f, int rival = 7, float first = 4000f, float last = 4100f)
        {
            bool joins = false;
            for (float t = 0f; t < time; t += 0.1f)
            {
                joins |= join.Update(rival, 0.1f, left, first, last);
            }
            return joins;
        }

        static RaceJoin Always() => new RaceJoin(new Random(1), 1f, 2500f);

        [Fact]
        public void OnlyRivalsAmongTheRacersJoin()
        {
            Assert.True(Joins(Always(), 4050f));
            Assert.True(Joins(Always(), 3980f));
            Assert.True(Joins(Always(), 4120f));
            Assert.False(Joins(Always(), 3900f));
            Assert.False(Joins(Always(), 4200f));
            Assert.False(Joins(Always(), null));
        }

        [Fact]
        public void NoneJoinOnceTheFirstIsCloseToTheGoal()
        {
            Assert.True(Joins(Always(), 2550f, first: 2510f, last: 2600f));
            Assert.False(Joins(Always(), 2550f, first: 2500f, last: 2600f));
            Assert.False(Joins(Always(), 2490f, first: 2510f, last: 2600f));
        }

        [Fact]
        public void PassingByIsNotJoining()
        {
            RaceJoin join = Always();
            Assert.False(Joins(join, 4050f, 1.5f));
            Assert.False(Joins(join, 4500f, 0.2f));
            Assert.False(Joins(join, 4050f, 1.5f));
        }

        [Fact]
        public void EachRivalHasOneChance()
        {
            Assert.False(Joins(new RaceJoin(new Random(1), 0f, 2500f), 4050f));
            RaceJoin half = new RaceJoin(new Random(1), 0.5f, 2500f), again = Always();
            Assert.InRange(Enumerable.Range(0, 1000).Count(i => Joins(half, 4050f, 10f, i)), 450, 550);
            Assert.True(Joins(again, 4050f));
            Assert.False(Joins(again, 4050f));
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
        public void TooFarBehindTheLastRacerForfeits()
        {
            var race = new Race(Config, 3, false);
            // Behind the last one still driving; one at the goal and one out don't count.
            Racer[] rivals = { At(5f), At(2000f), At(4400f, true) };
            Assert.Equal(RaceEnd.None, race.Update(1f, At(3499f), 0f, rivals));
            Assert.Null(race.BehindIn);
            Assert.Equal(RaceEnd.None, race.Update(1f, At(3500f), 0f, rivals));
            Assert.Equal(4f, race.BehindIn.Value, 3);
            // Closer again, it's made up for, twice as fast.
            race.Update(2f, At(3600f), 0f, rivals);
            race.Update(1f, At(3400f), 0f, rivals);
            Assert.Equal(4f, race.BehindIn.Value, 3);
            Assert.Equal(RaceEnd.None, race.Update(3f, At(3600f), 0f, rivals));
            Assert.Equal(RaceEnd.Behind, race.Update(1f, At(3600f), 0f, rivals));
        }

        [Fact]
        public void BeingFarBehindCountsOnlyWithTheSettingAndSomeoneDriving()
        {
            var never = new Race(HeatSettings.From("[Race]\nRaceBehind = 0\n"), 1, false);
            Assert.Equal(RaceEnd.None, never.Update(20f, At(5000f), 0f, new[] { At(500f) }));
            var alone = new Race(Config, 1, false);
            Assert.Equal(RaceEnd.None, alone.Update(10f, At(5000f), 0f, new[] { At(5f) }));
            Assert.Null(alone.BehindIn);
        }

        [Fact]
        public void ARivalThatJoinsCounts()
        {
            var race = new Race(Config, 1, false);
            race.Update(1f, At(3000f), 0f, new[] { At(3100f) });
            Assert.Equal((1, 2), (race.Place, race.Field));
            race.Join();
            race.Update(1f, At(2900f), 0f, new[] { At(3000f), At(2850f) });
            Assert.Equal((2, 3), (race.Place, race.Field));
            race.Update(1f, At(500f), 0f, new[] { At(600f), At(10f) });
            Assert.True(race.IsDone(1) && !race.IsDone(0));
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
            Assert.Equal(RaceEnd.None, race.Update(30f, At(1800f), 0f, new[] { At(0f), wrecked, At(400f) }));
            Assert.Null(race.LastIn);
            Assert.Equal(RaceEnd.None, race.Update(1f, At(1700f), 0f, new[] { At(-300f), wrecked, At(0f) }));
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
