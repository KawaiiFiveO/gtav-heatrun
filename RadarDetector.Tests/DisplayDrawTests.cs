using System.Drawing;
using System.Linq;
using Xunit;

namespace RadarDetector.Tests
{
    public class DisplayDrawTests
    {
        const float Wide = 1280f, UltraWide = 1680f, Height = 720f;
        static readonly PointF Origin = new PointF(20f, 12f);

        static void AssertPanels(float[] expected, float[] actual)
        {
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], 0.0001f);
            }
        }

        [Fact]
        public void PanelIsTheDisplaysCase()
        {
            AssertPanels(new[] { 0.0165f, 0.0183f, 0.1544f, 0.1080f }, DisplayDraw.Panels(Origin, 1f, Wide, false));
        }

        [Fact]
        public void ReadoutsCaseIsTheSecondPanel()
        {
            float[] panels = DisplayDraw.Panels(Origin, 1f, Wide, true);
            AssertPanels(DisplayDraw.Panels(Origin, 1f, Wide, false), panels.Take(4).ToArray());
            AssertPanels(new[] { 0.0165f, 0.1301f, 0.0381f, 0.0239f }, panels.Skip(4).ToArray());
        }

        [Fact]
        public void PanelsGrowWithScaleFromTheOrigin()
        {
            float[] one = DisplayDraw.Panels(Origin, 1f, Wide, true), two = DisplayDraw.Panels(Origin, 2f, Wide, true);
            // Distances from the origin double too.
            float[] origin = { Origin.X / Wide, Origin.Y / Height, 0f, 0f };
            AssertPanels(one.Select((v, i) => 2f * v - origin[i % 4]).ToArray(), two);
        }

        [Fact]
        public void WiderScreenChangesLeftAndWidthOnly()
        {
            float[] wide = DisplayDraw.Panels(Origin, 1f, Wide, true), ultraWide = DisplayDraw.Panels(Origin, 1f, UltraWide, true);
            AssertPanels(wide.Select((v, i) => i % 2 == 0 ? v * Wide / UltraWide : v).ToArray(), ultraWide);
        }
    }
}
