using System.Drawing;
using System.Linq;
using Xunit;

namespace RadarDetector.Tests
{
    public class DisplayDrawTests
    {
        const float Wide = 1280f, UltraWide = 1680f;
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
            AssertPanels(new[] { 0.0156f, 0.0167f, 0.15625f, 0.1112f }, DisplayDraw.Panels(Origin, 1f, Wide, false));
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
            AssertPanels(new[] { one[0], one[1], 2f * one[2], 2f * one[3] }, two.Take(4).ToArray());
            // The readout's distance from the origin doubles too.
            AssertPanels(new[] { 2f * one[4] - one[0], 2f * one[5] - one[1], 2f * one[6], 2f * one[7] }, two.Skip(4).ToArray());
        }

        [Fact]
        public void WiderScreenChangesLeftAndWidthOnly()
        {
            float[] wide = DisplayDraw.Panels(Origin, 1f, Wide, true), ultraWide = DisplayDraw.Panels(Origin, 1f, UltraWide, true);
            AssertPanels(wide.Select((v, i) => i % 2 == 0 ? v * Wide / UltraWide : v).ToArray(), ultraWide);
        }
    }
}
