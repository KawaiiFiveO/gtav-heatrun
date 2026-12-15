using System;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class SignalTests
    {
        [Fact]
        public void DetectorMarginIsZeroAtRangeAndFallsSixDbPerDoubling()
        {
            Assert.Equal(0f, Signal.DetectorMargin(1500f, 1500f, 0f, 0f, 0f, 0f), 3);
            float near = Signal.DetectorMargin(1500f, 400f, 0f, 0f, 0f, 0f);
            float far = Signal.DetectorMargin(1500f, 800f, 0f, 0f, 0f, 0f);
            Assert.Equal(20f * (float)Math.Log10(2), near - far, 3);
        }

        [Fact]
        public void BlockingAndWeatherLowerTheDetectorMargin()
        {
            float clear = Signal.DetectorMargin(1500f, 500f, 0f, 0f, 0f, 0f);
            Assert.Equal(clear - Signal.BlockDb, Signal.DetectorMargin(1500f, 500f, 0f, 0f, 1f, 0f), 3);
            Assert.Equal(clear - 2.5f, Signal.DetectorMargin(1500f, 500f, 0f, 0f, 0f, 5f), 3);
        }

        [Fact]
        public void RadarMarginFallsTwelveDbPerDoublingAndCountsTheBeamTwice()
        {
            Assert.Equal(0f, Signal.RadarMargin(400f, 400f, 0f, 0f, Signal.CarRcs), 3);
            float near = Signal.RadarMargin(400f, 100f, 0f, 0f, Signal.CarRcs);
            float far = Signal.RadarMargin(400f, 200f, 0f, 0f, Signal.CarRcs);
            Assert.Equal(40f * (float)Math.Log10(2), near - far, 3);
            Assert.Equal(near - 10f, Signal.RadarMargin(400f, 100f, 5f, 0f, Signal.CarRcs), 3);
        }

        [Fact]
        public void SmallerTargetIsClockedCloser()
        {
            Assert.True(Signal.RadarMargin(400f, 300f, 0f, 0f, 3f) < 0f);
            Assert.True(Signal.RadarMargin(400f, 300f, 0f, 0f, Signal.CarRcs) > 0f);
        }

        [Fact]
        public void LossesShrinkDetectionAndClockingRangeAlike()
        {
            // A loss of L dB costs the detector L and the radar 2L, so both ranges scale by the same factor.
            const float loss = 12f;
            double detect = 1500.0 * Math.Pow(10, -loss / 20.0);
            double clock = 400.0 * Math.Pow(10, -2 * loss / 40.0);
            Assert.Equal(0f, Signal.DetectorMargin(1500f, (float)detect, loss, 0f, 0f, 0f), 2);
            Assert.Equal(0f, Signal.RadarMargin(400f, (float)clock, loss, 0f, Signal.CarRcs), 2);
            Assert.Equal(1500.0 / 400.0, detect / clock, 3);
        }

        [Fact]
        public void PatternLossIsZeroOnAxisAndCapped()
        {
            var north = new Vector3(0f, 1f, 0f);
            Assert.Equal(0f, Signal.BeamLoss(north, new Vector3(0f, 100f, 0f), Band.Ka), 3);
            Assert.Equal(12f, Signal.PatternLoss(10f, 10f, 100f), 3);
            Assert.Equal(Signal.BeamFloorDb, Signal.BeamLoss(north, new Vector3(0f, -100f, 0f), Band.K));
            Assert.True(Signal.MainLobeLoss(north, new Vector3(0f, -100f, 0f), Band.K) > Signal.BeamFloorDb);
            Assert.Equal(Signal.AntennaFloorDb, Signal.AntennaLoss(180f));
            var aside = new Vector3(20f, 100f, 0f);
            Assert.True(Signal.BeamLoss(north, aside, Band.Ka) > Signal.BeamLoss(north, aside, Band.K));
        }

        [Fact]
        public void HillsCostLessThanTheSameAngleSideways()
        {
            var north = new Vector3(0f, 1f, 0f);
            float up = Signal.BeamLoss(north, new Vector3(0f, 100f, 15f), Band.Ka);
            float side = Signal.BeamLoss(north, new Vector3(15f, 100f, 0f), Band.Ka);
            Assert.True(up > 0f && up < side, $"up {up}, side {side}");
            Assert.Equal(Signal.BeamLoss(north, new Vector3(0f, 100f, 15f), Band.Ka), Signal.BeamLoss(north, new Vector3(0f, 100f, -15f), Band.Ka), 4);
        }

        [Fact]
        public void SegmentsStartAtZeroDbAndStopAtAll()
        {
            Assert.Equal(0, Signal.SegmentsFor(-0.1f));
            Assert.Equal(0, Signal.SegmentsFor(float.NaN));
            Assert.Equal(1, Signal.SegmentsFor(0f));
            Assert.Equal(Signal.Segments, Signal.SegmentsFor(1000f));
            for (float m = 0f; m < 40f; m += 0.5f)
            {
                Assert.True(Signal.SegmentsFor(m + 0.5f) >= Signal.SegmentsFor(m), $"{m} dB");
            }
        }

        [Fact]
        public void ArrowsFollowSectors()
        {
            float edge = Signal.FrontSector;
            Assert.Equal(Arrow.Front, Signal.ArrowFor(edge - 1f, null));
            Assert.Equal(Arrow.Side, Signal.ArrowFor(90f, null));
            Assert.Equal(Arrow.Side, Signal.ArrowFor(edge + 1f, null));
            Assert.Equal(Arrow.Rear, Signal.ArrowFor(180f - edge + 1f, null));
        }

        [Fact]
        public void ArrowHoldsNearAnEdge()
        {
            float edge = Signal.FrontSector, h = Signal.ArrowHysteresis;
            Assert.Equal(Arrow.Front, Signal.ArrowFor(edge + h / 2f, Arrow.Front));
            Assert.Equal(Arrow.Side, Signal.ArrowFor(edge + h + 1f, Arrow.Front));
            Assert.Equal(Arrow.Side, Signal.ArrowFor(edge - h / 2f, Arrow.Side));
            Assert.Equal(Arrow.Front, Signal.ArrowFor(edge - h - 1f, Arrow.Side));
            Assert.Equal(Arrow.Rear, Signal.ArrowFor(180f - edge - h / 2f, Arrow.Rear));
            Assert.Equal(Arrow.Side, Signal.ArrowFor(180f - edge + h / 2f, Arrow.Side));
        }

        [Fact]
        public void LaserArrowIsFrontOrRearWithHysteresis()
        {
            float h = Signal.ArrowHysteresis;
            Assert.Equal(Arrow.Front, Signal.LaserArrowFor(80f, null));
            Assert.Equal(Arrow.Rear, Signal.LaserArrowFor(100f, null));
            Assert.Equal(Arrow.Front, Signal.LaserArrowFor(90f + h / 2f, Arrow.Front));
            Assert.Equal(Arrow.Rear, Signal.LaserArrowFor(90f - h / 2f, Arrow.Rear));
            Assert.Equal(Arrow.Front, Signal.LaserArrowFor(90f - h - 1f, Arrow.Rear));
        }

        [Fact]
        public void BackscatterIsPickedUpAheadOrBehindInRange()
        {
            var forward = new Vector3(0f, 1f, 0f);
            Assert.True(Signal.Backscatter(new Vector3(5f, 40f, 1f), forward, 60f, out Arrow arrow));
            Assert.Equal(Arrow.Front, arrow);
            Assert.True(Signal.Backscatter(new Vector3(-3f, -30f, 0f), forward, 60f, out arrow));
            Assert.Equal(Arrow.Rear, arrow);
            Assert.False(Signal.Backscatter(new Vector3(0f, 70f, 0f), forward, 60f, out _));
            Assert.False(Signal.Backscatter(new Vector3(20f, 1f, 0f), forward, 60f, out _));
        }

        [Fact]
        public void BeepsSpeedUpWithStrength()
        {
            const float beep = 0.126f;
            Assert.Equal(Signal.SlowestBeep, Signal.BeepInterval(1, beep), 4);
            Assert.Equal(beep + Signal.FullGap, Signal.BeepInterval(Signal.Segments, beep), 4);
            for (int s = 1; s < Signal.Segments; s++)
            {
                Assert.True(Signal.BeepInterval(s + 1, beep) < Signal.BeepInterval(s, beep), $"{s} segments");
            }
        }

        [Fact]
        public void MeasuredSpeedIsTheSpeedAlongTheLine()
        {
            var velocity = new Vector3(0f, 30f, 0f);
            Assert.Equal(30f, Signal.MeasuredSpeed(velocity, new Vector3(0f, -100f, 0f)), 3);
            Assert.Equal(0f, Signal.MeasuredSpeed(velocity, new Vector3(50f, 0f, 0f)), 3);
            float angled = Signal.MeasuredSpeed(velocity, new Vector3(20f, 100f, 0f));
            Assert.True(angled < 30f && angled > 29f, $"{angled}");
        }

        [Fact]
        public void HeadingVectorFollowsGameHeadings()
        {
            Vector3 north = Signal.HeadingVector(0f), west = Signal.HeadingVector(90f);
            Assert.Equal(1f, north.Y, 4);
            Assert.Equal(0f, north.X, 4);
            Assert.Equal(-1f, west.X, 4);
            Assert.Equal(90f, Signal.Angle(north, west), 3);
            Assert.Equal(0f, Signal.Angle(Vector3.Zero, west));
        }

        [Fact]
        public void FlatDropsHeight()
        {
            Vector3 f = Signal.Flat(new Vector3(3f, 4f, 50f));
            Assert.Equal(0f, f.Z);
            Assert.Equal(1f, f.Length(), 4);
            Assert.Equal(Vector3.Zero, Signal.Flat(new Vector3(0f, 0f, 5f)));
        }

        [Fact]
        public void BeamNearTheRoadIsAimedAlongIt()
        {
            Vector3 road = Signal.HeadingVector(0f);
            Vector3 ahead = Signal.AimAlongRoad(Signal.HeadingVector(20f), road, 45f);
            Assert.Equal(0f, Signal.Angle(ahead, road), 3);
            Vector3 behind = Signal.AimAlongRoad(Signal.HeadingVector(200f), road, 45f);
            Assert.Equal(180f, Signal.Angle(behind, road), 3);
        }

        [Fact]
        public void BeamFarOffTheRoadKeepsItsDirection()
        {
            Vector3 beam = Signal.HeadingVector(87f);
            Assert.Equal(0f, Signal.Angle(beam, Signal.AimAlongRoad(beam, Signal.HeadingVector(0f), 45f)), 3);
        }
    }

    public class LaserMarginTests
    {
        /// <summary>Farthest reading, m, to the nearest 1 m.</summary>
        static float Range(float weather)
        {
            float d = 1f;
            while (Signal.LaserMargin(400f, d + 1f, weather) >= 0f)
            {
                d += 1f;
            }
            return d;
        }

        [Fact]
        public void ClearRangeIsClockRangeAndFallsSixDbPerDoubling()
        {
            Assert.Equal(0f, Signal.LaserMargin(400f, 400f, 0f), 3);
            Assert.Equal(20f * (float)Math.Log10(2), Signal.LaserMargin(400f, 200f, 0f), 3);
        }

        [Fact]
        public void WeatherShortensTheRange()
        {
            float rain = Range(WeatherLoss.DbPerKm(Hashes.Joaat("RAIN"), Band.Laser));
            float fog = Range(WeatherLoss.DbPerKm(Hashes.Joaat("FOGGY"), Band.Laser));
            Assert.InRange(rain, 250f, 300f);
            Assert.InRange(fog, 80f, 120f);
        }
    }

    public class WeatherLossTests
    {
        [Fact]
        public void RainCostsKaMoreThanK()
        {
            int rain = Hashes.Joaat("RAIN");
            Assert.True(WeatherLoss.DbPerKm(rain, Band.Ka) > WeatherLoss.DbPerKm(rain, Band.K));
            Assert.True(WeatherLoss.DbPerKm(rain, Band.K) > 0f);
            Assert.True(WeatherLoss.DbPerKm(rain, Band.Laser) > WeatherLoss.DbPerKm(rain, Band.Ka));
        }

        [Fact]
        public void FogCostsOnlyLaserAndMostOfAll()
        {
            int fog = Hashes.Joaat("FOGGY");
            Assert.Equal(0f, WeatherLoss.DbPerKm(fog, Band.K));
            Assert.True(WeatherLoss.DbPerKm(fog, Band.Laser) > WeatherLoss.DbPerKm(Hashes.Joaat("BLIZZARD"), Band.Laser));
            Assert.Equal(0f, WeatherLoss.DbPerKm(Hashes.Joaat("EXTRASUNNY"), Band.Laser));
        }

        [Fact]
        public void FogAndClearWeatherCostNothing()
        {
            foreach (string weather in new[] { "FOGGY", "SMOG", "CLEAR", "EXTRASUNNY", "OVERCAST" })
            {
                Assert.Equal(0f, WeatherLoss.DbPerKm(Hashes.Joaat(weather), Band.Ka));
            }
        }

        [Fact]
        public void BlendGoesBetweenWeathers()
        {
            int clear = Hashes.Joaat("CLEAR"), rain = Hashes.Joaat("RAIN");
            float full = WeatherLoss.DbPerKm(rain, Band.Ka);
            Assert.Equal(full / 2f, WeatherLoss.DbPerKm(clear, rain, 0.5f, Band.Ka), 4);
            Assert.Equal(full, WeatherLoss.DbPerKm(clear, rain, 2f, Band.Ka), 4);
        }
    }

    public class HashesTests
    {
        [Fact]
        public void MatchesTheGameModelHash()
        {
            Assert.Equal(unchecked((int)0xB779A091), Hashes.Joaat("adder"));
            Assert.Equal(Hashes.Joaat("adder"), Hashes.Joaat("ADDER"));
        }
    }
}
