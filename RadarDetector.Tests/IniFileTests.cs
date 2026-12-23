using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace RadarDetector.Tests
{
    public class IniFileTests
    {
        const string Text = "[A]\nScale = 1.5\nBad = fast\nCount = 3\nOn = true\nList = 10.5, 11\n";

        [Theory]
        [InlineData("en-US")]
        [InlineData("pt-BR")]
        [InlineData("de-DE")]
        public void ReadsDecimalsInAnyCulture(string culture)
        {
            Culture.Run(culture, () => WithIni(Text, ini =>
            {
                Assert.Equal(1.5f, ini.GetValue("A", "Scale", 0f));
                Assert.Equal(1.5, ini.GetValue("A", "Scale", 0.0));
            }));
        }

        [Fact]
        public void FallsBackWhenMissingOrUnreadable()
        {
            WithIni(Text, ini =>
            {
                Assert.Equal(2f, ini.GetValue("A", "Bad", 2f));
                Assert.Equal(2f, ini.GetValue("A", "Missing", 2f));
                Assert.Equal(2f, ini.GetValue("Missing", "Scale", 2f));
            });
        }

        [Fact]
        public void ReadsOtherTypes()
        {
            WithIni(Text, ini =>
            {
                Assert.Equal(3, ini.GetValue("A", "Count", 0));
                Assert.True(ini.GetValue("A", "On", false));
                Assert.Equal("10.5, 11", ini.GetValue("A", "List", ""));
            });
        }

        [Fact]
        public void GivenValuesTakeThePlaceOfTheInis()
        {
            var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["scale"] = "2.5", ["Count"] = "7", ["On"] = "False", ["List"] = "none", ["Missing"] = "4.5", ["Day"] = "friday" };
            Culture.Run("pt-BR", () => WithIni(Text + "Day = Monday\n", ini =>
            {
                Assert.Equal(new[] { 2.5f, 4.5f }, new[] { ini.GetValue("A", "Scale", 0f), ini.GetValue("A", "Missing", 0f) });
                Assert.Equal(7, ini.GetValue("A", "Count", 0));
                Assert.False(ini.GetValue("A", "On", true));
                Assert.Equal("none", ini.GetValue("A", "List", ""));
                Assert.Equal(DayOfWeek.Friday, ini.GetValue("A", "Day", DayOfWeek.Sunday));
            }, given));
        }

        [Fact]
        public void GivenValuesThatCantBeReadLeaveTheInis()
        {
            var given = new Dictionary<string, string> { ["Scale"] = "fast", ["Count"] = "3.5", ["On"] = "maybe", ["Day"] = "5" };
            WithIni(Text + "Day = Monday\n", ini =>
            {
                Assert.Equal(1.5f, ini.GetValue("A", "Scale", 0f));
                Assert.Equal(3, ini.GetValue("A", "Count", 0));
                Assert.True(ini.GetValue("A", "On", false));
                Assert.Equal(DayOfWeek.Monday, ini.GetValue("A", "Day", DayOfWeek.Sunday));
            }, given);
        }

        internal static void WithIni(string text, Action<IniFile> test, IReadOnlyDictionary<string, string> given = null)
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("RadarDetector.ini");
                File.WriteAllText(path, text);
                test(IniFile.Load(path, given));
            }
        }
    }
}
