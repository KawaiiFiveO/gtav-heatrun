using System.Globalization;
using Xunit;

namespace RadarDetector.Tests
{
    public class DetectorChoiceTests
    {
        const int Adder = unchecked((int)0xB779A091);

        [Fact]
        public void SameCarSameAnswer()
        {
            Assert.Equal(DetectorChoice.Roll(Adder, "FC1988"), DetectorChoice.Roll(Adder, "FC1988"));
            Assert.Equal(DetectorChoice.Roll(Adder, "fc1988"), DetectorChoice.Roll(Adder, " FC1988  "));
            Assert.NotEqual(DetectorChoice.Roll(Adder, "FC1988"), DetectorChoice.Roll(Adder, "FC1989"));
            Assert.NotEqual(DetectorChoice.Roll(Adder, "FC1988"), DetectorChoice.Roll(Adder + 1, "FC1988"));
        }

        [Fact]
        public void ChanceZeroIsNoneAndOneIsAll()
        {
            for (int i = 0; i < 1000; i++)
            {
                string plate = i.ToString("00000000", CultureInfo.InvariantCulture);
                Assert.False(DetectorChoice.Has(Adder, plate, 0f));
                Assert.True(DetectorChoice.Has(Adder, plate, 1f));
            }
        }

        [Fact]
        public void ShareWithADetectorMatchesTheChance()
        {
            // Game plates: two digits, three letters, three digits.
            int has = 0;
            const int count = 20000;
            for (int i = 0; i < count; i++)
            {
                string plate = string.Format(CultureInfo.InvariantCulture, "{0:00}{1}{2}{3}{4:000}",
                    i % 100, (char)('A' + i % 26), (char)('A' + i / 26 % 26), (char)('A' + i / 676 % 26), i % 1000);
                has += DetectorChoice.Has(Adder, plate, 0.15f) ? 1 : 0;
            }
            double share = has / (double)count;
            Assert.True(share > 0.13 && share < 0.17, $"{share}");
        }

        [Fact]
        public void RollIsBelowOne()
        {
            for (int i = 0; i < 1000; i++)
            {
                double r = DetectorChoice.Roll(i, "P" + i.ToString(CultureInfo.InvariantCulture));
                Assert.True(r >= 0.0 && r < 1.0, $"{r}");
            }
        }
    }
}
