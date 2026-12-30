using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    static class GpsMap
    {
        public static readonly StreetMap Game = StreetMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "streets.csv"));
        public static readonly StationList Stations = StationList.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv"));
        public static readonly RaceSpots Spots = RaceSpots.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "race_spots.csv"));

        public static readonly Vector3 North = new Vector3(0f, 1f, 0f), East = new Vector3(1f, 0f, 0f);

        /// <summary>A map of straight roads between places, both ways where speed is over 0, m/s, and one way below.</summary>
        public static StreetMap Of(Vector3[] places, params (int From, int To, StreetKind Kind, float Speed)[] roads)
        {
            var map = new StreetMap();
            uint name = 0;
            foreach ((int from, int to, StreetKind kind, float speed) in roads)
            {
                float time = places[from].DistanceTo(places[to]) / Math.Abs(speed);
                map.Add(from, to, kind, new[] { places[from], places[to] }, time, speed > 0f ? time : 0f, false, ++name);
            }
            return map;
        }

        public static GpsGoal At(Vector3 place, int id = 0) => new GpsGoal { Id = id, Place = place };

        /// <summary>Every so many roads of the game's map, from their middle.</summary>
        public static IEnumerable<(Vector3 Position, Vector3 Way)> Starts(int every, Func<StreetArc, bool> fits = null) =>
            Game.Arcs.Where(a => a.Length > 40f && (fits == null || fits(a))).Where((a, i) => i % every == 0).Select(a => (a.PointAt(a.Length / 2f), Flatland.Flat(a.PointAt(a.Length / 2f + 5f) - a.PointAt(a.Length / 2f - 5f))));

        public static List<GpsGoal> AllStations() => Enumerable.Range(0, Stations.Count).Select(s => At(Stations.Node(s), s)).ToList();
    }

    public class StreetSearchTests
    {
        [Fact]
        public void ReadsTheGamesStreets()
        {
            StreetMap map = GpsMap.Game;
            Assert.InRange(map.Arcs.Count, 10000, 20000);
            Assert.All(map.Arcs, a =>
            {
                Assert.True(a.Time > 0f && a.Length > 0f && a.Length / a.Time < 80f, "road " + a.Index);
                Assert.True(a.Back < 0 || (map.Arcs[a.Back].Back == a.Index && map.Arcs[a.Back].From == a.To && map.Arcs[a.Back].Kind == a.Kind));
                Assert.NotEmpty(map.Leaving(a.To));
            });
            foreach (StreetKind kind in Enum.GetValues(typeof(StreetKind)))
            {
                Assert.Contains(map.Arcs, a => a.Kind == kind);
            }
        }

        [Fact]
        public void EmptyWithNoFile() => Assert.Empty(StreetMap.Load("none.csv").Arcs);

        [Fact]
        public void FindsTheNearestPlaceOnARoad()
        {
            StreetMap map = GpsMap.Of(new[] { Vector3.Zero, new Vector3(0f, 500f, 0f) }, (0, 1, StreetKind.Street, 20f));
            List<StreetPlace> near = map.Near(new Vector3(6f, 120f, 1f), 20f);
            Assert.Equal(new[] { 120f, 380f }, near.Select(p => p.Along).OrderBy(a => a));
            Assert.All(near, p => Assert.Equal(6f, p.Off, 2));
            Assert.Empty(map.Near(new Vector3(6f, 120f, 9f), 20f));
            Assert.Equal(2, map.Near(new Vector3(6f, 120f, 9f), 20f, true).Count);
            Assert.Empty(map.Near(new Vector3(26f, 120f, 1f), 20f));
        }

        /// <summary>Straight on over slow streets is shorter; the freeway around them is faster.</summary>
        [Fact]
        public void TakesTheLeastTimeAndNotTheLeastDistance()
        {
            Vector3[] places = { Vector3.Zero, new Vector3(0f, 200f, 0f), new Vector3(0f, 2200f, 0f), new Vector3(600f, 400f, 0f), new Vector3(600f, 2000f, 0f), new Vector3(0f, 2400f, 0f) };
            StreetMap map = GpsMap.Of(places, (0, 1, StreetKind.Street, 30f), (1, 2, StreetKind.Alley, 15f), (1, 3, StreetKind.Ramp, 60f), (3, 4, StreetKind.Freeway, 70f), (4, 2, StreetKind.Ramp, 60f), (2, 5, StreetKind.Street, 30f));
            StreetRoute route = StreetSearch.Find(map, new Vector3(0f, 50f, 0f), GpsMap.North, new[] { GpsMap.At(places[5]) });
            Assert.Contains(route.Roads, r => r.Kind == StreetKind.Freeway);
            Assert.True(route.Left(route.Start) > 2350f);
            Assert.InRange(route.TimeLeft(route.Start), 50f, 75f);
        }

        [Fact]
        public void LeadsToTheGoalReachedSoonest()
        {
            List<GpsGoal> all = GpsMap.AllStations();
            int others = 0, count = 0;
            foreach ((Vector3 at, Vector3 way) in GpsMap.Starts(300))
            {
                StreetRoute best = StreetSearch.Find(GpsMap.Game, at, way, all);
                float least = all.Min(g => StreetSearch.Find(GpsMap.Game, at, way, new[] { g }).TimeLeft(0f));
                Assert.True(best.TimeLeft(0f) < least + 25f);
                count++;
                others += best.Goal.Id != all.OrderBy(g => g.Place.DistanceTo(at)).First().Id ? 1 : 0;
            }
            Assert.True(count > 15 && others > 0, $"{others} of {count}");
        }

        [Fact]
        public void EveryRoadLeadsToTheStationsAndRaces()
        {
            List<GpsGoal> stations = GpsMap.AllStations(), spots = Enumerable.Range(0, GpsMap.Spots.Count).Select(s => new GpsGoal { Id = s, Place = GpsMap.Spots.Place(s), Freeway = true }).ToList();
            foreach (GpsGoal goal in stations.Concat(spots))
            {
                (Vector3 at, Vector3 way) = GpsMap.Starts(1).Skip(goal.Id * 97 + (goal.Freeway ? 31 : 0)).First();
                StreetRoute route = StreetSearch.Find(GpsMap.Game, at, way, new[] { goal });
                Assert.True(route != null, "no way to " + goal.Id);
                Assert.Equal(goal.Id, route.Goal.Id);
                List<Vector3> line = route.Line(route.Start, 1e6f);
                Assert.InRange(line[0].DistanceTo(at), 0f, 1f);
                Assert.InRange(Vector3.Distance2D(line[line.Count - 1], goal.Place), 0f, 60f);
                for (int r = 1; r < route.Roads.Count; r++)
                {
                    Assert.Equal(route.Roads[r - 1].To, route.Roads[r].From);
                }
                Assert.InRange(line.Zip(line.Skip(1), (a, b) => a.DistanceTo(b)).Sum(), route.Left(route.Start) - 5f, route.Left(route.Start) + 5f);
            }
        }

        /// <summary>A race can be started from both sides of the freeway.</summary>
        [Fact]
        public void RaceSpotsAreReachedInBothDirections()
        {
            int sides = 0;
            for (int s = 0; s < GpsMap.Spots.Count; s++)
            {
                var goal = new GpsGoal { Id = s, Place = GpsMap.Spots.Place(s), Freeway = true };
                List<StreetPlace> near = GpsMap.Game.Near(goal.Place, 40f).Where(p => p.Arc.Highway && !p.Arc.LaneChange && p.Along > 20f).ToList();
                sides += near.Count;
                Assert.All(near, p => Assert.InRange(StreetSearch.Find(GpsMap.Game, p.Arc.PointAt(p.Along - 15f), p.Way, new[] { goal }).Left(0f), 0f, p.Along + 40f));
            }
            Assert.InRange(sides, GpsMap.Spots.Count * 3 / 2, GpsMap.Spots.Count * 4);
        }

        [Fact]
        public void APlaceBehindIsReachedByTurningAroundOnlyOnAShortWay()
        {
            StreetMap map = GpsMap.Of(new[] { Vector3.Zero, new Vector3(0f, 1000f, 0f), new Vector3(100f, 1000f, 0f), new Vector3(100f, 0f, 0f) },
                (0, 1, StreetKind.Street, 30f), (1, 2, StreetKind.Street, 30f), (2, 3, StreetKind.Street, 30f), (3, 0, StreetKind.Street, 30f));
            StreetRoute route = StreetSearch.Find(map, new Vector3(0f, 400f, 0f), GpsMap.North, new[] { GpsMap.At(new Vector3(0f, 200f, 0f)) });
            Assert.Equal(TurnKind.UTurn, route.Turns(route.Start, 5)[0].Kind);
            Assert.Equal(0f, route.Turns(route.Start, 5)[0].Distance);
            // Around the block, back to the same road.
            map = GpsMap.Of(new[] { Vector3.Zero, new Vector3(0f, 300f, 0f), new Vector3(100f, 300f, 0f), new Vector3(100f, 0f, 0f) },
                (0, 1, StreetKind.Street, -30f), (1, 2, StreetKind.Street, -30f), (2, 3, StreetKind.Street, -30f), (3, 0, StreetKind.Street, -30f));
            route = StreetSearch.Find(map, new Vector3(0f, 200f, 0f), GpsMap.North, new[] { GpsMap.At(new Vector3(0f, 100f, 0f)) });
            Assert.Equal(5, route.Roads.Count);
            Assert.Equal(700f, route.Left(route.Start), 0);
        }

        [Fact]
        public void NoWayWithNoRoadsOrGoals()
        {
            Assert.Null(StreetSearch.Find(new StreetMap(), Vector3.Zero, GpsMap.North, new[] { GpsMap.At(Vector3.Zero) }));
            Assert.Null(StreetSearch.Find(GpsMap.Game, new Vector3(20000f, 20000f, 0f), GpsMap.North, GpsMap.AllStations()));
            Assert.Null(StreetSearch.Find(GpsMap.Game, GpsMap.Starts(1).First().Position, GpsMap.North, Array.Empty<GpsGoal>()));
        }

        [Fact]
        public void IsFastEnough()
        {
            var starts = GpsMap.Starts(300).ToList();
            GpsGoal far = GpsMap.At(GpsMap.Stations.Node(0));
            StreetSearch.Find(GpsMap.Game, starts[0].Position, starts[0].Way, new[] { far });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            starts.ForEach(s => StreetSearch.Find(GpsMap.Game, s.Position, s.Way, new[] { far }));
            Assert.InRange(watch.Elapsed.TotalMilliseconds / starts.Count, 0.0, 60.0);
        }
    }

    public class GpsTurnTests
    {
        static readonly Vector3 Middle = new Vector3(0f, 500f, 0f);

        /// <summary>From the south to the middle, and on to a place, with other roads from there.</summary>
        static List<GpsTurn> Turns(Vector3 to, StreetKind kind, params (Vector3 To, StreetKind Kind)[] others)
        {
            var places = new List<Vector3> { Vector3.Zero, Middle, Middle + to };
            places.AddRange(others.Select(o => Middle + o.To));
            var roads = new List<(int, int, StreetKind, float)> { (0, 1, StreetKind.Street, 30f), (1, 2, kind, 30f) };
            roads.AddRange(others.Select((o, i) => (1, i + 3, o.Kind, 30f)));
            StreetRoute route = StreetSearch.Find(GpsMap.Of(places.ToArray(), roads.ToArray()), new Vector3(0f, 100f, 0f), GpsMap.North, new[] { GpsMap.At(places[2]) });
            return route.Turns(route.Start, 9);
        }

        [Theory]
        [InlineData(400f, 0f, TurnKind.Right)]
        [InlineData(-400f, 50f, TurnKind.Left)]
        [InlineData(300f, -300f, TurnKind.SharpRight)]
        [InlineData(-300f, -300f, TurnKind.SharpLeft)]
        public void TellsTurns(float x, float y, object kind)
        {
            GpsTurn turn = Assert.Single(Turns(new Vector3(x, y, 0f), StreetKind.Street, (new Vector3(0f, 400f, 0f), StreetKind.Street)));
            Assert.Equal((TurnKind)kind, turn.Kind);
            Assert.Equal(400f, turn.Distance, 1);
            Assert.Equal(2u, turn.Street);
        }

        [Fact]
        public void SaysNothingStraightOnAcrossAStreetOrInACurve()
        {
            Assert.Empty(Turns(new Vector3(0f, 400f, 0f), StreetKind.Street, (new Vector3(400f, 0f, 0f), StreetKind.Street), (new Vector3(-400f, 0f, 0f), StreetKind.Street)));
            Assert.Empty(Turns(new Vector3(400f, 0f, 0f), StreetKind.Street));
        }

        [Theory]
        [InlineData(StreetKind.Freeway, StreetKind.Freeway, TurnKind.KeepLeft)]
        [InlineData(StreetKind.Ramp, StreetKind.Freeway, TurnKind.KeepLeft)]
        [InlineData(StreetKind.Freeway, StreetKind.Ramp, null)]
        public void TellsTheSideAtForksUnlessItGoesOnAlongTheFreeway(object own, object other, object kind)
        {
            List<GpsTurn> turns = Turns(new Vector3(-60f, 600f, 0f), (StreetKind)own, (new Vector3(60f, 600f, 0f), (StreetKind)other));
            Assert.Equal(kind == null ? Array.Empty<TurnKind>() : new[] { (TurnKind)kind }, turns.Select(t => t.Kind));
            Assert.All(turns, t => Assert.True(t.IsFork));
        }

        /// <summary>A left turn over a street with a median: two junctions 15 m apart.</summary>
        [Fact]
        public void JunctionsOfAWideStreetAreOne()
        {
            Vector3[] places = { Vector3.Zero, new Vector3(0f, 500f, 0f), new Vector3(0f, 515f, 0f), new Vector3(-400f, 515f, 0f), new Vector3(400f, 500f, 0f), new Vector3(0f, 900f, 0f), new Vector3(400f, 515f, 0f) };
            StreetMap map = GpsMap.Of(places, (0, 1, StreetKind.Street, 30f), (1, 2, StreetKind.Street, 30f), (2, 3, StreetKind.Main, 30f), (1, 4, StreetKind.Main, 30f), (2, 5, StreetKind.Street, 30f), (6, 2, StreetKind.Main, -30f));
            StreetRoute route = StreetSearch.Find(map, new Vector3(0f, 100f, 0f), GpsMap.North, new[] { GpsMap.At(places[3]) });
            GpsTurn turn = Assert.Single(route.Turns(route.Start, 9));
            Assert.Equal((TurnKind.Left, 3u), (turn.Kind, turn.Street));
        }

        /// <summary>On the game's map, turns are in order, and few enough to read.</summary>
        [Fact]
        public void TurnsOnTheGamesMapAreFew()
        {
            var perKm = new List<float>();
            foreach ((Vector3 at, Vector3 way) in GpsMap.Starts(150))
            {
                StreetRoute route = StreetSearch.Find(GpsMap.Game, at, way, new[] { GpsMap.At(GpsMap.Stations.Node(9)) });
                List<GpsTurn> turns = route.Turns(route.Start, 200);
                Assert.Equal(turns.OrderBy(t => t.Distance).Select(t => t.Distance), turns.Select(t => t.Distance));
                Assert.All(turns, t => Assert.InRange(t.Distance, 0f, route.Left(route.Start)));
                // What's left from a turn stays the same on the way to it.
                Assert.All(turns.Skip(1), t => Assert.Equal(route.Left(route.Start), t.Distance + t.Left, 0));
                Assert.Equal(turns.Skip(1).Select(t => t.Left), route.Turns(route.Start + 5f, 200).Where(t => turns.Skip(1).Any(u => u.Left == t.Left)).Select(t => t.Left));
                perKm.Add(turns.Count / Math.Max(1f, route.Left(route.Start) / 1000f));
            }
            Assert.InRange(perKm.Average(), 0.3f, 3f);
        }
    }

    public class GpsGuideTests
    {
        /// <summary>Follows a route at a speed, m/s, from its start; act can stop it.</summary>
        static int Drive(GpsGuide guide, StreetRoute route, IReadOnlyList<GpsGoal> goals, float speed, Func<float, bool> goesOn, ref int now)
        {
            const float Dt = 0.05f;
            int changes = 0;
            for (float at = route.Start; at < route.Start + route.Left(route.Start) && goesOn(at); at += speed * Dt)
            {
                now += 50;
                Vector3 place = route.PointAt(at), way = Flatland.Flat(route.PointAt(at + 3f) - route.PointAt(at - 3f));
                changes += guide.Update(now, Dt, GpsMap.Game, place, way, speed, goals) ? 1 : 0;
            }
            return changes;
        }

        [Fact]
        public void KeepsTheRouteWhileThePlayerFollowsIt()
        {
            List<GpsGoal> all = GpsMap.AllStations();
            foreach ((Vector3 at, Vector3 way) in GpsMap.Starts(1500))
            {
                var guide = new GpsGuide(false);
                int now = 1000;
                Assert.True(guide.Update(now, 0.05f, GpsMap.Game, at, way, 30f, all));
                StreetRoute route = guide.Route;
                Assert.Equal(0, Drive(guide, route, all, 40f, _ => true, ref now));
                Assert.Same(route, guide.Route);
                Assert.InRange(guide.Left, 0f, 5f);
            }
        }

        [Fact]
        public void FindsAnotherWayAfterAMissedTurn()
        {
            int missed = 0;
            foreach ((Vector3 at, Vector3 way) in GpsMap.Starts(700))
            {
                GpsGoal[] goal = { GpsMap.At(GpsMap.Stations.Node(9)) };
                var guide = new GpsGuide(false);
                int now = 1000;
                guide.Update(now, 0.05f, GpsMap.Game, at, way, 30f, goal);
                StreetRoute first = guide.Route;
                // The first junction with a long road that isn't on the route.
                int leaves = Enumerable.Range(1, first.Roads.Count - 1).FirstOrDefault(r => GpsMap.Game.Leaving(first.Roads[r].From).Any(a => Fits(a, first, r)));
                if (leaves == 0)
                {
                    continue;
                }
                StreetArc other = GpsMap.Game.Leaving(first.Roads[leaves].From).First(a => Fits(a, first, leaves));
                float until = first.Roads.Take(leaves).Sum(r => r.Length);
                Drive(guide, first, goal, 30f, a => a < until, ref now);
                for (float d = 0f; d < 200f; d += 1.5f)
                {
                    now += 50;
                    guide.Update(now, 0.05f, GpsMap.Game, other.PointAt(d), Flatland.Flat(other.PointAt(d + 3f) - other.PointAt(d - 3f)), 30f, goal);
                }
                missed++;
                Assert.NotSame(first, guide.Route);
                Assert.False(guide.Lost);
                Assert.InRange(guide.Line(500f)[0].DistanceTo(other.PointAt(198.5f)), 0f, 10f);
            }
            Assert.True(missed > 5, $"{missed}");
        }

        static bool Fits(StreetArc other, StreetRoute route, int r) =>
            other.Length > 260f && !other.LaneChange && other.Index != route.Roads[r - 1].Back && Math.Abs(StreetRoute.Angle(other.WayIn, route.Roads[r].WayIn)) > 50f && !route.Roads.Contains(other) && route.Roads.Take(r).Sum(a => a.Length) > route.Start;

        static GpsGoal Race(int spot) => new GpsGoal { Id = spot, Place = GpsMap.Spots.Place(spot), Freeway = true, Ahead = true };

        /// <summary>A finish going north by the coast: a race 23 s behind was picked over one 45 s ahead.</summary>
        [Fact]
        public void TurnsBackForARaceOnlyWithNoneAhead()
        {
            Vector3 at = new Vector3(-2995f, 1605f, 30f), way = Flatland.Flat(new Vector3(-15f, 41f, 0f));
            GpsGoal behind = Race(11), ahead = Race(9);
            GpsGoal[] all = { ahead, behind, Race(3), Race(8), Race(13) };
            GpsGoal Pick(params GpsGoal[] goals)
            {
                var guide = new GpsGuide(false);
                guide.Update(1000, 0.05f, GpsMap.Game, at, way, 40f, goals);
                Assert.Equal(guide.Route.Goal.Id == behind.Id, guide.Route.HasTurnAround);
                return guide.Route.Goal;
            }
            Assert.Equal(ahead.Id, Pick(all).Id);
            Assert.Equal(behind.Id, Pick(behind).Id);
            // Stations are still the soonest ones.
            Assert.Equal(behind.Id, Pick(all.Select(g => new GpsGoal { Id = g.Id, Place = g.Place, Freeway = true }).ToArray()).Id);
        }

        /// <summary>On all freeways, with 5 races on.</summary>
        [Fact]
        public void RacesAheadComeFirst()
        {
            var random = new Random(2);
            int turned = 0, needed = 0, all = 0;
            foreach ((Vector3 at, Vector3 way) in GpsMap.Starts(9, a => a.Highway && !a.LaneChange))
            {
                GpsGoal[] goals = Enumerable.Range(0, GpsMap.Spots.Count).OrderBy(i => random.Next()).Take(5).Select(Race).ToArray();
                StreetRoute best = StreetSearch.Best(GpsMap.Game, at, way, goals, -1, 0f);
                all++;
                if (best.HasTurnAround)
                {
                    turned++;
                    // Without that, each of the others is over 2 minutes longer, turns around, too, or is behind.
                    needed += goals.Where(g => g.Id != best.Goal.Id).Select(g => StreetSearch.Find(GpsMap.Game, at, way, new[] { g }, around: 132f))
                        .All(r => r.HasTurnAround || r.TimeLeft(r.Start) > best.TimeLeft(best.Start) + 119f || Vector3.Dot(way, Flatland.Flat(r.Goal.Place - at)) < -0.49f) ? 1 : 0;
                }
            }
            Assert.Equal(turned, needed);
            Assert.True(turned < all / 6, $"{turned} of {all}");
        }

        /// <summary>Halfway between two goals, the first one stays until the other is much closer.</summary>
        [Fact]
        public void DoesntSwitchBetweenGoalsAboutAsFar()
        {
            Vector3[] places = { Vector3.Zero, new Vector3(0f, 4000f, 0f) };
            StreetMap map = GpsMap.Of(places, (0, 1, StreetKind.Street, 40f));
            GpsGoal[] goals = { GpsMap.At(places[0], 1), GpsMap.At(places[1], 2) };
            var guide = new GpsGuide(false);
            guide.Update(1000, 0.05f, map, new Vector3(0f, 2300f, 0f), GpsMap.North, 0f, goals);
            Assert.Equal(2, guide.Route.Goal.Id);
            guide.Update(5000, 0.05f, map, new Vector3(0f, 1950f, 0f), -GpsMap.North, 0f, goals);
            Assert.Equal(2, guide.Route.Goal.Id);
            guide.Update(9000, 0.05f, map, new Vector3(0f, 500f, 0f), -GpsMap.North, 0f, goals);
            guide.Update(13000, 0.05f, map, new Vector3(0f, 500f, 0f), -GpsMap.North, 0f, goals);
            Assert.Equal(1, guide.Route.Goal.Id);
        }

        /// <summary>A road to the north with the goal at its end, and a player 400 m beside it who drives there and on along it.</summary>
        [Fact]
        public void OffTheRoadsItLeadsToTheNearestOne()
        {
            StreetMap map = GpsMap.Of(new[] { Vector3.Zero, new Vector3(0f, 3000f, 0f) }, (0, 1, StreetKind.Street, 30f));
            GpsGoal[] goal = { GpsMap.At(new Vector3(0f, 3000f, 0f)) };
            var guide = new GpsGuide(false);
            int now = 1000;
            Vector3 west = new Vector3(-1f, 0f, 0f);
            void Go(Vector3 at, Vector3 way) => guide.Update(now += 100, 0.1f, map, at, way, 20f, goal);
            for (float x = 400f; x > 50f; x -= 2f)
            {
                Go(new Vector3(x, 1000f, 30f), west);
                Assert.Equal(new Vector3(0f, 1000f, 0f), guide.Join);
                Assert.False(guide.Lost);
                Assert.Empty(guide.Turns(5));
            }
            for (float x = 44f; x > 0f; x -= 2f)
            {
                Go(new Vector3(x, 1000f, 0f), west);
            }
            Assert.Null(guide.Join);
            for (float y = 1000f; y < 1300f; y += 2f)
            {
                Go(new Vector3(0f, y, 0f), GpsMap.North);
            }
            Assert.Null(guide.Join);
            Assert.InRange(guide.Left, 1700f, 1710f);
            // Off it for a moment, then for good.
            Go(new Vector3(80f, 1300f, 0f), GpsMap.North);
            Assert.Null(guide.Join);
            for (int i = 0; i < 30; i++)
            {
                Go(new Vector3(80f, 1300f, 0f), GpsMap.North);
            }
            Assert.Equal(new Vector3(0f, 1300f, 0f), guide.Join);
        }

        /// <summary>The arrow went from one half of the way to the other in each frame.</summary>
        [Fact]
        public void AWayBackAlongTheSameRoadHasOneTurnAtATime()
        {
            // North to a dead end, back south, and east.
            Vector3[] places = { Vector3.Zero, new Vector3(0f, 600f, 0f), new Vector3(800f, 0f, 0f) };
            StreetMap map = GpsMap.Of(places, (0, 1, StreetKind.Street, 20f), (0, 2, StreetKind.Street, 20f));
            StreetArc[] roads = { map.Arcs.First(a => a.From == 0 && a.To == 1), map.Arcs.First(a => a.From == 1 && a.To == 0), map.Arcs.First(a => a.From == 0 && a.To == 2) };
            var route = new StreetRoute(map, roads, 100f, 700f, GpsMap.At(places[2]), false, 0f);
            float at = route.Start;
            var random = new Random(1);
            for (float y = 100f; y < 560f; y += 0.5f)
            {
                at = route.Follow(new Vector3((float)random.NextDouble() * 6f - 3f, y, 0f), at, GpsMap.North, out float off, out _);
                Assert.InRange(at, y - 1f, y + 1f);
                Assert.InRange(off, 0f, 3.1f);
            }
            at = 640f;
            for (float y = 560f; y > 50f; y -= 0.5f)
            {
                at = route.Follow(new Vector3((float)random.NextDouble() * 6f - 3f, y, 0f), at, -GpsMap.North, out _, out _);
                Assert.InRange(at, 1200f - y - 1f, 1200f - y + 1f);
            }
        }

        /// <summary>It said to turn around, and that it looked for another way, by turns.</summary>
        [Fact]
        public void SaysToTurnAroundUntilThePlayerDoes()
        {
            StreetMap map = GpsMap.Of(new[] { Vector3.Zero, new Vector3(0f, 6000f, 0f) }, (0, 1, StreetKind.Street, 30f));
            GpsGoal[] goal = { GpsMap.At(new Vector3(0f, 100f, 0f)) };
            var guide = new GpsGuide(false);
            var random = new Random(1);
            int now = 1000;
            float y = 1000f;
            void Go(Vector3 way, float speed)
            {
                y += way.Y * speed / 60f;
                guide.Update(now += 17, 1f / 60f, map, new Vector3((float)random.NextDouble() * 0.2f, y, 0f), way, speed, goal);
            }
            for (int i = 0; i < 1200; i++)
            {
                // Standing still at first.
                Go(GpsMap.North, i < 300 ? 0f : 40f);
                Assert.False(guide.Lost);
                Assert.Equal(TurnKind.UTurn, guide.Turns(3).Single().Kind);
            }
            for (int i = 0; i < 300; i++)
            {
                Go(-GpsMap.North, 20f);
                Assert.False(guide.Lost);
                Assert.Empty(guide.Turns(3));
            }
        }

        [Fact]
        public void EveryPlaceOnTheMapHasARoadToGetTo()
        {
            int off = 0;
            for (float x = -2500f; x <= 3000f; x += 500f)
            {
                for (float y = -2500f; y <= 6500f; y += 500f)
                {
                    var at = new Vector3(x, y, 60f);
                    StreetRoute route = StreetSearch.Find(GpsMap.Game, at, GpsMap.North, GpsMap.AllStations());
                    Assert.NotNull(route);
                    Assert.Equal(!StreetSearch.IsOnRoad(GpsMap.Game, at), route.Joins);
                    Assert.DoesNotContain(route.Turns(route.Start, 1), t => route.Joins && t.Kind == TurnKind.UTurn && t.Distance <= 0f);
                    off += route.Joins ? 1 : 0;
                }
            }
            Assert.True(off > 50, $"{off}");
        }

        [Fact]
        public void ANewGoalHasANewRouteAtOnce()
        {
            (Vector3 at, Vector3 way) = GpsMap.Starts(1).Skip(500).First();
            var guide = new GpsGuide(false);
            guide.Update(1000, 0.05f, GpsMap.Game, at, way, 0f, new[] { GpsMap.At(GpsMap.Stations.Node(3), 3) });
            Assert.Equal(3, guide.Route.Goal.Id);
            Assert.True(guide.Update(1050, 0.05f, GpsMap.Game, at, way, 0f, new[] { GpsMap.At(GpsMap.Stations.Node(5), 5) }));
            Assert.Equal(5, guide.Route.Goal.Id);
            Assert.False(guide.Update(1100, 0.05f, GpsMap.Game, at, way, 0f, Array.Empty<GpsGoal>()));
            Assert.Null(guide.Route);
            Assert.Empty(guide.Line(100f));
        }

        /// <summary>The game finds a waypoint's height only near the player.</summary>
        [Fact]
        public void TheHeightOfAWaypointDoesntMatter()
        {
            (Vector3 at, Vector3 way) = GpsMap.Starts(1).Skip(500).First();
            GpsGoal low = new GpsGoal { Place = Flatland.Flatten(GpsMap.Stations.Node(3)), Flat = true }, high = new GpsGoal { Place = low.Place + new Vector3(0f, 0f, 60f), Flat = true };
            var guide = new GpsGuide(false);
            Assert.True(guide.Update(1000, 0.05f, GpsMap.Game, at, way, 0f, new[] { low }));
            StreetRoute route = guide.Route;
            Assert.False(guide.Update(1050, 0.05f, GpsMap.Game, at, way, 0f, new[] { high }));
            Assert.Same(route, guide.Route);
        }

        [Fact]
        public void SearchesInTheBackground()
        {
            (Vector3 at, Vector3 way) = GpsMap.Starts(1).Skip(900).First();
            var guide = new GpsGuide();
            GpsGoal[] first = { GpsMap.At(GpsMap.Stations.Node(3), 3) }, second = { GpsMap.At(GpsMap.Stations.Node(5), 5) };
            Assert.False(guide.Update(1000, 0.01f, GpsMap.Game, at, way, 0f, first));
            // What was looked for before a change is left out.
            Assert.True(System.Threading.SpinWait.SpinUntil(() => guide.Update(1010, 0.01f, GpsMap.Game, at, way, 0f, second), 20000));
            Assert.Equal(5, guide.Route.Goal.Id);
        }
    }

    public class TurnKeeperTests
    {
        static GpsTurn Turn(float distance, float left) => new GpsTurn { Distance = distance, Left = left, Kind = TurnKind.KeepLeft };

        static GpsRow Row(float distance, float left) => new GpsRow { Distance = distance, Left = left, Kind = TurnKind.Left };

        [Fact]
        public void ATurnThatShowsStaysAsThePlayerBrakes()
        {
            var keeper = new TurnKeeper();
            Assert.Null(keeper.Next(Row(401f, 1000f), 400f));
            Assert.NotNull(keeper.Next(Row(399f, 1000f), 400f));
            Assert.NotNull(keeper.Next(Row(398f, 1000f), 250f));
            // The one after it has to get close first.
            Assert.Null(keeper.Next(Row(390f, 600f), 250f));
            Assert.Null(keeper.Next(null, 250f));
            Assert.Null(keeper.Next(Row(390f, 1000f), 250f));
        }

        [Fact]
        public void ARacesTurnsStayForAMomentOffItsRoute()
        {
            var keeper = new TurnKeeper();
            Assert.Empty(keeper.Keep(null, 1f));
            var found = new List<GpsTurn> { Turn(3f, 900f), Turn(200f, 703f) };
            Assert.Same(found, keeper.Keep(found, 1f));
            Assert.Equal(new[] { (1f, 900f), (198f, 703f) }, keeper.Keep(null, 2f).Select(t => (t.Distance, t.Left)));
            Assert.Equal(new[] { 196f }, keeper.Keep(null, 2f).Select(t => t.Distance));
            keeper.Forget();
            Assert.Empty(keeper.Keep(null, 2f));
        }
    }

    public class GpsChoiceTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static GpsNeeds Needs(float health = 1f, int stake = 0, bool waypoint = false, bool racing = false, bool canRepair = true, bool canCashOut = true, bool station = true, bool spot = true) =>
            new GpsNeeds { Health = health, Stake = stake, HasWaypoint = waypoint, Racing = racing, CanRepair = canRepair, CanCashOut = canCashOut, HasStation = station, HasSpot = spot };

        [Fact]
        public void PicksTheBestDestination()
        {
            GpsAim Pick(GpsNeeds needs) => new GpsChoice().Update(needs, Config);
            Assert.Equal(GpsAim.Race, Pick(Needs()));
            Assert.Equal(GpsAim.Repair, Pick(Needs(health: 0.3f)));
            Assert.Equal(GpsAim.Repair, Pick(Needs(health: 0.3f, stake: 50000)));
            Assert.Equal(GpsAim.CashOut, Pick(Needs(stake: 20000)));
            Assert.Equal(GpsAim.Race, Pick(Needs(stake: 19999)));
            Assert.Equal(GpsAim.Race, Pick(Needs(stake: 50000, canCashOut: false)));
            Assert.Equal(GpsAim.Race, Pick(Needs(health: 0.3f, canRepair: false)));
            Assert.Equal(GpsAim.Race, Pick(Needs(health: 0.3f, station: false)));
            Assert.Equal(GpsAim.Waypoint, Pick(Needs(health: 0.3f, waypoint: true)));
            Assert.Equal(GpsAim.Goal, Pick(Needs(health: 0.3f, waypoint: true, racing: true)));
            GpsNeeds duel = Needs(racing: true);
            duel.NoGoal = true;
            Assert.Equal(GpsAim.Forks, Pick(duel));
            Assert.Equal(GpsAim.None, Pick(Needs(spot: false)));
        }

        [Fact]
        public void ZeroIsForNever()
        {
            HeatConfig never = HeatSettings.From("[Gps]\nGasHealth = 0\nGasStake = 0\n");
            Assert.Equal(GpsAim.Race, new GpsChoice().Update(Needs(health: 0.01f, stake: 90000), never));
        }

        [Fact]
        public void LeadsOnlyWhereTheSettingAllows()
        {
            GpsAim Pick(string use, GpsNeeds needs) => new GpsChoice().Update(needs, HeatSettings.From("[Gps]\nMode = " + use + "\n"));
            GpsNeeds free = Needs(health: 0.3f, stake: 50000), waypoint = Needs(waypoint: true), racing = Needs(health: 0.3f, racing: true);
            Assert.Equal(new[] { GpsAim.Repair, GpsAim.Waypoint, GpsAim.Goal }, new[] { Pick("Auto", free), Pick("Auto", waypoint), Pick("Auto", racing) });
            Assert.Equal(new[] { GpsAim.Race, GpsAim.Waypoint, GpsAim.Goal }, new[] { Pick("Races", free), Pick("Races", waypoint), Pick("Races", racing) });
            Assert.Equal(new[] { GpsAim.None, GpsAim.None, GpsAim.Goal }, new[] { Pick("InRace", free), Pick("InRace", waypoint), Pick("InRace", racing) });
            Assert.Equal(new[] { GpsAim.None, GpsAim.Waypoint, GpsAim.Goal }, new[] { Pick("InRaceWaypoint", free), Pick("InRaceWaypoint", waypoint), Pick("InRaceWaypoint", racing) });
            Assert.Equal(new[] { GpsAim.None, GpsAim.None, GpsAim.None }, new[] { Pick("Off", free), Pick("Off", waypoint), Pick("Off", racing) });
        }

        [Theory]
        [InlineData("Races")]
        [InlineData("InRace")]
        [InlineData("InRaceWaypoint")]
        public void TheKeyLeadsPastTheSetting(string use)
        {
            HeatConfig config = HeatSettings.From("[Gps]\nMode = " + use + "\n");
            var choice = new GpsChoice();
            choice.Next(true);
            Assert.Equal(GpsAim.Race, choice.Update(Needs(), config));
            choice.Next(true);
            Assert.Equal(GpsAim.Station, choice.Update(Needs(), config));
            choice.Next(true);
            Assert.Equal(GpsAim.Waypoint, choice.Update(Needs(waypoint: true), config));
        }

        [Fact]
        public void LeadsOnlyToARepairThatStationsMake()
        {
            HeatConfig config = HeatSettings.From("[Gps]\nGasHealth = 100\n[Stations]\nRepairUnder = 95\n");
            Assert.Equal(new[] { GpsAim.Race, GpsAim.Repair }, new[] { 0.96f, 0.94f }.Select(h => new GpsChoice().Update(Needs(health: h), config)));
        }

        [Fact]
        public void StaysWithARepairNearTheLimit()
        {
            var choice = new GpsChoice();
            Assert.Equal(GpsAim.Race, choice.Update(Needs(health: 0.45f), Config));
            Assert.Equal(GpsAim.Repair, choice.Update(Needs(health: 0.39f), Config));
            Assert.Equal(GpsAim.Repair, choice.Update(Needs(health: 0.45f), Config));
            Assert.Equal(GpsAim.Race, choice.Update(Needs(), Config));
        }

        /// <summary>Outside a run, there are no stations or race spots to go to.</summary>
        [Theory]
        [InlineData("Auto")]
        [InlineData("Races")]
        [InlineData("InRaceWaypoint")]
        public void OutsideARunItLeadsToTheWaypointOnly(string use)
        {
            HeatConfig config = HeatSettings.From("[Gps]\nMode = " + use + "\n");
            var choice = new GpsChoice();
            GpsNeeds waypoint = Needs(waypoint: true, station: false, spot: false), none = Needs(health: 0.1f, station: false, spot: false);
            Assert.Equal(new[] { GpsAim.Waypoint, GpsAim.None }, new[] { choice.Update(waypoint, config), choice.Update(none, config) });
            Assert.Equal(GpsMode.Off, choice.Toggle());
            Assert.Equal(GpsAim.None, choice.Update(waypoint, config));
            Assert.Equal(GpsMode.Auto, choice.Toggle());
            Assert.Equal(GpsAim.Waypoint, choice.Update(waypoint, config));
        }

        [Fact]
        public void TheKeyGoesThroughTheModes()
        {
            var choice = new GpsChoice();
            Assert.Equal(new[] { GpsMode.Race, GpsMode.Gas, GpsMode.Waypoint, GpsMode.Off, GpsMode.Auto }, Enumerable.Range(0, 5).Select(i => choice.Next(true)).ToArray());
            Assert.Equal(new[] { GpsMode.Race, GpsMode.Gas, GpsMode.Off, GpsMode.Auto }, Enumerable.Range(0, 4).Select(i => choice.Next(false)).ToArray());
            choice.Next(true);
            Assert.Equal(GpsAim.Race, choice.Update(Needs(health: 0.1f), Config));
            choice.Next(true);
            Assert.Equal(GpsAim.Station, choice.Update(Needs(), Config));
            choice.Next(true);
            Assert.Equal(GpsAim.Waypoint, choice.Update(Needs(waypoint: true), Config));
            // Back to Auto once the waypoint is gone.
            Assert.Equal(GpsAim.Race, choice.Update(Needs(), Config));
            Assert.Equal(GpsMode.Auto, choice.Mode);
        }
    }
}
