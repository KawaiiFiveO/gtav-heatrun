using System.Collections.Generic;
using System.Linq;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class IntroWatchTests
    {
        const int Own = 5, Game = -1;

        static string Describe(IEnumerable<IntroFrame> frames)
        {
            var watch = new IntroWatch("animation", Own);
            foreach (IntroFrame frame in frames)
            {
                watch.Update(frame, camera => "camera " + camera);
            }
            return watch.Describe();
        }

        static IntroFrame Frame(int camera = Own, bool hidden = true, int gear = 4, float revs = 0.5f, float length = 0.01f, bool minimap = false) =>
            new IntroFrame { Camera = camera, HudHidden = hidden, Gear = gear, Revs = revs, Length = length, MinimapDrawn = minimap };

        [Fact]
        public void NothingChangesInASteadyPart() =>
            Assert.Equal("intro: animation, 10 frames; HUD hidden in 10, changed 0 times; minimap drawn in 0; camera changed 0 times, another in 0; "
                + "gear changed 0 times, into the red 0 times; frames 10.0 ms on average, longest 10 ms, 0 over 1.5 times the one before", Describe(Enumerable.Repeat(Frame(), 10)));

        [Fact]
        public void CountsWhatGoesBackAndForth()
        {
            string text = Describe(Enumerable.Range(0, 6).Select(i => i % 2 == 0 ? Frame() : Frame(Game, false, 5, 1f, 0.02f, true)));
            Assert.Contains("HUD hidden in 3, changed 5 times; minimap drawn in 3; camera changed 5 times, another in 3, first camera -1; gear changed 5 times, into the red 3 times", text);
            Assert.Contains("longest 20 ms, 3 over", text);
        }

        [Fact]
        public void APartCanHaveNoFrames() => Assert.Equal("intro: animation, no frames", Describe(new IntroFrame[0]));
    }
}
