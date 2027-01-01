using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RivalCars.Tests
{
    public class RivalNameTests
    {
        static List<RivalName> Shipped() => RivalName.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "names.txt"));

        static float[] Values(Style s) => new[]
        {
            s.Pace, s.Cornering, s.Braking, s.Clearance, s.Weaving, s.Oncoming, s.Drift, s.Wander, s.CarHits, s.WallHits,
            s.Lane, s.LeftCurves, s.RightCurves, s.Throttle, s.TurnIn, s.Consistency, s.Pressure, s.Radar, s.Detector, s.Composure,
        };

        [Fact]
        public void HashStaysTheSame()
        {
            Assert.Equal(2731317244u, RivalName.Hash("Takumi", "seed"));
            Assert.Equal(1804413302u, RivalName.Hash("O'Conner", "fast"));
            Assert.Equal(RivalName.Hash("Takumi", "fast"), RivalName.Hash("TAKUMI", "Fast"));
        }

        [Fact]
        public void ReadsNamesWithProfilesOnce()
        {
            List<RivalName> names = RivalName.Parse(new[] { "Takumi", "", "; Bunta", "  Keisuke = fast ", "takumi", "El Gato", "= fast", "Rena =" });
            Assert.Equal(new[] { "Takumi", "Keisuke", "El Gato", "Rena" }, names.Select(n => n.Name));
            Assert.Equal(new[] { "", "fast", "", "" }, names.Select(n => n.Profile));
        }

        [Theory]
        [InlineData("Keisuke = fast, sultanrs", "fast", "sultanrs")]
        [InlineData("Keisuke = , sultanrs", "", "sultanrs")]
        [InlineData("Keisuke = fast,", "fast", "")]
        [InlineData("Keisuke = 6Y6A-FGMG-QYZV-QERA ,sultanrs ", "6Y6A-FGMG-QYZV-QERA", "sultanrs")]
        [InlineData("Keisuke", "", "")]
        public void ReadsCarsAfterProfiles(string line, string profile, string car)
        {
            RivalName name = RivalName.Parse(new[] { line }).Single();
            Assert.Equal(new[] { "Keisuke", profile, car }, new[] { name.Name, name.Profile, name.Car });
            Assert.Equal(new RivalName("Keisuke", profile).Pick(Style.Presets).Name, name.Pick(Style.Presets).Name);
        }

        static string Show(Paint? paint) => paint is Paint p ? p.Custom is Color c ? $"{c.R},{c.G},{c.B}" : $"{p.Number}" : "";

        [Theory]
        [InlineData("fast, sultanrs", "", "", null)]
        [InlineData("fast, sultanrs, #F2F2F2, livery 2", "242,242,242", "242,242,242", 2)]
        [InlineData("fast, sultanrs, Livery 12 , 111", "111", "111", 12)]
        [InlineData(", sultanrs, 111/#0a0B0c", "111", "10,11,12", null)]
        [InlineData("fast, , 160 / 0", "160", "0", null)]
        [InlineData("fast, sultanrs, , livery 1,", "", "", 1)]
        [InlineData("fast, , livery 0", "", "", 0)]
        public void ReadsPaintAndLiveryAfterCars(string values, string primary, string secondary, int? livery)
        {
            CarLook look = RivalName.Parse(new[] { "Keisuke = " + values }).Single().Look;
            Assert.Equal(new[] { primary, secondary }, new[] { Show(look.Primary), Show(look.Secondary) });
            Assert.Equal(livery, look.Livery);
            Assert.Empty(look.Unread);
        }

        [Theory]
        [InlineData("161")]
        [InlineData("-1")]
        [InlineData("white")]
        [InlineData("#FFF")]
        [InlineData("#F2F2F2F2")]
        [InlineData("#GGGGGG")]
        [InlineData("111/")]
        [InlineData("1/2/3")]
        [InlineData("livery")]
        [InlineData("livery -2")]
        public void KeepsTheGamesLookForOtherValues(string value)
        {
            CarLook look = RivalName.Parse(new[] { "Keisuke = fast, sultanrs, " + value }).Single().Look;
            Assert.Equal(new[] { value }, look.Unread);
            Assert.True(look.Primary == null && look.Secondary == null && look.Livery == null);
        }

        [Fact]
        public void FindsANameInTheListOrMakesOne()
        {
            List<RivalName> names = RivalName.Parse(new[] { "Takumi", "Keisuke = fast, sultanrs" });
            Assert.Same(names[1], RivalName.Find(names, "keisuke"));
            RivalName other = RivalName.Find(names, "Rena");
            Assert.Equal(new[] { "Rena", "", "" }, new[] { other.Name, other.Profile, other.Car });
        }

        [Fact]
        public void ShippedNamesAreReadAndSpreadOverTheProfiles()
        {
            Assert.Equal(60, Shipped().Count);
            Assert.All(Shipped().Where(n => n.Profile.Length > 0), n => Assert.Equal(n.Profile, n.Pick(Style.Presets).Name));
            var counts = Enumerable.Range(0, 6500).GroupBy(i => new RivalName("Rival " + i, "").Pick(Style.Presets).Name).Select(g => g.Count()).ToList();
            Assert.Equal(Style.Presets.Length - 1, counts.Count);
            Assert.All(counts, c => Assert.InRange(c, 6500 / counts.Count * 0.8, 6500 / counts.Count * 1.2));
        }

        [Fact]
        public void ANewProfileTakesNamesOnlyForItself()
        {
            Style[] before = Style.Presets, after = before.Concat(new[] { new Style { Name = "player" } }).Reverse().ToArray();
            foreach (RivalName name in Shipped())
            {
                string now = name.Pick(after).Name;
                Assert.True(now == "player" || now == name.Pick(before).Name, name.Name);
            }
        }

        [Fact]
        public void UsesTheProfileInTheListIfItExists()
        {
            Assert.Equal("smooth", new RivalName("Takumi", "Smooth").Pick(Style.Presets).Name);
            Assert.Equal(new RivalName("Takumi", "").Pick(Style.Presets).Name, new RivalName("Takumi", "gone").Pick(Style.Presets).Name);
        }

        [Fact]
        public void PerfectIsOnlyForNamesSetToIt()
        {
            Assert.DoesNotContain("perfect", Enumerable.Range(0, 2000).Select(i => new RivalName("Rival " + i, "").Pick(Style.Presets).Name));
            Assert.DoesNotContain("perfect", Style.AtRandom(Style.Presets).Select(s => s.Name));
            Style own = new RivalName("Takumi", "perfect").Pick(Style.Presets);
            Assert.Equal("perfect", own.Name);
            Assert.Equal(Values(own), Values(own.For("Takumi")));
            Assert.Equal("perfect", new RivalName("Takumi", "").Pick(new[] { own }).Name);
        }

        [Fact]
        public void PerfectIsOnTheComputedLineAllTheWay()
        {
            foreach (Course c in HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv")).Courses)
            {
                var mix = new LineMix(5, Style.Presets.Single(s => s.Name == "perfect").RacingLine);
                int line = Array.IndexOf(c.Names.ToArray(), "computed");
                Assert.All(Enumerable.Range(0, c.Count / 10), i => Assert.Equal(1f, mix.Shares(c, i * 10)[line], 4));
            }
        }

        [Fact]
        public void ANameVariesItsProfileALittleAndAlwaysTheSame()
        {
            Style fast = Style.Presets[1], smooth = Style.Presets[0];
            Assert.Equal(Values(fast.For("Takumi")), Values(fast.For("Takumi")));
            Assert.NotEqual(Values(fast.For("Takumi")), Values(fast.For("Keisuke")));
            foreach (RivalName name in Shipped())
            {
                Style own = fast.For(name.Name);
                Assert.InRange(own.Pace, 0.98f, 1.02f);
                Assert.InRange(own.Throttle, 0.92f, 1f);
                Assert.InRange(own.Lane, -0.2f, 0.2f);
                Assert.InRange(own.Composure, 0.85f, 1.15f);
                Assert.Equal(0f, smooth.For(name.Name).Oncoming);
                Assert.Equal(0f, smooth.For(name.Name).CarHits);
            }
        }
    }

    public class WarmupTests
    {
        [Fact]
        public void CompilesAndDrives()
        {
            Assert.True(Warmup.Compile(typeof(Warmup).Assembly) > 200);
            Warmup.Drive();
        }
    }

    public class NameRoundTests
    {
        static readonly List<RivalName> Names = Enumerable.Range(0, 20).Select(i => new RivalName("Rival " + i, "")).ToList();
        static readonly string[] Nobody = Array.Empty<string>();

        static string Next(NameRound round, IReadOnlyCollection<RivalName> names, params string[] busy)
        {
            RivalName name = round.Pick(names, busy);
            round.Use(name);
            return name.Name;
        }

        [Fact]
        public void EveryNameComesOnceBeforeAnyComesAgain()
        {
            var round = new NameRound(new Random(1), Nobody);
            List<string> first = Names.Select(_ => Next(round, Names)).ToList(), second = Names.Select(_ => Next(round, Names)).ToList();
            Assert.Equal(20, first.Distinct().Count());
            Assert.Equal(20, second.Distinct().Count());
            Assert.NotEqual(first, second);
        }

        [Fact]
        public void GoesOnFromTheNamesUsedBefore()
        {
            var before = new NameRound(new Random(1), Nobody);
            List<string> used = Enumerable.Range(0, 12).Select(_ => Next(before, Names)).ToList();
            var after = new NameRound(new Random(2), before.Used.ToList());
            Assert.Empty(Enumerable.Range(0, 8).Select(_ => Next(after, Names)).Intersect(used));
        }

        [Fact]
        public void APickWithNoRivalSpawnedKeepsItsTurn()
        {
            var round = new NameRound(new Random(1), Names.Skip(1).Select(n => n.Name));
            Assert.Equal("Rival 0", round.Pick(Names, Nobody).Name);
            Assert.Equal("Rival 0", round.Pick(Names, Nobody).Name);
        }

        [Fact]
        public void SkipsBusyNamesAndTakesNewOnes()
        {
            var round = new NameRound(new Random(1), Names.Skip(1).Select(n => n.Name));
            Assert.NotEqual("Rival 0", Next(round, Names, "Rival 0"));
            var more = new NameRound(new Random(1), Names.Select(n => n.Name));
            Assert.Equal("Rena", Next(more, Names.Concat(new[] { new RivalName("Rena", "") }).ToList()));
            Assert.Null(round.Pick(new List<RivalName>(), Nobody));
            Assert.Null(round.Pick(Names.Take(1).ToList(), new[] { "Rival 0" }));
        }
    }

    public class AdvantageTests
    {
        static readonly HumanRoads Roads = HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv"));

        [Theory]
        [InlineData(500, 520, -100f)]
        [InlineData(520, 500, 100f)]
        [InlineData(3, -3, 30f)]
        [InlineData(-3, 3, -30f)]
        public void IsMeasuredAlongTheRoadAndRoundTheLoop(int player, int rival, float lead)
        {
            foreach (Course c in Roads.Courses)
            {
                int a = c.Wrap(player), b = c.Wrap(rival);
                float found = Advantage.OnCourse(Roads, c.Points[a] + c.Ways[a] * 2f, c.Ways[a], c.Points[b], c.Ways[b]) ?? float.NaN;
                Assert.InRange(found, lead + 2f - 1f, lead + 2f + 1f);
            }
        }

        [Fact]
        public void OncomingRivalsAndOtherRoadsDontCount()
        {
            Course c = Roads.Courses[0], other = Roads.Courses[1];
            Assert.Null(Advantage.OnCourse(Roads, c.Points[500], c.Ways[500], other.Points[700], other.Ways[700]));
            Assert.Null(Advantage.OnCourse(Roads, c.Points[500], c.Ways[500], c.Points[510] + new Vector3(0f, 0f, 30f), c.Ways[510]));
        }

        [Fact]
        public void UsesTheRivalsRoadElsewhere()
        {
            var way = new Vector3(0f, 1f, 0f);
            var road = new Line(Enumerable.Range(0, 20).Select(i => way * (i * 30f)).ToList());
            Vector3 rival = way * 200f;
            Assert.Equal(-100f, Advantage.OnLine(road, new Vector3(5f, 100f, 0f), way, rival).Value, 1);
            Assert.Equal(150f, Advantage.OnLine(road, new Vector3(-5f, 350f, 0f), way, rival).Value, 1);
            Assert.Null(Advantage.OnLine(road, new Vector3(5f, 100f, 0f), -way, rival));
            Assert.Null(Advantage.OnLine(road, new Vector3(60f, 100f, 0f), way, rival));
            Assert.Null(Advantage.OnLine(road, new Vector3(5f, 100f, 20f), way, rival));
            Assert.Null(Advantage.OnLine(road, new Vector3(0f, -200f, 0f), way, rival));
        }

        [Fact]
        public void CarNameIsTheBestThereIs()
        {
            Assert.Equal("F50", Advantage.CarName("F50", "ff50"));
            Assert.Equal("ff50", Advantage.CarName("NULL", "ff50"));
            Assert.Equal("ff50", Advantage.CarName("", "ff50"));
            Assert.Equal("ff50", Advantage.CarName(null, "ff50"));
        }

        [Theory]
        [InlineData(85.4f, "+85m", true)]
        [InlineData(-44.2f, "-44m", false)]
        [InlineData(0f, "+0m", true)]
        [InlineData(-0.4f, "+0m", true)]
        public void TextHasTheSignOfTheLead(float lead, string text, bool ahead)
        {
            Assert.Equal(text, Advantage.Text(lead));
            Assert.Equal(ahead, Advantage.Ahead(lead));
        }
    }

    public class NameTagTests
    {
        [Theory]
        [InlineData(0f, 100f, 1f)]
        [InlineData(50f, 100f, 1f)]
        [InlineData(75f, 100f, 0.5f)]
        [InlineData(100f, 100f, 0f)]
        [InlineData(300f, 100f, 0f)]
        [InlineData(0f, 0f, 0f)]
        public void FadesWithDistance(float distance, float range, float opacity) => Assert.Equal(opacity, NameTag.Opacity(distance, range), 3);
    }

    public class TagFadeTests
    {
        const float Dt = 0.05f;

        /// <summary>50 ms a frame from start, ms.</summary>
        static void Run(TagFade fade, int start, int frames, bool seen)
        {
            for (int i = 0; i < frames; i++)
            {
                fade.Update(start + i * 50, Dt, seen);
            }
        }

        [Fact]
        public void FadesInAndOut()
        {
            var fade = new TagFade();
            fade.Update(100, Dt, false);
            Assert.Equal(0f, fade.Shown);
            Run(fade, 150, 2, true);
            Assert.Equal(0.4f, fade.Shown, 3);
            Run(fade, 250, 8, true);
            Assert.Equal(1f, fade.Shown, 3);
            Run(fade, 650, 30, false);
            Assert.Equal(0f, fade.Shown);
        }

        [Fact]
        public void HoldsWhileTheCarIsHiddenBriefly()
        {
            var fade = new TagFade();
            Run(fade, 0, 10, true);
            Run(fade, 500, 7, false);
            Assert.Equal(1f, fade.Shown, 3);
            Run(fade, 850, 4, false);
            Assert.InRange(fade.Shown, 0.1f, 0.9f);
        }

        [Fact]
        public void HideEndsTheHold()
        {
            var fade = new TagFade();
            Run(fade, 0, 10, true);
            fade.Hide();
            fade.Update(500, Dt, false);
            Assert.Equal(0f, fade.Shown);
        }

        [Fact]
        public void SizeChangesInSteps()
        {
            var fade = new TagFade();
            Assert.Equal(0.5f, fade.Size(0.5f));
            Run(fade, 0, 10, true);
            Assert.Equal(0.5f, fade.Size(0.49f));
            Assert.Equal(0.5f, fade.Size(0.51f));
            Assert.Equal(0.48f, fade.Size(0.48f));
            Assert.Equal(0.48f, fade.Size(0.49f));
        }
    }

    public class FinerProfileTests
    {
        const float Dt = 1f / 60f, NodeGap = 20f, Straight = 400f, Radius = 260f, Curve = 280f;

        struct Sample
        {
            public float Along, Speed, Side;
        }

        static Style Clean(Action<Style> change = null)
        {
            var style = new Style { CarHits = 0f, WallHits = 0f, Drift = 0f, Wander = 0f, Oncoming = 0f };
            change?.Invoke(style);
            return style;
        }

        /// <summary>Drives a one-way road of 3 lanes: a straight, a left curve, a straight, a right curve, and so on.</summary>
        static List<Sample> Drive(Style style, float seconds = 70f, float pressed = 0f)
        {
            var nodes = new List<RoadNode>();
            Vector3 at = Vector3.Zero;
            float heading = 0f, section = Straight + Curve;
            for (int i = 0; i < 500; i++)
            {
                float into = i * NodeGap % section;
                heading += into < Straight ? 0f : ((int)(i * NodeGap / section) % 2 == 0 ? 1f : -1f) * NodeGap / Radius;
                var way = new Vector3(-(float)Math.Sin(heading), (float)Math.Cos(heading), 0f);
                nodes.Add(new RoadNode(at, way, RoadNode.HighwayFlag).With(Lanes.OneWay(3)));
                at += way * NodeGap;
            }
            var driver = new RoadDriver(1f, 2.4f, new CarLimits(), style, new HumanRoads(), 1) { Pressed = pressed };
            int node = 4;
            Vector3 position = nodes[node].Position, forward = nodes[node].Direction, velocity = forward * 60f;
            var samples = new List<Sample>();
            for (int frame = 0; frame * Dt < seconds && node < 460; frame++)
            {
                while (Vector3.Dot(position - nodes[node + 1].Position, nodes[node + 1].Direction) > 0f)
                {
                    node++;
                }
                if (frame % 6 == 0)
                {
                    driver.Plan(frame * Dt, nodes.GetRange(Math.Max(0, node - 4), 36), position, velocity, new List<Obstacle>(), (p, d, l, s) => new Room(-9f, 9f));
                }
                velocity = driver.Step(frame * Dt, Dt, position, velocity, forward, false).Velocity;
                position += velocity * Dt;
                forward = Flatland.Flat(velocity);
                Vector3 gap = position - nodes[node].Position;
                samples.Add(new Sample
                {
                    Along = node * NodeGap + Vector3.Dot(gap, nodes[node].Direction),
                    Speed = velocity.Length(),
                    Side = Vector3.Dot(gap, Flatland.Right(nodes[node].Direction)),
                });
            }
            return samples;
        }

        /// <summary>Samples from to to, m, after each curve's start; left curves, right ones, or both.</summary>
        static IEnumerable<Sample> AtCurves(List<Sample> drive, float from, float to, bool left = true, bool right = true)
        {
            const float Section = Straight + Curve;
            foreach (Sample s in drive)
            {
                int n = (int)Math.Floor((s.Along - Straight - from) / Section);
                float after = s.Along - Straight - n * Section;
                if (n > 0 && after >= from && after <= to && (n % 2 == 0 ? left : right))
                {
                    yield return s;
                }
            }
        }

        static float Slowest(List<Sample> drive, bool left, bool right) => AtCurves(drive, 0f, Curve, left, right).Min(s => s.Speed);

        static float Average(List<Sample> drive) => drive.Average(s => s.Speed);

        [Fact]
        public void DefaultsDriveAsBefore()
        {
            Style s = new Style();
            Assert.Equal(new[] { 0f, 1f, 1f, 1f, 0f, 1f, 0f }, new[] { s.Lane, s.LeftCurves, s.RightCurves, s.Throttle, s.TurnIn, s.Consistency, s.Pressure });
            Assert.Equal(Drive(Clean(), 30f).Last(), Drive(Clean(), 30f, pressed: 1f).Last());
        }

        [Fact]
        public void LanePicksASideOfTheRoad()
        {
            float left = Drive(Clean(s => s.Lane = -1f)).Average(s => s.Side), middle = Drive(Clean()).Average(s => s.Side), right = Drive(Clean(s => s.Lane = 1f)).Average(s => s.Side);
            Assert.True(left < middle - 1.5f && right > middle + 1.5f, $"{left:0.0}, {middle:0.0}, {right:0.0} m");
        }

        [Fact]
        public void CurvesEachWayHaveTheirOwnSpeed()
        {
            List<Sample> drive = Drive(Clean(s => s.LeftCurves = 0.75f)), even = Drive(Clean());
            float left = Slowest(drive, true, false), right = Slowest(drive, false, true);
            Assert.True(left < right * 0.93f, $"left {left:0.0}, right {right:0.0} m/s");
            Assert.InRange(Slowest(even, true, false) / Slowest(even, false, true), 0.96f, 1.04f);
            Assert.InRange(right / Slowest(even, false, true), 0.97f, 1.03f);
        }

        [Fact]
        public void FastCurvesAreApartFromTightOnes()
        {
            Assert.Equal(new[] { 0f, 0f, 1f, 1f }, new[] { 0.02f, 1f / 150f, 1f / 400f, 0.0001f }.Select(b => RoadDriver.Fastness(b)));
            // The radius here is in between.
            float fast = Slowest(Drive(Clean(s => s.FastCurves = 1.3f)), true, true), even = Slowest(Drive(Clean()), true, true);
            Assert.InRange(fast / even, 1.03f, 1.1f);
        }

        [Fact]
        public void ThrottleSetsTheSpeedOutOfCurvesOnly()
        {
            List<Sample> soft = Drive(Clean(s => s.Throttle = 0.4f)), full = Drive(Clean());
            float a = AtCurves(soft, Curve + 120f, Curve + 160f).Average(s => s.Speed), b = AtCurves(full, Curve + 120f, Curve + 160f).Average(s => s.Speed);
            Assert.True(a < b - 2f, $"{a:0.0} and {b:0.0} m/s after curves");
            Assert.InRange(Slowest(soft, true, true) / Slowest(full, true, true), 0.97f, 1.03f);
        }

        [Fact]
        public void TurnInMovesToTheInsideEarlier()
        {
            // Left curves' inside is to the left.
            float At(float turnIn) => AtCurves(Drive(Clean(s => s.TurnIn = turnIn)), -30f, 30f, right: false).Average(s => s.Side);
            float early = At(1f), normal = At(0f), late = At(-1f);
            Assert.True(early < normal - 0.1f && normal < late - 0.1f, $"early {early:0.00}, normal {normal:0.00}, late {late:0.00} m");
        }

        [Fact]
        public void ConsistencyVariesCurveFromCurve()
        {
            float Spread(float consistency)
            {
                var speeds = AtCurves(Drive(Clean(s => s.Consistency = consistency), 110f), 0f, Curve).GroupBy(s => (int)(s.Along / (Straight + Curve))).Select(g => g.Min(s => s.Speed)).ToList();
                return speeds.Max() - speeds.Min();
            }
            float steady = Spread(1f), loose = Spread(0f);
            Assert.True(loose > steady + 2f, $"{steady:0.0} and {loose:0.0} m/s between curves");
        }

        [Fact]
        public void PressureCountsOnlyWithThePlayerBehind()
        {
            float calm = Average(Drive(Clean(s => s.Pressure = 1f))), plain = Average(Drive(Clean()));
            float harder = Average(Drive(Clean(s => s.Pressure = 1f), pressed: 1f)), softer = Average(Drive(Clean(s => s.Pressure = -1f), pressed: 1f));
            Assert.Equal(plain, calm, 3);
            Assert.True(harder > plain + 1f && softer < plain - 1f, $"{softer:0.0}, {plain:0.0}, {harder:0.0} m/s");
        }

        [Fact]
        public void PerfectIsFasterThanFastInCurves()
        {
            float perfect = Slowest(Drive(Style.Presets.Single(s => s.Name == "perfect")), true, true), fast = Slowest(Drive(Clean()), true, true);
            Assert.True(perfect > fast + 2f, $"{perfect:0.0} and {fast:0.0} m/s");
        }

        [Fact]
        public void EveryPresetStaysOnTheRoad()
        {
            foreach (Style preset in Style.Presets)
            {
                List<Sample> drive = Drive(preset.For("Takumi"), 40f, 1f);
                Assert.True(drive.Max(s => Math.Abs(s.Side)) < 8.5f && drive.Skip(60).Min(s => s.Speed) > 20f, $"{preset}: {drive.Max(s => Math.Abs(s.Side)):0.0} m, {drive.Min(s => s.Speed):0.0} m/s");
            }
        }
    }
}
