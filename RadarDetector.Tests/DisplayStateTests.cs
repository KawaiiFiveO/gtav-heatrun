using System;
using System.Collections.Generic;
using Xunit;

namespace RadarDetector.Tests
{
    public class DisplayStateTests
    {
        static readonly List<Bogey> None = new List<Bogey>();

        static DisplayFrame Compose(List<Bogey> bogeys, bool allBogeys = false, float allBogeysTime = 0f, float time = 0f, float front = 6f)
            => DisplayState.Compose(bogeys, allBogeys ? DisplayMode.AllBogeys : DisplayMode.Radar, allBogeysTime, time, front);

        static DisplayFrame Heat(List<Bogey> bogeys, int chasing = 0, float modeTime = 5f) => DisplayState.Compose(bogeys, DisplayMode.Heat, modeTime, 0f, 6f, -1, chasing);

        [Fact]
        public void HalfStarBlinksOnlyWhilePoliceSearch()
        {
            Assert.True(DisplayDraw.StarLit(100, false) && DisplayDraw.StarLit(500, false));
            Assert.True(DisplayDraw.StarLit(100, true));
            Assert.False(DisplayDraw.StarLit(500, true));
        }

        [Fact]
        public void ShowsTheModeLetterWithNoBogeys()
        {
            DisplayFrame radar = Compose(None);
            Assert.Equal('R', radar.Digit);
            Assert.False(radar.DecimalPoint);
            Assert.Equal(0, radar.Strength);
            Assert.Null(radar.Band);
            Assert.False(radar.Front || radar.Side || radar.Rear);
            Assert.False(radar.Laser || radar.Ka || radar.K);

            DisplayFrame all = Compose(None, true, 5f);
            Assert.Equal('A', all.Digit);
            Assert.True(all.DecimalPoint);
        }

