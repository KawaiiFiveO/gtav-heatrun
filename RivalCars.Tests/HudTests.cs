using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    /// <summary>Keeps what the HUD draws, with no game.</summary>
    sealed class RecordingDraw : HudDraw
    {
        /// <summary>Middle and size, 0 to 1 across and down the screen.</summary>
        public struct Item
        {
            public string Name, Text;
            public float X, Y, Width, Height, U1, V1, U2, V2;
            public Color Color;
            public int Layer;
            /// <summary>To the right, deg.</summary>
            public float Turn;
        }

        public readonly List<Item> Items = new List<Item>();

        public RecordingDraw(HeatConfig config, Size screen, bool textured) => Begin(config, screen, textured);

        /// <summary>Textures of the round map, or the others.</summary>
        public int Counted(bool map) => Items.Count(i => i.Name.StartsWith("map_", StringComparison.Ordinal) == map);

        protected override void PutTexture(string name, float x, float y, float width, float height, float u1, float v1, float u2, float v2, Color color, int layer, string file, float turn) =>
            Items.Add(new Item { Name = name, X = x, Y = y, Width = width, Height = height, U1 = u1, V1 = v1, U2 = u2, V2 = v2, Color = color, Layer = layer, Turn = turn });

        protected override void PutRect(float x, float y, float width, float height, Color color) =>
            Items.Add(new Item { Name = "rect", X = x + width / 2f, Y = y + height / 2f, Width = width, Height = height, Color = color });

        protected override void PutText(string text, float x, float y, float size, Color color)
        {
            float width = GameWidth(text, size);
            Items.Add(new Item { Name = "text", Text = text, X = x + width / 2f, Y = y, Width = width, Height = size * 0.035f, Color = color, Layer = 1 });
        }

        protected override float GameWidth(string text, float size) => text.Length * size * 0.011f;
    }

    [Collection("HUD")]
    public class HudTests
    {
        static readonly Size Usual = new Size(2560, 1440);

        /// <summary>A run with a race, a chase, a roadblock, and all else that shows: with the player going the wrong way, or following a rival, whose gauge shows.</summary>
        static RecordingDraw Busy(Size screen, bool textured, string settings = "", bool follows = false)
        {
            HeatConfig config = HeatSettings.From("[Score]\nRace1 = 5135\nRace2 = 17140\n[Heat]\nHeatTakedown = 100\n" + settings);
            var heat = new HeatMeter(config);
            Enumerable.Range(0, 7).ToList().ForEach(i => heat.Takedown(false));
            var score = new RunScore(config, 20000);
            score.Race(1, false, 0);
            score.CashOut();
            score.Race(2, false, 0);
            var pursuit = new PursuitState();
            pursuit.Update(0.1f, true, 3f, 6f, 60f);
            var heli = new HeliShift();
            Enumerable.Range(0, 20).ToList().ForEach(i => heli.Update(1f, true, true, 45f, 120f, 0f));
            var messages = new MessageBar();
            messages.Add(1000, "Clean takedown", "+700", MessageKind.Points);
            messages.Add(1000, "Takedown x3", "+1,400", MessageKind.Points, "+30");
            messages.Add(1000, "Reinforcements arriving", "", MessageKind.Police);
            var draw = new RecordingDraw(config, screen, textured);
            var near = new RivalRow { Name = "Nelly", Car = "F40", Lead = 212f };
            IReadOnlyList<RivalRow> racing = RivalRow.Order(3400f, new[] { ("Sonoshee", "Trans Am 20000", 3486f, false), ("Mercer", "NSX", 3275f, false) });
            Show(draw, () =>
            {
                HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Shown(racing, new[] { near }, 4), true);
                HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, new Vector3(-800f, 3300f, 0f));
                HeatHud.DrawRace(config, 2, 3, 3400f, follows ? (float?)null : 4.2f);
                HeatHud.DrawWay(config, new Fork { Side = -1, Distance = 450f }, "ROADBLOCK, GAP ", true);
                HeatHud.DrawGps(config, Way(GpsAim.Goal, 3400f, Row(TurnKind.KeepLeft, 450f, "Los Santos Fwy"), Row(TurnKind.KeepRight, 1200f, "Olympic Fwy"), Row(TurnKind.Straight, 2900f, "Elysian Fields Fwy"), Row(TurnKind.KeepLeft, 3100f, "Del Perro Fwy")));
                HeatHud.DrawMark(config, 0.22f, 0.45f, 0.7f, 1f);
                HeatHud.DrawMark(config, 0.78f, 0.5f, 0.25f, 0.8f);
                HeatHud.DrawScore(config, BarOf(heat), score);
                if (draw.HasMap)
                {
                    DrawMap(config, true);
                }
                HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 3), 0.64f, 0.8f, draw.HasMap);
                HeatHud.DrawPursuit(config, pursuit, 6, heli, 0f);
                HeatHud.DrawArrows(config, new[] { Arrow("Sonoshee", 0.1f, 86f) }, true);
                if (follows)
                {
                    HeatHud.DrawPressure(config, Gauge(1f, 0.6f), 0, 0.4f, 0.4f, 0.45f, 1f);
                }
                HeatHud.DrawMessages(config, messages, 2000);
            });
            return draw;
        }

        /// <summary>Being busted by day, on foot no more, with one repair of many left.</summary>
        static RecordingDraw Caught(Size screen, bool textured)
        {
            HeatConfig config = HeatSettings.From("[Heat]\nHeatTakedown = 45\n");
            var heat = new HeatMeter(config);
            Enumerable.Range(0, 6).ToList().ForEach(i => heat.Takedown(false));
            var score = new RunScore(config, 0);
            score.Race(1, false, 2);
            var messages = new MessageBar();
            messages.Add(1000, "Repaired, cashed out", "32,526", MessageKind.Money);
            messages.Add(1000, "Race lost", "", MessageKind.Bad);
            var draw = new RecordingDraw(config, screen, textured);
            Show(draw, () =>
            {
                HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, null);
                HeatHud.DrawTurn(config, Row(TurnKind.Right, 180f, "Elgin Ave"), false);
                HeatHud.DrawGps(config, Way(GpsAim.Repair, 960f, Row(TurnKind.Right, 180f, "Elgin Ave"), Row(TurnKind.SharpLeft, 420f, "Hawick Ave"), Row(TurnKind.Left, 760f, "")));
                HeatHud.DrawScore(config, BarOf(heat), score);
                HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 0.22f, 1f);
                HeatHud.DrawPursuit(config, new PursuitState(), 3, new HeliShift(), 0.55f);
                HeatHud.DrawMessages(config, messages, 2000);
            });
            return draw;
        }

        /// <summary>To a destination, m away.</summary>
        static GpsView Way(GpsAim aim, float left, params GpsRow[] turns) =>
            new GpsView { Aim = aim, Left = left, Turns = turns.Select(t => new GpsRow { Kind = t.Kind, Distance = t.Distance, Left = left - t.Distance, Street = t.Street }).ToList() };

        static GpsRow Row(TurnKind kind, float distance, string street) => new GpsRow { Kind = kind, Distance = distance, Street = street };

        /// <summary>After an escape, with a race spot on the compass.</summary>
        static RecordingDraw Search()
        {
            HeatConfig config = HeatSettings.From("");
            var pursuit = new PursuitState();
            new[] { true, false, false }.ToList().ForEach(s => pursuit.Update(10f, s, 3f, 6f, 60f));
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () =>
            {
                HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, new Vector3(1200f, 900f, 0f), new Vector3(-300f, 1500f, 0f));
                HeatHud.DrawScore(config, BarOf(new HeatMeter(config)), new RunScore(config, 0));
                HeatHud.DrawWay(config, new Fork { Side = 1, Distance = 320f }, null, false);
                HeatHud.DrawGps(config, Way(GpsAim.Waypoint, 2300f, Row(TurnKind.KeepRight, 320f, "Vinewood Park Dr"), Row(TurnKind.UTurn, 1700f, "Mirror Park Blvd")));
                DrawMap(config, false);
                HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 0.9f, 1f, true);
                HeatHud.DrawPursuit(config, pursuit, 3, new HeliShift(), 0f);
            });
            return draw;
        }

        /// <summary>In another car, with the run car in view, on the compass, and at the map's edge.</summary>
        static RecordingDraw InOtherCar(Size screen, bool textured, string settings = "")
        {
            HeatConfig config = HeatSettings.From(settings);
            var messages = new MessageBar();
            messages.Add(1000, "Not your run car: no repairs or cashing out", "", MessageKind.Bad);
            var draw = new RecordingDraw(config, screen, textured);
            var parked = new Vector3(-60f, 140f, 0f);
            Show(draw, () =>
            {
                HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, null, null, parked);
                HeatHud.DrawRunCar(config, 0.6f, 0.45f, parked.Length());
                HeatHud.DrawScore(config, BarOf(new HeatMeter(config)), new RunScore(config, 0));
                if (draw.HasMap)
                {
                    var scene = new MapScene { Heading = 20f, View = 20f, Range = 100f, Street = "Elgin Ave", Area = "Hawick" };
                    scene.Marks.Add(new MapMark { Kind = MapMarkKind.Car, Place = parked, OnEdge = true });
                    MapHud.Show(config, scene);
                }
                HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 3), 0.8f, 1f, draw.HasMap);
                HeatHud.DrawPursuit(config, new PursuitState(), 0, new HeliShift(), 0f);
                HeatHud.DrawMessages(config, messages, 2000);
            });
            return draw;
        }

        [Fact]
        public void TheRunCarIsMarkedOverItOnTheMapAndOnTheCompass()
        {
            Assert.Equal(3, InOtherCar(Usual, true).Items.Count(i => i.Name == "icon_car"));
            string away = Compass.Distance(new Vector3(-60f, 140f, 0f).Length());
            string[] texts = InOtherCar(Usual, false).Items.Select(i => i.Text).ToArray();
            Assert.Contains(away, texts);
            Assert.Contains("RUN CAR " + away, texts);
        }

        static readonly RoadMap Roads = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>The round map on a freeway through the city, with a race on, or police searching.</summary>
        static void DrawMap(HeatConfig config, bool racing)
        {
            Assert.True(Roads.Find(new Vector3(-400f, -500f, 25f), new Vector3(1f, 0f, 0f), 80f, out MapRoad road, out float along) || Roads.Find(new Vector3(-400f, -500f, 25f), new Vector3(-1f, 0f, 0f), 80f, out road, out along));
            RoadNode at = Roads.NodeAhead(road, along, 0f);
            float heading = (float)(Math.Atan2(-at.Direction.X, at.Direction.Y) * 180.0 / Math.PI);
            var scene = new MapScene { Player = at.Position, Heading = heading, View = heading - 4f, Range = racing ? 420f : 260f, Flash = true, State = racing ? Pursuit.Chase : Pursuit.Searching, Street = racing ? "Del Perro Fwy" : "Vinewood Blvd", Area = racing ? "Little Seoul" : "Downtown Vinewood" };
            Vector3 Ahead(float distance, float side = 0f) => Roads.NodeAhead(road, along, distance).Beside(side);
            if (racing)
            {
                scene.Way = RaceRoute.Make(Roads, at.Position, at.Direction, 5000f, new Random(5)).Line(250);
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Goal, Place = scene.Way[scene.Way.Count - 1], OnEdge = true });
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Rival, Place = Ahead(130f), Heading = heading });
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Rival, Place = Ahead(230f), Heading = heading });
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Roadblock, Place = Ahead(700f), OnEdge = true });
                scene.Marks.AddRange(new[] { -90f, -140f, -220f }.Select((d, i) => new MapMark { Kind = MapMarkKind.Police, Place = at.Position + at.Direction * d + Flatland.Right(at.Direction) * (i * 6f - 6f), Heading = heading + i * 25f }));
            }
            else
            {
                scene.SearchMiddle = Ahead(80f, 60f);
                scene.SearchRadius = 170f;
                Vector3 station = Stations().Middle(4);
                scene.Own = true;
                scene.Way = StreetSearch.Find(GpsMap.Game, at.Position, at.Direction, new[] { GpsMap.At(station) }) is StreetRoute way ? way.Line(way.Start, 900f) : null;
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Waypoint, Place = station, OnEdge = true });
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Spot, Place = at.Position + new Vector3(900f, 1200f, 0f), OnEdge = true });
                scene.Marks.AddRange(new[] { new Vector3(120f, 90f, 0f), new Vector3(-60f, 150f, 0f) }.Select(d => new MapMark { Kind = MapMarkKind.Police, Place = at.Position + d, Heading = d.X }));
            }
            scene.Marks.Add(new MapMark { Kind = MapMarkKind.Station, Place = at.Position + new Vector3(-160f, 210f, 0f), OnEdge = true });
            MapHud.Show(config, scene);
        }

        static HeatBar BarOf(HeatMeter heat)
        {
            var bar = new HeatBar();
            bar.Update(0f, heat, 0f);
            return bar;
        }

        static void Show(HudDraw draw, Action show)
        {
            HudDraw before = HeatHud.Draw;
            HeatHud.Draw = draw;
            try
            {
                show();
            }
            finally
            {
                HeatHud.Draw = before;
            }
        }

        static StationList Stations() => StationList.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv"));

        [Theory]
        [InlineData(2560, 1440)]
        [InlineData(3440, 1440)]
        [InlineData(1280, 1024)]
        public void EverythingIsOnTheScreen(int width, int height)
        {
            foreach (bool textured in new[] { true, false })
            {
                foreach (RecordingDraw draw in new[] { Busy(new Size(width, height), textured), Caught(new Size(width, height), textured), InOtherCar(new Size(width, height), textured) })
                {
                    Assert.NotEmpty(draw.Items);
                    // Bands fade out toward their ends, and a chevron's texture has room around it.
                    Assert.All(draw.Items.Where(i => i.Name != "band" && i.Name != "chevron"), i => Assert.True(i.X - i.Width / 2f >= 0f && i.X + i.Width / 2f <= 1f && i.Y - i.Height / 2f >= 0f && i.Y + i.Height / 2f <= 1f, i.Name + " " + i.Text + " " + i.X + " " + i.Y));
                }
            }
        }

        [Fact]
        public void StaysFarUnderTheMostRectanglesOfAFrame()
        {
            RecordingDraw busy = Busy(Usual, true);
            Assert.Equal(busy.Items.Count, busy.Count);
            // DriftPhysicsV's gauge takes about 250 of the 450 or so that the game draws; here is more than shows at once.
            Assert.InRange(busy.Count, 60, 225);
            Assert.InRange(Busy(Usual, true, "", true).Count, 60, 225);
            Assert.InRange(busy.Counted(true), 10, 60);
            Assert.InRange(Busy(Usual, true, "[Hud]\nFont = Game\n").Items.Count(i => i.Name != "text" && !i.Name.StartsWith("map_", StringComparison.Ordinal)), 30, 80);
        }

        [Theory]
        [InlineData(GpsAim.Goal, false, "GOAL")]
        [InlineData(GpsAim.Waypoint, false, "WAYPOINT")]
        [InlineData(GpsAim.CashOut, false, "GAS, CASH OUT")]
        [InlineData(GpsAim.Race, true, "REROUTING")]
        [InlineData(GpsAim.None, false, null)]
        public void TheGpsNamesWhereItLeads(object aim, bool lost, string text)
        {
            var draw = new RecordingDraw(HeatSettings.From(""), Usual, false);
            Show(draw, () => HeatHud.DrawGps(HeatSettings.From(""), new GpsView { Aim = (GpsAim)aim, Left = 700f, Lost = lost }));
            Assert.Equal(text == null, draw.Items.Count == 0);
            Assert.True(text == null || draw.Items.Any(i => i.Text == text));
        }

        [Fact]
        public void OffTheRoadsTheGpsOnlyPointsToTheRoute()
        {
            HeatConfig config = HeatSettings.From("");
            GpsView view = Way(GpsAim.Race, 3400f, Row(TurnKind.Left, 450f, "Elgin Ave"));
            view.Join = new Vector3(180f, 0f, 0f);
            var plain = new RecordingDraw(config, Usual, false);
            Show(plain, () => HeatHud.DrawGps(config, view, Vector3.Zero, 0f));
            Assert.Equal(new[] { "180 m", "PROCEED TO ROUTE" }, plain.Items.Where(i => i.Name == "text").Select(i => i.Text));
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawGps(config, view, Vector3.Zero, 0f));
            Assert.Equal(90f, Assert.Single(draw.Items, i => i.Name == "turn_straight").Turn, 2);
        }

        static EdgeArrow Arrow(string name, float across, float distance, bool leading = true)
        {
            var arrow = new EdgeArrow { Name = name, Leading = leading };
            arrow.Update(1f, across, distance, 100f);
            return arrow;
        }

        /// <summary>A race with no police and rivals behind.</summary>
        static RecordingDraw Trailed(params EdgeArrow[] arrows)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () =>
            {
                HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Order(3400f, new[] { ("Sonoshee", "RX-7", 3412f, false), ("Mercer", "NSX", 3445f, false), ("Nelly", "F40", 3520f, false) }), true);
                HeatHud.DrawRace(config, 1, 4, 3400f, null);
                HeatHud.DrawScore(config, BarOf(new HeatMeter(config)), new RunScore(config, 0));
                DrawMap(config, true);
                HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 0.9f, 1f, true);
                HeatHud.DrawArrows(config, arrows, false);
                HeatHud.DrawName(config, "Sonoshee", 0.365f, 0.33f, 0.45f, 1f);
                HeatHud.DrawName(config, "Mercer", 0.3f, 0.36f, 0.36f, 0.6f);
            });
            return draw;
        }

        static RecordingDraw Trailed() => Trailed(Arrow("Sonoshee", 0.12f, 12f), Arrow("Mercer", -0.3f, 45f), Arrow("Nelly", -0.78f, 105f));

        /// <summary>A gauge filled to a level, 0 to 1.</summary>
        static PressureGauge Gauge(float composure, float level)
        {
            HeatConfig config = HeatSettings.From("[Pressure]\nPressureTime = 10\n");
            var gauge = new PressureGauge(config, new Random(1), composure);
            gauge.Update(10f * composure * level, new PressureView { Behind = true, Gap = 40f });
            return gauge;
        }

        /// <summary>Rivals with gauges at all stages; the game shows only the closest one's.</summary>
        static RecordingDraw Pressed()
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () =>
            {
                foreach ((string name, float x, float size, float composure, float level) in new[] { ("Sonoshee", 0.3f, 0.5f, 1f, 0.25f), ("Bunta", 0.4f, 0.5f, 2f, 0.5f), ("Mercer", 0.5f, 0.5f, 0.7f, 0.8f), ("Nelly", 0.6f, 0.4f, 1f, 1f) })
                {
                    HeatHud.DrawName(config, name, x, 0.4f, size, 1f);
                    HeatHud.DrawPressure(config, Gauge(composure, level), 0, x, 0.4f, size, 1f);
                }
            });
            return draw;
        }

        [Fact]
        public void TheGaugeIsAsLongAsComposureAndFlashesWhenFull()
        {
            HeatConfig config = HeatSettings.From("");
            RecordingDraw.Item[] Bar(float composure, float level, int now)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawPressure(config, Gauge(composure, level), now, 0.5f, 0.5f, 0.5f, 1f));
                Assert.Equal(new[] { "bar_track", "bar" }, draw.Items.Select(i => i.Name));
                return draw.Items.ToArray();
            }
            Assert.Equal(2f, Bar(2f, 0.5f, 0)[0].Width / Bar(1f, 0.5f, 0)[0].Width, 2);
            Color start = Bar(1f, 0.05f, 0)[1].Color, middle = Bar(1f, 0.5f, 0)[1].Color, end = Bar(1f, 0.95f, 0)[1].Color;
            Assert.True(start.B > start.R && middle.R > middle.B && middle.G > middle.B && end.R > 2 * end.G, $"{start}, {middle}, {end}");
            Assert.Equal(255, Bar(1f, 0.95f, 300)[1].Color.A);
            Assert.Equal(new[] { true, false }, new[] { 0, 300 }.Select(t => Bar(1f, 1f, t)[1].Color.A == 255));
        }

        static IntroText Intro(int won, int lost) => new IntroText { Name = "Keisuke", Car = "RX-7", Won = won, Lost = lost, Place = "Los Santos Fwy", Direction = "Southbound", Weather = "Dry", Time = "Night" };

        /// <summary>The start animation of a duel after a time, s.</summary>
        static RecordingDraw Starting(float time, IntroText text = null, Size? screen = null, bool textured = true, IntroCamera film = null)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, screen ?? Usual, textured);
            Show(draw, () => IntroHud.Show(config, text ?? Intro(3, 4), film ?? IntroCamera.Short, time));
            return draw;
        }

        static RecordingDraw Counting(float left, string shift)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => IntroHud.DrawCount(config, left, shift));
            return draw;
        }

        [Fact]
        public void TheNameplateAndTitleAreOnTheScreen()
        {
            foreach (Size screen in new[] { Usual, new Size(3440, 1440), new Size(1280, 1024) })
            {
                foreach (bool textured in new[] { true, false })
                {
                    IntroText wide = Intro(12, 10);
                    wide.Name = "Wolfgang Amadeus Mozart the Third";
                    wide.Car = "Trans Am 20000 Special Edition";
                    foreach ((IntroCamera film, float time, int least) in new[] { (IntroCamera.Short, 2f, 10), (IntroCamera.Long, 2f, 5), (IntroCamera.Long, 11f, 5) })
                    {
                        RecordingDraw draw = Starting(time, wide, screen, textured, film);
                        Assert.All(draw.Items.Where(i => i.Name != "band"), i => Assert.True(i.X - i.Width / 2f >= 0f && i.X + i.Width / 2f <= 1f && i.Y - i.Height / 2f >= 0f && i.Y + i.Height / 2f <= 1f, i.Name + " " + i.Text + " " + i.X + " " + i.Y));
                        Assert.InRange(draw.Items.Count, least, 70);
                    }
                }
            }
        }

        [Theory]
        [InlineData(3, 4, "RIVAL  |3|WINS|-|4")]
        [InlineData(1, 0, "RIVAL  |1|WIN|-|0")]
        [InlineData(0, 2, "RIVAL  |0|WINS|-|2")]
        [InlineData(0, 0, "NEW RIVAL")]
        public void TheNameplateHasTheRecord(int won, int lost, string text) =>
            Assert.Equal(new[] { "LOS SANTOS FWY", "SOUTHBOUND", "DRY", "NIGHT", "KEISUKE", "RX-7" }.Concat(text.Split('|')), Starting(2f, Intro(won, lost), null, false).Items.Where(i => i.Name == "text" && i.Color.A > 0).Select(i => i.Text));

        [Fact]
        public void TheNameplateComesInAndFadesOut()
        {
            Assert.DoesNotContain(Starting(0.2f).Items, i => i.Name == "plate");
            RecordingDraw early = Starting(0.4f), there = Starting(1.5f), late = Starting(3.4f);
            float Right(RecordingDraw d) => d.Items.First(i => i.Name == "plate").X;
            Assert.True(Right(early) > Right(there) + 0.02f);
            // The flash, over the panel.
            Assert.InRange(Starting(0.65f).Items.Last(i => i.Name == "plate").Color.A, 150, 255);
            Assert.Equal(0, there.Items.Last(i => i.Name == "plate").Color.A);
            Assert.True(late.Items.First(i => i.Name == "plate").Color.A < there.Items.First(i => i.Name == "plate").Color.A / 2);
            // V and S meet.
            float Apart(RecordingDraw d) => d.Items.Single(i => i.Name == "vs_s").X - d.Items.Single(i => i.Name == "vs_v").X;
            Assert.True(Apart(Starting(0.05f)) > 5f * Apart(there));
        }

        [Fact]
        public void TheLongAnimationHasItsTitleFirstAndTheNameplateAtTheTopLeft()
        {
            string[] Texts(float time) => Starting(time, null, null, false, IntroCamera.Long).Items.Where(i => i.Name == "text" && i.Color.A > 0).Select(i => i.Text).ToArray();
            Assert.Equal(new[] { "LOS SANTOS FWY", "SOUTHBOUND", "DRY", "NIGHT" }, Texts(1.5f));
            Assert.Empty(Texts(5f));
            Assert.Equal(new[] { "KEISUKE", "RX-7", "RIVAL  ", "3", "WINS", "-", "4" }, Texts(10f));
            Assert.Empty(Texts(14f));
            RecordingDraw early = Starting(8.7f, film: IntroCamera.Long), there = Starting(10f, film: IntroCamera.Long);
            float Plate(RecordingDraw d) => d.Items.First(i => i.Name == "plate").X;
            Assert.True(Plate(early) < Plate(there) - 0.02f);
            Assert.All(there.Items, i => Assert.True(i.X < 0.5f && i.Y < 0.25f, i.Name));
        }

        [Fact]
        public void FadesCoverTheScreenBehindTheNameplate()
        {
            foreach (Size screen in new[] { Usual, new Size(3440, 1440) })
            {
                foreach ((float time, int shade) in new[] { (0f, 0), (8f, 255), (12.44f, 0), (15.39f, 0) })
                {
                    RecordingDraw.Item first = Starting(time, null, screen, true, IntroCamera.Long).Items.First();
                    Assert.Equal(Color.FromArgb(255, shade, shade, shade).ToArgb(), first.Color.ToArgb());
                    Assert.True(first.X - first.Width / 2f < 0f && first.X + first.Width / 2f > 1f && first.Y - first.Height / 2f < 0f && first.Y + first.Height / 2f > 1f);
                }
            }
            Assert.DoesNotContain(Starting(10f, film: IntroCamera.Long).Items, i => i.Name == "band");
        }

        [Fact]
        public void CountsDownToGo()
        {
            Assert.Equal(new[] { "count_3", "count_2", "count_1", "count_go" }, new[] { 2.6f, 1.6f, 0.6f, -0.3f }.Select(l => Assert.Single(Counting(l, null).Items).Name));
            Assert.Empty(Counting(-1f, null).Items);
            Assert.True(Counting(1.5f, "Shift to 3").Items.Count > 2);
            Assert.Single(Counting(-0.3f, "Shift to 3").Items);
        }

        [Fact]
        public void TheRaceTellsWhyItEndsSoon()
        {
            string Text(float? wrong, float? last, float? behind)
            {
                var draw = new RecordingDraw(HeatSettings.From(""), Usual, false);
                Show(draw, () => HeatHud.DrawRace(HeatSettings.From(""), 4, 4, 3400f, wrong, last, behind));
                return draw.Items.Single(i => i.Name == "text").Text;
            }
            Assert.EndsWith("TOO FAR BEHIND, ENDS IN 5 s", Text(null, null, 4.2f));
            Assert.EndsWith("WRONG WAY, ENDS IN 3 s", Text(2.5f, null, 4.2f));
            Assert.EndsWith("   ENDS IN 9 s", Text(null, 8.5f, null));
            Assert.EndsWith("3.4 km", Text(null, null, null));
        }

        [Fact]
        public void LeadsAreHiddenWithTheHeadlightsOff()
        {
            HeatConfig config = HeatSettings.From("");
            var duel = new Duel(200f, 120f);
            duel.Update(1f, 1000f, 1085f, 0f, false);
            string[] Texts(bool blind)
            {
                var draw = new RecordingDraw(config, Usual, false);
                Show(draw, () =>
                {
                    HeatHud.DrawDuel(config, duel, null, blind);
                    HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Order(500f, new[] { ("Sonoshee", "RX-7", 585f, false), ("Mercer", "NSX", 0f, true) }), true, blind);
                });
                return draw.Items.Where(i => i.Name == "text").Select(i => i.Text).ToArray();
            }
            Assert.Equal(2, Texts(true).Count(t => t == "---m"));
            Assert.DoesNotContain(Texts(true), t => t.Contains("85"));
            Assert.Contains("GOAL", Texts(true));
            Assert.Equal(2, Texts(false).Count(t => t == "+85 m"));
        }

        /// <summary>A duel of a Dogfight run, with a number of wins and an older best.</summary>
        static RecordingDraw Fighting(int wins, int best, bool textured = true)
        {
            HeatConfig config = HeatSettings.From("");
            var score = new RunScore(config, best, false);
            Enumerable.Range(0, wins).ToList().ForEach(i => score.Win());
            var draw = new RecordingDraw(config, Usual, textured);
            Show(draw, () =>
            {
                HeatHud.DrawCompass(config, new StationList(), 0, Vector3.Zero, 20f, null);
                HeatHud.DrawScore(config, BarOf(new HeatMeter(config)), score);
                HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Order(0f, new[] { ("Sonoshee", "RX-7", 85f, false) }), true);
                var duel = new Duel(200f, 120f);
                duel.Update(36f, 1000f, 1085f, 0f, false);
                HeatHud.DrawDuel(config, duel);
                HeatHud.DrawCar(config, new RunRules(RunMode.Dogfight, 0), 0.9f, 1f);
            });
            return draw;
        }

        [Fact]
        public void ADogfightShowsWinsAndTheBest()
        {
            string[] Texts(int wins, int best) => Fighting(wins, best, false).Items.Where(i => i.Name == "text").Select(i => i.Text).ToArray();
            Assert.Contains("WINS", Texts(0, 0));
            Assert.DoesNotContain("BEST", Texts(0, 0));
            Assert.DoesNotContain("STAKE", Texts(3, 12));
            Assert.Contains("12", Texts(3, 12));
            Color Best(int wins) => Fighting(wins, 4, false).Items.Last(i => i.Text == Math.Max(wins, 4).ToString(CultureInfo.InvariantCulture)).Color;
            Assert.NotEqual(Best(3), Best(5));
        }

        static ForkSign Fork(int side, bool picked, string chooser = "") => new ForkSign { Left = "Los Santos Freeway", Right = "Elysian Fields Fwy", Side = side, Picked = picked, Distance = 180f, Chooser = chooser };

        [Fact]
        public void AForkShowsBothRoadsUntilOneIsPicked()
        {
            HeatConfig config = HeatSettings.From("");
            string[] Texts(ForkSign sign)
            {
                var draw = new RecordingDraw(config, Usual, false);
                Show(draw, () => HeatHud.DrawFork(config, sign));
                return draw.Items.Where(i => i.Name == "text").Select(i => i.Text).ToArray();
            }
            Assert.Equal(new[] { "LOS SANTOS FREEWAY", "ELYSIAN FIELDS FWY", "CHOOSE ROUTE   180 m" }, Texts(Fork(-1, false)));
            Assert.Equal("SONOSHEE CHOOSES   180 m", Texts(Fork(0, false, "Sonoshee")).Last());
            Assert.Equal(new[] { "LOS SANTOS FREEWAY", "KEEP LEFT   180 m" }, Texts(Fork(-1, true)));
            Assert.Equal(new[] { "ELYSIAN FIELDS FWY", "KEEP RIGHT   180 m" }, Texts(Fork(1, true)));
        }

        [Fact]
        public void OnlyTheSignOnThePlayersSideIsLit()
        {
            HeatConfig config = HeatSettings.From("");
            int[] Shares(int side)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawFork(config, Fork(side, false)));
                return new[] { "turn_keep_left", "turn_keep_right" }.Select(n => (int)draw.Items.Single(i => i.Name == n).Color.A).ToArray();
            }
            Assert.True(Shares(-1)[0] > Shares(-1)[1]);
            Assert.True(Shares(1)[1] > Shares(1)[0]);
            Assert.Equal(Shares(0)[0], Shares(0)[1]);
        }

        /// <summary>A duel, ahead of the rival.</summary>
        static RecordingDraw Dueling(float lead, bool textured = true, ForkSign? fork = null)
        {
            HeatConfig config = HeatSettings.From("");
            var duel = new Duel(200f, 120f);
            duel.Update(36f, 1000f, 1000f + lead, 0f, false);
            var draw = new RecordingDraw(config, Usual, textured);
            Show(draw, () =>
            {
                HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Order(0f, new[] { ("Sonoshee", "RX-7", lead, false) }), true);
                HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, null);
                HeatHud.DrawScore(config, BarOf(new HeatMeter(config)), new RunScore(config, 0));
                HeatHud.DrawDuel(config, duel);
                if (fork.HasValue)
                {
                    HeatHud.DrawFork(config, fork.Value);
                }
                HeatHud.DrawGps(config, fork?.Picked == false ? new GpsView { Aim = GpsAim.Forks } : Way(GpsAim.Forks, 3400f, Row(TurnKind.KeepLeft, 450f, "Los Santos Fwy"), Row(TurnKind.KeepRight, 1200f, "Olympic Fwy")));
                HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 0.9f, 1f);
                HeatHud.DrawArrows(config, new[] { Arrow("Sonoshee", 0.12f, 60f) }, false);
            });
            return draw;
        }

        [Theory]
        [InlineData(85f)]
        [InlineData(-120f)]
        [InlineData(260f)]
        public void TheBarOfADuelFillsToTheSideOfWhoIsAhead(float lead)
        {
            HeatConfig config = HeatSettings.From("");
            var duel = new Duel(200f, 120f);
            duel.Update(1f, 1000f, 1000f + lead, 0f, false);
            var draw = new RecordingDraw(config, Usual, false);
            Show(draw, () => HeatHud.DrawDuel(config, duel));
            Assert.Contains(draw.Items, i => i.Text == (lead < 0f ? "-" : "+") + Math.Abs(lead) + " m");
            Assert.Contains(draw.Items, i => i.Text == "1:59");
            RecordingDraw.Item bar = draw.Items.Last(i => i.Name == "rect");
            float left = bar.X - bar.Width / 2f, right = bar.X + bar.Width / 2f;
            Assert.Equal(0.5f, lead < 0f ? right : left, 3);
            Assert.InRange(bar.Width * 1920f, 5f, 120.1f);
        }

        [Fact]
        public void TheGpsOfADuelHasForksOnly()
        {
            RecordingDraw With(GpsView view)
            {
                var draw = new RecordingDraw(HeatSettings.From(""), Usual, false);
                Show(draw, () => HeatHud.DrawGps(HeatSettings.From(""), view));
                return draw;
            }
            Assert.Empty(With(Way(GpsAim.Forks, 3400f)).Items);
            RecordingDraw forks = With(Way(GpsAim.Forks, 3400f, Row(TurnKind.KeepLeft, 450f, "Los Santos Fwy")));
            Assert.Contains(forks.Items, i => i.Text == "450 m");
            Assert.DoesNotContain(forks.Items, i => i.Text == "GOAL");
        }

        [Theory]
        [InlineData(0.5f, 5f)]
        [InlineData(0.32f, 100f)]
        public void NamesOverCarsAreAsOnArrows(float size, float distance)
        {
            HeatConfig config = HeatSettings.From("[Map]\nOn = false\n");
            RecordingDraw over = new RecordingDraw(config, Usual, true), arrow = new RecordingDraw(config, Usual, true);
            Show(over, () => HeatHud.DrawName(config, "Mercer", 0.5f, 0.5f, size, 0.5f));
            Show(arrow, () => HeatHud.DrawArrows(config, new[] { Arrow("Mercer", 0f, distance) }, false));
            List<RecordingDraw.Item> letters = arrow.Items.Where(i => i.Name != "chevron").ToList();
            Assert.Equal(letters.Select(i => (i.Name, i.U1)), over.Items.Select(i => (i.Name, i.U1)));
            Assert.InRange(over.Items[0].Height / letters[0].Height, 0.97f, 1.03f);
            Assert.All(over.Items, i => Assert.Equal(127, i.Color.A));
            Assert.All(over.Items, i => Assert.True(i.Y < 0.5f));
        }

        [Fact]
        public void ArrowsReachBothSidesUnderTheMap()
        {
            foreach (Size screen in new[] { Usual, new Size(3440, 1440), new Size(1280, 1024) })
            {
                HeatConfig config = HeatSettings.From("");
                var draw = new RecordingDraw(config, screen, true);
                Show(draw, () => HeatHud.DrawArrows(config, new[] { Arrow("Sonoshee", -1f, 5f), Arrow("Nelly", 1f, 5f) }, false));
                List<RecordingDraw.Item> chevrons = draw.Items.Where(i => i.Name == "chevron").ToList();
                float bottom = config.MapY + MapHud.BottomAt(config) / 1080f;
                Assert.All(chevrons, i => Assert.True(i.Y + 0.29f * i.Height <= 1f && i.Y - 0.22f * i.Height > bottom, screen + " " + i.Y + " " + bottom));
                Assert.InRange(chevrons.Min(i => i.X - 0.42f * i.Width), 0f, 0.02f);
                Assert.InRange(chevrons.Max(i => i.X + 0.42f * i.Width), 0.98f, 1f);
                var map = new RecordingDraw(config, screen, true);
                Show(map, () => DrawMap(config, true));
                Assert.All(draw.Items.Except(chevrons), i => Assert.DoesNotContain(map.Items, m => Math.Abs(m.X - i.X) < (m.Width + i.Width) / 2f && Math.Abs(m.Y - i.Y) < (m.Height + i.Height) / 2f));
            }
        }

        [Theory]
        [InlineData(5f, 0f, false, true)]
        [InlineData(5f, 0f, true, false)]
        [InlineData(5f, 1f, true, true)]
        [InlineData(100f, 0f, true, true)]
        public void NamesStayOffTheLineOfTheChase(float distance, float across, bool chase, bool named)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawArrows(config, new[] { Arrow("Mercer", across, distance) }, chase));
            Assert.Single(draw.Items, i => i.Name == "chevron");
            Assert.Equal(named, draw.Items.Count > 1);
        }

        [Fact]
        public void OfArrowsInOnePlaceTheClosestHasItsName()
        {
            RecordingDraw apart = Trailed(Arrow("Mercer", -0.5f, 10f), Arrow("Mercer", 0.5f, 10f)), close = Trailed(Arrow("Mercer", 0f, 10f), Arrow("Mercer", 0.05f, 100f));
            Assert.Equal(new[] { 2, 2 }, new[] { apart, close }.Select(d => d.Items.Count(i => i.Name == "chevron")));
            Assert.True(close.Items.Count < apart.Items.Count);
            // The closest is over the other one.
            Assert.True(close.Items.Last(i => i.Name == "chevron").Width > close.Items.First(i => i.Name == "chevron").Width);
        }

        static RecordingDraw OffRoad()
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawGps(config, new GpsView { Aim = GpsAim.Race, Left = 3400f, Join = new Vector3(120f, 134f, 0f) }));
            return draw;
        }

        /// <summary>Only the next turn's distance goes down on the way to it.</summary>
        [Theory]
        [InlineData(0f, "450 m")]
        [InlineData(200f, "250 m")]
        [InlineData(440f, "NOW")]
        public void LaterDistancesInTheGpsAreFromTheRowBefore(float driven, string first)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, false);
            Show(draw, () => HeatHud.DrawGps(config, Way(GpsAim.Race, 3400f - driven, Row(TurnKind.Left, 450f - driven, ""), Row(TurnKind.Right, 1200f - driven, ""), Row(TurnKind.Left, 2900f - driven, ""))));
            Assert.Equal(new[] { first, "750 m", "1.7 km", "500 m" }, draw.Items.Where(i => i.Name == "text" && (i.Text == "NOW" || i.Text.EndsWith("m", StringComparison.Ordinal))).Select(i => i.Text));
        }

        /// <summary>Outside a run, with blips of the game and the way to a waypoint.</summary>
        static RecordingDraw FreeRoaming(bool textured = true)
        {
            StreetRoute route = OverTheRamp();
            HeatConfig config = HeatSettings.From("");
            Vector3 at = route.PointAt(route.Start);
            (int Sprite, float East, float North, Color Color, bool OnEdge)[] blips =
            {
                (110, 90f, 120f, Color.White, false), (73, -120f, 60f, Color.White, false), (71, -60f, -110f, Color.White, false), (72, 150f, -60f, Color.White, false), (52, 40f, 190f, Color.White, false),
                (1, -30f, 60f, Color.FromArgb(240, 200, 80), false), (225, 110f, 20f, Color.White, false), (40, -170f, -20f, Color.FromArgb(114, 204, 114), false),
                (78, -900f, 1200f, Color.FromArgb(101, 180, 212), true), (66, 2000f, 300f, Color.FromArgb(240, 200, 80), true), (88, -700f, -900f, Color.FromArgb(171, 237, 171), true), (60, 20f, -170f, Color.White, false),
            };
            var draw = new RecordingDraw(config, Usual, textured);
            Show(draw, () =>
            {
                HeatHud.DrawCompass(config, new StationList(), 0, at, 180f, null, at + new Vector3(400f, -1300f, 0f));
                HeatHud.DrawNext(config, Row(TurnKind.Right, 180f, "Popular St"), false, true);
                HeatHud.DrawGps(config, Way(GpsAim.Waypoint, 2300f, Row(TurnKind.Right, 180f, "Popular St"), Row(TurnKind.Left, 900f, "Capital Blvd")), down: config.FreeGpsDown);
                if (textured)
                {
                    var scene = new MapScene { Player = at, Heading = 180f, View = 180f, Range = 250f, Way = route.Line(route.Start, 900f), Own = true, Street = "Popular St", Area = "La Mesa" };
                    scene.Marks.AddRange(blips.Select(b =>
                    {
                        MapMark mark = BlipLook.MarkOf(b.Sprite);
                        (mark.Place, mark.Color, mark.OnEdge) = (at + new Vector3(b.East, b.North, 0f), b.Color, b.OnEdge);
                        return mark;
                    }));
                    scene.Marks.Add(new MapMark { Kind = MapMarkKind.Waypoint, Place = at + new Vector3(400f, -1300f, 0f), OnEdge = true });
                    MapHud.Show(config, scene);
                }
                HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 0.8f, 1f, textured);
                HeatHud.DrawRivals(config, 0.02f, 0.16f, RivalRow.Shown(Array.Empty<RivalRow>(), new[] { new RivalRow { Name = "Mercer", Car = "NSX", Lead = -45f }, new RivalRow { Name = "Sonoshee", Car = "RX-7", Lead = 85f } }, 4), false);
                HeatHud.DrawName(config, "Mercer", 0.36f, 0.42f, 0.4f, 1f);
            });
            return draw;
        }

        [Fact]
        public void OutsideARunTheHudHasNoHeatOrGasStations()
        {
            RecordingDraw plain = FreeRoaming(false), draw = FreeRoaming();
            Assert.DoesNotContain(plain.Items, i => i.Text != null && (i.Text.StartsWith("HEAT", StringComparison.Ordinal) || i.Text == "STAKE"));
            Assert.DoesNotContain(draw.Items, i => i.Name == "icon_pump");
            Assert.Contains(draw.Items, i => i.Name == "icon_scissors");
            Assert.InRange(draw.Count, 40, 150);
        }

        [Theory]
        [InlineData("Always")]
        [InlineData("Hurt")]
        public void OnFootOnlyThePlayersHealthShows(string shown)
        {
            var draw = new RecordingDraw(HeatSettings.From("[Hud]\nCarHealth = " + shown + "\n"), Usual, false);
            void Draw(float life) => HeatHud.DrawCar(HeatSettings.From("[Hud]\nCarHealth = " + shown + "\n"), new RunRules(RunMode.Endless, 0), null, life, true, default, 1f);
            Show(draw, () => Draw(1f));
            Assert.Empty(draw.Items);
            Show(draw, () => Draw(0.6f));
            Assert.Equal(new[] { "YOU" }, draw.Items.Where(i => i.Name == "text").Select(i => i.Text));
        }

        [Fact]
        public void TheGpsMovesDownWhole()
        {
            const float Down = 0.08f;
            HeatConfig config = HeatSettings.From("");
            List<RecordingDraw.Item> At(float down)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawGps(config, Way(GpsAim.Waypoint, 2300f, Row(TurnKind.Right, 180f, "Popular St")), down: down));
                return draw.Items;
            }
            Assert.All(At(0f).Zip(At(Down), (a, b) => (A: a, B: b)), i => Assert.Equal((i.A.X, i.A.Y + Down), (i.B.X, i.B.Y), new Near()));
        }

        sealed class Near : IEqualityComparer<(float X, float Y)>
        {
            public bool Equals((float X, float Y) a, (float X, float Y) b) => Math.Abs(a.X - b.X) < 0.0001f && Math.Abs(a.Y - b.Y) < 0.0001f;

            public int GetHashCode((float X, float Y) at) => 0;
        }

        [Theory]
        [InlineData(TurnKind.KeepLeft, "sign_left", "turn_keep_left")]
        [InlineData(TurnKind.KeepRight, "sign_right", "turn_keep_right")]
        [InlineData(TurnKind.Straight, "sign_up", "turn_straight")]
        public void ForksHaveASignOrTheGpsArrow(object kind, string sign, string arrow)
        {
            List<string> Names(string setting)
            {
                HeatConfig config = HeatSettings.From("[Race]\n" + setting + "\n");
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawNext(config, Row((TurnKind)kind, 180f, ""), true));
                return draw.Items.Select(i => i.Name).ToList();
            }
            List<string> signs = Names(""), arrows = Names("ForkGpsArrows = true");
            Assert.Contains(sign, signs);
            Assert.DoesNotContain(arrow, signs);
            Assert.Contains(arrow, arrows);
            Assert.DoesNotContain(arrows, n => n != null && n.StartsWith("sign", StringComparison.Ordinal));
        }

        /// <summary>The next turn takes the place of Heat and points, under the compass and not over its distances.</summary>
        [Fact]
        public void AloneTheNextTurnIsRightUnderTheCompass()
        {
            HeatConfig config = HeatSettings.From("");
            RecordingDraw.Item Arrow(bool alone)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawNext(config, Row(TurnKind.Right, 180f, ""), false, alone));
                return draw.Items.Single(i => i.Name == "turn_right");
            }
            Assert.True(Arrow(true).Y < Arrow(false).Y);
            var compass = new RecordingDraw(config, Usual, true);
            Show(compass, () => HeatHud.DrawCompass(config, Stations(), 0, Vector3.Zero, 20f, null));
            Assert.True(Arrow(true).Y - Arrow(true).Height / 2f > compass.Items.Where(i => i.Name == HudFont.Texture).Max(i => i.Y));
        }

        static StreetRoute OverTheRamp()
        {
            StreetPlace start = GpsMap.Game.Near(new Vector3(795f, -1124f, 26f), 60f, true).OrderBy(p => p.Off).First();
            return StreetSearch.Find(GpsMap.Game, start.Arc.PointAt(start.Along), new Vector3(0f, -1f, 0f), new[] { new GpsGoal { Place = new Vector3(1268.4f, -2504.6f, 43.2f), Freeway = true } });
        }

        static RecordingDraw Ramp()
        {
            StreetRoute route = OverTheRamp();
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => MapHud.Show(config, new MapScene { Player = route.PointAt(route.Start), Heading = 180f, View = 180f, Range = 250f, Way = route.Line(route.Start, 900f), Street = "Popular St", Area = "La Mesa" }));
            return draw;
        }

        /// <summary>At the loop of a ramp by Popular St, which once took so many that the game left out the rest of the HUD.</summary>
        [Fact]
        public void TheWayOnTheMapTakesFewPiecesInCurves()
        {
            StreetRoute route = OverTheRamp();
            Assert.Contains(route.Turns(route.Start, 5), t => t.Distance < 200f);
            foreach (float range in new[] { 200f, 300f, 450f })
            {
                var view = new MapView(route.PointAt(route.Start), 180f, 112f, range);
                Assert.InRange(view.Line(route.Line(route.Start, 900f), 7f, "line", "dot").Count, 2, 35);
            }
        }

        [Fact]
        public void WithNoTexturesTheTextIsTheGames()
        {
            RecordingDraw plain = Busy(Usual, false);
            Assert.Equal(new[] { "rect", "text" }, plain.Items.Select(i => i.Name).Distinct().OrderBy(n => n));
            Assert.Contains(plain.Items, i => i.Text == "CLEAN TAKEDOWN");
            Assert.DoesNotContain(Busy(Usual, true).Items, i => i.Name == "text");
        }

        [Fact]
        public void TextsOfARowDontOverlap()
        {
            foreach (RecordingDraw draw in new[] { Busy(Usual, true), Caught(Usual, true) })
            {
                // Pieces have room around them that overlaps their neighbors'.
                float room = 2.5f * HudFont.Room * 24f / 1920f;
                foreach (var row in draw.Items.Where(i => i.Name == HudFont.Texture).GroupBy(i => (int)Math.Round(i.Y * 1080f)))
                {
                    List<RecordingDraw.Item> pieces = row.OrderBy(i => i.X).ToList();
                    for (int i = 1; i < pieces.Count; i++)
                    {
                        Assert.True(pieces[i].X - pieces[i].Width / 2f >= pieces[i - 1].X + pieces[i - 1].Width / 2f - room, "row at " + row.Key);
                    }
                }
            }
        }

        [Fact]
        public void WholeWordsAreOnePiece()
        {
            Assert.Single(HudText.Pieces("REINFORCEMENTS"));
            Assert.Equal(2, HudText.Pieces("CLEAN TAKEDOWN").Count);
            Assert.Equal(new[] { 3, 2, 2 }, new[] { "17,140", "450", "1.7" }.Select(t => HudText.Pieces(t).Count));
            Assert.Equal(3, HudText.Pieces("ELYSIAN FIELDS FWY").Count);
            float words = HudText.WidthOf("CLEAN") + HudFont.Space + HudText.WidthOf("TAKEDOWN");
            Assert.Equal(words, HudText.WidthOf("CLEAN TAKEDOWN"), 3);
            Assert.Equal(0f, HudText.WidthOf(""));
        }

        [Fact]
        public void TextWithLettersTheFontLacksIsLeftToTheGame()
        {
            Assert.Null(HudText.Pieces("東京"));
            Assert.NotNull(HudText.Pieces("JOSÉ"));
        }

        [Theory]
        [InlineData(100, 420, 17)]
        [InlineData(10, 700, 15)]
        [InlineData(5, 25, 17)]
        public void SlicesOfABarJoinAndKeepItsEnds(int left, int right, int height)
        {
            var slices = BarShape.Slices(left, right, height).ToList();
            Assert.Equal(left, slices[0].Left);
            Assert.Equal(right, slices[slices.Count - 1].Right);
            Assert.All(Enumerable.Range(1, slices.Count - 1), i => Assert.Equal(slices[i - 1].Right, slices[i].Left));
            // An end's part of the texture, 16 times as wide as high, is as wide as it's drawn.
            Assert.Equal((slices[0].Right - left) / (float)height, slices[0].U2 * 16f, 3);
            Assert.Equal(1f, slices[slices.Count - 1].U2);
        }

        [Fact]
        public void FillsByItsShare()
        {
            Assert.Equal(0f, BarShape.Filled(240f, 13f, 0f));
            Assert.Equal(240f, BarShape.Filled(240f, 13f, 1f), 3);
            Assert.Equal(240f, BarShape.Filled(240f, 13f, 7f), 3);
            Assert.InRange(BarShape.Filled(240f, 13f, 0.5f), 120f, 130f);
            Assert.InRange(BarShape.Filled(240f, 13f, 0.01f), 13f, 16f);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LongTextsAreCutOff(bool textured)
        {
            const float Height = 10f;
            const string Car = "TRANS AM 20000";
            var draw = new RecordingDraw(HeatSettings.From(""), Usual, textured);
            foreach (string part in new[] { Car, "TRANS AM", "TRANS", "T" })
            {
                Assert.Equal(part, draw.Fit(Car, Height, draw.WidthOf(part, Height) + 0.1f));
            }
            Assert.Equal("", draw.Fit(Car, Height, 1f));
        }

        [Theory]
        [InlineData("Nelly", 1)]
        [InlineData("Rustygmr", 3)]
        public void EveryRivalHasACar(string name, int place)
        {
            HeatConfig config = HeatSettings.From("");
            float Right(string car)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawRivals(config, 0.02f, 0.16f, new[] { new RivalRow { Name = name, Car = car, Place = place, Lead = -1234f } }, place > 0));
                // The distance is on the right.
                List<RecordingDraw.Item> texts = draw.Items.Where(i => i.Name == HudFont.Texture).OrderBy(i => i.X).ToList();
                return texts.Take(texts.Count - HudText.Pieces("-1234 m").Count).Max(i => i.X);
            }
            Assert.True(Right("Lamborghini Aventador LP 780-4 Ultimae") > Right("") + 0.01f);
        }

        [Theory]
        [InlineData(Pursuit.Chase)]
        [InlineData(Pursuit.Escaping)]
        [InlineData(Pursuit.Searching)]
        [InlineData(Pursuit.Patrol)]
        public void PoliceOnTheMapAreTrianglesInTheColorOfTheChase(object pursuit)
        {
            HeatConfig config = HeatSettings.From("");
            var scene = new MapScene { State = (Pursuit)pursuit, Range = 300f, Heading = 30f, View = 30f };
            scene.Marks.Add(new MapMark { Kind = MapMarkKind.Police, Place = new Vector3(50f, 50f, 0f), Heading = -60f });
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => MapHud.Show(config, scene));
            RecordingDraw.Item[] parts = draw.Items.Where(i => i.Name == "marker").ToArray();
            Assert.Equal(90f, Assert.Single(parts).Turn, 2);
            Color color = parts[0].Color;
            string seen = color.B > color.R ? "blue" : color.G > 100 ? "orange" : "red";
            Assert.Equal((Pursuit)pursuit == Pursuit.Patrol ? "blue" : (Pursuit)pursuit == Pursuit.Chase ? "red" : "orange", seen);
        }

        [Fact]
        public void TheMapFadesIn()
        {
            Assert.Equal(new[] { 0f, 0.25f, 1f, 1f }, new[] { 0, 500, 2000, 9000 }.Select(ms => HudDraw.Faded(ms, 2f)));
            Assert.Equal(1f, HudDraw.Faded(0, 0f));
            HeatConfig config = HeatSettings.From("");
            int[] Alphas(float opacity)
            {
                var draw = new RecordingDraw(config, Usual, true) { Opacity = opacity };
                Show(draw, () => DrawMap(config, true));
                return draw.Items.Select(i => (int)i.Color.A).ToArray();
            }
            int[] whole = Alphas(1f);
            Assert.All(Alphas(0f), a => Assert.Equal(0, a));
            Assert.Equal(whole.Select(a => a / 2), Alphas(0.5f));
        }

        [Fact]
        public void RivalsOfTheRaceComeFirstByPlace()
        {
            IReadOnlyList<RivalRow> race = RivalRow.Order(1000f, new[] { ("Behind", "", 1250f, false), ("Ahead", "", 900f, false), ("There", "", 0f, true) });
            Assert.Equal(new[] { "There", "Ahead", "Behind" }, race.Select(r => r.Name));
            // The player is third.
            Assert.Equal(new[] { 1, 2, 4 }, race.Select(r => r.Place));
            Assert.Equal(new[] { -100f, 250f }, race.Skip(1).Select(r => r.Lead));
            var near = new[] { "A", "B", "C" }.Select(n => new RivalRow { Name = n }).ToList();
            Assert.Equal(new[] { "There", "Ahead", "Behind", "A" }, RivalRow.Shown(race, near, 4).Select(r => r.Name));
            Assert.Equal(3, RivalRow.Shown(race, near, 2).Count);
            Assert.Equal(new[] { "A", "B", "C" }, RivalRow.Shown(Array.Empty<RivalRow>(), near, 4).Select(r => r.Name));
        }

        [Fact]
        public void TheSearchIsSmallAndFaint()
        {
            HeatConfig config = HeatSettings.From("");
            RecordingDraw.Item[] Line(params bool[] seen)
            {
                var pursuit = new PursuitState();
                seen.ToList().ForEach(s => pursuit.Update(10f, s, 3f, 6f, 60f));
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawPursuit(config, pursuit, 3, new HeliShift(), 0f));
                return draw.Items.ToArray();
            }
            // Seen; and lost, then escaped.
            RecordingDraw.Item[] chase = Line(true), search = Line(true, false, false);
            Assert.NotEmpty(search);
            Assert.True(search.Max(i => i.Height) < chase.Max(i => i.Height) * 0.7f);
            Assert.True(search.Max(i => i.Color.A) < 160);
            Assert.Empty(Line());
        }

        [Theory]
        [InlineData(-1, "sign_left")]
        [InlineData(0, "sign_up")]
        [InlineData(1, "sign_right")]
        public void SignsPointTheWayInGreenForForksAndYellowForRoadblocks(int side, string face)
        {
            HeatConfig config = HeatSettings.From("");
            Color ColorOf(string gap)
            {
                var draw = new RecordingDraw(config, Usual, true);
                Show(draw, () => HeatHud.DrawWay(config, new Fork { Side = side, Distance = 300f }, gap, false));
                Assert.Equal(new[] { "sign", face }, draw.Items.Select(i => i.Name).Where(n => n.StartsWith("sign", StringComparison.Ordinal)));
                return draw.Items.First(i => i.Name == "sign").Color;
            }
            Color fork = ColorOf(null), block = ColorOf("ROADBLOCK, GAP ");
            Assert.True(fork.G > fork.R);
            Assert.True(block.R > 200 && block.G > 150 && block.B < 50);
        }

        [Theory]
        [InlineData(null, null, "2ND / 3   1.2 km")]
        [InlineData(null, 16.4f, "2ND / 3   1.2 km   ENDS IN 17 s")]
        [InlineData(3.2f, 16.4f, "2ND / 3   1.2 km   WRONG WAY, ENDS IN 4 s")]
        public void TheRaceSaysWhenItEnds(float? forfeit, float? last, string text)
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, false);
            Show(draw, () => HeatHud.DrawRace(config, 2, 3, 1200f, forfeit, last));
            Assert.Equal(text, Assert.Single(draw.Items, i => i.Name == "text").Text);
        }

        [Fact]
        public void RepairsLeftAreOneWrenchAndTheirNumber()
        {
            HeatConfig config = HeatSettings.From("");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 5), 1f, 1f));
            // The car's own, and the one for repairs.
            Assert.Equal(2, draw.Items.Count(i => i.Name == "icon_wrench"));
            // "x" and "5".
            Assert.Equal(2, draw.Items.Count(i => i.Name == HudFont.Texture));
            draw.Items.Clear();
            Show(draw, () => HeatHud.DrawCar(config, new RunRules(RunMode.Endless, 0), 1f, 1f));
            Assert.Single(draw.Items, i => i.Name == "icon_wrench");
        }

        [Theory]
        [InlineData("hurt", 1, 1)]
        [InlineData("Never", 2, 1)]
        [InlineData("Sometimes", 0, 4)]
        [InlineData("7", 0, 4)]
        public void ReadsWhenTheCarsHealthShows(string text, int shown, float time)
        {
            HeatConfig config = HeatSettings.From("[Hud]\nCarHealth = " + text + "\n" + (time == 4f ? "" : "CarHealthTime = 1\n"));
            Assert.Equal(((CarHealthShown)shown, time), (config.CarHealth, config.CarHealthTime));
        }

        /// <summary>With the round map: the repairs stay where they are, over its middle, and the car's health is over them.</summary>
        [Theory]
        [InlineData("Hurt", 0f, false)]
        [InlineData("Hurt", 1f, true)]
        [InlineData("Never", 1f, false)]
        public void RepairsStayWithNoHealthOfTheCar(string setting, float hurt, bool bar)
        {
            HeatConfig config = HeatSettings.From("[Hud]\nCarHealth = " + setting + "\n");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 5), 0.5f, 1f, true, default, hurt));
            RecordingDraw.Item[] repairs = draw.Items.Take(3).ToArray();
            Assert.Equal(new[] { "icon_wrench", HudFont.Texture, HudFont.Texture }, repairs.Select(i => i.Name));
            float left = repairs.Min(i => i.X - i.Width / 2f), right = repairs.Max(i => i.X + i.Width / 2f);
            Assert.InRange((left + right) / 2f * 1920f, config.MapX * 1920f - 1.5f, config.MapX * 1920f + 1.5f);
            Assert.Equal(config.MapY * 1080f + MapHud.HealthAt(config), repairs[0].Y * 1080f, 1);
            Assert.Equal(bar, draw.Items.Any(i => i.Name == "bar"));
            Assert.Equal(bar, draw.Items.Count > 3);
            Assert.All(draw.Items.Skip(3), i => Assert.True(i.Y < repairs[0].Y));
        }

        [Fact]
        public void TheCarsHealthFadesOut()
        {
            HeatConfig config = HeatSettings.From("[Hud]\nCarHealth = Hurt\n");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 5), 0.5f, 1f, true, default, 0.5f));
            Assert.Equal(new[] { 255, 127 }, draw.Items.Where(i => i.Name == "icon_wrench").Select(i => (int)i.Color.A));
            Assert.Equal(1f, draw.Opacity);
        }

        [Fact]
        public void TheMapItsTextAndTheCarsHealthSwayTogether()
        {
            HeatConfig config = HeatSettings.From("");
            RecordingDraw At(PointF sway)
            {
                var draw = new RecordingDraw(config, Usual, true);
                var scene = new MapScene { Range = 300f, Street = "Del Perro Fwy", Area = "Little Seoul", Sway = sway };
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Police, Place = new Vector3(50f, 50f, 0f) });
                Show(draw, () =>
                {
                    MapHud.Show(config, scene);
                    HeatHud.DrawCar(config, new RunRules(RunMode.Yolo, 3), 0.64f, 0.8f, true, sway);
                });
                return draw;
            }
            // Pixels of a screen 1080 high; bars are on whole pixels of the screen.
            const float Right = 9f, Down = -4.5f, Pixel = 1080f / 1440f;
            List<RecordingDraw.Item> still = At(PointF.Empty).Items, moved = At(new PointF(Right, Down)).Items;
            Assert.Equal(still.Count, moved.Count);
            Assert.All(still.Zip(moved, (a, b) => (A: a, B: b)), i =>
            {
                Assert.InRange((i.B.X - i.A.X) * 1920f, Right - Pixel, Right + Pixel);
                Assert.InRange((i.B.Y - i.A.Y) * 1080f, Down - Pixel, Down + Pixel);
            });
        }

        /// <summary>A rival's row, with place 0 for one that's not in the race.</summary>
        [Theory]
        [InlineData(true, false, 0, true)]
        [InlineData(true, true, 0, false)]
        [InlineData(true, true, 1, true)]
        [InlineData(false, false, 0, false)]
        [InlineData(false, true, 0, false)]
        [InlineData(false, true, 1, true)]
        public void RivalsAreFaintInARaceTheyreNotIn(bool setting, bool inRace, int place, bool solid)
        {
            HeatConfig config = HeatSettings.From("[Hud]\nSolidRivals = " + (setting ? "true" : "false") + "\n");
            var draw = new RecordingDraw(config, Usual, true);
            Show(draw, () => HeatHud.DrawRivals(config, 0.02f, 0.16f, new[] { new RivalRow { Name = "Tommy", Car = "GTR96", Place = place, Lead = 67f } }, inRace));
            Assert.Equal(solid ? 185 : 110, draw.Items.Single(i => i.Name == "band").Color.A);
            Assert.Equal(solid ? 255 : 150, draw.Items.Single(i => i.Name == "rect").Color.A);
            // The car's name is at 3/4 of the rest.
            Assert.Equal(solid ? new[] { 191, 255 } : new[] { 112, 150 }, draw.Items.Where(i => i.Name == HudFont.Texture).Select(i => (int)i.Color.A).Distinct().OrderBy(a => a));
        }

        /// <summary>After the points, and smaller.</summary>
        [Fact]
        public void PointsForExcessHeatAreSmaller()
        {
            List<RecordingDraw.Item> texts = Busy(Usual, false).Items.Where(i => i.Name == "text").ToList();
            RecordingDraw.Item points = texts.Single(i => i.Text == "+1,400"), excess = texts.Single(i => i.Text == "+30");
            Assert.Equal(points.Y, excess.Y, 2);
            Assert.InRange(excess.Height / points.Height, 0.6f, 0.9f);
            Assert.True(excess.X - excess.Width / 2f > points.X + points.Width / 2f);
        }

        [Fact]
        public void WithNoTexturesIconsHaveWords()
        {
            RecordingDraw plain = Busy(Usual, false);
            Assert.Contains(plain.Items, i => i.Text == "3 REPAIRS");
            Assert.Contains(plain.Items, i => i.Text != null && i.Text.StartsWith("HELICOPTER", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("o", 0f)]
        [InlineData("G", 0f)]
        [InlineData("g", 7f)]
        [InlineData("p", 7f)]
        [InlineData("y", 7f)]
        public void LettersWithATailAreDrawnFartherDown(string letter, float texels)
        {
            // The font's capitals are 44 texels high, in a texture of 2048.
            const float Capitals = 44f, High = 20f, Texture = 2048f;
            RecordingDraw.Item Drawn(string text)
            {
                var draw = new RecordingDraw(HeatSettings.From(""), Usual, true);
                Show(draw, () =>
                {
                    draw.At(0.5f, 0.5f, 1f);
                    draw.Text(text, 0f, 0f, High, Color.White);
                });
                return draw.Items.Single();
            }
            RecordingDraw.Item plain = Drawn("H"), item = Drawn(letter);
            float farther = (item.Y + item.Height / 2f - plain.Y - plain.Height / 2f) * 1080f;
            Assert.Equal(texels / Capitals * High, farther, 2);
            Assert.Equal(plain.Y - plain.Height / 2f, item.Y - item.Height / 2f, 4);
            // At the same scale, down to the end of the tail.
            Assert.Equal((plain.V2 - plain.V1) * Texture + texels, (item.V2 - item.V1) * Texture, 1);
        }

        /// <summary>For references/hud/render.py, which makes pictures of the HUD from them.</summary>
        [Fact]
        public void WritesWhatItDraws()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hud");
            Directory.CreateDirectory(folder);
            foreach ((string name, RecordingDraw draw) in new[] { ("chase", Busy(Usual, true)), ("busted", Caught(Usual, true)), ("search", Search()), ("other-car", InOtherCar(Usual, true)), ("ramp", Ramp()), ("free-roam", FreeRoaming()), ("off-road", OffRoad()), ("arrows", Trailed()), ("pressure", Pressed()), ("duel", Dueling(85f)), ("duel-behind", Dueling(-120f)), ("dogfight", Fighting(3, 12)), ("fork-choose", Dueling(85f, true, Fork(-1, false))), ("fork-rival", Dueling(-60f, true, Fork(0, false, "Sonoshee"))), ("fork-picked", Dueling(85f, true, Fork(-1, true))), ("fork-right", Dueling(-60f, true, Fork(1, true))), ("start-1", Starting(0.12f)), ("start-2", Starting(0.42f)), ("start-3", Starting(0.72f)), ("start-4", Starting(2f)), ("start-long-title", Starting(1.8f, film: IntroCamera.Long)), ("start-long-slide", Starting(8.78f, film: IntroCamera.Long)), ("start-long-card", Starting(10f, film: IntroCamera.Long)), ("start-long-black", Starting(12.2f, film: IntroCamera.Long)), ("count-3", Counting(2.6f, "Shift to 3")), ("count-go", Counting(-0.3f, null)), ("plain", Busy(Usual, false)), ("game-font", Busy(Usual, true, "[Hud]\nFont = Game\n")), ("no-health", Busy(Usual, true, "[Hud]\nCarHealth = Never\n")) })
            {
                string[] rows = draw.Items.Select(i => string.Join("\t", new object[] { i.Name, i.X, i.Y, i.Width, i.Height, i.U1, i.V1, i.U2, i.V2, i.Color.R, i.Color.G, i.Color.B, i.Color.A, i.Layer, i.Text, i.Turn }
                    .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))).ToArray();
                File.WriteAllLines(Path.Combine(folder, name + ".tsv"), rows);
                Assert.NotEmpty(rows);
            }
        }
    }

    public class HurtWatchTests
    {
        readonly HurtWatch watch = new HurtWatch();

        float At(int now, float health)
        {
            watch.Update(now, health, 4f);
            return watch.Shown;
        }

        [Fact]
        public void ShowsForATimeAfterDamage()
        {
            Assert.Equal(new[] { 0f, 0f }, new[] { At(0, 0.8f), At(100, 0.8f) });
            Assert.Equal(new[] { 1f, 1f, 1f }, new[] { At(200, 0.7f), At(300, 0.7f), At(4200, 0.7f) });
            Assert.Equal(0.5f, At(4450, 0.7f), 2);
            Assert.Equal(1f, At(4500, 0.6f));
            Assert.Equal(new[] { 0f, 0f }, new[] { At(9100, 0.6f), At(9200, 0.6f) });
        }

        [Fact]
        public void StaysWhileLowAndForATimeAfterARepair()
        {
            At(0, 0.25f);
            Assert.Equal(new[] { 1f, 1f }, new[] { At(60000, 0.25f), At(60100, 1f) });
            Assert.Equal(1f, At(63900, 1f));
            Assert.Equal(0f, At(64600, 1f));
        }

        [Fact]
        public void SmallDamageAddsUp()
        {
            At(0, 0.8f);
            Assert.Equal(0f, At(100, 0.799f));
            Assert.Equal(1f, At(200, 0.7975f));
        }

        [Fact]
        public void ARepairAndANewRunDontShowIt()
        {
            At(0, 0.5f);
            Assert.Equal(0f, At(100, 1f));
            watch.Reset();
            Assert.Equal(0f, At(200, 0.4f));
        }
    }

    public class MapSwayTests
    {
        const int Car = 7;
        static readonly Vector3 Right = new Vector3(1f, 0f, 0f), Forward = new Vector3(0f, 1f, 0f);
        readonly MapSway sway = new MapSway();
        Vector3 velocity;
        float time;

        /// <summary>Drives with an acceleration, g, for a time, s; gives each frame's offset.</summary>
        List<PointF> Drive(float right, float forward, float seconds, float fps = 60f, float amount = 1f, bool inAir = false)
        {
            var offsets = new List<PointF>();
            for (float end = time + seconds; time < end;)
            {
                time += 1f / fps;
                velocity += (Right * right + Forward * forward) * (9.81f / fps);
                sway.Update((int)(time * 1000f), 1f / fps, Car, velocity, Right, Forward, inAir, amount);
                offsets.Add(sway.Offset);
            }
            return offsets;
        }

        /// <summary>1.5 times DriftPhysicsV's pixels, which are of a screen 720 high.</summary>
        [Theory]
        [InlineData(1f, 0f, 1f, 60f, -6f, 0f)]
        [InlineData(-1f, 0f, 1f, 30f, 6f, 0f)]
        [InlineData(0f, 1f, 1f, 60f, 0f, 3f)]
        [InlineData(0f, -1f, 1f, 144f, 0f, -3f)]
        [InlineData(1f, 0f, 2f, 60f, -12f, 0f)]
        [InlineData(5f, 5f, 1f, 60f, -9f, 4.5f)]
        [InlineData(1f, 1f, 0f, 60f, 0f, 0f)]
        public void SettlesOppositeTheAcceleration(float right, float forward, float amount, float fps, float x, float y)
        {
            Drive(right, forward, 3f, fps, amount);
            Assert.InRange(sway.Offset.X, x - 0.05f, x + 0.05f);
            Assert.InRange(sway.Offset.Y, y - 0.05f, y + 0.05f);
        }

        [Fact]
        public void SwingsPastItsPlaceAndComesBack()
        {
            Drive(1f, 0f, 3f);
            List<PointF> after = Drive(0f, 0f, 2f);
            Assert.InRange(after.Max(o => o.X), 0.5f, 3f);
            Assert.InRange(sway.Offset.X, -0.05f, 0.05f);
        }

        [Fact]
        public void NeverGoesPastTheMost()
        {
            var offsets = new List<PointF>();
            for (int i = 0; i < 12; i++)
            {
                offsets.AddRange(Drive(i % 2 == 0 ? 9f : -9f, i % 3 == 0 ? 9f : -9f, 0.17f));
            }
            Assert.InRange(offsets.Max(o => Math.Sqrt(o.X * o.X + o.Y * o.Y)), 11.9, 12.01);
        }

        [Fact]
        public void StaysInPlaceInTheAir()
        {
            Assert.All(Drive(2f, 2f, 1f, inAir: true), o => Assert.Equal(PointF.Empty, o));
        }

        /// <summary>After another car, or a time without the map, the change of velocity isn't an acceleration.</summary>
        [Theory]
        [InlineData(Car + 1, 0)]
        [InlineData(Car, 1000)]
        public void StartsOver(int car, int later)
        {
            Drive(1f, 0f, 1f);
            Assert.True(sway.Offset.X < -5f);
            int now = (int)(time * 1000f) + 16 + later;
            sway.Update(now, 0.016f, car, Vector3.Zero, Right, Forward, false, 1f);
            Assert.Equal(PointF.Empty, sway.Offset);
            sway.Update(now + 16, 0.016f, car, Vector3.Zero, Right, Forward, false, 1f);
            Assert.Equal(PointF.Empty, sway.Offset);
        }
    }
}
