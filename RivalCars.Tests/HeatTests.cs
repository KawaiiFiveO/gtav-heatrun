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
                Assert.Equal(Keys.Shift | Keys.F8, c.Race);
                Assert.Equal(new[] { 5000f, 25f, 1000f, 400f }, new[] { c.RaceDistance, c.GoalRadius, c.RaceLeave, c.RaceTimeout });
                Assert.Equal(new[] { 60f, 180f, 0.5f, 0.03f }, new[] { c.StationSpeed, c.StationCooldown, c.CompassX, c.CompassY });
                Assert.True(c.Waypoint && c.StationBlips && c.ShowCompass);
                Assert.Equal(new[] { 1.5f, 0.05f }, new[] { c.FlipAfter, c.MostDent });
                Assert.Equal(new[] { 50f, 30f, 20f }, c.HeatRaces);
                Assert.Equal(RunMode.Endless, c.Mode);
                Assert.Equal(Keys.Control | Keys.F8, c.SwitchMode);
                Assert.Equal(new[] { 5, 0, 4 }, new[] { c.Repairs, c.BestYolo, c.HeliFrom });
                Assert.Equal(new[] { 60f, 120f, 250f, 350f / 3.6f }, new[] { c.HeliTime, c.HeliEvery, c.HeliView, c.HeliSpeed });
                Assert.Equal(60.0, c.PitSpin * 180.0 / Math.PI, 3);
                Assert.Equal(new[] { 15f, 10f, 1f, 20f, 5f, 0.5f }, new[] { c.HeatTakedown, c.HeatTrap, c.HeatTrapPer10, c.HeatEscape, c.HeatEscapeTakedown, c.HeatChase });
                Assert.Equal(0.5f, c.HeatBonus);
                Assert.Equal(new[] { 1000, 500, 250 }, c.Races);
                Assert.Equal(new[] { 200, 100, 10, 300, 10, 250, 0 }, new[] { c.Takedown, c.ComboStep, c.TrapPerKmh, c.Escape, c.EscapePerSecond, c.RivalWreck, c.Best });
                Assert.Equal(new[] { 10f, 1.5f, 200f }, new[] { c.ComboTime, c.HotRace, c.TrapSpeed });
                Assert.Equal(new[] { 0.02f, 0.3f, 0.5f }, new[] { c.HudX, c.HudY, c.HudSize });
                Assert.Equal(new[] { 2, 3, 4, 4, 5, 6 }, c.Patrols);
                Assert.Equal(new[] { 2, 3, 4, 5, 6, 8 }, c.Cops);
                Assert.Equal(HeatMeter.MaxLevel + 1, c.Cars.Length);
                Assert.Equal(new[] { "police", "police2", "sheriff" }, c.Cars[0]);
                Assert.Equal(new[] { "police4", "fbi", "fbi2" }, c.Cars[5]);
                Assert.Equal(new[] { 4f, 3.8f, 3.6f, 3.4f, 3.2f, 3f }, c.Damage);
                Assert.Equal(new[] { 0.25f, 80f, 3f }, new[] { c.RammedDamage, c.CopHealth, c.LostAfter });
                Assert.Equal(new[] { 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f }, c.CopPower);
                Assert.Equal(new[] { 80f, 90f, 100f, 110f, 120f, 140f }, c.View);
                Assert.Equal(new[] { 0.3f, 0.4f, 0.5f, 0.65f, 0.8f, 1f }, c.CatchPower);
                Assert.Equal(new[] { 6f, 6f, 6.5f, 7f, 7.5f, 8f }, c.EscapeTime);
                Assert.Equal(new[] { 350f, 600f, 6f, 20f, 400f, 10f, 100f, 150f }, new[] { c.AppearFrom, c.GiveUp, c.BackupEvery, c.PatrolEvery, c.WreckHealth, c.TakedownWindow, c.SpeedLimit, c.HighwayLimit });
                Assert.Equal(new[] { 15f, 10f, 4f, 0.6f }, new[] { c.BustSpeed, c.BustRange, c.BustTime, c.PlayerDamage });
                Assert.Equal(new[] { 1, 1, 1, 2, 2, 3 }, c.Attackers);
                Assert.Equal(new[] { 8f, 7f, 6f, 5f, 4f, 3f }, c.AttackEvery);
                Assert.Equal(new[] { 40f, 50f }, new[] { c.CatchUp, c.RamRange });
                Assert.Equal(new[] { 0.9f, 0.93f, 0.96f, 1f, 1.03f, 1.06f }, c.CopTop);
                Assert.Equal(new[] { 0, 1, 1, 2, 2, 3 }, c.Ahead);
                Assert.Equal(new[] { 60f, 5f, 60f, 200f / 3.6f }, new[] { c.SearchTime, c.RadioEvery, c.RadioError, c.CopLeastTop });
                Assert.Equal(new[] { 2.5f, 1.5f, 0.6f, 8f, 10f }, new[] { c.CopCarHits, c.CopWallHits, c.CopSpins, c.ForkArrow, c.HeatCleanTakedown });
                Assert.Equal(200, c.CleanTakedown);
                Assert.Equal(new[] { "fast", "fast-straights", "reckless" }, c.CopProfiles);
                Assert.True(c.CopBlips && c.CosmeticDamage && c.Explode && !c.Log && !c.Overlay);
            }
        }

        [Fact]
        public void ReadsAndLimitsValuesInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                HeatConfig c = HeatSettings.From("[HeatRun]\nOn = false\nStart = Ctrl+F7\n[Heat]\nHeatRace1 = 12.5\nHeatTakedown = 500\nHeatBonus = -5\n"
                    + "[Score]\nRace1 = -10\nTakedown = 9999999\nComboTime = 2.5\nHotRace = 0\nBest = 1234\n[Police]\nTrapSpeed = 5\nPatrols2 = 50\nCops0 = 0\nCars1 = f4090 ,, police\nDamage5 = 1.75\nView3 = 9000\nRammedDamage = 150\nCopHealth = -5\n[Busted]\nBustTime = 0\nMostDent = 500\n[Hud]\nX = 120\nSize = 0\n");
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
                Assert.Equal(new[] { 12, 1 }, new[] { c.Patrols[2], c.Cops[0] });
                Assert.Equal(new[] { "f4090", "police" }, c.Cars[1]);
                Assert.Equal(new[] { 1f, 0f }, new[] { c.RammedDamage, c.CopHealth });
                Assert.Equal(new[] { 1.75f, 500f, 0.5f }, new[] { c.Damage[5], c.View[3], c.BustTime });
                Assert.Equal(1f, c.MostDent);
                Assert.Equal(1f, c.HudX);
                Assert.Equal(0.2f, c.HudSize);
            });
        }

        [Theory]
        [InlineData("YOLO", RunMode.Yolo)]
        [InlineData(" yolo ", RunMode.Yolo)]
        [InlineData("Endless", RunMode.Endless)]
        [InlineData("7", RunMode.Endless)]
        [InlineData("other", RunMode.Endless)]
        public void ReadsTheMode(string text, object mode) => Assert.Equal((RunMode)mode, HeatSettings.From("[HeatRun]\nMode = " + text + "\n").Mode);

        [Fact]
        public void KeyCanBeTurnedOff() => Assert.Equal(Keys.None, HeatSettings.From("[HeatRun]\nStart = None\n").Start);
    }

    public class RunRulesTests
    {
        [Fact]
        public void YoloEndsWhenLostAndCountsRepairs()
        {
            var yolo = new RunRules(RunMode.Yolo, 2);
            Assert.True(yolo.EndsWhenLost && yolo.CountsRepairs && yolo.CanRepair);
            yolo.Repair();
            Assert.Equal(1, yolo.RepairsLeft);
            yolo.Repair();
            Assert.False(yolo.CanRepair);
            yolo.Repair();
            Assert.Equal(0, yolo.RepairsLeft);
        }

        [Fact]
        public void EndlessGoesOnWithAnyNumberOfRepairs()
        {
            var endless = new RunRules(RunMode.Endless, 0);
            endless.Repair();
            Assert.True(endless.CanRepair && !endless.EndsWhenLost && !endless.CountsRepairs);
        }

        [Fact]
        public void NamesCanBeReadBack() => Assert.All(new[] { RunMode.Endless, RunMode.Yolo }, m => Assert.Equal(m, HeatSettings.From("[HeatRun]\nMode = " + RunRules.NameOf(m) + "\n").Mode));
    }

    public class HeatMeterTests
    {
        static HeatMeter New(string ini = "") => new HeatMeter(HeatSettings.From(ini));

        [Fact]
        public void FullMeterRaisesTheLevelAndKeepsTheRest()
        {
            HeatMeter heat = New("[Heat]\nHeatRace1 = 60\n");
            Assert.False(heat.Race(1));
            Assert.Equal(60f, heat.Meter);
            Assert.True(heat.Race(1));
            Assert.Equal(1, heat.Level);
            Assert.Equal(20f, heat.Meter);
        }

        [Fact]
        public void FirstOffenseGoesStraightToOne()
        {
            HeatMeter heat = New();
            heat.Takedown(false);
            Assert.True(heat.Offend());
            Assert.Equal(1, heat.Level);
            Assert.Equal(0f, heat.Meter);
            heat.Takedown(false);
            Assert.False(heat.Offend());
            Assert.Equal(15f, heat.Meter);
        }

        [Fact]
        public void ChaseTimeCounts()
        {
            HeatMeter heat = New();
            Assert.False(heat.Chase(199f));
            Assert.True(heat.Chase(1.5f));
            Assert.Equal(1, heat.Level);
        }

        [Fact]
        public void StopsAtTheTopLevelWithTheMeterFull()
        {
            HeatMeter heat = New("[Heat]\nHeatTakedown = 100\n");
            for (int i = 0; i < HeatMeter.MaxLevel; i++)
            {
                Assert.True(heat.Takedown(false));
            }
            Assert.False(heat.Takedown(false));
            Assert.False(heat.Takedown(false));
            Assert.Equal(HeatMeter.MaxLevel, heat.Level);
            Assert.Equal(100f, heat.Meter);
        }

        [Theory]
        [InlineData(0, 0f)]
        [InlineData(1, 50f)]
        [InlineData(3, 20f)]
        [InlineData(4, 0f)]
        public void OnlyTheFirstThreePlacesCount(int place, float meter)
        {
            HeatMeter heat = New();
            heat.Race(place);
            Assert.Equal(meter, heat.Meter);
        }

        [Theory]
        [InlineData(199f, 0f)]
        [InlineData(200f, 10f)]
        [InlineData(250f, 15f)]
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
            Assert.Equal(35f, heat.Meter, 3);
        }
    }

    public class RunScoreTests
    {
        static RunScore New(string ini = "")
        {
            HeatConfig config = HeatSettings.From(ini);
            return new RunScore(config, config.Best);
        }

        [Fact]
        public void HeatRaisesPoints()
        {
            RunScore score = New();
            Assert.Equal(1000, score.Race(1, false, 0));
            Assert.Equal(2000, score.Race(1, false, 2));
            Assert.Equal(3000, score.Stakes);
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
            Assert.Equal(200, score.Takedown(1000, 0, false));
            Assert.Equal(300, score.Takedown(11000, 0, false));
            Assert.Equal(400, score.Takedown(20000, 0, false));
            Assert.True(score.InCombo(30000));
            Assert.False(score.InCombo(30001));
            Assert.Equal(200, score.Takedown(30001, 0, false));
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
        public void CashingOutKeepsPointsAndLosingDoesNot()
        {
            RunScore score = New("[Score]\nBest = 1200\n");
            score.Race(1, false, 0);
            Assert.Equal(1000, score.CashOut());
            Assert.Equal(new[] { 0, 1000, 1200 }, new[] { score.Stakes, score.Winnings, score.Best });
            score.Race(2, false, 0);
            Assert.Equal(500, score.Lose());
            Assert.Equal(new[] { 0, 1000, 1200 }, new[] { score.Stakes, score.Winnings, score.Best });
            score.Race(2, false, 0);
            score.CashOut();
            Assert.Equal(new[] { 0, 1500, 1500 }, new[] { score.Stakes, score.Winnings, score.Best });
        }

        [Fact]
        public void TellsWhenCashingOutBeatsTheBest()
        {
            RunScore score = New("[Score]\nBest = 1200\n"), first = New();
            score.Race(1, false, 0);
            Assert.False(score.CanBeatBest);
            score.Race(2, false, 0);
            Assert.True(score.CanBeatBest);
            score.CashOut();
            score.Race(2, false, 0);
            Assert.False(score.CanBeatBest);
            first.Race(1, false, 0);
            Assert.False(first.CanBeatBest);
        }

        [Fact]
        public void WeaponsEarnBasePointsAndNoCombo()
        {
            RunScore score = New();
            Assert.Equal(400, score.Takedown(1000, 2, false));
            Assert.Equal(200, score.Shot());
            Assert.Equal(1, score.Combo);
            Assert.Equal(600, score.Takedown(2000, 2, false));
        }

        [Fact]
        public void CleanTakedownsEarnPointsAndLessHeat()
        {
            HeatConfig config = HeatSettings.From("[Score]\nTakedown = 300\nCleanTakedown = 150\n");
            var score = new RunScore(config, config.Best);
            Assert.Equal(300, score.Takedown(1000, 2, true));
            Assert.Equal(800, score.Takedown(2000, 2, false));
            HeatMeter clean = new HeatMeter(config), rammed = new HeatMeter(config);
            clean.Takedown(true);
            rammed.Takedown(false);
            Assert.Equal(new[] { 10f, 15f }, new[] { clean.Meter, rammed.Meter });
        }

        [Fact]
        public void LosingEndsTheCombo()
        {
            RunScore score = New();
            score.Takedown(1000, 0, false);
            score.Lose();
            Assert.False(score.InCombo(1500));
            Assert.Equal(200, score.Takedown(2000, 0, false));
        }
    }
}
