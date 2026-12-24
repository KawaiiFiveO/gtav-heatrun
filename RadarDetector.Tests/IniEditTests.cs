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

        [Fact]
        public void SaveKeepsTheEncoding()
        {
            const string Before = "[Driver]\nName = Jos\u00e9\nOn = true\n", After = "[Driver]\nName = Jos\u00e9\nOn = false\n";
            Encoding ansi = Encoding.GetEncoding(1252);
            using (var dir = new TempDir())
            {
                foreach (Encoding encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode, new UTF8Encoding(true), new UTF8Encoding(false), ansi })
                {
                    string path = dir.File(encoding.WebName + ".ini");
                    File.WriteAllText(path, Before, encoding);
                    IniEdit.Save(path, "Driver", "On", "false");
                    Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes(After)), File.ReadAllBytes(path));
                }
            }
        }

        [Fact]
        public void AFailedSaveLeavesTheFile()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.ini");
                File.WriteAllText(path, "[D]\nOn = true\n");
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.ThrowsAny<IOException>(() => IniEdit.Save(path, "D", "On", "false"));
                }
                Assert.Equal("[D]\nOn = true\n", File.ReadAllText(path));
                Assert.Equal(new[] { path }, Directory.GetFiles(dir.Path));
            }
        }
    }
}
