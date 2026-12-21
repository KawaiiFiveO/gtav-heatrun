using System;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class RoadsTests
    {
        static readonly Vector3 North = Signal.HeadingVector(0f);

        [Fact]
        public void TwoWayRoadHasLanesBothWaysAlongTraffic()
        {
            Assert.True(Roads.TwoWay(1, 2, Signal.HeadingVector(10f) * 40f, North));
            Assert.True(Roads.TwoWay(1, 1, Signal.HeadingVector(190f) * 40f, North));
            Assert.False(Roads.TwoWay(0, 2, North * 40f, North));
            Assert.False(Roads.TwoWay(2, 0, North * 40f, North));
        }

        [Fact]
        public void TurnaroundAcrossTheMedianIsNotATwoWayRoad()
        {
            Assert.False(Roads.TwoWay(1, 1, Signal.HeadingVector(54f) * 20f, North));
            Assert.False(Roads.TwoWay(1, 1, Signal.HeadingVector(126f) * 20f, North));
            Assert.False(Roads.TwoWay(1, 1, Vector3.Zero, North));
        }

        /// <summary>Spot at the origin; northbound road to the east, southbound to the west, at these distances, m.</summary>
        static bool OnMedian(float east, float west, float along = 10f, float up = 0f)
            => Roads.OnMedian(Vector3.Zero, new[] { (new Vector3(east, along, 0f), 0f), (new Vector3(-west, -along, up), 180f) });

        [Fact]
        public void MedianHasOppositeTrafficOnEitherSide()
        {
            Assert.True(OnMedian(12f, 13f));
            Assert.True(OnMedian(6f, 43f));
        }

        [Fact]
        public void ShoulderIsNotAMedian()
        {
            // Both roads to the west, southbound farther, then both to the east.
            Assert.False(OnMedian(-10f, 37f));
            Assert.False(OnMedian(37f, -10f));
        }

        [Fact]
        public void RoadsFarOffOrAtAnotherLevelDoNotCount()
        {
            Assert.False(OnMedian(12f, 60f));
            Assert.False(OnMedian(12f, 13f, along: 50f));
            Assert.False(OnMedian(12f, 13f, up: 10f));
        }

        [Fact]
        public void SameWayTrafficOnEitherSideIsNotAMedian()
        {
            Assert.False(Roads.OnMedian(Vector3.Zero, new[] { (new Vector3(8f, 0f, 0f), 0f), (new Vector3(-8f, 0f, 0f), 0f) }));
            Assert.False(Roads.OnMedian(Vector3.Zero, Array.Empty<(Vector3, float)>()));
        }
    }
}
