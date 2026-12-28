using System;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class EdgeArrowTests
    {
        /// <summary>To the north, level.</summary>
        static CameraView View(float heading = 0f, float pitch = 0f) => new CameraView { Position = new Vector3(100f, 200f, 30f), Heading = heading, Pitch = pitch, Fov = 50f, Aspect = 16f / 9f };

        static float? At(float right, float ahead, float up = 0f, float pitch = 0f) => EdgeArrow.PlaceOf(View(0f, pitch), View().Position + new Vector3(right, ahead, up));

        [Fact]
        public void OnlyRivalsOutOfViewHaveAPlace()
        {
            Assert.Null(At(0f, 50f));
            Assert.Null(At(30f, 50f));
            Assert.NotNull(At(60f, 50f));
            Assert.NotNull(At(0f, -20f));
        }

        [Theory]
        [InlineData(0f, -20f, 0f)]
        [InlineData(3.5f, -10f, 0.14f)]
        [InlineData(-3.5f, -10f, -0.14f)]
        [InlineData(10f, 0f, 0.64f)]
        public void TheSideIsTheRivals(float right, float ahead, float across) => Assert.Equal(across, At(right, ahead).Value, 1);

        [Fact]
        public void ARivalThatPassesSlidesToTheSideItComesIntoViewAt()
        {
            float[] places = Enumerable.Range(-400, 800).Select(i => At(3.5f, i / 10f)).TakeWhile(p => p.HasValue).Select(p => p.Value).ToArray();
            Assert.InRange(places[0], 0f, 0.1f);
            Assert.InRange(places.Last(), 0.95f, 1f);
            Assert.True(places.Zip(places.Skip(1), (a, b) => b >= a && b - a < 0.03f).All(ok => ok));
        }

        [Fact]
        public void UnderTheViewItsPlaceIsAsOnTheScreen()
        {
            Assert.Equal(0f, At(0f, 10f, -20f).Value, 3);
            // Both ways meet at the side of the view.
            float wide = (float)Math.Tan(25.0 * Math.PI / 180.0) * 16f / 9f * 10f;
            Assert.Equal(At(wide - 0.01f, 10f, -20f).Value, At(wide + 0.01f, 10f, -20f).Value, 2);
        }

        [Fact]
        public void ThePlaceGoesByTheCamera()
        {
            Vector3 south = View().Position + new Vector3(0f, -30f, 0f);
            Assert.NotNull(EdgeArrow.PlaceOf(View(), south));
            Assert.Null(EdgeArrow.PlaceOf(View(180f), south));
            // Heading is to the left: east is to the right of north, and to the left of south.
            Assert.True(EdgeArrow.PlaceOf(View(), View().Position + new Vector3(30f, 0f, 0f)) > 0f);
            Assert.True(EdgeArrow.PlaceOf(View(180f), View().Position + new Vector3(30f, 0f, 0f)) < 0f);
            Assert.Null(At(0f, 10f, -10f, -45f));
            Assert.NotNull(At(0f, 10f, 0f, -45f));
        }

        [Fact]
        public void CloserRivalsHaveLargerArrows()
        {
            Assert.Equal(1f, EdgeArrow.SizeAt(3f, 100f));
            Assert.Equal(0.5f, EdgeArrow.SizeAt(100f, 100f));
            Assert.True(EdgeArrow.SizeAt(20f, 100f) > EdgeArrow.SizeAt(60f, 100f));
        }

        [Theory]
        [InlineData(20f, 1f)]
        [InlineData(100f, 1f)]
        [InlineData(110f, 0.5f)]
        [InlineData(120f, 0f)]
        [InlineData(300f, 0f)]
        public void PastItsRangeItFadesOut(float distance, float shown)
        {
            var arrow = new EdgeArrow();
            arrow.Update(1f, 0f, distance, 100f);
            Assert.Equal(shown, arrow.Shown, 2);
        }

        [Fact]
        public void ItSlidesAndFades()
        {
            var arrow = new EdgeArrow();
            arrow.Update(0.02f, -0.4f, 20f, 100f);
            Assert.Equal(-0.4f, arrow.Across);
            Assert.InRange(arrow.Shown, 0.01f, 0.5f);
            arrow.Update(0.02f, 0.4f, 20f, 100f);
            Assert.InRange(arrow.Across, -0.39f, 0f);
            Enumerable.Range(0, 50).ToList().ForEach(i => arrow.Update(0.02f, 0.4f, 20f, 100f));
            Assert.Equal(0.4f, arrow.Across, 2);
            Assert.Equal(1f, arrow.Shown);
            Enumerable.Range(0, 20).ToList().ForEach(i => arrow.Update(0.02f, null, 20f, 100f));
            Assert.Equal(0f, arrow.Shown);
        }
    }
}