        [Fact]
        public void AllBogeysShowsItsLetterThenTheCount()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 10f, 0f, Arrow.Front), new Bogey(Band.K, 0f, 10f, Arrow.Rear) };
            Assert.Equal('A', Compose(bogeys, true, DisplayState.ModeLetterTime / 2f).Digit);
            DisplayFrame later = Compose(bogeys, true, DisplayState.ModeLetterTime);
            Assert.Equal('2', later.Digit);
            Assert.True(later.DecimalPoint);
        }

        [Fact]
        public void HeatShowsItsLetterThenThePoliceChasing()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 10f, 0f, Arrow.Front), new Bogey(Band.K, 0f, 10f, Arrow.Rear) };
            Assert.Equal('H', Heat(None).Digit);
            Assert.Equal('H', Heat(bogeys, 4, 0.5f).Digit);
            Assert.Equal('2', Heat(bogeys).Digit);
            Assert.Equal('4', Heat(bogeys, 4).Digit);
            Assert.Equal('3', Heat(None, 3).Digit);
            Assert.False(Heat(bogeys, 4).DecimalPoint);
        }

        [Fact]
        public void HeatPutsSpeedTrapsBeforePolice()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 30f, 0f, Arrow.Front, 1), new Bogey(Band.Ka, 1f, 0f, Arrow.Rear, 2) };
            Assert.Equal(2, Heat(bogeys, 1).Priority);
        }

        [Fact]
        public void CountsBogeysAtOrAboveZeroUpToNine()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, -1f, -2f, Arrow.Front) };
            Assert.Equal('R', Compose(bogeys).Digit);
            for (int i = 0; i < 12; i++)
            {
                bogeys.Add(new Bogey(Band.Ka, 1f, 0f, Arrow.Front));
            }
            DisplayFrame frame = Compose(bogeys);
            Assert.Equal(12, frame.Count);
            Assert.Equal('9', frame.Digit);
        }

        [Fact]
        public void PriorityIsTheStrongestWithSourcesAheadWeighted()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 0f, 20f, Arrow.Rear, 1), new Bogey(Band.K, 30f, 0f, Arrow.Front, 2) };
            Assert.Equal(2, Compose(bogeys).Priority);

            // Within a band, a source behind beats one ahead only by more than the front weighting.
            var close = new List<Bogey> { new Bogey(Band.K, 0f, 24f, Arrow.Rear, 1), new Bogey(Band.K, 20f, 0f, Arrow.Front, 2) };
            Assert.Equal(2, Compose(close, front: 6f).Priority);
            Assert.Equal(1, Compose(close, front: 0f).Priority);
        }

        [Fact]
        public void LaserBeatsKaBeatsKWhateverTheStrength()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 30f, 0f, Arrow.Front, 1), new Bogey(Band.Ka, 1f, 0f, Arrow.Rear, 2) };
            Assert.Equal(2, Compose(bogeys).Priority);
            bogeys.Add(new Bogey(Band.Laser, 0.5f, 0f, Arrow.Rear, 3));
            Assert.Equal(3, Compose(bogeys).Priority);

            // A held K source loses to Ka at once.
            var held = new List<Bogey> { new Bogey(Band.K, 10f, 0f, Arrow.Side, 1), new Bogey(Band.Ka, 2f, 0f, Arrow.Side, 2) };
            Assert.Equal(2, DisplayState.Compose(held, DisplayMode.Radar, 0f, 0f, 6f, 1).Priority);
        }

        [Fact]
        public void AllBogeysRanksByMarginAlone()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.Laser, 3f, 0f, Arrow.Front, 1), new Bogey(Band.K, 15f, 0f, Arrow.Front, 2) };
            DisplayFrame frame = Compose(bogeys, true, 5f);
            Assert.Equal(2, frame.Priority);
            Assert.Equal(Band.K, frame.Band);
            Assert.Equal(Signal.SegmentsFor(15f), frame.Strength);
            Assert.Equal(1, Compose(bogeys).Priority);
        }

        [Fact]
        public void PriorityHoldsUntilBeatenByTheHoldMargin()
        {
            var bogeys = new List<Bogey> { new Bogey(Band.K, 10f, 0f, Arrow.Side, 1), new Bogey(Band.K, 12f, 0f, Arrow.Side, 2) };
            Assert.Equal(2, Compose(bogeys).Priority);
            Assert.Equal(1, DisplayState.Compose(bogeys, DisplayMode.Radar, 0f, 0f, 6f, 1).Priority);
            var beaten = new List<Bogey> { new Bogey(Band.K, 10f, 0f, Arrow.Side, 1), new Bogey(Band.K, 10f + DisplayState.PriorityHoldDb + 1f, 0f, Arrow.Side, 2) };
            Assert.Equal(2, DisplayState.Compose(beaten, DisplayMode.Radar, 0f, 0f, 6f, 1).Priority);
            Assert.Equal(2, DisplayState.Compose(bogeys, DisplayMode.Radar, 0f, 0f, 6f, 99).Priority);
        }

        [Fact]
        public void StrengthIsThePrioritySourcesMarginInEveryBand()
        {
            Assert.Equal(Signal.SegmentsFor(7f), Compose(new List<Bogey> { new Bogey(Band.Ka, 7f, 0f, Arrow.Front) }).Strength);
            Assert.Equal(1, Compose(new List<Bogey> { new Bogey(Band.Laser, 0.5f, 0f, Arrow.Front) }).Strength);
            Assert.Equal(Signal.Segments, Compose(new List<Bogey> { new Bogey(Band.Laser, 30f, 0f, Arrow.Front) }).Strength);
        }

        [Fact]
        public void PriorityArrowIsSteadyOnItsOwnArrowAndFlashesAmongOthers()
        {
            float on = 0f, off = 0.6f / DisplayState.FlashHz;
            var alone = new List<Bogey> { new Bogey(Band.Ka, 20f, 0f, Arrow.Front) };
            Assert.True(Compose(alone, time: on).Front);
            Assert.True(Compose(alone, time: off).Front);

            var shared = new List<Bogey> { new Bogey(Band.Ka, 20f, 0f, Arrow.Front), new Bogey(Band.K, 10f, 0f, Arrow.Front) };
            Assert.True(Compose(shared, time: on).Front);
            Assert.True(Compose(shared, time: off).Front);

            var other = new List<Bogey> { new Bogey(Band.Ka, 20f, 0f, Arrow.Front), new Bogey(Band.K, 0f, 10f, Arrow.Rear) };
            DisplayFrame frame = Compose(other, time: off);
            Assert.True(frame.Rear);
            Assert.False(frame.Front);

            // The priority arrow flashes over another bogey on it, with a third elsewhere.
            other.Add(new Bogey(Band.K, 5f, 0f, Arrow.Front));
            Assert.True(Compose(other, time: on).Front);
            Assert.False(Compose(other, time: off).Front);
        }

        [Fact]
        public void EveryBandIsLitAndThePrioritysFlashesAmongOthers()
        {
            float on = 0f, off = 0.6f / DisplayState.FlashHz;
            var bogeys = new List<Bogey> { new Bogey(Band.Ka, 20f, 0f, Arrow.Front), new Bogey(Band.Ka, 0f, 10f, Arrow.Rear) };
            DisplayFrame frame = Compose(bogeys, time: off);
            Assert.True(frame.Ka);
            Assert.False(frame.Laser || frame.K);

            // Below 0 dB, a source lights nothing.
            bogeys.Add(new Bogey(Band.Laser, -1f, -1f, Arrow.Front));
            bogeys.Add(new Bogey(Band.K, 5f, 0f, Arrow.Front));
            frame = Compose(bogeys, time: on);
            Assert.True(frame.Ka && frame.K);
            Assert.False(frame.Laser);
            frame = Compose(bogeys, time: off);
            Assert.True(frame.K);
            Assert.False(frame.Ka);
        }

        [Fact]
        public void SweepFillsThenEmpties()
        {
            float half = DisplayState.SweepHalf;
            Assert.Equal(0, DisplayState.SweepStrength(0f));
            Assert.Equal(Signal.Segments, DisplayState.SweepStrength(half));
            Assert.Equal(0, DisplayState.SweepStrength(2f * half));
            int last = 0;
            for (float t = 0f; t <= half; t += half / 20f)
            {
                int s = DisplayState.SweepStrength(t);
                Assert.True(s >= last, $"{t} s");
                last = s;
            }
        }
    }

    public class AlertBeeperTests
    {
        static readonly Bogey Strong = new Bogey(Band.Ka, 20f, 0f, Arrow.Front, 1), Weak = new Bogey(Band.K, 5f, 0f, Arrow.Front, 2);
        static readonly List<Bogey> None = new List<Bogey>();

        static List<Bogey> Of(params Bogey[] bogeys) => new List<Bogey>(bogeys);

        [Fact]
        public void BeepsStartWithEachAlert()
        {
            var beeper = new AlertBeeper();
            var one = Of(new Bogey(Band.Ka, 0f, -10f, Arrow.Front, 1));
            Assert.False(beeper.Update(0.1f, None, 6f, -1, out int sound));
            Assert.Equal(-1, sound);
            Assert.True(beeper.Update(0.1f, one, 6f, -1, out sound));
            Assert.Equal(0, sound);
            Assert.False(beeper.Update(0.1f, one, 6f, -1, out _));
            beeper.Update(0.1f, None, 6f, -1, out _);
            Assert.True(beeper.Update(0.1f, one, 6f, -1, out _));
        }

        [Fact]
        public void NewSourceSoundsWhileTheMutedOneStaysMuted()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Mute();
            Assert.False(beeper.Update(0.01f, Of(Strong), 6f, -1, out int sound));
            Assert.True(beeper.Muted);
            Assert.Equal(0, sound);

            // The weaker new source sounds at once; the muted one is still the display's priority.
            Assert.True(beeper.Update(0.01f, Of(Strong, Weak), 6f, -1, out sound));
            Assert.False(beeper.Muted);
            Assert.Equal(1, sound);

            beeper.Update(0.1f, Of(Strong), 6f, -1, out sound);
            Assert.True(beeper.Muted);
            Assert.Equal(0, sound);
        }

        [Fact]
        public void SoundsTheDisplaysPriorityUnlessMuted()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong, Weak), 6f, Weak.Id, out int sound);
            Assert.Equal(1, sound);
            beeper.Mute();
            beeper.Update(0.1f, Of(Strong, Weak), 6f, Weak.Id, out sound);
            Assert.True(beeper.Muted);
            Assert.Equal(1, sound);
        }

        [Fact]
        public void MutedSourceThatComesBackStaysMuted()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            beeper.Mute();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            Assert.True(beeper.Muted);
        }

        [Fact]
        public void MutedSourceStaysMutedThroughADropoutAlone()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Mute();
            beeper.Update(AlertBeeper.ForgetAfter / 2f, None, 6f, -1, out _);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.True(beeper.Muted);
        }

        [Fact]
        public void SourceOutOfRangeLongerThanForgetAfterIsNew()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Mute();
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            beeper.Update(AlertBeeper.ForgetAfter + 1f, None, 6f, -1, out _);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.Muted);
            beeper.Update(2f, Of(Strong, Weak), 6f, -1, out _);
            Assert.True(beeper.Locked);
        }

        [Fact]
        public void LockSoundsWhenABogeyJoinsAnAlert()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.Locked);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.Locked);
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            Assert.True(beeper.Locked);
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            Assert.False(beeper.Locked);
        }

        [Fact]
        public void LockSkipsASignalThatDropsOutAndBack()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Update(2f, Of(Strong, Weak), 6f, -1, out _);
            Assert.True(beeper.Locked);
            beeper.Update(2f, Of(Strong), 6f, -1, out _);
            beeper.Update(2f, Of(Strong, Weak), 6f, -1, out _);
            Assert.False(beeper.Locked);
        }

        [Fact]
        public void LockSoundsAtMostEachInterval()
        {
            var beeper = new AlertBeeper();
            var third = new Bogey(Band.K, 3f, 0f, Arrow.Front, 3);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            beeper.Update(0.1f, Of(Strong, Weak), 6f, -1, out _);
            Assert.True(beeper.Locked);
            beeper.Update(AlertBeeper.LockInterval / 2f, Of(Strong, Weak, third), 6f, -1, out _);
            Assert.False(beeper.Locked);
            var fourth = new Bogey(Band.K, 2f, 0f, Arrow.Rear, 4);
            beeper.Update(AlertBeeper.LockInterval, Of(Strong, Weak, third, fourth), 6f, -1, out _);
            Assert.True(beeper.Locked);
        }

        [Fact]
        public void NewBogeyCountsTheFirstAndSkipsOnesHeardBefore()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.True(beeper.NewBogey);
            Assert.False(beeper.Locked);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.NewBogey);
            beeper.Update(AlertBeeper.LockInterval / 2f, Of(Strong, Weak), 6f, -1, out _);
            Assert.False(beeper.NewBogey);
            Assert.True(beeper.Locked);
            beeper.Update(2f, None, 6f, -1, out _);
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.NewBogey);
        }

        [Fact]
        public void MuteWithNoAlertDoesNothing()
        {
            var beeper = new AlertBeeper();
            beeper.Update(0.1f, None, 6f, -1, out _);
            beeper.Mute();
            beeper.Update(0.1f, Of(Strong), 6f, -1, out _);
            Assert.False(beeper.Muted);
        }

        [Fact]
        public void LaserStartsAtItsLevelThenGoesQuiet()
        {
            Assert.Equal(0.2f, AlertBeeper.LaserVolume(0f, 2f, 0.5f, 0.2f, true));
            Assert.Equal(0.5f, AlertBeeper.LaserVolume(1f, 2f, 0.5f, 0.2f));
            Assert.Equal(0.2f, AlertBeeper.LaserVolume(10f, 2f, 0.5f, 0.2f), 4);
            float fading = AlertBeeper.LaserVolume(2.25f, 2f, 0.5f, 0.2f);
            Assert.True(fading < 0.5f && fading > 0.2f, $"{fading}");
        }
    }

    public class MarginFilterTests
    {
        [Fact]
        public void FirstSampleIsTakenAsIsThenSmoothed()
        {
            var filter = new MarginFilter();
            filter.Update(0.016f, 10f, 2f, out float front, out float rear);
            Assert.Equal(10f, front);
            Assert.Equal(2f, rear);
            filter.Update(MarginFilter.SmoothTime / 2f, 20f, 2f, out front, out _);
            Assert.True(front > 10f && front < 20f, $"{front}");
            for (int i = 0; i < 200; i++)
            {
                filter.Update(0.016f, 20f, 2f, out front, out _);
            }
            Assert.Equal(20f, front, 1);
        }

        [Fact]
        public void HoldsAtZeroUntilBelowTheDrop()
        {
            var filter = new MarginFilter();
            filter.Update(0.016f, 1f, -10f, out _, out _);
            Assert.True(filter.Active);
            filter.Reset();
            filter.Update(0.016f, 1f, -10f, out _, out _);
            filter.Update(10f, -MarginFilter.DropDb / 2f, -10f, out float front, out float rear);
            Assert.True(filter.Active);
            Assert.Equal(0f, front, 3);
            Assert.True(rear < front);
            filter.Update(10f, -MarginFilter.DropDb - 1f, -10f, out front, out _);
            Assert.False(filter.Active);
            Assert.True(front < 0f);

            // Below 0 dB, a source that isn't counting yet stays out.
            filter.Update(10f, -1f, -10f, out _, out _);
            Assert.False(filter.Active);
        }

        [Fact]
        public void NoSignalCountsAsTheFloor()
        {
            var filter = new MarginFilter();
            filter.Update(0.016f, float.NegativeInfinity, float.NaN, out float front, out float rear);
            Assert.False(filter.Active);
            Assert.False(float.IsInfinity(front) || float.IsNaN(rear));
        }
    }

    public class RivalAlertsTests
    {
        /// <summary>An installed Rival Cars or DriftPhysicsV can be older or newer than Radar Detector.</summary>
        [Fact]
        public void SharedDataStaysTheSame()
        {
            Assert.Equal("RivalCars.Detectors", SharedData.RivalDetectors);
            Assert.Equal("RadarDetector.RivalAlerts", SharedData.RivalAlerts);
            Assert.Equal("RadarDetector.PlayerAlert", SharedData.PlayerAlert);
            Assert.Equal("RadarDetector.HudPanels", SharedData.HudPanels);
            Assert.Equal("RadarDetector.HudPanelsFrame", SharedData.HudPanelsFrame);
            Assert.Equal(new[] { 0, 1, 2 }, new[] { (int)Band.K, (int)Band.Ka, (int)Band.Laser });
        }

        [Fact]
        public void PlayersStrongestAlertIsShared()
        {
            Assert.Equal(new[] { 0, 0, 150 }, RivalAlerts.PlayerAlert(Array.Empty<Bogey>(), 150f));
            var weak = new Bogey(Band.K, 1f, -20f, Arrow.Front);
            var strong = new Bogey(Band.Ka, -20f, 30f, Arrow.Rear);
            int[] alert = RivalAlerts.PlayerAlert(new[] { weak, strong }, 120f);
            Assert.Equal(new[] { (int)Band.Ka, Signal.SegmentsFor(30f), 120 }, alert);
            Assert.True(alert[1] > RivalAlerts.PlayerAlert(new[] { weak }, 120f)[1]);
        }
    }
}
