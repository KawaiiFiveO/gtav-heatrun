using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace RadarDetector.Tests
{
    public class IniEditTests
    {
        [Fact]
        public void ReplacesTheValueInItsSectionOnly()
        {
            const string text = "; Power.\n[Keys]\nOn = F1\n\n[Detector]\n; Power.\non = true\nMode = Arcade\n";
            Assert.Equal("; Power.\n[Keys]\nOn = F1\n\n[Detector]\n; Power.\non = false\nMode = Arcade\n",
                IniEdit.SetValue(text, "Detector", "On", "false"));
        }

        [Fact]
        public void SkipsComments()
        {
            Assert.Equal("[Detector]\n; On = true\nOn = false\n", IniEdit.SetValue("[Detector]\n; On = true\nOn = true\n", "Detector", "On", "false"));
        }

        [Fact]
        public void AddsAMissingKeyAtTheEndOfItsSection()
        {
            Assert.Equal("[Detector]\nMode = Arcade\nOn = false\n\n[Display]\nX = 0\n",
                IniEdit.SetValue("[Detector]\nMode = Arcade\n\n[Display]\nX = 0\n", "Detector", "On", "false"));
        }

        [Fact]
        public void AddsAMissingSection()
        {
            Assert.Equal("[Keys]\nMute = F6\n\n[Detector]\nOn = false\n", IniEdit.SetValue("[Keys]\nMute = F6\n", "Detector", "On", "false"));
            Assert.Equal("[Detector]\nOn = false\n", IniEdit.SetValue("", "Detector", "On", "false"));
        }

        [Fact]
        public void KeepsLineEndings()
        {
            Assert.Equal("[Detector]\r\nOn = false\r\n", IniEdit.SetValue("[Detector]\r\nOn = true\r\n", "Detector", "On", "false"));
            Assert.Equal("[Detector]\nOn = false", IniEdit.SetValue("[Detector]\nOn = true", "Detector", "On", "false"));
        }

        [Fact]
        public void SaveKeepsTheByteOrderMark()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                File.WriteAllBytes(path, new byte[] { 0xEF, 0xBB, 0xBF, (byte)'[', (byte)'D', (byte)']', (byte)'\n' });
                IniEdit.Save(path, "D", "On", "false");
                byte[] bytes = File.ReadAllBytes(path);
                Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, new[] { bytes[0], bytes[1], bytes[2] });
                Assert.Equal("[D]\nOn = false\n", File.ReadAllText(path));
                string plain = dir.File("b.ini");
                File.WriteAllText(plain, "[D]\nOn = true\n");
                IniEdit.Save(plain, "D", "On", "false");
                Assert.Equal((byte)'[', File.ReadAllBytes(plain)[0]);
            }
        }

        [Theory]
        [InlineData("[Detector] ; power", "[Detector]")]
        [InlineData("[ Detector ] // power", "[Keys] ; keys")]
        public void ReadsHeadersWithACommentAsScriptSettingsDoes(string header, string next)
        {
            string text = header + "\nOn = true\nMode = Arcade\n\n" + next + "\nOn = F1\n";
            string saved = IniEdit.SetValue(text, "Detector", "On", "false");
            Assert.Equal(text.Replace("On = true", "On = false"), saved);
            IniFileTests.WithIni(saved, ini => Assert.False(ini.GetValue("Detector", "On", true)));
        }

        [Theory]
        [InlineData("utf-16")]
        [InlineData("utf-16BE")]
        [InlineData("utf-8")]
        public void SaveKeepsTheEncoding(string name)
        {
            // Written with its byte order mark.
            Encoding encoding = Encoding.GetEncoding(name);
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                File.WriteAllText(path, "; \u00e9\u8eca\r\n[Rivals]\r\nOn = true\r\nPlayerName = Jos\u00e9\r\n", encoding);
                IniEdit.Save(path, "Rivals", "On", "false");
                Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes("; \u00e9\u8eca\r\n[Rivals]\r\nOn = false\r\nPlayerName = Jos\u00e9\r\n")), File.ReadAllBytes(path));
                IniFile ini = IniFile.Load(path);
                Assert.False(ini.GetValue("Rivals", "On", true));
                Assert.Equal("Jos\u00e9", ini.GetValue("Rivals", "PlayerName", ""));
            }
        }

        [Fact]
        public void SaveKeepsUtf8WithNoByteOrderMark()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                File.WriteAllText(path, "[Driver]\nName = Jos\u00e9\nOn = true\n");
                IniEdit.Save(path, "Driver", "On", "false");
                Assert.Equal(new UTF8Encoding(false).GetBytes("[Driver]\nName = Jos\u00e9\nOn = false\n"), File.ReadAllBytes(path));
            }
        }

        [Fact]
        public void SaveKeepsTheBytesOfAWindowsCodePage()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                // 0xE9 alone isn't UTF-8.
                byte[] Bytes(string on) => Encoding.ASCII.GetBytes("; caf?\n[D]\nOn = " + on + "\n").Select(b => b == '?' ? (byte)0xE9 : b).ToArray();
                File.WriteAllBytes(path, Bytes("true"));
                IniEdit.Save(path, "D", "On", "false");
                Assert.Equal(Bytes("false"), File.ReadAllBytes(path));
            }
        }

        [Fact]
        public void SaveLeavesAFileItCantReplaceAsItWas()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                File.WriteAllText(path, "[D]\nOn = true\n");
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.ThrowsAny<IOException>(() => IniEdit.Save(path, "D", "On", "false"));
                }
                File.SetAttributes(path, FileAttributes.ReadOnly);
                Assert.Throws<System.UnauthorizedAccessException>(() => IniEdit.Save(path, "D", "On", "false"));
                File.SetAttributes(path, FileAttributes.Normal);
                Assert.Equal("[D]\nOn = true\n", File.ReadAllText(path));
                Assert.Equal(new[] { path }, Directory.GetFiles(dir.Path));
                IniEdit.Save(path, "D", "On", "false");
                IniEdit.Save(dir.File("new.ini"), "D", "On", "false");
                Assert.Equal("[D]\nOn = false\n", File.ReadAllText(path));
                Assert.Equal("[D]\nOn = false\n", File.ReadAllText(dir.File("new.ini")));
                Assert.Equal(2, Directory.GetFiles(dir.Path).Length);
            }
        }
    }
}
