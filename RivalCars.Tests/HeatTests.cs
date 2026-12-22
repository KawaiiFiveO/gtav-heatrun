using System;
using System.IO;
using System.Windows.Forms;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    static class HeatSettings
    {
        public static HeatConfig From(string ini)
        {
            using (var dir = new TempDir())
            {
                return HeatConfig.Load(dir.File("HeatRun.ini", ini));
            }
        }
    }

    public class HeatConfigTests
    {
        [Fact]
        public void ShippedIniGivesTheDefaults()
        {
            string shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HeatRun.ini");
            Assert.True(File.Exists(shipped));
            foreach (HeatConfig c in new[] { HeatSettings.From(""), HeatConfig.Load(shipped) })
            {
                Assert.True(c.On);
                Assert.Equal(Keys.F8, c.Start);
                Assert.Equal(new[] { 40f, 25f, 15f }, c.HeatRaces);
                Assert.Equal(new[] { 10f, 5f, 1f, 20f, 2f }, new[] { c.HeatTakedown, c.HeatTrap, c.HeatTrapPer10, c.HeatEscape, c.HeatEscapeTakedown });
                Assert.Equal(0.5f, c.HeatBonus);
                Assert.Equal(new[] { 1000, 500, 250 }, c.Races);
                Assert.Equal(new[] { 200, 100, 10, 300, 10, 250, 0 }, new[] { c.Takedown, c.ComboStep, c.TrapPerKmh, c.Escape, c.EscapePerSecond, c.RivalWreck, c.Best });
                Assert.Equal(new[] { 10f, 1.5f, 200f }, new[] { c.ComboTime, c.HotRace, c.TrapSpeed });
                Assert.Equal(new[] { 0.02f, 0.3f, 0.5f }, new[] { c.HudX, c.HudY, c.HudSize });
            }
        }

        [Fact]
        public void ReadsAndLimitsValuesInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                HeatConfig c = HeatSettings.From("[HeatRun]\nOn = false\nStart = Ctrl+F7\n[Heat]\nHeatRace1 = 12.5\nHeatTakedown = 500\nHeatBonus = -5\n"
                    + "[Score]\nRace1 = -10\nTakedown = 9999999\nComboTime = 2.5\nHotRace = 0\nBest = 1234\n[Police]\nTrapSpeed = 5\n[Hud]\nX = 120\nSize = 0\n");
                Assert.False(c.On);
                Assert.Equal(Keys.Control | Keys.F7, c.Start);
                Assert.Equal(12.5f, c.HeatRaces[0]);
                Assert.Equal(100f, c.HeatTakedown);
                Assert.Equal(0f, c.HeatBonus);
                Assert.Equal(0, c.Races[0]);
                Assert.Equal(100000, c.Takedown);
                Assert.Equal(2.5f, c.ComboTime);
                Assert.Equal(1f, c.HotRace);
                Assert.Equal(1234, c.Best);
                Assert.Equal(50f, c.TrapSpeed);
                Assert.Equal(1f, c.HudX);
                Assert.Equal(0.2f, c.HudSize);
            });
        }

        [Fact]
        public void KeyCanBeTurnedOff() => Assert.Equal(Keys.None, HeatSettings.From("[HeatRun]\nStart = None\n").Start);
    }

    public class HeatMeterTests
    {
        static HeatMeter New(string ini = "") => new HeatMeter(HeatSettings.From(ini));

        [Fact]
        public void FullMeterRaisesTheLevelAndEmpties()
        {
            HeatMeter heat = New();
            Assert.False(heat.Race(1));
            Assert.False(heat.Race(1));
            Assert.Equal(80f, heat.Meter);
            Assert.True(heat.Race(1));
            Assert.Equal(1, heat.Level);
            Assert.Equal(0f, heat.Meter);
        }

        [Fact]
        public void StopsAtTheTopLevelWithTheMeterFull()
        {
            HeatMeter heat = New("[Heat]\nHeatTakedown = 100\n");
            for (int i = 0; i < HeatMeter.MaxLevel; i++)
            {
                Assert.True(heat.Takedown());
            }
            Assert.False(heat.Takedown());
            Assert.False(heat.Takedown());
            Assert.Equal(HeatMeter.MaxLevel, heat.Level);
            Assert.Equal(100f, heat.Meter);
        }

        [Theory]
        [InlineData(0, 0f)]
        [InlineData(1, 40f)]
        [InlineData(3, 15f)]
        [InlineData(4, 0f)]
        public void OnlyTheFirstThreePlacesCount(int place, float meter)
        {
            HeatMeter heat = New();
            heat.Race(place);
            Assert.Equal(meter, heat.Meter);
        }

        [Theory]
        [InlineData(199f, 0f)]
        [InlineData(200f, 5f)]
        [InlineData(250f, 10f)]
        public void TrapsCountFromTrapSpeed(float kmh, float meter)
        {
            HeatMeter heat = New();
            heat.Trap(kmh);
            Assert.Equal(meter, heat.Meter, 3);
        }

        [Fact]
        public void EscapeCountsTakedowns()
        {
            HeatMeter heat = New();
            heat.Escape(3);
            Assert.Equal(26f, heat.Meter, 3);
        }
    }

    public class RunScoreTests
    {
        static RunScore New(string ini = "") => new RunScore(HeatSettings.From(ini));

        [Fact]
        public void HeatRaisesPoints()
        {
            RunScore score = New();
            Assert.Equal(1000, score.Race(1, false, 0));
            Assert.Equal(2000, score.Race(1, false, 2));
            Assert.Equal(3000, score.AtRisk);
        }

        [Fact]
        public void HotRacesAreWorthMore()
        {
            RunScore score = New();
            Assert.Equal(1500, score.Race(1, true, 0));
            Assert.Equal(1125, score.Race(2, true, 1));
            Assert.Equal(0, score.Race(4, true, 1));
        }

        [Fact]
        public void TakedownsInARowAreWorthMore()
        {
            RunScore score = New();
            Assert.Equal(200, score.Takedown(1000, 0));
            Assert.Equal(300, score.Takedown(11000, 0));
            Assert.Equal(400, score.Takedown(20000, 0));
            Assert.True(score.InCombo(30000));
            Assert.False(score.InCombo(30001));
            Assert.Equal(200, score.Takedown(30001, 0));
            Assert.Equal(1, score.Combo);
        }

        [Fact]
        public void ScoresTrapsEscapesAndRivals()
        {
            RunScore score = New();
            Assert.Equal(0, score.Trap(180f, 0));
            Assert.Equal(450, score.Trap(245f, 0));
            Assert.Equal(900, score.Escape(60f, 0));
            Assert.Equal(375, score.RivalWreck(1));
        }

        [Fact]
        public void BankingKeepsPointsAndLosingDoesNot()
        {
            RunScore score = New("[Score]\nBest = 1200\n");
            score.Race(1, false, 0);
            Assert.Equal(1000, score.Bank());
            Assert.Equal(new[] { 0, 1000, 1200 }, new[] { score.AtRisk, score.Banked, score.Best });
            score.Race(2, false, 0);
            Assert.Equal(500, score.Lose());
            Assert.Equal(new[] { 0, 1000, 1200 }, new[] { score.AtRisk, score.Banked, score.Best });
            score.Race(2, false, 0);
            score.Bank();
            Assert.Equal(new[] { 0, 1500, 1500 }, new[] { score.AtRisk, score.Banked, score.Best });
        }

        [Fact]
        public void LosingEndsTheCombo()
        {
            RunScore score = New();
            score.Takedown(1000, 0);
            score.Lose();
            Assert.False(score.InCombo(1500));
            Assert.Equal(200, score.Takedown(2000, 0));
        }
    }
}
