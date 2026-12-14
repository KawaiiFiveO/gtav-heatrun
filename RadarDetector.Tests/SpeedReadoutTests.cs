using Xunit;

namespace RadarDetector.Tests
{
    public class SpeedReadoutTests
    {
        [Fact]
        public void EmptyAtFirst()
        {
            Assert.Equal(-1, new SpeedReadout().Value);
        }

        [Fact]
        public void LockedSpeedFlashesThenHolds()
        {
            var r = new SpeedReadout();
            r.Lock(160);
            Assert.Equal(160, r.Value);
            Assert.True(r.DigitsLit);
            r.Update(SpeedReadout.FlashHalf + 0.05f);
            Assert.Equal(160, r.Value);
            Assert.False(r.DigitsLit);
            r.Update(SpeedReadout.FlashHalf);
            Assert.True(r.DigitsLit);
            r.Update(SpeedReadout.Flashes * 2f * SpeedReadout.FlashHalf);
            Assert.True(r.DigitsLit);
            r.Update(SpeedReadout.HoldTime);
            Assert.Equal(-1, r.Value);
        }

        [Fact]
        public void LiveReadingShowsSteadyUntilReadingsStop()
        {
            var r = new SpeedReadout();
            r.Live(120);
            r.Update(SpeedReadout.LiveTime / 2f);
            Assert.Equal(120, r.Value);
            Assert.True(r.DigitsLit);
            r.Live(125);
            r.Update(SpeedReadout.LiveTime / 2f);
            Assert.Equal(125, r.Value);
            r.Update(SpeedReadout.LiveTime);
            Assert.Equal(-1, r.Value);
        }

        [Fact]
        public void LockedSpeedShowsOverLive()
        {
            var r = new SpeedReadout();
            r.Live(140);
            r.Lock(155);
            r.Live(100);
            Assert.Equal(155, r.Value);
            r.Clear();
            Assert.Equal(-1, r.Value);
        }

        [Fact]
        public void ConvertsToTheUnit()
        {
            Assert.Equal(144, SpeedReadout.InUnit(40f, SpeedUnit.Kph));
            Assert.Equal(89, SpeedReadout.InUnit(40f, SpeedUnit.Mph));
        }
    }
}
