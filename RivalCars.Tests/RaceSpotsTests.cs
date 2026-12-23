using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class RaceSpotsTests
    {
        static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
        static readonly RoadMap Map = RoadMap.Load(Path.Combine(Folder, "roadmap.csv"), new HumanRoads());
        static readonly Vector3 Far = new Vector3(20000f, 20000f, 0f);

        static RaceSpots Shipped() => RaceSpots.Load(Path.Combine(Folder, "race_spots.csv"));

        static IEnumerable<Vector3> Ways() => Enumerable.Range(0, 16).Select(i => new Vector3((float)Math.Cos(i * Math.PI / 8), (float)Math.Sin(i * Math.PI / 8), 0f));

        [Fact]
        public void ShippedPlacesHaveARaceEachWay()
        {
            RaceSpots spots = Shipped();
            Assert.Equal(15, spots.Count);
            HeatConfig config = HeatSettings.From("");
            for (int i = 0; i < spots.Count; i++)
            {
                Vector3 at = spots.Place(i);
                // Directions of the freeways there, by the roads found for each way.
                var found = new List<RoadNode>();
                foreach (Vector3 way in Ways())
                {
                    if (Map.Find(at, way, 30f, out MapRoad road, out float along) && road.Highway)
                    {
                        found.Add(Map.NodeAhead(road, along, 0f));
                    }
                }
                Assert.True(found.Any(a => found.Any(b => Vector3.Dot(a.Direction, b.Direction) < -0.8f)), "one way at " + (i + 1));
                foreach (RoadNode node in found)
                {
                    for (int seed = 0; seed < 20; seed++)
                    {
                        RaceRoute route = RaceRoute.Make(Map, node.Position, node.Direction, config.RaceLongest, new Random(seed));
                        Assert.True(route?.Length >= config.RaceLongest - 1f, $"at {i + 1}, {node.Position.X:0}, {node.Position.Y:0}: {route?.Length ?? 0f:0} m");
                    }
                }
            }
        }

        [Fact]
        public void AFewAreActiveAndApart()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                RaceSpots spots = Shipped();
                Assert.True(spots.Update(0.1f, Vector3.Zero, 5, 180f, -1, new Random(seed)));
                Assert.Equal(5, spots.Active.Distinct().Count());
                Assert.False(spots.Update(0.1f, Vector3.Zero, 5, 180f, -1, new Random(seed)));
                float apart = spots.Active.SelectMany(a => spots.Active.Where(b => b != a).Select(b => Vector3.Distance2D(spots.Place(a), spots.Place(b)))).Min();
                Assert.True(apart > 1000f, "seed " + seed + ": " + apart);
            }
        }

        [Fact]
        public void OneMovesOnceInAWhile()
        {
            RaceSpots spots = Shipped();
            var random = new Random(1);
            spots.Update(0.1f, Far, 5, 180f, -1, random);
            var seen = new HashSet<int>(spots.Active);
            for (int move = 0; move < 40; move++)
            {
                int[] before = spots.Active.ToArray();
                Assert.False(spots.Update(100f, Far, 5, 180f, -1, random));
                Assert.True(spots.Update(100f, Far, 5, 180f, -1, random));
                Assert.Equal(before.Skip(1), spots.Active.Take(4));
                Assert.DoesNotContain(before[0], spots.Active);
                seen.UnionWith(spots.Active);
            }
            Assert.Equal(spots.Count, seen.Count);
            Assert.False(spots.Update(9999f, Far, 5, 0f, -1, random));
        }

        [Fact]
        public void TheOneByThePlayerStaysAndNoneAppearsClose()
        {
            var random = new Random(2);
            for (int i = 0; i < 100; i++)
            {
                RaceSpots spots = Shipped();
                spots.Update(0.1f, Far, 5, 180f, -1, random);
                int close = spots.Active[0], busy = spots.Active[1];
                Vector3 player = spots.Place(close) + new Vector3(300f, 0f, 0f);
                int[] before = spots.Active.ToArray();
                spots.Update(200f, player, 5, 180f, busy, random);
                Assert.Contains(close, spots.Active);
                Assert.Contains(busy, spots.Active);
                Assert.All(spots.Active.Except(before), a => Assert.True(Vector3.Distance2D(spots.Place(a), player) >= 1000f));
            }
        }

        [Fact]
        public void MovesAfterItsRace()
        {
            RaceSpots spots = Shipped();
            var random = new Random(3);
            spots.Update(0.1f, Far, 5, 180f, -1, random);
            int used = spots.Active[2];
            spots.Use(used);
            Assert.Equal(4, spots.Active.Count);
            Assert.True(spots.Update(0.1f, Far, 5, 180f, -1, random));
            Assert.Equal(5, spots.Active.Count);
            Assert.DoesNotContain(used, spots.Active);
        }

        [Fact]
        public void FindsTheOneAhead()
        {
            RaceSpots spots = Shipped();
            spots.Update(0.1f, Far, 5, 180f, -1, new Random(4));
            int spot = spots.Active[0];
            Vector3 place = spots.Place(spot), way = new Vector3(0f, 1f, 0f), before = place - way * 300f;
            Assert.Equal(spot, spots.Ahead(before, way, 350f));
            Assert.Equal(-1, spots.Ahead(before, way, 250f));
            Assert.Equal(-1, spots.Ahead(before, -way, 350f));
            Assert.Equal(-1, spots.Ahead(before + new Vector3(0f, 0f, 60f), way, 350f));
            Assert.False(spots.IsPassed(spot, before, way));
            Assert.True(spots.IsPassed(spot, place + way * 5f, way));
        }

        [Fact]
        public void NoneWithNoFileOrTurnedOff()
        {
            RaceSpots none = RaceSpots.Load(Path.Combine(Folder, "none.csv"));
            Assert.False(none.Update(1f, Far, 5, 180f, -1, new Random(1)));
            Assert.Equal(-1, none.Nearest(Far));
            Assert.Equal(-1, none.Ahead(Far, new Vector3(1f, 0f, 0f), 500f));
            RaceSpots off = Shipped();
            Assert.False(off.Update(1f, Far, 0, 180f, -1, new Random(1)));
            Assert.Empty(off.Active);
        }
    }
}
