using System;
using System.IO;
using System.Windows.Forms;
using Xunit;

namespace RadarDetector.Tests
{
    public class ConfigTests
    {
        [Theory]
        [InlineData("F6", Keys.F6)]
        [InlineData("Ctrl+F6", Keys.Control | Keys.F6)]
        [InlineData("alt+shift+k", Keys.Alt | Keys.Shift | Keys.K)]
        [InlineData("5", Keys.D5)]
        [InlineData("Ctrl+0", Keys.Control | Keys.D0)]
        [InlineData("NumPad5", Keys.NumPad5)]
        public void ParsesKeysWithModifiers(string text, Keys expected)
        {
            Assert.True(KeyName.TryParse(text, out Keys key));
            Assert.Equal(expected, key);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Ctrl")]
        [InlineData("NotAKey")]
        [InlineData("05")]
        [InlineData("116")]
        [InlineData("-5")]
        [InlineData("XButton1")]
        [InlineData("Ctrl+LButton")]
        public void RejectsOtherKeys(string text)
        {
            Assert.False(KeyName.TryParse(text, out _));
        }

        [Fact]
        public void ShippedIniGivesTheDefaults()
        {
            Culture.Run("pt-BR", () =>
            {
                using (var dir = new TempDir())
                {
                    Config empty = Config.Load(dir.File("missing.ini"));
                    // The runner loads the test DLL from a copy elsewhere, without the INI.
                    string shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RadarDetector.ini");
                    Assert.True(File.Exists(shipped), shipped);
                    Config read = Config.Load(shipped);
                    Assert.Equal(empty.Mode, read.Mode);
                    Assert.Equal(DetectorMode.Arcade, read.Mode);
                    Assert.Equal(new[] { Placement.Shifts, Placement.Shifts }, new[] { empty.Placement, read.Placement });
                    var run = new System.Collections.Generic.Dictionary<string, string> { ["Placement"] = "Adversarial", ["MovingChance"] = "12.5" };
                    Config given = Config.Load(shipped, run);
                    Assert.Equal(Placement.Adversarial, given.Placement);
                    Assert.Equal(0.125f, given.MovingChance, 4);
                    run["Placement"] = "None";
                    Assert.Equal(Placement.None, Config.Load(shipped, run).Placement);
                    Assert.Equal(read.TrapRange, given.TrapRange);
                    Assert.Equal(empty.MuteKey, read.MuteKey);
                    Assert.Equal(empty.HideKey, read.HideKey);
                    Assert.Equal(Keys.Shift | Keys.F6, read.HideKey);
                    Assert.Equal(empty.Scale, read.Scale);
                    Assert.Equal(empty.Volume, read.Volume);
                    Assert.Equal(empty.MutedVolume, read.MutedVolume);
                    Assert.Equal(empty.LaserVolume, read.LaserVolume);
                    Assert.Equal(empty.LaserQuietVolume, read.LaserQuietVolume);
                    Assert.Equal(0f, read.MutedVolume);
                    Assert.False(read.DebugAlwaysDetector);
                    Assert.False(read.DebugAlwaysAllBogeys || empty.DebugAlwaysAllBogeys);
                    Assert.Equal(0f, read.SensitivityDb, 4);
                    Assert.Equal(empty.TrapRange, read.TrapRange);
                    Assert.Equal(empty.TwoAntennaChance, read.TwoAntennaChance);
                    Assert.Equal(empty.LaserChance, read.LaserChance);
                    Assert.Equal(0.05f, read.LaserChance, 4);
                    Assert.Equal(empty.BackscatterRange, read.BackscatterRange);
                    Assert.Equal(4f, read.LaserInterval);
                    Assert.Equal(4f, read.InstantOnInterval);
                    Assert.Equal(empty.InstantOnInterval, read.InstantOnInterval);
                    Assert.True(read.ClockTraffic && empty.ClockTraffic);
                    Assert.Equal(30f, read.DropWantedAfter);
                    Assert.Equal(30f, empty.DropWantedAfter);
                    Assert.Equal(200f, read.DropWantedSpeed);
                    Assert.Equal(200f, empty.DropWantedSpeed);
                    Assert.Equal(empty.LaserInterval, read.LaserInterval);
                    Assert.Equal(empty.ClassChance, read.ClassChance);
                    Assert.Equal(empty.LiveSpeed, read.LiveSpeed);
                    Assert.True(read.HalfStar && empty.HalfStar);
                    Assert.Equal(new[] { 0f, 0f, 1f }, new[] { read.HalfStarX, read.HalfStarY, read.HalfStarScale });
                    Assert.Equal(new[] { 0f, 0f, 1f }, new[] { empty.HalfStarX, empty.HalfStarY, empty.HalfStarScale });
                    Assert.True(read.On);
                    Assert.Equal(empty.On, read.On);
                    Assert.Equal(Keys.Control | Keys.F6, read.PowerKey);
                    Assert.Equal(empty.PowerKey, read.PowerKey);
                    Assert.Equal(SpeedUnit.Mph, empty.Unit);
                    Assert.Equal(empty.Unit, read.Unit);
                    Assert.Equal(0.8f, read.Volume);
                    Assert.Equal(0.6f, read.ChanceFor(7), 4);
                    Assert.Equal(0f, read.ChanceFor(18));
                }
            });
        }

        [Fact]
        public void ReadsValuesAndClampsThem()
        {
            Culture.Run("pt-BR", () =>
            {
                using (var dir = new TempDir())
                {
                    File.WriteAllText(dir.File("a.ini"), "[Detector]\nOn = false\nMode = realistic\nSensitivity = 200\n[Display]\nScale = 1.5\nAnchor = BottomRight\nLiveSpeed = true\nSpeedUnit = KPH\nHalfStar = false\nHalfStarX = 2.5\nHalfStarScale = 9\n[Sound]\nVolume = 3\n[Chance]\nSuper = 150\n[Radar]\nLaserChance = 150\nBackscatterRange = -5\nLaserInterval = 0\nInstantOnInterval = 1\nClockTraffic = false\nDropWantedAfter = 9999\nDropWantedSpeed = 10\n[Keys]\nMute = None\n[Debug]\nAlwaysAllBogeys = true\n");
                    Config c = Config.Load(dir.File("a.ini"));
                    Assert.Equal(DetectorMode.Realistic, c.Mode);
                    Assert.False(c.On);
                    Assert.Equal(20f * (float)System.Math.Log10(2), c.SensitivityDb, 3);
                    Assert.Equal(1.5f, c.Scale);
                    Assert.Equal(Anchor.BottomRight, c.Anchor);
                    Assert.True(c.LiveSpeed);
                    Assert.Equal(SpeedUnit.Kph, c.Unit);
                    Assert.False(c.HalfStar);
                    Assert.Equal(2.5f, c.HalfStarX);
                    Assert.Equal(4f, c.HalfStarScale);
                    Assert.Equal(1f, c.Volume);
                    Assert.Equal(1f, c.ChanceFor(7));
                    Assert.Equal(1f, c.LaserChance);
                    Assert.Equal(0f, c.BackscatterRange);
                    Assert.Equal(0.5f, c.LaserInterval);
                    Assert.Equal(1.5f, c.InstantOnInterval);
                    Assert.False(c.ClockTraffic);
                    Assert.Equal(600f, c.DropWantedAfter);
                    Assert.Equal(50f, c.DropWantedSpeed);
                    Assert.Equal(Keys.None, c.MuteKey);
                    Assert.True(c.DebugAlwaysAllBogeys);
                }
            });
        }
    }
}
