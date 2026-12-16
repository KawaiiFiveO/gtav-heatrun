using Xunit;

namespace RadarDetector.Tests
{
    public class FrameWatchTests
    {
        [Fact]
        public void DescribesSlowFramesAndThisScriptsPart()
        {
            double now = 0.0;
            var watch = new FrameWatch(() => now);
            Assert.Null(watch.Begin());
            now += 2.0;
            watch.Mark("driving");
            now += 5.0;
            watch.Mark("drawing");
            now += 1593.0;
            string slow = watch.Begin();
            Assert.StartsWith("slow frame: 1600 ms, this script 7.0 ms, most in drawing 5.0 ms, ", slow);
            now += 8.0;
            Assert.Null(watch.Begin());
            now += FrameWatch.Slow + 1.0;
            Assert.StartsWith("slow frame: 101 ms, this script 0.0 ms, most in nothing 0.0 ms, ", watch.Begin());
        }
    }
}
