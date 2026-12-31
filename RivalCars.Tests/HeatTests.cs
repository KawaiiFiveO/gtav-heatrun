using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA.Math;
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
                Assert.Equal(Keys.None, c.Race);
                Assert.Equal(new[] { 4000f, 6000f, 25f, 1000f, 400f }, new[] { c.RaceShortest, c.RaceLongest, c.GoalRadius, c.RaceLeave, c.RaceTimeout });
                Assert.Equal(new[] { 60f, 180f, 0.5f, 0.03f }, new[] { c.StationSpeed, c.StationCooldown, c.CompassX, c.CompassY });
                Assert.Equal(0.95f, c.RepairUnder);
                Assert.True(c.SpeedingAnyHeat && c.StationBlips && c.ShowCompass && c.CarMark);
                Assert.Equal(RaceGuide.Route, c.Guide);
                Assert.Equal(20, c.GuideWidth);
                Assert.Equal(new[] { 1500f, 6f, 20f, 10f }, new[] { c.RaceBehind, c.RaceForfeit, c.RaceLast, c.HeliDelay });
                Assert.Equal(Keys.None, c.Intro);
                Assert.False(c.NoPolice);
                Assert.Empty(c.DuelRivals);
                Assert.Equal(new[] { 8f, 3f }, new[] { c.ForkArrow, c.ForkPick });
                Assert.Equal(new[] { 0.6f, 5f, 3f, 21f, 5f, 200f }, new[] { c.SpotTime, c.BlindTime, c.BlindSearchTime, c.NightFrom, c.NightTo, c.BlindAttack });
                Assert.Equal(new[] { 10f, 0.1f }, new[] { c.DogfightBreak, c.DogfightRepair });
                Assert.Equal(new[] { 0.5f, 7000f }, new[] { c.FreeChance, c.FreeLength });
                Assert.True(c.DuelIntro);
                Assert.Equal(new[] { 0.33f, 0.25f }, new[] { c.DuelLongIntro, c.DuelVolume });
                Assert.Equal(new[] { 0.5f, 2500f, 0.5f, 300f, 200f, 120f }, new[] { c.JoinChance, c.JoinUntil, c.DuelChance, c.DuelEvery, c.DuelLead, c.DuelTime });
                Assert.Equal(new[] { 1, 1, 2, 2, 3, 3 }, c.RoadPatrol);
                Assert.Equal(new[] { 6000f, 5000f, 4000f, 4000f, 3000f, 3000f }, c.RoadPatrolEvery);
                Assert.Equal(new[] { 1.5f, 0.05f }, new[] { c.FlipAfter, c.MostDent });
                Assert.Equal(new[] { 50f, 30f, 20f }, c.HeatRaces);
                Assert.Equal(RunMode.Yolo, c.Mode);
                Assert.Equal(Keys.Control | Keys.F8, c.SwitchMode);
                Assert.Equal(new[] { 5, 4 }, new[] { c.Repairs, c.HeliFrom });
                Assert.Equal(new[] { 5, 150 }, new[] { c.RoadblockFrom, c.Roadblock });
                Assert.Equal(new[] { 30f, 4.5f }, new[] { c.RoadblockEvery, c.RoadblockGap });
                Assert.Equal(new[] { "policet", "riot" }, c.RoadblockCars);
                Assert.Equal(new[] { "policet", "riot" }, c.HeavyCars);
                Assert.Equal(new[] { 0f, 0f, 0f, 0.1f, 0.2f, 0.3f }, c.Heavy);
                Assert.Equal(new[] { 50f, 70f, 120f, 250f, 350f / 3.6f }, new[] { c.HeliShortest, c.HeliLongest, c.HeliEvery, c.HeliView, c.HeliSpeed });
                Assert.Equal(60.0, c.PitSpin * 180.0 / Math.PI, 3);
                Assert.Equal(new[] { 15f, 3f, 0.3f, 20f, 5f, 0.5f }, new[] { c.HeatTakedown, c.HeatTrap, c.HeatTrapPer10, c.HeatEscape, c.HeatEscapeTakedown, c.HeatChase });
                Assert.Equal(0.5f, c.HeatBonus);
                Assert.True(c.Pressure);
                Assert.Equal(new[] { 20f, 20f, 15f, 3f, 0.01f }, new[] { c.PressureTime, c.PressureFade, c.SlipRange, c.SlipFactor, c.SlipBoost });
                Assert.Equal(new[] { 12f, 0.6f, 0.8f, 0.9f, 0.5f, 3f, 15f }, new[] { c.RattledTime, c.RattledSpin, c.RattledDodge, c.RattledGrip, c.RattledFallBack, c.FallBackTime, c.BumpSpeed });
                Assert.Equal(250, c.RivalMistake);
                Assert.Equal(12f, c.RearView);
                Assert.Equal(25, c.LeastShown);
                Assert.True(c.Drift && c.AirTime && c.NearMiss);
                Assert.Equal(new[] { 10f, 15f, 8f, 0.3f, 10f, 1f, 10f, 0.5f }, new[] { c.StuntPoints, c.DriftAngle, c.DriftSpeed, c.AirMinTime, c.AirSpeed, c.NearMissGap, c.NearMissSpeed, c.NearMissTime });
                Assert.Equal(new[] { 1000, 500, 250 }, c.Races);
                Assert.Equal(new[] { 200, 100, 5, 300, 10, 250 }, new[] { c.Takedown, c.ComboStep, c.TrapPerKmh, c.Escape, c.EscapePerSecond, c.RivalWreck });
                Assert.Equal(new[] { 10f, 1.5f, 200f }, new[] { c.ComboTime, c.HotRace, c.TrapSpeed });
                Assert.Equal(new[] { 50f / 100f, 93.7f / 100f, 1.6f / 100f, 77.6f / 100f, 1f }, new[] { c.ChaseX, c.ChaseY, c.CarX, c.CarY, c.HudScale });
                Assert.False(c.GameFont);
                Assert.True(c.SolidRivals);
                Assert.Equal(new[] { 1f, 100f }, new[] { c.RivalArrows, c.RivalArrowRange });
                Assert.Equal((CarHealthShown.Always, 4f), (c.CarHealth, c.CarHealthTime));
                Assert.True(c.ShowMap && c.MapRotate && c.MapAlone && c.MapSway);
                Assert.Equal(new[] { 11.6f / 100f, 78.9f / 100f, 112f, 200f, 450f, 1f, 1f, 50f }, new[] { c.MapX, c.MapY, c.MapRadius, c.MapNear, c.MapFar, c.MapSwayAmount, c.MapFadeIn, c.HeatBarSpeed });
                Assert.Equal(RunSounds.Defaults.OrderBy(s => s.Key), c.Sounds.OrderBy(s => s.Key));
                Assert.Equal(5, c.Spots);
                Assert.Equal(180f, c.SpotsMove);
                Assert.Equal(GpsUse.Auto, c.Gps);
                Assert.False(c.ForkGpsArrows);
                Assert.Equal(Keys.Shift | Keys.F8, c.GpsKey);
                Assert.Empty(c.GpsPad);
                Assert.False(c.PadComboOrder);
                Assert.False(c.FreeHud);
                Assert.True(c.FreeOnFoot);
                Assert.Equal(0.08f, c.FreeGpsDown, 4);
                Assert.False(c.FreeCompassAlways);
                Assert.Equal(MapIcons.All, c.FreeIcons);
                Assert.Equal(Keys.Control | Keys.Shift | Keys.F8, c.FreeHudKey);
                Assert.Equal((4, 20000), (c.GpsTurns, c.GasStake));
                Assert.Equal(new[] { 98.4f / 100f, 1.8f / 100f, 0.4f }, new[] { c.GpsX, c.GpsY, c.GasHealth });
                Assert.True(c.Voices);
                Assert.Equal(VoiceSource.Auto, c.VoiceSource);
                Assert.Equal(new[] { 0.6f, 0.3f, 0.2f }, new[] { c.VoiceCarChase, c.VoiceCarChaseAgain, c.VoiceCarOrders });
                Assert.Equal((2, Keys.None), (c.ExcessHeat, c.EndRun));
                Assert.Equal(new[] { 0.3f, 1f, 15f, 25f, 60f }, new[] { c.VoiceVolume, c.VoicePause, c.VoiceRepeat, c.VoiceOrders, c.VoiceStatus });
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
                Assert.Equal(new[] { 350f, 600f, 35f, 55f, 20f, 400f, 10f, 100f, 150f }, new[] { c.AppearFrom, c.GiveUp, c.WaveShortest, c.WaveLongest, c.PatrolEvery, c.WreckHealth, c.TakedownWindow, c.SpeedLimit, c.HighwayLimit });
                Assert.Equal(new[] { 15f, 10f, 4f, 0.6f }, new[] { c.BustSpeed, c.BustRange, c.BustTime, c.PlayerDamage });
                Assert.Equal(new[] { 1, 1, 1, 2, 2, 3 }, c.Attackers);
                Assert.Equal(new[] { 8f, 7f, 6f, 5f, 4f, 3f }, c.AttackEvery);
                Assert.Equal(new[] { 40f, 50f }, new[] { c.CatchUp, c.RamRange });
                Assert.Equal(new[] { 0.9f, 0.93f, 0.96f, 1f, 1.03f, 1.06f }, c.CopTop);
                Assert.Equal(new[] { 0, 1, 1, 2, 2, 3 }, c.Ahead);
                Assert.Equal(new[] { 60f, 5f, 60f, 200f / 3.6f }, new[] { c.SearchTime, c.RadioEvery, c.RadioError, c.CopLeastTop });
                Assert.Equal(new[] { 2.5f, 1.5f, 0.6f, 8f, 10f }, new[] { c.CopCarHits, c.CopWallHits, c.CopSpins, c.ForkArrow, c.HeatCleanTakedown });
                Assert.Equal(200, c.CleanTakedown);
                Assert.Equal(0.8f, c.SportsCarHealth, 4);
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
                    + "[Score]\nRace1 = -10\nTakedown = 9999999\nComboTime = 2.5\nHotRace = 0\n[Police]\nTrapSpeed = 5\nPatrols2 = 50\nCops0 = 0\nCars1 = f4090 ,, police\nDamage5 = 1.75\nView3 = 9000\nRammedDamage = 150\nCopHealth = -5\nSportsCarHealth = 5\n[Busted]\nBustTime = 0\nMostDent = 500\n[Hud]\nCarX = 120\nScale = 0\nFont = game\nHeatBarSpeed = -20\n[Map]\nFadeIn = 50\nMapSwayAmount = -1\n[Gps]\nKey = None\nTurns = 40\nX = 120\nGasHealth = 250\nGasStake = -4\n[Voices]\nOn = false\nVolume = 150\nPause = -1\nRepeat = 7.5\nOrders = 9999\n");
                Assert.False(c.On);
                Assert.Equal(Keys.Control | Keys.F7, c.Start);
                Assert.Equal(12.5f, c.HeatRaces[0]);
                Assert.Equal(100f, c.HeatTakedown);
                Assert.Equal(0f, c.HeatBonus);
                Assert.Equal(0, c.Races[0]);
                Assert.Equal(100000, c.Takedown);
                Assert.Equal(2.5f, c.ComboTime);
                Assert.Equal(1f, c.HotRace);
                Assert.Equal(50f, c.TrapSpeed);
                Assert.Equal(new[] { 12, 1 }, new[] { c.Patrols[2], c.Cops[0] });
                Assert.Equal(new[] { "f4090", "police" }, c.Cars[1]);
                Assert.Equal(new[] { 1f, 0f }, new[] { c.RammedDamage, c.CopHealth });
                Assert.Equal(new[] { 1.75f, 500f, 0.5f }, new[] { c.Damage[5], c.View[3], c.BustTime });
                Assert.Equal(1f, c.MostDent);
                Assert.Equal(0.5f, c.SportsCarHealth);
                Assert.Equal(1f, c.CarX);
                Assert.Equal(0.5f, c.HudScale);
                Assert.Equal(new[] { 0f, 10f, 0f }, new[] { c.HeatBarSpeed, c.MapFadeIn, c.MapSwayAmount });
                Assert.Equal((Keys.None, 8, 0), (c.GpsKey, c.GpsTurns, c.GasStake));
                Assert.Equal(new[] { 1f, 1f }, new[] { c.GpsX, c.GasHealth });
                Assert.True(c.GameFont);
                Assert.False(c.Voices);
                Assert.Equal(new[] { 1f, 0f, 7.5f, 600f }, new[] { c.VoiceVolume, c.VoicePause, c.VoiceRepeat, c.VoiceOrders });
            });
        }

        [Theory]
        [InlineData("YOLO", RunMode.Yolo)]
        [InlineData(" yolo ", RunMode.Yolo)]
        [InlineData("Endless", RunMode.Endless)]
        [InlineData("7", RunMode.Yolo)]
        [InlineData("other", RunMode.Yolo)]
        public void ReadsTheMode(string text, object mode) => Assert.Equal((RunMode)mode, HeatSettings.From("[HeatRun]\nMode = " + text + "\n").Mode);

        [Theory]
        [InlineData("Waypoint", RaceGuide.Waypoint)]
        [InlineData(" none ", RaceGuide.None)]
        [InlineData("7", RaceGuide.Route)]
        [InlineData("other", RaceGuide.Route)]
        public void ReadsTheGuide(string text, object guide) => Assert.Equal((RaceGuide)guide, HeatSettings.From("[Race]\nGuide = " + text + "\n").Guide);

        [Theory]
        [InlineData("Races", GpsUse.Races)]
        [InlineData(" inrace ", GpsUse.InRace)]
        [InlineData("InRaceWaypoint", GpsUse.InRaceWaypoint)]
        [InlineData("off", GpsUse.Off)]
        [InlineData("7", GpsUse.Auto)]
        [InlineData("other", GpsUse.Auto)]
        public void ReadsTheGpsMode(string text, object use) => Assert.Equal((GpsUse)use, HeatSettings.From("[Gps]\nMode = " + text + "\n").Gps);

        [Fact]
        public void ReadsTheGpsButtons()
        {
            HeatConfig c = HeatSettings.From("[Gps]\nPad = scriptlb + ScriptPadRight\nPadComboOrder = true\n");
            Assert.Equal(new[] { GTA.Control.ScriptLB, GTA.Control.ScriptPadRight }, c.GpsPad);
            Assert.True(c.PadComboOrder);
        }

        [Theory]
        [InlineData("", true, false, true)]
        [InlineData("", false, false, false)]
        [InlineData("", true, true, false)]
        [InlineData("[FreeRoam]\nCompassAlways = true\n", false, false, true)]
        [InlineData("[FreeRoam]\nCompassAlways = true\n", false, true, true)]
        [InlineData("[FreeRoam]\nCompassAlways = true\n[Hud]\nCompass = false\n", true, false, false)]
        public void OutsideARunTheCompassGoesByTheWaypoint(string ini, bool waypoint, bool walking, bool shows) =>
            Assert.Equal(shows, FreeHud.ShowsCompass(HeatSettings.From(ini), waypoint, walking));

        [Theory]
        [InlineData("minimal", MapIcons.Minimal)]
        [InlineData("All", MapIcons.All)]
        [InlineData("Few", MapIcons.All)]
        [InlineData("7", MapIcons.All)]
        public void ReadsTheIconsOutsideARun(string text, object icons) => Assert.Equal((MapIcons)icons, HeatSettings.From("[FreeRoam]\nIcons = " + text + "\n").FreeIcons);

        [Fact]
        public void ReadsTheHudOutsideARun()
        {
            HeatConfig c = HeatSettings.From("[FreeRoam]\nHud = true\nKey = None\nOnFoot = false\nGpsDown = 90\n");
            Assert.False(c.FreeOnFoot);
            Assert.True(c.FreeHud);
            Assert.Equal(0.5f, c.FreeGpsDown);
            Assert.Equal(Keys.None, c.FreeHudKey);
        }

        [Theory]
        [InlineData("")]
        [InlineData("None")]
        [InlineData("ScriptLB+Bogus")]
        [InlineData("ScriptLB+")]
        [InlineData("ScriptLB,ScriptPadRight")]
        [InlineData("99999")]
        public void UnreadableGpsButtonsAreNone(string text) => Assert.Empty(HeatSettings.From("[Gps]\nPad = " + text + "\n").GpsPad);

        [Fact]
        public void LimitsRaceAndPatrolSettings()
        {
            HeatConfig c = HeatSettings.From("[Race]\nGuideWidth = 900\nRaceForfeit = -3\nRaceLast = 9999\n[Police]\nHeliDelay = 500\nRoadPatrol5 = 40\nRoadPatrolEvery0 = 0\nSpeedingAnyHeat = false\n");
            Assert.Equal(new[] { 0f, 300f, 120f, 1000f }, new[] { c.RaceForfeit, c.RaceLast, c.HeliDelay, c.RoadPatrolEvery[0] });
            Assert.Equal(new[] { 100, 6 }, new[] { c.GuideWidth, c.RoadPatrol[5] });
            Assert.False(c.SpeedingAnyHeat);
        }

        [Fact]
        public void KeyCanBeTurnedOff() => Assert.Equal(Keys.None, HeatSettings.From("[HeatRun]\nStart = None\n").Start);

        [Fact]
        public void NoPoliceLeavesOutPatrols()
        {
            HeatConfig c = HeatSettings.From("[Debug]\nNoPolice = true\n[Police]\nPatrols2 = 5\nRoadPatrol5 = 3\n");
            Assert.True(c.NoPolice);
            Assert.Equal(new int[6], c.Patrols);
            Assert.Equal(new int[6], c.RoadPatrol);
        }

        [Fact]
        public void ReadsTheDuelRivals()
        {
            Assert.Equal(new[] { "El Gato" }, HeatSettings.From("[Debug]\nDuelRival =  El Gato \n").DuelRivals);
            Assert.Equal(new[] { "Keisuke", "El Gato", "Bunta" }, HeatSettings.From("[Debug]\nDuelRival = Keisuke,El Gato , , Bunta,\n").DuelRivals);
        }

        [Fact]
        public void RaceKeyIsADebugKey() => Assert.Equal(Keys.Shift | Keys.F8, HeatSettings.From("[Debug]\nRace = Shift+F8\n").Race);
    }

    public class RunSoundsTests
    {
        [Fact]
        public void EveryEventHasASoundThatCanBeSet()
        {
            RunSound[] events = Enum.GetValues(typeof(RunSound)).Cast<RunSound>().Where(s => s != RunSound.None).ToArray();
            Assert.Equal(events, RunSounds.Defaults.Keys.OrderBy(s => s));
            HeatConfig config = HeatSettings.From("[Sounds]\nTakedown = PICK_UP, HUD_FRONTEND_DEFAULT_SOUNDSET\nChase = None\n");
            Assert.Equal(("PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET"), RunSounds.Parse(config.Sounds[RunSound.Takedown]));
            Assert.Equal(((string)null, (string)null), RunSounds.Parse(config.Sounds[RunSound.Chase]));
            Assert.Equal(("FRANKLIN_BIG_01", (string)null), RunSounds.Parse(config.Sounds[RunSound.CashOut]));
            Assert.Empty(HeatSettings.From("[Sounds]\nOn = false\n").Sounds);
        }

        [Fact]
        public void RacesEndWithTheGamesOwnSounds()
        {
            Assert.Equal(("MEDAL_UP", "HUD_MINI_GAME_SOUNDSET"), RunSounds.Parse(RunSounds.Defaults[RunSound.RaceWon]));
            Assert.Equal(("RACE_PLACED", "HUD_AWARDS"), RunSounds.Parse(RunSounds.Defaults[RunSound.RacePlaced]));
        }

        [Fact]
        public void TheMoreImportantPlaysFirstAndTheOtherAfterIt()
        {
            var sounds = new RunSounds();
            sounds.Want(1000, RunSound.HeatUp);
            sounds.Want(1000, RunSound.RacePlaced);
            sounds.Want(1000, RunSound.Points);
            Assert.Equal(RunSound.RacePlaced, sounds.Next(1000));
            Assert.Equal(RunSound.None, sounds.Next(1500));
            Assert.Equal(RunSound.HeatUp, sounds.Next(1700));
            Assert.Equal(RunSound.None, sounds.Next(5000));
            sounds.Want(6000, RunSound.Points);
            Assert.Equal(RunSound.Points, sounds.Next(6000));
        }

        [Fact]
        public void LateOnesAreLeftOut()
        {
            var sounds = new RunSounds();
            sounds.Want(1000, RunSound.CashOut);
            Assert.Equal(RunSound.None, sounds.Next(4000));
            sounds.Want(5000, RunSound.CashOut);
            sounds.Clear();
            Assert.Equal(RunSound.None, sounds.Next(5000));
        }

        [Fact]
        public void TicksFasterAsTheBustedMeterFills()
        {
            int Ticks(float level)
            {
                var sounds = new RunSounds();
                return Enumerable.Range(0, 300).Count(i =>
                {
                    sounds.Tick(i * 10, level, true);
                    return sounds.Next(i * 10) == RunSound.BustedTick;
                });
            }
            Assert.InRange(Ticks(0.05f), 3, 5);
            Assert.InRange(Ticks(0.95f), 8, 10);
            var none = new RunSounds();
            none.Tick(0, 0.5f, false);
            Assert.Equal(RunSound.None, none.Next(0));
        }
    }

    public class MessageBarTests
    {
        [Fact]
        public void AHeldMessageCanChangeItsTextAndTime()
        {
            var bar = new MessageBar();
            Heat.Message cashed = bar.Hold(1000, null, "Cashed out", "100", MessageKind.Money, MessageBar.ShownMs);
            Assert.Same(cashed, bar.Hold(1020, cashed, "Cashed out, new best", "150", MessageKind.Money, MessageBar.ShownMs));
            Heat.Message shown = Assert.Single(bar.Rows(4900)).Message;
            Assert.Equal(("Cashed out, new best", "150"), (shown.Text, shown.Value));
            Assert.Empty(bar.Rows(5000));
        }

        [Fact]
        public void ShowsTheLatestFewForAShortTime()
        {
            var bar = new MessageBar();
            for (int i = 0; i < 5; i++)
            {
                bar.Add(1000 + i * 100, "m" + i, "", MessageKind.Info);
            }
            Assert.Equal(new[] { "m2", "m3", "m4" }, bar.Rows(1700).Select(r => r.Message.Text));
            Assert.Equal(new[] { "m4" }, bar.Rows(5350).Select(r => r.Message.Text));
            Assert.Empty(bar.Rows(6000));
        }

        [Fact]
        public void FadesInAndOut()
        {
            var bar = new MessageBar();
            bar.Add(1000, "Takedown", "+200", MessageKind.Points);
            float[] shown = new[] { 1000, 1100, 1500, 4900, 4990 }.Select(t => bar.Rows(t).Single().Shown).ToArray();
            Assert.InRange(shown[0], 0f, 0.05f);
            Assert.InRange(shown[1], 0.4f, 0.6f);
            Assert.Equal(1f, shown[2]);
            Assert.InRange(shown[3], 0.4f, 0.6f);
            Assert.InRange(shown[4], 0f, 0.1f);
        }

        [Fact]
        public void AMessageThatCountsUpStaysUntilItsLastChange()
        {
            var bar = new MessageBar();
            Heat.Message drift = null;
            for (int now = 1000; now <= 9000; now += 20)
            {
                drift = bar.Hold(now, drift, "Drift", "+" + now, MessageKind.Points);
            }
            (Heat.Message message, float shown) = Assert.Single(bar.Rows(9000));
            Assert.Equal(("+9000", 1f), (message.Value, shown));
            bar.Add(9000, "Takedown", "+200", MessageKind.Points);
            Assert.Equal(2, bar.Rows(11000).Count());
            Assert.Equal("Takedown", Assert.Single(bar.Rows(11400)).Message.Text);
        }

        [Fact]
        public void AMessageThatCountsUpComesBackAfterOthersPushItOut()
        {
            var bar = new MessageBar();
            Heat.Message drift = bar.Hold(1000, null, "Drift", "+1", MessageKind.Points);
            Enumerable.Range(0, MessageBar.MostRows).ToList().ForEach(i => bar.Add(1100, "m" + i, "", MessageKind.Info));
            Assert.DoesNotContain(bar.Rows(1200), r => r.Message == drift);
            drift = bar.Hold(1300, drift, "Drift", "+2", MessageKind.Points);
            Assert.Equal(new[] { "m1", "m2", "Drift" }, bar.Rows(1400).Select(r => r.Message.Text));
        }

        [Fact]
        public void ForgetsMessagesWhenTheGamesTimeStartsOver()
        {
            var bar = new MessageBar();
            bar.Add(900000, "old", "", MessageKind.Info);
            Assert.Empty(bar.Rows(1000));
        }
    }

    // With HudTests: ArrowShape keeps its arrows in a Dictionary, which parallel tests can break.
    [Collection("HUD")]
    public class ArrowShapeTests
    {
        static bool Covers(int side, float x, float y) => ArrowShape.Of(side, 0f).Any(r => x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + ArrowShape.RowHeight(0f));

        [Theory]
        [InlineData(0, 0f, -0.45f)]
        [InlineData(1, 0.3f, -0.3f)]
        [InlineData(-1, -0.3f, -0.3f)]
        public void PointsUpOrDiagonallyUp(int side, float x, float y)
        {
            // The tip, the middle, and the shaft's end; and nothing opposite the tip's sides.
            Assert.True(Covers(side, x, y));
            Assert.True(Covers(side, 0f, 0f));
            Assert.True(Covers(side, -x, -y));
            Assert.False(side != 0 && (Covers(side, -x, y) || Covers(side, x, -y)));
        }

        [Fact]
        public void LeftIsRightMirroredAndTheOutlineIsLarger()
        {
            var left = ArrowShape.Of(-1, 0f);
            var right = ArrowShape.Of(1, 0f);
            Assert.Equal(right.Sum(r => r.Width), left.Sum(r => r.Width), 2);
            Assert.True(right.Max(r => r.X + r.Width) > 0.25f && left.Min(r => r.X) < -0.25f);
            Assert.All(new[] { -1, 0, 1 }, side =>
            {
                Assert.True(ArrowShape.Of(side, 0.055f).Sum(r => r.Width) * ArrowShape.RowHeight(0.055f) > ArrowShape.Of(side, 0f).Sum(r => r.Width) * ArrowShape.RowHeight(0f) * 1.3f);
                // The game draws up to 399 rectangles in a frame.
                Assert.True(ArrowShape.Of(side, 0.055f).Count + ArrowShape.Of(side, 0f).Count < 160);
            });
        }
    }

    public class BlindSightTests
    {
        const float Look = 0.2f, Spot = 0.6f, Time = 5f, Memory = 3f;

        /// <summary>For a time, s. Gives whether the cop saw the player at any look, and how often they got past it.</summary>
        static (bool Seen, int Passed) Run(BlindSight cop, float time, bool view, bool blind = true, bool offends = true, bool behind = false, bool atOnce = false)
        {
            bool seen = false;
            int passed = 0;
            for (float t = 0f; t < time - 0.01f; t += Look)
            {
                seen |= cop.Look(Look, view, blind, offends, behind, atOnce, blind ? Time : Spot, Memory);
                passed += cop.Passed ? 1 : 0;
            }
            return (seen, passed);
        }

        [Fact]
        public void GettingPastInTimeGivesPointsOncePerCop()
        {
            var cop = new BlindSight();
            Assert.Equal((false, 0), Run(cop, 4.5f, true));
            // Out of view with the cop still ahead, such as behind a hill.
            Assert.Equal((false, 0), Run(cop, 1f, false));
            Assert.Equal((false, 1), Run(cop, 10f, false, behind: true));
            Assert.Equal((false, 0), Run(cop, 2f, true));
            Assert.Equal((false, 0), Run(cop, 10f, false, behind: true));
        }

        [Fact]
        public void AfterTheTimeInViewTheCopSeesThePlayer()
        {
            var cop = new BlindSight();
            Run(cop, 3f, true);
            Run(cop, 2f, false);
            Assert.Equal((true, 0), Run(cop, 2.2f, true));
            Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
            // It starts over once it had no view for a while.
            Assert.Equal((false, 0), Run(cop, 4.5f, true));
        }

        [Fact]
        public void HeadlightsOnAreSeenAtOnceAfterAWhileInView()
        {
            var cop = new BlindSight();
            Run(cop, 2f, true);
            Assert.Equal((true, 0), Run(cop, Look, true, false));
            Assert.Equal((true, 0), Run(cop, Look, true));
            Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
        }

        [Fact]
        public void AShortLookIsNotEnoughWithTheHeadlightsOn()
        {
            var cop = new BlindSight();
            Assert.Equal((false, 0), Run(cop, 0.4f, true, false));
            // Short looks add up, until the cop had no view for a while; and they give no points.
            Run(cop, 1f, false, false);
            Assert.True(cop.Look(Look, true, false, true, false, false, Spot, Memory) && cop.Noticed);
            Assert.True(cop.Look(Look, true, false, true, false, false, Spot, Memory) && !cop.Noticed);
            Run(cop, 4f, false, false);
            Assert.Equal((false, 0), Run(cop, 0.4f, true, false));
            Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
        }

        [Fact]
        public void BrakeLightsAndCopsInAChaseNeedOneLook()
        {
            foreach (bool blind in new[] { false, true })
            {
                var cop = new BlindSight();
                Assert.Equal((true, 0), Run(cop, Look, true, blind, atOnce: true));
                Assert.Equal((true, 0), Run(cop, Look, true, blind));
                Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
            }
        }

        [Fact]
        public void ALightShownInViewGivesNoPoints()
        {
            var cop = new BlindSight();
            Assert.Equal((false, 0), Run(cop, Look, true, false));
            Assert.Equal((false, 0), Run(cop, 2f, true));
            Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
        }

        [Fact]
        public void NoPointsWithNothingToSeeOrNoView()
        {
            var cop = new BlindSight();
            Run(cop, 2f, true, offends: false);
            Assert.Equal((false, 0), Run(cop, 5f, false, behind: true));
            Assert.Equal((false, 0), Run(new BlindSight(), 5f, false, behind: true));
        }

        [Theory]
        [InlineData(21, 0, true)]
        [InlineData(20, 59, false)]
        [InlineData(0, 30, true)]
        [InlineData(4, 59, true)]
        [InlineData(5, 0, false)]
        [InlineData(12, 0, false)]
        public void NightGoesOverMidnight(int hour, int minute, bool night) => Assert.Equal(night, BlindRide.IsNight(hour * 60 + minute, 21f, 5f));

        [Fact]
        public void NightCanBeWithinADay() => Assert.Equal(new[] { false, true, false }, new[] { 0, 90, 300 }.Select(m => BlindRide.IsNight(m, 1f, 5f)));

        [Fact]
        public void PointsHaveTheHeatBonus()
        {
            var score = new RunScore(HeatSettings.From(""), 0);
            Assert.Equal(new[] { 200, 700 }, new[] { score.BlindAttack(0), score.BlindAttack(5) });
        }
    }

    public class DogfightTests
    {
        const float Dt = 0.1f;

        /// <summary>Until the next rival is due, s.</summary>
        static float Wait(Dogfight plan, bool busy = false)
        {
            float time = 0f;
            for (; !plan.Due && time < 100f; time += Dt)
            {
                plan.Update(Dt, busy);
            }
            return time;
        }

        [Fact]
        public void TheFirstRivalComesAtOnceAndTheNextAfterTheBreak()
        {
            var plan = new Dogfight();
            plan.Reset();
            Assert.True(plan.Due);
            Assert.True(plan.Called());
            Assert.Equal(100f, Wait(plan, true), 0);
            plan.Rest(10f);
            Assert.InRange(Wait(plan), 9.8f, 10.2f);
            Assert.True(plan.Called());
        }

        [Fact]
        public void ARivalWhoDidNotComeIsCalledAgainWithNoMessage()
        {
            var plan = new Dogfight();
            plan.Reset();
            plan.Called();
            Assert.InRange(Wait(plan), 4.8f, 5.2f);
            Assert.False(plan.Called());
        }

        [Theory]
        // From behind, fast or slow.
        [InlineData(60f, false, false, 58.5f)]
        [InlineData(37f, false, false, 36f)]
        [InlineData(20f, false, false, 20f)]
        // Ahead: sped up, unless it's faster, or parked.
        [InlineData(30f, true, false, 31.5f)]
        [InlineData(60f, true, false, 60f)]
        [InlineData(2f, true, false, 2f)]
        // The other way.
        [InlineData(30f, true, true, 28.5f)]
        [InlineData(1f, true, true, 0f)]
        public void PoliceStayOffTheCarsOfAStart(float now, bool ahead, bool coming, float next) => Assert.Equal(next, Dogfight.Held(Dt, now, 40f, ahead, coming), 2);

        [Fact]
        public void WinsCountInPlaceOfPoints()
        {
            var score = new RunScore(HeatSettings.From(""), 2, false);
            Assert.Equal(new[] { 0, 0, 0, 0 }, new[] { score.Race(1, true, 5), score.Takedown(0, 5, true), score.Escape(60f, 5), score.ExcessHeat(50f) });
            score.Win();
            score.Win();
            Assert.Equal((2, 2, 2, false), (score.Wins, score.Total, score.Best, score.IsBest));
            score.Win();
            Assert.Equal((3, 3, true), (score.Total, score.Best, score.IsBest));
            Assert.Equal(new[] { 0, 0 }, new[] { score.CashOut(), score.Winnings });
            Assert.False(score.CanBeatBest);
            Assert.Equal(new[] { "0 wins", "1 win", "12 wins" }, new[] { 0, 1, 12 }.Select(RunScore.WinsText));
        }

        [Fact]
        public void HasNoStationsAndEndsWhenLost()
        {
            var rules = new RunRules(RunMode.Dogfight, 5);
            Assert.True(rules.DuelsOnly && rules.EndsWhenLost && !rules.CountsRepairs);
            Assert.False(new RunRules(RunMode.Yolo, 5).DuelsOnly || new RunRules(RunMode.Endless, 5).DuelsOnly);
            StationList stations = StationList.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv"));
            Vector3 place = stations.Middle(0);
            Assert.True(stations.Count > 0 && stations.At(place, 5f) == 0);
            stations.Open = false;
            Assert.Equal((0, -1, 0), (stations.Count, stations.At(place, 5f), stations.Nearby(place, 3).Count));
            Assert.NotNull(stations.Nearest(place));
        }

        [Fact]
        public void TheKeyGoesThroughEveryMode() =>
            Assert.Equal(new[] { RunMode.Yolo, RunMode.Dogfight, RunMode.Endless }, new[] { RunMode.Endless, RunMode.Yolo, RunMode.Dogfight }.Select(RunRules.Next));
    }

    public class RideWatchTests
    {
        const int Own = 7, Taxi = 8, Van = 9;

        [Theory]
        [InlineData(new[] { Own, Own }, 0, false)]
        [InlineData(new[] { Own, 0, 0 }, 0, true)]
        [InlineData(new[] { Own, 0, Taxi, Taxi }, 1, true)]
        [InlineData(new[] { Own, 0, Taxi, Van }, 2, true)]
        [InlineData(new[] { Own, 0, Taxi, 0, Taxi }, 2, true)]
        [InlineData(new[] { Own, 0, Taxi, 0, Own }, 1, false)]
        public void WarnsOnceForEachTimeInAnotherCar(int[] rides, int warnings, bool away)
        {
            var watch = new RideWatch();
            Assert.Equal(warnings, rides.Count(r => watch.Update(r, Own)));
            Assert.Equal(away, watch.Away);
        }

        [Fact]
        public void ANewRunStartsInTheRunCar()
        {
            var watch = new RideWatch();
            watch.Update(Taxi, Own);
            watch.Reset();
            Assert.False(watch.Away);
            Assert.True(watch.Update(Taxi, Own));
        }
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
        public void NamesCanBeReadBack() => Assert.All(new[] { RunMode.Endless, RunMode.Yolo, RunMode.Dogfight }, m => Assert.Equal(m, HeatSettings.From("[HeatRun]\nMode = " + RunRules.NameOf(m) + "\n").Mode));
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

        [Fact]
        public void PastTheTopLevelTheRestIsExcess()
        {
            HeatMeter heat = New("[Heat]\nHeatTakedown = 80\nHeatChase = 0.5\n");
            for (int i = 0; i < 6; i++)
            {
                heat.Takedown(false);
                Assert.Equal(0f, heat.TakeExcess());
            }
            // 560%: 60 over the 5 levels.
            Assert.True(heat.Takedown(false));
            Assert.Equal(60f, heat.TakeExcess(), 3);
            Assert.Equal(0f, heat.TakeExcess());
            heat.Takedown(false);
            heat.Chase(10f);
            Assert.Equal(85f, heat.TakeExcess(), 3);
            Assert.Equal(100f, heat.Meter);
        }

        /// <summary>At 60 frames per second, each gives less than a point.</summary>
        [Fact]
        public void ExcessHeatGivesPointsWithNoBonus()
        {
            var score = new RunScore(HeatSettings.From(""), 0);
            Assert.Equal(30, score.ExcessHeat(15f));
            Assert.Equal(30, score.Stakes);
            for (int i = 0; i < 60 * 20; i++)
            {
                score.ExcessHeat(0.5f / 60f);
            }
            Assert.InRange(score.Stakes, 49, 50);
            Assert.Equal(0, new RunScore(HeatSettings.From("[Score]\nExcessHeat = 0\n"), 0).ExcessHeat(50f));
        }

        [Fact]
        public void EndRunIsADebugKey() => Assert.Equal(Keys.Control | Keys.Alt | Keys.F8, HeatSettings.From("[Debug]\nEndRun = Ctrl+Alt+F8\n").EndRun);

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
        [InlineData(200f, 3f)]
        [InlineData(250f, 4.5f)]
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

    public class HeatBarTests
    {
        static readonly HeatConfig Config = HeatSettings.From("[Heat]\nHeatTakedown = 60\n");

        [Fact]
        public void RisesAtAnEvenSpeedOverLevels()
        {
            var heat = new HeatMeter(Config);
            var bar = new HeatBar();
            heat.Takedown(false);
            heat.Takedown(false);
            Assert.Equal((1, 20f), (heat.Level, heat.Meter));
            var shares = new List<(int Level, float Share)>();
            for (int i = 0; i < 6; i++)
            {
                bar.Update(0.5f, heat, 50f);
                shares.Add((bar.Level, (float)Math.Round(bar.Share, 3)));
            }
            Assert.Equal(new[] { (0, 0.25f), (0, 0.5f), (0, 0.75f), (1, 0f), (1, 0.2f), (1, 0.2f) }, shares);
        }

        [Fact]
        public void FallsAtOnceAsInANewRun()
        {
            var heat = new HeatMeter(Config);
            var bar = new HeatBar();
            heat.Takedown(false);
            bar.Update(0.1f, heat, 0f);
            Assert.Equal(0.6f, bar.Share, 3);
            bar.Update(0.1f, new HeatMeter(Config), 50f);
            Assert.Equal((0, 0f), (bar.Level, bar.Share));
        }

        [Fact]
        public void IsFullAtTheHighestLevel()
        {
            var heat = new HeatMeter(Config);
            var bar = new HeatBar();
            for (int i = 0; i < 20; i++)
            {
                heat.Takedown(false);
            }
            bar.Update(0.1f, heat, 0f);
            Assert.Equal((HeatMeter.MaxLevel, 1f), (bar.Level, bar.Share));
        }
    }

    public class RunScoreTests
    {
        static RunScore New(int best = 0) => new RunScore(HeatSettings.From(""), best);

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
            Assert.Equal(225, score.Trap(245f, 0));
            Assert.Equal(900, score.Escape(60f, 0));
            Assert.Equal(375, score.RivalWreck(1));
        }

        [Fact]
        public void CashingOutKeepsPointsAndLosingDoesNot()
        {
            RunScore score = New(1200);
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
            RunScore score = New(1200), first = New();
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
            var score = new RunScore(config, 0);
            Assert.Equal(300, score.Takedown(1000, 2, true));
            Assert.Equal(800, score.Takedown(2000, 2, false));
            HeatMeter clean = new HeatMeter(config), rammed = new HeatMeter(config);
            clean.Takedown(true);
            rammed.Takedown(false);
            Assert.Equal(new[] { 10f, 15f }, new[] { clean.Meter, rammed.Meter });
        }

        [Fact]
        public void StuntsEarnPointsByTimeWithTheHeatBonus()
        {
            HeatConfig config = HeatSettings.From("[Stunts]\nStuntPoints = 50\n[Heat]\nHeatBonus = 50\n");
            foreach ((int heat, int expected) in new[] { (0, 100), (2, 200) })
            {
                var score = new RunScore(config, 0);
                int points = Enumerable.Range(0, 120).Sum(i => score.Stunt(1f / 60f, heat));
                Assert.InRange(points, expected - 1, expected);
                Assert.Equal(points, score.Stakes);
            }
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
