using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class MapViewTests
    {
        const float Radius = 112f, Range = 300f;

        static MapView View(Vector3 middle, float heading) => new MapView(middle, heading, Radius, Range);

        [Theory]
        // North up: east is to the right.
        [InlineData(0f, 100f, 0f, 1f, 0f)]
        [InlineData(0f, 0f, 100f, 0f, -1f)]
        // Facing west: west is up, and north to the right.
        [InlineData(90f, -100f, 0f, 0f, -1f)]
        [InlineData(90f, 0f, 100f, 1f, 0f)]
        // Facing east.
        [InlineData(-90f, 100f, 0f, 0f, -1f)]
        public void TurnsWithTheView(float heading, float east, float north, float x, float y)
        {
            (float atX, float atY) = View(new Vector3(500f, 800f, 30f), heading).At(new Vector3(500f + east, 800f + north, 0f));
            float scale = Radius / Range * 100f;
            Assert.Equal(x * scale, atX, 3);
            Assert.Equal(y * scale, atY, 3);
        }

        [Fact]
        public void ArrowsPointWhereTheyGo()
        {
            Assert.Equal(0f, View(Vector3.Zero, 37f).TurnOf(37f), 3);
            // North up, and going west: to the left.
            Assert.Equal(-90f, View(Vector3.Zero, 0f).TurnOf(90f), 3);
            Assert.Equal(20f, View(Vector3.Zero, 370f).TurnOf(-10f), 3);
        }

        [Fact]
        public void ColumnsCoverTheCircleAndHideUnderTheRing()
        {
            float band = Radius * MapTiles.RingBand, last = 0f;
            var columns = MapView.Columns(Radius, band).ToList();
            foreach ((float from, float to, float high) in columns)
            {
                Assert.Equal(last, from, 3);
                Assert.True(high * high + from * from >= Radius * Radius - 0.5f);
                Assert.InRange(Math.Sqrt(high * high + to * to), 0.0, Radius + band + 0.01);
                last = to;
            }
            Assert.InRange(last, Radius - 0.51f, Radius);
            Assert.InRange(columns.Count, 5, 9);
        }

        [Theory]
        [InlineData(-300f, -900f, 0f)]
        [InlineData(1200f, 2500f, 63f)]
        // At corners of tiles, and off the map.
        [InlineData(396f, 4004f, 128f)]
        [InlineData(390f, -92f, 211f)]
        [InlineData(-3600f, 8000f, 300f)]
        public void TilesShowEveryPlaceWhereItIs(float x, float y, float heading)
        {
            var middle = new Vector3(x, y, 0f);
            MapView view = View(middle, heading);
            List<MapPiece> pieces = view.Tiles();
            Assert.InRange(pieces.Count, 1, 52);
            var random = new Random(4);
            for (int i = 0; i < 400; i++)
            {
                double angle = random.NextDouble() * Math.PI * 2.0, far = Math.Sqrt(random.NextDouble()) * (Range - 2f);
                Vector3 place = middle + new Vector3((float)(Math.Cos(angle) * far), (float)(Math.Sin(angle) * far), 0f);
                float column = (place.X - MapTiles.West) / MapTiles.Side, row = (MapTiles.North - place.Y) / MapTiles.Side;
                if (column < 0f || row < 0f || column >= MapTiles.Columns || row >= MapTiles.Rows)
                {
                    continue;
                }
                (float atX, float atY) = view.At(place);
                var shown = new List<(string Tile, float U, float V)>();
                foreach (MapPiece p in pieces)
                {
                    // Turned back to the texture's own directions.
                    double turn = p.Turn * Math.PI / 180.0;
                    float dx = atX - p.X, dy = atY - p.Y, across = (float)(dx * Math.Cos(turn) + dy * Math.Sin(turn)), down = (float)(-dx * Math.Sin(turn) + dy * Math.Cos(turn));
                    if (Math.Abs(across) <= p.Width / 2f && Math.Abs(down) <= p.Height / 2f)
                    {
                        shown.Add((p.Texture, p.U1 + (across / p.Width + 0.5f) * (p.U2 - p.U1), p.V1 + (down / p.Height + 0.5f) * (p.V2 - p.V1)));
                    }
                }
                (string tile, float u, float v) = Assert.Single(shown);
                Assert.Equal(MapTiles.NameOf((int)column, (int)row), tile);
                // Within 1 m.
                Assert.Equal(column - (int)column, u, 3);
                Assert.Equal(row - (int)row, v, 3);
            }
        }

        [Fact]
        public void LinesEndAtTheEdge()
        {
            MapView view = View(Vector3.Zero, 0f);
            List<MapPiece> line = view.Line(new[] { new Vector3(-1000f, 0f, 0f), new Vector3(0f, 0f, 0f), new Vector3(0f, 1000f, 0f), new Vector3(900f, 1000f, 0f) }, 7f, "line", "dot");
            Assert.Equal(new[] { "dot", "line", "line" }, line.Select(p => p.Texture));
            Assert.Equal(new[] { Radius, Radius }, line.Where(p => p.Texture == "line").Select(p => (float)Math.Round(p.Width, 2)));
            Assert.Equal(new[] { (-Radius / 2f, 0f), (0f, -Radius / 2f) }, line.Where(p => p.Texture == "line").Select(p => ((float)Math.Round(p.X, 2) + 0f, (float)Math.Round(p.Y, 2) + 0f)));
            Assert.Equal(-90f, line[2].Turn, 2);
            Assert.Empty(view.Line(new[] { new Vector3(-1000f, 500f, 0f), new Vector3(1000f, 500f, 0f) }, 7f, "line", "dot"));
            Assert.Empty(view.Line(Array.Empty<Vector3>(), 7f, "line", "dot"));
        }

        [Fact]
        public void FarPlacesAreOnTheEdge()
        {
            MapView view = View(Vector3.Zero, 0f);
            (float x, float y) = view.OnMap(new Vector3(3000f, 0f, 0f), out bool inside);
            Assert.False(inside);
            Assert.Equal((Radius, 0f), ((float)Math.Round(x, 2), (float)Math.Round(y, 2)));
            view.OnMap(new Vector3(100f, 100f, 0f), out inside);
            Assert.True(inside);
        }

        [Fact]
        public void TheSearchShowsWhereItsOnTheMap()
        {
            MapView view = View(Vector3.Zero, 0f);
            Assert.Empty(view.Circle("disc", new Vector3(2000f, 0f, 0f), 200f));
            List<MapPiece> whole = view.Circle("disc", Vector3.Zero, 100f);
            Assert.All(whole, p => Assert.True(p.U1 >= -0.001f && p.U2 <= 1.001f && p.V1 >= -0.001f && p.V2 <= 1.001f));
            float area = whole.Sum(p => p.Width * p.Height), side = 200f * Radius / Range;
            Assert.Equal(side * side, area, 0);
            Assert.NotEmpty(view.Circle("disc", new Vector3(350f, 0f, 0f), 200f));
        }

        [Fact]
        public void ShowsMoreAtSpeed()
        {
            var zoom = new MapZoom();
            Assert.Equal(200f, zoom.Update(0.1f, 0f, 200f, 450f));
            float after = zoom.Update(0.1f, 90f, 200f, 450f);
            Assert.InRange(after, 201f, 230f);
            for (int i = 0; i < 100; i++)
            {
                after = zoom.Update(0.1f, 90f, 200f, 450f);
            }
            Assert.InRange(after, 445f, 450f);
        }
    }

    public class MapWatchTests
    {
        /// <summary>Frames of 100 ms after the map is there.</summary>
        static List<string> Seen(int count, Func<int, (string HiddenBy, bool InMemory, bool Minimap)> frame)
        {
            var watch = new MapWatch();
            watch.Update(0, true, null, true, false, false, 0.1f, 0);
            return Enumerable.Range(1, count).Select(i =>
            {
                (string hiddenBy, bool inMemory, bool minimap) = frame(i);
                return watch.Update(i * 100, true, hiddenBy, inMemory, minimap, minimap, 0.1f, 200 + i % 5);
            }).Where(s => s != null).ToList();
        }

        [Fact]
        public void TellsHowLongTheLoadTook()
        {
            var watch = new MapWatch();
            Assert.Null(watch.Update(1000, false, null, false, false, false, 0.02f, 0));
            Assert.Null(watch.Update(1020, false, null, false, false, false, 0.25f, 0));
            Assert.Equal("round map loaded after 270 ms, 3 frames, longest 250 ms", watch.Update(1270, true, null, true, false, false, 0.02f, 0));
        }

        [Fact]
        public void SaysNothingWhileAllIsWell() => Assert.Empty(Seen(50, i => (null, true, false)));

        [Fact]
        public void DescribesSecondsWithSomethingWrong()
        {
            List<string> seen = Seen(40, i => i == 12 || i == 14 ? ("a fade", true, false) : i == 25 ? (null, false, false) : (null, true, i == 26));
            Assert.Equal(new[]
            {
                "round map: of 10 frames, HUD hidden in 2 by a fade, textures gone in 0, game's minimap back in 0, drawn in 0; longest frame 100 ms, up to 204 drawn",
                "round map: of 10 frames, HUD hidden in 0, textures gone in 1, game's minimap back in 1, drawn in 1; longest frame 100 ms, up to 204 drawn",
            }, seen);
        }
    }

    public class ScriptChangesTests
    {
        static Dictionary<int, string> Threads(params (int Id, string Name)[] threads) => threads.ToDictionary(t => t.Id, t => t.Name);

        /// <summary>At 100 ms, shop 7 stops, and launcher 9 and another shop start.</summary>
        static ScriptChanges Changed()
        {
            var changes = new ScriptChanges();
            changes.Update(0, Threads((1, "selector"), (7, "shop")));
            changes.Update(100, Threads((1, "selector"), (9, "launcher"), (8, "shop")));
            return changes;
        }

        [Fact]
        public void TellsScriptsThatStartedAndStopped() =>
            Assert.Equal("shop 7 stopped 50 ms ago, shop 8 started 50 ms ago, launcher 9 started 50 ms ago", Changed().Describe(150));

        [Fact]
        public void LeavesOutScriptsAlreadyRunningAtTheStart()
        {
            var changes = new ScriptChanges();
            changes.Update(0, Threads((1, "selector")));
            Assert.Equal("none", changes.Describe(0));
        }

        [Fact]
        public void ForgetsOldChanges()
        {
            ScriptChanges changes = Changed();
            changes.Update(350, Threads((1, "selector"), (9, "launcher"), (8, "shop")));
            Assert.Equal("shop 7 stopped 250 ms ago, shop 8 started 250 ms ago, launcher 9 started 250 ms ago", changes.Describe(350));
            changes.Update(351, Threads((1, "selector"), (9, "launcher")));
            Assert.Equal("shop 8 stopped 0 ms ago", changes.Describe(351));
        }

        [Fact]
        public void StartsAgainForANewRun()
        {
            ScriptChanges changes = Changed();
            changes.Reset();
            changes.Update(200, Threads((3, "shop")));
            Assert.Equal("none", changes.Describe(200));
        }
    }

    public class ScriptWatchTests
    {
        /// <summary>10 s of 100 ms frames, with the minimap back in frames 32 and 57, where launcher runs, and selector always.</summary>
        static ScriptWatch Watched(Action onList = null)
        {
            var watch = new ScriptWatch();
            for (int i = 0; i < 100; i++)
            {
                bool back = i == 32 || i == 57;
                watch.Update(i * 100, back, () =>
                {
                    onList?.Invoke();
                    return back ? new[] { "selector", "launcher", "launcher" } : i < 50 ? new[] { "selector", "shop" } : new[] { "selector" };
                });
            }
            return watch;
        }

        [Fact]
        public void ComparesScriptsWithTheMinimapBackToTheRest() =>
            Assert.Equal("game's minimap back in 2 frames; scripts running then/otherwise, % of 2 and 10 samples: launcher 100/0, selector 100/100", Watched().Describe());

        [Fact]
        public void ListsScriptsOnceASecondAndWithTheMinimapBack()
        {
            int lists = 0;
            Watched(() => lists++);
            Assert.Equal(12, lists);
        }

        [Fact]
        public void SaysNothingWithTheMinimapNeverBack()
        {
            var watch = new ScriptWatch();
            watch.Update(0, false, () => new[] { "selector" });
            Assert.Null(watch.Describe());
        }

        [Fact]
        public void StartsAgainForANewRun()
        {
            ScriptWatch watch = Watched();
            watch.Reset();
            Assert.Null(watch.Describe());
            watch.Update(0, true, () => new[] { "selector" });
            Assert.Equal("game's minimap back in 1 frames; scripts running then/otherwise, % of 1 and 0 samples: selector 100/0", watch.Describe());
        }
    }
}
