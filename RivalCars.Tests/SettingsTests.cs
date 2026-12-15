using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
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
                Assert.Equal(empty.CarChoice, read.CarChoice);
                Assert.Equal("", read.Profile);
                Assert.Equal(empty.Profile, read.Profile);
                Assert.Equal(empty.TestKeys, read.TestKeys);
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
        static CarPool Pool(params (int Hash, float Top, bool AddOn)[] cars)
        {
            var pool = new CarPool();
            pool.Cars.AddRange(cars.Select(c => new PoolCar { Hash = c.Hash, Top = c.Top, AddOn = c.AddOn }));
            return pool;
        }

        [Fact]
        public void MatchesCarsCloseInTopSpeedAndNotThePlayersModel()
        {
            CarPool pool = Pool((1, 325f, true), (2, 329f, true), (3, 305f, true), (4, 319f, true), (5, 205f, false), (6, 210f, false), (7, 215f, false));
            Assert.Equal(new[] { 2, 3, 4 }, pool.Matching(1, 325f).Select(c => c.Hash).OrderBy(h => h));
            Assert.Equal(new[] { 5, 6, 7 }, pool.Matching(99, 212f).Select(c => c.Hash).OrderBy(h => h));
        }

        [Fact]
        public void TakesTheClosestWhenNoneMatch()
        {
            CarPool pool = Pool((1, 200f, false), (2, 210f, false), (3, 220f, false), (4, 230f, false));
            Assert.Equal(new[] { 2, 3, 4 }, pool.Matching(99, 400f).Select(c => c.Hash).OrderBy(h => h));
        }

        [Fact]
        public void RandomChoiceGivesAddOnsHalfTheTime()
        {
            CarPool pool = Pool((1, 300f, true), (2, 200f, false), (3, 200f, false), (4, 200f, false));
            var random = new Random(4);
            int addOns = Enumerable.Range(0, 2000).Count(_ => pool.Pick(random, false, 0, 0f).AddOn);
            Assert.InRange(addOns, 900, 1100);
            Assert.Null(Pool().Pick(random, true, 0, 300f));
        }
    }
}
