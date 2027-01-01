using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    /// <summary>Empty folder in the temp folder, deleted with its files on Dispose.</summary>
    sealed class TempDir : IDisposable
    {
        public readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RivalCars.Tests", Guid.NewGuid().ToString("N"));

        public TempDir()
        {
            Directory.CreateDirectory(Path);
        }

        public string File(string name, string text = null)
        {
            string path = System.IO.Path.Combine(Path, name);
            if (text != null)
            {
                System.IO.File.WriteAllText(path, text);
            }
            return path;
        }

        public void Dispose()
        {
            Directory.Delete(Path, true);
        }
    }

    static class Culture
    {
        /// <summary>Runs action with the thread's culture set to name, such as pt-BR, where "1.5" is not a decimal.</summary>
        public static void Run(string name, Action action)
        {
            CultureInfo old = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
            try
            {
                action();
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = old;
            }
        }
    }

    public class RunSettingsTests
    {
        static string Shipped(string name) => File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name));

        [Fact]
        public void ShippedOnesAreForRunsOnly()
        {
            RunSettings rivals = RunSettings.ForRivalCars(Shipped("HeatRun.ini"), Shipped("RivalCars.ini")), radar = RunSettings.ForRadarDetector(Shipped("HeatRun.ini"), Shipped("RadarDetector.ini"));
            Assert.Equal(new[] { "ChallengeChance = 100", "Interval = 30" }, rivals.Values.Select(v => v.Key + " = " + v.Value).OrderBy(v => v));
            Assert.Equal(new[] { "Placement = Adversarial" }, radar.Values.Select(v => v.Key + " = " + v.Value));
            Assert.Empty(rivals.Problems.Concat(radar.Problems));
            Culture.Run("pt-BR", () =>
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RivalCars.ini");
                Config own = Config.Load(path), run = Config.Load(path, rivals.Values);
                Assert.Equal(new[] { 60f, 0.75f, 30f, 1f }, new[] { own.Interval, own.ChallengeChance, run.Interval, run.ChallengeChance });
                Assert.Equal(new[] { own.MaxRivals, own.Range, own.Speed }, new[] { run.MaxRivals, run.Range, run.Speed });
            });
        }

        [Fact]
        public void ReadsItsSectionOnlyAndLeavesOutEmptyOnes()
        {
            RunSettings settings = RunSettings.ForRivalCars("Interval = 1\n[Police]\nRange = 3\n[rivalcars]\n; Speed = 50\nSpeed = 87.5\r\nModels = \nCarChoice=Random\n[Debug]\nLog = true\n", "[Rivals]\nSpeed = 100\nModels =\nCarChoice = Match\n");
            Assert.Equal(new[] { "CarChoice=Random", "Speed=87.5" }, settings.Values.Select(v => v.Key + "=" + v.Value).OrderBy(v => v));
            Assert.Empty(settings.Problems);
        }

        [Fact]
        public void KeepsSomeSettingsAndReportsWrongNames()
        {
            RunSettings settings = RunSettings.ForRivalCars("[RivalCars]\nOn = false\nrelearn = true\nIntervall = 20\n", "[Rivals]\nOn = true\nInterval = 60\n[RivalProfile]\nRelearn = false\n");
            Assert.Equal(new[] { "Intervall" }, settings.Values.Keys);
            Assert.Equal(3, settings.Problems.Count);
            Assert.Contains("Intervall isn't in RivalCars.ini", settings.Problems);
            Assert.Empty(RunSettings.ForRivalCars("[RivalCars]\nAutopilot = F4\nAutopilotProfile = fast\n", "").Values);
            Assert.Empty(RunSettings.ForRadarDetector("[RadarDetector]\nMute = F1\nOn = false\n", "").Values);
        }

        [Fact]
        public void NoPoliceLeavesOutSpeedTraps()
        {
            string own = Shipped("RadarDetector.ini");
            Assert.Equal("None", RunSettings.ForRadarDetector("[RadarDetector]\nplacement = Adversarial\n", own, true).Values["Placement"]);
            Assert.Equal("None", RunSettings.ForRadarDetector("", own, true).Values["Placement"]);
            Assert.Empty(RunSettings.ForRadarDetector("", own).Values);
        }

        /// <summary>A run's settings have no section.</summary>
        [Theory]
        [InlineData("RivalCars.ini")]
        [InlineData("RadarDetector.ini")]
        public void NamesAreInOneSectionOnly(string ini)
        {
            string[] names = RunSettings.Lines(Shipped(ini)).Select(l => l.Name).ToArray();
            Assert.True(names.Length > 20);
            Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
    }

    public class ConfigTests
    {
        [Fact]
        public void ShippedIniGivesTheDefaults()
        {
            using (var dir = new TempDir())
            {
                Config empty = Config.Load(dir.File("missing.ini"));
                string shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RivalCars.ini");
                Assert.True(File.Exists(shipped));
                Config read = Config.Load(shipped);
                Assert.Equal(1f, read.Speed);
                Assert.Equal(empty.Speed, read.Speed);
                Assert.Equal(0.1f, read.RainSlowdown, 4);
                Assert.Equal(empty.RainSlowdown, read.RainSlowdown);
                Assert.Equal(CarChoice.Match, read.CarChoice);
                Assert.True(read.Learn && empty.Learn && !read.Relearn && !empty.Relearn);
                Assert.Equal(new[] { 50f, 50f }, new[] { read.LearnDistance, empty.LearnDistance });
                Assert.Equal(new[] { "Player", "Player" }, new[] { read.PlayerName, empty.PlayerName });
                Assert.Equal(empty.CarChoice, read.CarChoice);
                Assert.Equal("", read.Profile);
                Assert.Equal(empty.Profile, read.Profile);
                foreach (Config c in new[] { empty, read })
                {
                    Assert.True(c.On && c.Blips && c.GameCars && c.AddOnCars);
                    Assert.Equal(Keys.None, c.Power);
                    Assert.Equal(60f, c.NameTags);
                    Assert.True(c.Advantage);
                    Assert.Equal(new[] { 0.02f, 0.16f, 0.5f }, new[] { c.AdvantageX, c.AdvantageY, c.AdvantageSize });
                    Assert.Equal(3, c.MaxRivals);
                    Assert.Equal(60f, c.Interval);
                    Assert.Equal(0.1f, c.OncomingChance, 4);
                    Assert.Equal(0.15f, c.GroupChance, 4);
                    Assert.Equal(0.75f, c.ChallengeChance);
                    Assert.Equal(0.5f, c.DetectorChance);
                    Assert.Equal(130f, c.SlowSpeed);
                    Assert.Equal(200f, c.ChallengeMaxSpeed);
                    Assert.Equal(0.7f, c.AheadSpeed, 4);
                    Assert.Equal(500f, c.Range);
                    Assert.Equal(0.85f, c.FollowChance, 4);
                    Assert.Equal(0.25f, c.ShortcutChance, 4);
                    Assert.Equal(0.5f, c.AddOnShare);
                    Assert.Empty(c.Models);
                    Assert.Empty(c.Exclude);
                }
                foreach (Config c in new[] { empty, read })
                {
                    Assert.False(c.TestKeys || c.Overlay || c.Lines || c.Log);
                    Assert.Equal(Keys.None, c.Autopilot);
                    Assert.Equal("player", c.AutopilotProfile);
                }
            }
        }

        [Fact]
        public void ReadsAndLimitsValuesInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                using (var dir = new TempDir())
                {
                    Config c = Config.Load(dir.File("a.ini", "[Rivals]\nSpeed = 87.5\nRainSlowdown = 20\nCarChoice = Random\nProfile = reckless\n"));
                    Assert.Equal(0.875f, c.Speed, 4);
                    Assert.Equal(0.2f, c.RainSlowdown, 4);
                    Assert.Equal(CarChoice.Random, c.CarChoice);
                    Assert.Equal("reckless", c.Profile);
                    c = Config.Load(dir.File("b.ini", "[Rivals]\nSpeed = 900\nRainSlowdown = -5\n"));
                    Assert.Equal(1.6f, c.Speed, 4);
                    Assert.Equal(0f, c.RainSlowdown);
                    c = Config.Load(dir.File("c.ini", "[Rivals]\nPower = Ctrl+F7\nMaxRivals = 40\nInterval = 0\nGroupChance = 120\nChallengeMaxSpeed = 20\nAheadSpeed = 120\nDetectorChance = 150\nSlowSpeed = 5\nNameTags = -20\nRange = 20\n"
                        + "[Advantage]\nShow = false\nX = 120\nSize = 0\n[Cars]\nModels = por959, f4090 ,\nExclude = adder\n"
                        + "[Debug]\nAutopilot = Shift+F9\nAutopilotProfile = 7AV0-ZYS9-HYZY-QPRT \n"));
                    Assert.Equal(Keys.Shift | Keys.F9, c.Autopilot);
                    Assert.Equal("7AV0-ZYS9-HYZY-QPRT", c.AutopilotProfile);
                    Assert.Equal(Keys.Control | Keys.F7, c.Power);
                    Assert.Equal(6, c.MaxRivals);
                    Assert.Equal(10f, c.Interval);
                    Assert.Equal(1f, c.GroupChance);
                    Assert.Equal(100f, c.ChallengeMaxSpeed);
                    Assert.Equal(0.95f, c.AheadSpeed, 4);
                    Assert.Equal(1f, c.DetectorChance);
                    Assert.Equal(60f, c.SlowSpeed);
                    Assert.Equal(0f, c.NameTags);
                    Assert.False(c.Advantage);
                    Assert.Equal(1f, c.AdvantageX);
                    Assert.Equal(0.2f, c.AdvantageSize);
                    Assert.Equal(500f, c.Range);
                    Assert.Equal(new[] { "por959", "f4090" }, c.Models);
                    Assert.Equal(new[] { "adder" }, c.Exclude);
                }
            });
        }

        [Theory]
        [InlineData(0f, 1f)]
        [InlineData(0.5f, 0.95f)]
        [InlineData(1f, 0.9f)]
        [InlineData(3f, 0.9f)]
        public void RainSlowsRivalsByItsLevel(float rain, float expected)
        {
            Assert.Equal(expected, new Config { RainSlowdown = 0.1f }.InRain(rain), 4);
        }
    }

    public class StyleTests
    {
        [Fact]
        public void PresetsAreWrittenOnceAndReadBack()
        {
            Culture.Run("pt-BR", () =>
            {
                using (var dir = new TempDir())
                {
                    List<Style> read = Style.LoadAll(dir.Path);
                    foreach (Style preset in Style.Presets)
                    {
                        Style back = read.Single(s => s.Name == preset.Name);
                        Assert.Equal(preset.Pace, back.Pace, 3);
                        Assert.Equal(preset.Braking, back.Braking, 3);
                        Assert.Equal(preset.Oncoming, back.Oncoming, 3);
                        Assert.Equal(preset.CarHits, back.CarHits, 3);
                    }
                    File.WriteAllText(dir.File("fast.ini"), "Pace = 0.5\n");
                    Assert.Equal(0.5f, Style.LoadAll(dir.Path).Single(s => s.Name == "fast").Pace);
                }
            });
        }

        [Fact]
        public void FilesWithNoComposureHaveThatOfTheirPreset()
        {
            using (var dir = new TempDir())
            {
                foreach ((string name, string text, float composure) in new[] { ("Reckless", "Pace = 0.9\n", 0.7f), ("reckless-left", "Composure = 1.6\n", 1.6f), ("friend", "Pace = 0.9\n", 1f), ("player", "Pace = 0.9\n", 2f), ("Player", "Composure = 1.2\n", 1.2f) })
                {
                    Assert.Equal(composure, Style.Load(dir.File(name + ".ini", text)).Composure);
                }
            }
        }

        [Fact]
        public void PlayersHaveTheMostComposure()
        {
            Style code = Style.Find(Style.Presets, "7AV0-ZYS9-HYZY-QPRT");
            Assert.Equal(new[] { 2f, 2f, 2f }, new[] { code.Composure, code.For("Kat").Composure, new Learner().Style().Composure });
            Assert.Equal(2f, Style.Presets.Max(s => s.Composure));
        }

        [Fact]
        public void FindsAProfileByNameOrCode()
        {
            Assert.Equal("reckless", Style.Find(Style.Presets, "Reckless").Name);
            Assert.Equal(1.035f, Style.Find(Style.Presets, "7AV0-ZYS9-HYZY-QPRT").Pace, 3);
            Assert.Null(Style.Find(Style.Presets, "player"));
            Assert.Null(Style.Find(Style.Presets, ""));
        }

        [Fact]
        public void SharedProfilesAreLimited()
        {
            using (var dir = new TempDir())
            {
                Style s = Style.Load(dir.File("friend.ini", "; Pace = 0.4\npace = 99\nDrift = -3\nWeaving = fast\n"));
                Assert.Equal("friend", s.Name);
                Assert.Equal(1.1f, s.Pace);
                Assert.Equal(0f, s.Drift);
                Assert.Equal(new Style().Weaving, s.Weaving);
            }
        }
    }

    public class CarPoolTests
    {
        static readonly Config Match = new Config { CarChoice = CarChoice.Match, GameCars = true, AddOnCars = true, AddOnShare = 0.5f };
        static readonly Config Random = new Config { CarChoice = CarChoice.Random, GameCars = true, AddOnCars = true, AddOnShare = 0.5f };

        static CarPool Pool(params PoolCar[] cars)
        {
            var pool = new CarPool();
            pool.Cars.AddRange(cars);
            return pool;
        }

        static PoolCar Car(int hash, float top, bool addOn = false) => new PoolCar { Hash = hash, Top = top, AddOn = addOn };

        /// <summary>Every car picked in 500 tries, in order.</summary>
        static int[] Picked(CarPool pool, Config config, int playerHash = 0, float playerTop = 0f, float pace = 1f)
        {
            var random = new Random(4);
            return Enumerable.Range(0, 500).Select(_ => pool.Pick(random, config, playerHash, playerTop, pace)?.Hash ?? 0).Distinct().OrderBy(h => h).ToArray();
        }

        [Fact]
        public void MatchesCarsCloseInTopSpeedAndNotThePlayersModel()
        {
            CarPool pool = Pool(Car(1, 325f, true), Car(2, 329f, true), Car(3, 305f, true), Car(4, 319f, true), Car(5, 205f), Car(6, 210f), Car(7, 215f));
            Assert.Equal(new[] { 2, 3, 4 }, Picked(pool, Match, 1, 325f));
            Assert.Equal(new[] { 5, 6, 7 }, Picked(pool, Match, 99, 212f));
        }

        /// <summary>A careful style gets a faster car, and drives it about as fast as the player's can go.</summary>
        [Fact]
        public void MatchesTheSpeedAStyleDrivesAt()
        {
            CarPool pool = Pool(Car(1, 331f), Car(2, 327f), Car(3, 325f), Car(4, 300f), Car(5, 285f), Car(6, 280f), Car(7, 275f));
            Assert.Equal(new[] { 1, 2, 3, 4 }, Picked(pool, Match, 99, 285f, 0.88f));
            Assert.Equal(new[] { 5, 6, 7 }, Picked(pool, Match, 99, 270f, 1.03f).Intersect(new[] { 1, 2, 3, 5, 6, 7 }));
        }

        [Fact]
        public void TakesTheClosestWhenNoneMatch()
        {
            CarPool pool = Pool(Car(1, 200f), Car(2, 210f), Car(3, 220f), Car(4, 230f));
            Assert.Equal(new[] { 2, 3, 4 }, Picked(pool, Match, 99, 400f));
        }

        [Fact]
        public void RandomChoiceGivesAddOnsTheirShare()
        {
            CarPool pool = Pool(Car(1, 300f, true), Car(2, 200f), Car(3, 200f), Car(4, 200f));
            var random = new Random(4);
            int addOns = Enumerable.Range(0, 2000).Count(_ => pool.Pick(random, Random, 0, 0f, 1f).AddOn);
            Assert.InRange(addOns, 900, 1100);
            Assert.Null(Pool().Pick(random, Match, 0, 300f, 1f));
        }

        [Fact]
        public void UsesTheCarsTheSettingsAllow()
        {
            PoolCar truck = Car(5, 120f), excluded = Car(6, 200f), left = Car(7, 120f);
            truck.Listed = truck.OnlyListed = left.OnlyListed = excluded.Excluded = true;
            CarPool pool = Pool(Car(1, 300f, true), Car(2, 200f), truck, excluded, left);
            Assert.Equal(new[] { 1, 2, 5 }, Picked(pool, Random));
            Assert.Equal(new[] { 2, 5 }, Picked(pool, new Config { CarChoice = CarChoice.Random, GameCars = true, AddOnShare = 0.5f }));
            Assert.Equal(new[] { 5 }, Picked(pool, new Config { CarChoice = CarChoice.Match, AddOnShare = 0.5f }, 99, 300f));
        }
    }

    public class HeadStartTests
    {
        const float Dt = 1f / 60f, Kmh = 1f / 3.6f;

        /// <summary>Time until the rival speeds up, s; until then, it drives at its cap.</summary>
        static float CatchUpTime(float gap, Func<float, float> playerKmh)
        {
            var start = new HeadStart(0.7f, playerKmh(0f) * Kmh);
            float time = 0f;
            while (!start.Over)
            {
                float player = playerKmh(time) * Kmh;
                gap += (start.Cap - player) * Dt;
                time += Dt;
                start.Update(Dt, gap, player);
            }
            Assert.Equal(float.MaxValue, start.Cap);
            return time;
        }

        [Theory]
        [InlineData(300f, 250f)]
        [InlineData(450f, 250f)]
        [InlineData(450f, 300f)]
        public void PlayerCatchesUpSoon(float gap, float kmh) => Assert.InRange(CatchUpTime(gap, t => kmh), 5f, 20f);

        [Fact]
        public void StaysWithinReachOfAPlayerWhoSlows() => Assert.InRange(CatchUpTime(400f, t => Math.Max(160f, 270f - t * 20f)), 15f, 35f);

        [Fact]
        public void DrivesOnWithoutThePlayer()
        {
            Assert.InRange(CatchUpTime(300f, t => 0f), 44f, 46f);
            Assert.Equal(80f, new HeadStart(0.7f, 0f).Cap / Kmh, 2);
        }

        [Fact]
        public void ChangesSpeedSmoothly()
        {
            var start = new HeadStart(0.7f, 75f);
            float before = start.Cap;
            start.Update(0.1f, 400f, 20f);
            Assert.InRange(before - start.Cap, 0.4f, 0.6f);
        }
    }

    public class RadarBrakeTests
    {
        const float Dt = 1f / 60f, Slow = 130f / 3.6f, Speed = 250f / 3.6f;
        static readonly int[] Ka = { RadarBrake.Ka, 4 };

        /// <summary>Time until it starts or stops braking, s.</summary>
        static float Until(RadarBrake brake, int[] alert, float speed = Speed)
        {
            float time = 0f;
            while (!brake.Update(Dt, alert, speed, Slow))
            {
                time += Dt;
                Assert.True(time < 60f);
            }
            return time;
        }

        [Fact]
        public void BrakesAfterAMomentAndSpeedsUpAfterTheAlert()
        {
            var times = Enumerable.Range(0, 100).Select(seed => Until(new RadarBrake(new Random(seed)), Ka)).ToList();
            Assert.InRange(times.Min(), 0.45f, 0.7f);
            Assert.InRange(times.Max(), 1.3f, 1.55f);
            var brake = new RadarBrake(new Random(1));
            Until(brake, Ka);
            Assert.Equal(Slow, brake.Cap);
            Assert.InRange(Until(brake, null), 2.9f, 3.1f);
            Assert.False(brake.Braking);
            Assert.Equal(float.MaxValue, brake.Cap);
            Assert.InRange(Until(brake, Ka), 0.45f, 1.55f);
        }

        [Fact]
        public void KeepsSlowWhileAWeakAlertLasts()
        {
            var brake = new RadarBrake(new Random(1));
            int[] weak = { RadarBrake.Ka, 2 };
            Until(brake, weak);
            for (float t = 0f; t < 20f; t += Dt)
            {
                Assert.False(brake.Update(Dt, weak, Slow, Slow), $"speeds up after {t:0.0} s");
            }
        }

        [Fact]
        public void BrakesForAShortBurst()
        {
            var brake = new RadarBrake(new Random(1));
            brake.Update(Dt, Ka, Speed, Slow);
            Assert.InRange(Until(brake, null), 0.4f, 1.55f);
            Assert.True(brake.Braking);
        }

        [Fact]
        public void RunsFromItsShareOfAlerts()
        {
            var brake = new RadarBrake(new Random(1), 0.7f);
            int braked = 0, ran = 0;
            for (int i = 0; i < 400; i++)
            {
                Until(brake, Ka);
                Assert.True(brake.Braking != brake.Running);
                Assert.Equal(brake.Braking ? Slow : float.MaxValue, brake.Cap);
                bool ranNow = brake.Running;
                braked += ranNow ? 0 : 1;
                ran += ranNow ? 1 : 0;
                for (float t = 0f; t < 4f; t += Dt)
                {
                    // One choice for the whole alert.
                    brake.Update(Dt, t < 0.5f ? Ka : null, Speed, Slow);
                }
                Assert.False(brake.Braking || brake.Running);
            }
            Assert.InRange(braked / (float)(braked + ran), 0.63f, 0.77f);
        }

        [Theory]
        [InlineData(RadarBrake.K, 1, 120f, true)]
        [InlineData(RadarBrake.Laser, 1, 120f, true)]
        [InlineData(RadarBrake.Ka, 2, 180f, false)]
        [InlineData(RadarBrake.Ka, 3, 180f, true)]
        [InlineData(RadarBrake.Ka, 2, 280f, true)]
        [InlineData(RadarBrake.Ka, 1, 280f, false)]
        public void WeakKaCountsOnlyAtHighSpeed(int band, int segments, float kmh, bool counts) =>
            Assert.Equal(counts, RadarBrake.Counts(band, segments, kmh / 3.6f));

        /// <summary>Speed trap: the detector's range, and the range it clocks at, m.</summary>
        [Theory]
        [InlineData(200f)]
        [InlineData(260f)]
        [InlineData(300f)]
        public void SlowsBeforeASpeedTrapClocksIt(float kmh)
        {
            const float Detected = 1500f, Clocked = 400f, ClockSpeed = 150f / 3.6f;
            var nodes = Enumerable.Range(0, 120).Select(i => new RoadNode(new Vector3(0f, i * 30f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(3))).ToList();
            for (int seed = 0; seed < 5; seed++)
            {
                var brake = new RadarBrake(new Random(seed));
                var driver = new RoadDriver(1f, 2.4f, new CarLimits { Top = kmh / 3.6f }, new Style { Pace = 1f, CarHits = 0f, WallHits = 0f }, new HumanRoads(), 1);
                Vector3 position = new Vector3(0f, 60f, 0f), velocity = new Vector3(0f, kmh / 3.6f, 0f), forward = new Vector3(0f, 1f, 0f);
                float trap = position.Y + Detected + 100f;
                for (int frame = 0; trap - position.Y > Clocked; frame++)
                {
                    float distance = trap - position.Y, margin = 20f * (float)Math.Log10(Detected / distance);
                    brake.Update(Dt, margin >= 0f ? new[] { RadarBrake.Ka, 1 + (int)(margin / 3f) } : null, velocity.Y, Slow);
                    driver.Cap = brake.Cap;
                    if (frame % 6 == 0)
                    {
                        driver.Plan(frame * Dt, nodes.GetRange(Math.Max(0, (int)(position.Y / 30f) - 2), 30), position, velocity, new List<Obstacle>(), (p, d, l, s) => new Room(-10f, 10f));
                    }
                    velocity = driver.Step(frame * Dt, Dt, position, velocity, forward, false).Velocity;
                    position += velocity * Dt;
                }
                Assert.True(velocity.Length() < ClockSpeed, $"{velocity.Length() * 3.6f:0} km/h at {Clocked} m");
            }
        }
    }

    public class SpawnPlanTests
    {
        [Fact]
        public void IsDueByHighwayTimeAlone()
        {
            var plan = new SpawnPlan(new Random(1));
            for (int i = 0; i < 10000; i++)
            {
                Assert.False(plan.Due(1f, false, 300f));
            }
            var waits = new List<float>();
            for (int n = 0; n < 400; n++)
            {
                float wait = 0f;
                while (!plan.Due(1f, true, 300f))
                {
                    wait += 1f;
                }
                waits.Add(wait);
                plan.Done();
            }
            Assert.InRange(waits.Average(), 280f, 320f);
            Assert.InRange(waits.Min(), 115f, 160f);
            Assert.InRange(waits.Max(), 440f, 485f);
        }

        [Fact]
        public void TriesAgainSoonAfterAFailure()
        {
            var plan = new SpawnPlan(new Random(1));
            Assert.True(plan.Due(1000f, true, 300f));
            plan.Failed();
            Assert.False(plan.Due(5f, true, 300f));
            Assert.True(plan.Due(5f, true, 300f));
        }

        [Fact]
        public void TakesAShorterIntervalAtOnce()
        {
            var plan = new SpawnPlan(new Random(1));
            Assert.False(plan.Due(1f, true, 3000f));
            Assert.True(plan.Due(20f, true, 10f));
        }

        [Fact]
        public void OvertakesOnlyASlowerPlayer()
        {
            var plan = new SpawnPlan(new Random(1));
            Assert.Equal(SpawnKind.Overtaking, plan.Kind(0f, 120f, 280f));
            Assert.Equal(SpawnKind.Ahead, plan.Kind(0f, 270f, 280f));
            Assert.Equal(SpawnKind.Oncoming, plan.Kind(1f, 120f, 280f));
        }

        [Theory]
        [InlineData(40f, 0f, 20f, false)]
        [InlineData(150f, 0f, 20f, false)]
        [InlineData(170f, 0f, 20f, true)]
        [InlineData(40f, 5f, 20f, true)]
        [InlineData(-20f, 0f, 20f, true)]
        [InlineData(25f, 0f, 80f, true)]
        [InlineData(250f, 0f, -25f, false)]
        public void SpawnsWithTimeToAvoidAVehicleAhead(float ahead, float side, float speed, bool clears)
        {
            Assert.Equal(clears, SpawnPlan.Clears(ahead, side, speed, 80f));
            Assert.True(SpawnPlan.Reach(80f) > 250f);
        }

        [Fact]
        public void GroupsAreTwoOrThreeWithinTheRoomLeft()
        {
            var plan = new SpawnPlan(new Random(1));
            Assert.Equal(new[] { 2, 3 }, Enumerable.Range(0, 200).Select(_ => plan.Count(1f, 6)).Distinct().OrderBy(c => c));
            Assert.All(Enumerable.Range(0, 200).Select(_ => plan.Count(1f, 1)), c => Assert.Equal(1, c));
            Assert.All(Enumerable.Range(0, 200).Select(_ => plan.Count(0f, 6)), c => Assert.Equal(1, c));
        }
    }

    public class RadarHabitTests
    {
        const float Dt = 0.05f;

        /// <summary>The player's speed, km/h, over time with an alert from 1 s to until, and 5 s more.</summary>
        static bool?[] Drive(Func<float, float> kmh, float until = 9f, int segments = 4, bool wanted = false)
        {
            var habit = new RadarHabit();
            var told = new List<bool?>();
            for (float t = 0f; t < until + 5f; t += Dt)
            {
                bool? slowed = habit.Update(Dt, new[] { RadarBrake.Ka, t >= 1f && t < until ? segments : 0, 150 }, kmh(t) / 3.6f, wanted);
                if (slowed != null)
                {
                    told.Add(slowed);
                }
            }
            Assert.False(habit.Alerted);
            return told.ToArray();
        }

        [Fact]
        public void TellsSlowingFromRunning()
        {
            Assert.Equal(new bool?[] { true }, Drive(t => Math.Max(120f, 260f - Math.Max(0f, t - 2f) * 40f)));
            Assert.Equal(new bool?[] { false }, Drive(t => 260f));
            Assert.Equal(new bool?[] { false }, Drive(t => t > 3f ? 180f : 260f));
        }

        [Fact]
        public void LeavesOutAlertsThatTellNothing()
        {
            Assert.Empty(Drive(t => 120f));
            Assert.Empty(Drive(t => 260f, wanted: true));
            Assert.Empty(Drive(t => 260f, segments: 1));
            Assert.Empty(Drive(t => 260f, until: 2f));
        }

        [Fact]
        public void NeedsADetector()
        {
            var habit = new RadarHabit();
            Assert.Null(habit.Update(Dt, null, 80f, false));
            Assert.False(habit.Alerted);
            habit.Update(Dt, new[] { RadarBrake.K, 2, 150 }, 80f, false);
            Assert.True(habit.Alerted);
            habit.Reset();
            Assert.False(habit.Alerted);
        }
    }
}
