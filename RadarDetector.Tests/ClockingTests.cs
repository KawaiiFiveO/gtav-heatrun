using System.Collections.Generic;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class ClockingTests
    {
        // A trap at the origin aimed north, down the road at traffic coming south toward it.
        static readonly Vector3[] North = { new Vector3(0f, 1f, 0f) };
        static readonly Vector3 South = new Vector3(0f, -40f, 0f);

        static Target Car(float y, Vector3 velocity, float rcs = Signal.CarRcs) => new Target(new Vector3(2f, y, 0f), velocity, rcs);

        static float Margin(Target t, RadarMode mode = RadarMode.Approaching) =>
            Clocking.Margin(Vector3.Zero, Vector3.Zero, North, mode, Band.Ka, 400f, 0f, t);

        [Fact]
        public void ApproachingUnitsClockOnlyApproachingCars()
        {
            Assert.True(Margin(Car(200f, South)) > 0f);
            Assert.Equal(float.NegativeInfinity, Margin(Car(200f, -South)));
            Assert.Equal(float.NegativeInfinity, Margin(Car(200f, Vector3.Zero)));
        }

        [Fact]
        public void RecedingUnitsClockCarsMovingEitherWay()
        {
            Assert.True(Margin(Car(200f, -South), RadarMode.Receding) > 0f);
            Assert.True(Margin(Car(200f, South), RadarMode.Receding) > 0f);
            Assert.Equal(float.NegativeInfinity, Margin(Car(200f, Vector3.Zero), RadarMode.Receding));
        }

        [Fact]
        public void CountsFollowsTheMode()
        {
            Assert.True(Clocking.Counts(RadarMode.Approaching, 5f, 1f));
            Assert.False(Clocking.Counts(RadarMode.Approaching, -5f, 1f));
            Assert.True(Clocking.Counts(RadarMode.Receding, 5f, 1f));
            Assert.True(Clocking.Counts(RadarMode.Receding, -5f, 1f));
            Assert.False(Clocking.Counts(RadarMode.Receding, 0.5f, 1f));
        }

        [Fact]
        public void CarsBehindTheUnitAreNotClocked()
        {
            Assert.True(Margin(Car(-20f, -South)) < 0f);
            Assert.True(Margin(Car(20f, -South), RadarMode.Receding) > 0f);
        }

        [Fact]
        public void ClockedWithinRangeOnly()
        {
            var none = new List<Target>();
            Assert.True(Clocking.Clocks(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.Ka, 400f, 0f, Car(300f, South), none));
            Assert.False(Clocking.Clocks(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.Ka, 400f, 0f, Car(600f, South), none));
        }

        [Fact]
        public void StrongerReturnNearbyCoversThePlayer()
        {
            Target player = Car(300f, South);
            var truckAlongside = new List<Target> { new Target(new Vector3(-2f, 295f, 0f), South, 300f) };
            var truckFarAhead = new List<Target> { new Target(new Vector3(-2f, 150f, 0f), South, 300f) };
            var sedanAlongside = new List<Target> { new Target(new Vector3(-2f, 305f, 0f), South, Signal.CarRcs) };
            Assert.False(Clocking.Clocks(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.Ka, 400f, 0f, player, truckAlongside));
            Assert.True(Clocking.Clocks(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.Ka, 400f, 0f, player, truckFarAhead));
            Assert.True(Clocking.Clocks(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.Ka, 400f, 0f, player, sedanAlongside));
        }

        [Fact]
        public void MotorcyclesAreClockedCloser()
        {
            Assert.True(Margin(Car(300f, South, Clocking.Rcs(8))) < Margin(Car(300f, South)));
            Assert.True(Clocking.Rcs(20) > Clocking.Rcs(1));
        }

        [Fact]
        public void MovingRadarMeasuresTrueSpeedAndTrapsTheSpeedAlongTheLine()
        {
            var player = new Target(new Vector3(20f, 20f, 0f), South, Signal.CarRcs);
            Assert.Equal(40f, Clocking.MeasuredSpeed(true, Vector3.Zero, player), 3);
            float trap = Clocking.MeasuredSpeed(false, Vector3.Zero, player);
            Assert.True(trap < 40f && trap > 20f, $"{trap}");
        }

        [Fact]
        public void MovingRadarCountsClosingSpeed()
        {
            // A patrol car driving north and a car ahead going the same way, slower: they close.
            var patrol = new Vector3(0f, 30f, 0f);
            var ahead = new Target(new Vector3(0f, 100f, 0f), new Vector3(0f, 20f, 0f), Signal.CarRcs);
            Assert.True(Clocking.Margin(Vector3.Zero, patrol, North, RadarMode.Approaching, Band.K, 150f, 0f, ahead) > 0f);
            Assert.Equal(float.NegativeInfinity, Clocking.Margin(Vector3.Zero, Vector3.Zero, North, RadarMode.Approaching, Band.K, 150f, 0f, ahead));
        }
    }
}
