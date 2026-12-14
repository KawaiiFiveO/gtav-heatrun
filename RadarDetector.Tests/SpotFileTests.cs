using System.IO;
using Xunit;

namespace RadarDetector.Tests
{
    public class SpotFileTests
    {
        [Fact]
        public void ReadsSpotsWithComments()
        {
            Culture.Run("pt-BR", () =>
            {
                Assert.True(SpotFile.TryParse("-1580.61, 1357.95, 129.50, 320.9  # Tongva Dr, flags 0x2 (2)", out Spot spot));
                Assert.Equal(-1580.61f, spot.Position.X, 2);
                Assert.Equal(129.5f, spot.Position.Z, 2);
                Assert.Equal(320.9f, spot.Heading, 2);
            });
        }

        [Theory]
        [InlineData("")]
        [InlineData("# comment only")]
        [InlineData("1, 2, 3")]
        [InlineData("1, 2, 3, 4, 5")]
        [InlineData("1, 2, x, 4")]
        [InlineData("1, 2, NaN, 4")]
        [InlineData("1,5, 2, 3, 4")]
        public void SkipsAnythingElse(string line)
        {
            Assert.False(SpotFile.TryParse(line, out _));
        }

        [Fact]
        public void LoadsSpotsInOrderAndNoneForAMissingFile()
        {
            using (var dir = new TempDir())
            {
                Assert.Empty(SpotFile.Load(dir.File("missing.txt")));
                File.WriteAllText(dir.File("spots.txt"), "# spots\n1, 2, 3, 4\n\nbad\n5, 6, 7, 8  # note\n");
                var spots = SpotFile.Load(dir.File("spots.txt"));
                Assert.Equal(2, spots.Count);
                Assert.Equal(1f, spots[0].Position.X);
                Assert.Equal(8f, spots[1].Heading);
            }
        }
    }
}
