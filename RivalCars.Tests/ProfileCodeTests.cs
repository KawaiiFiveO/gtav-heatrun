using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RivalCars.Tests
{
    public class ProfileCodeTests
    {
        /// <summary>Shared codes must keep their meaning.</summary>
        [Fact]
        public void FormatStaysTheSame()
        {
            Assert.Equal("6Y6A-FGMG-QYZV-QERA", ProfileCode.Of(new Style()));
            Assert.Equal("7AV0-ZYS9-HYZY-QPRT", ProfileCode.Of(Style.Presets.First(s => s.Name == "reckless-left")));
            Assert.True(ProfileCode.TryRead("7AV0-ZYS9-HYZY-QPRT", out Style read));
            Assert.Equal(new[] { 1.035f, 1.16f, 1.02f, 0.25f, 1f, 1f, 0.4f, -0.857f, 0.857f }, new[] { read.Pace, read.Cornering, read.Braking, read.Clearance, read.Radar, read.Oncoming, read.Drift, read.Lane, read.Pressure }.Select(v => (float)Math.Round(v, 3)));
        }

        static Style Any(Random random)
        {
            float Next(float low, float high) => low + (high - low) * (float)random.NextDouble();
            float balance = Next(-0.42f, 0.42f);
            return new Style
            {
                Pace = Next(0.7f, 1.1f), Cornering = Next(0.5f, 1.43f), Braking = Next(0.3f, 1.2f), Clearance = Next(0.1f, 2.35f), Radar = Next(0f, 1f), Oncoming = Next(0f, 1f),
                Drift = Next(0f, 1f), CarHits = Next(0f, 20f), WallHits = Next(0f, 20f), Lane = Next(-1f, 1f), Throttle = Next(0.2f, 1f), TurnIn = Next(-1f, 1f), Consistency = Next(0f, 1f),
                Pressure = Next(-1f, 1f), FastCurves = Next(0.65f, 1.35f), LeftCurves = 1f + balance / 2f, RightCurves = 1f - balance / 2f, Wander = Next(0f, 2f), RacingLine = Next(0f, 1f),
            };
        }

        [Fact]
        public void ComesBackTheSameAndCloseToTheProfile()
        {
            var random = new Random(3);
            for (int i = 0; i < 300; i++)
            {
                Style style = Any(random);
                string code = ProfileCode.Of(style);
                Assert.Equal(19, code.Length);
                Assert.True(ProfileCode.TryRead(code, out Style read));
                Assert.Equal(code, ProfileCode.Of(read));
                Assert.Equal(code, ProfileCode.Of(ProfileCode.Rounded(read)));
                Assert.Equal(new[] { 0f, 1f }, new[] { read.Random, read.Detector });
                Assert.True(Math.Abs(read.Pace - style.Pace) < 0.0066f && Math.Abs(read.Cornering - style.Cornering) < 0.016f && Math.Abs(read.Braking - style.Braking) < 0.031f);
                Assert.True(Math.Abs(read.Lane - style.Lane) < 0.072f && Math.Abs(read.CarHits - style.CarHits) < 1.4f && Math.Abs(read.FastCurves - style.FastCurves) < 0.026f);
                Assert.True(Math.Abs(read.LeftCurves - style.LeftCurves) < 0.016f && Math.Abs(read.RightCurves - style.RightCurves) < 0.016f && Math.Abs(read.Wander - style.Wander) < 0.17f);
            }
        }

        [Fact]
        public void KeepsTheMiddleOfValuesThatHaveOne()
        {
            Style read = ProfileCode.Rounded(new Style());
            Assert.Equal(new[] { 0f, 0f, 0f, 1f, 1f, 1f, 1f }, new[] { read.Lane, read.TurnIn, read.Pressure, read.FastCurves, read.LeftCurves, read.RightCurves, read.Wander }.Select(v => (float)Math.Round(v, 5)));
        }

        [Fact]
        public void TellsAnyWrongCharacterAndAnyTwoSwapped()
        {
            const string Characters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
            string code = ProfileCode.Of(Any(new Random(8))).Replace("-", "");
            for (int i = 0; i < code.Length; i++)
            {
                foreach (char wrong in Characters.Where(c => c != code[i]))
                {
                    Assert.False(ProfileCode.TryRead(code.Substring(0, i) + wrong + code.Substring(i + 1), out _));
                }
                for (int j = i + 1; j < code.Length; j++)
                {
                    char[] swapped = code.ToCharArray();
                    swapped[i] = code[j];
                    swapped[j] = code[i];
                    Assert.Equal(code[i] == code[j], ProfileCode.TryRead(new string(swapped), out _));
                }
            }
        }

        [Fact]
        public void ReadsCodesAsPeopleTypeThemAndNothingElse()
        {
            string code = ProfileCode.Of(Any(new Random(5)));
            Assert.True(ProfileCode.TryRead(code.ToLowerInvariant().Replace("-", " "), out _));
            Assert.True(ProfileCode.TryRead(code.Replace('0', 'o').Replace('1', 'l'), out _));
            Assert.True(ProfileCode.TryRead(code.Replace("-", ""), out _));
            foreach (string other in new[] { "", "fast", "reckless-nervous", "0000-0000-0000-0000", code + "0", code.Substring(1), "ÄÖÜ!-0000-0000-0000" })
            {
                Assert.False(ProfileCode.TryRead(other, out Style none));
                Assert.Null(none);
            }
        }

        [Fact]
        public void NamesCanHaveACode()
        {
            string code = ProfileCode.Of(Any(new Random(5))), typo = (code[0] == '7' ? "8" : "7") + code.Substring(1);
            List<RivalName> names = RivalName.Parse(new[] { "Keisuke = " + code, "Takumi = " + typo, "Bunta" });
            Style shared = names[0].Pick(Style.Presets);
            Assert.Equal(code, ProfileCode.Of(shared.For("Keisuke")));
            Assert.Equal(code, ProfileCode.Of(shared.For("Someone")));
            Assert.Equal(new RivalName("Takumi", "").Pick(Style.Presets).Name, names[1].Pick(Style.Presets).Name);
        }
    }
}
