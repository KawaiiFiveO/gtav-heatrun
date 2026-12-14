using System;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class TerrainTests
    {
        static readonly Vector3 A = new Vector3(0f, 0f, 11f), B = new Vector3(1000f, 0f, 11f);

        [Fact]
        public void FlatGroundDoesNotBlock()
        {
            Assert.False(Terrain.Blocks(A, B, (x, y) => 0f, 25f, 10f, 50f));
        }

        [Fact]
        public void HillBetweenBlocks()
        {
            Func<float, float, float> hill = (x, y) => Math.Abs(x - 500f) < 40f ? 30f : 0f;
            Assert.True(Terrain.Blocks(A, B, hill, 25f, 10f, 50f));
        }

        [Fact]
        public void MarginRaisesTheGround()
        {
            Func<float, float, float> rise = (x, y) => 5f;
            Assert.False(Terrain.Blocks(A, B, rise, 25f, 0f, 50f));
            Assert.True(Terrain.Blocks(A, B, rise, 25f, 10f, 50f));
        }

        [Fact]
        public void EndsAreSkipped()
        {
            Func<float, float, float> wallAtStart = (x, y) => x < 30f ? 100f : 0f;
            Assert.False(Terrain.Blocks(A, B, wallAtStart, 25f, 0f, 50f));
            Assert.True(Terrain.Blocks(A, B, wallAtStart, 25f, 0f, 0f));
        }
    }
}
