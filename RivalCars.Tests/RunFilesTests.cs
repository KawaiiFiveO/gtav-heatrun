using System.IO;
using System.Linq;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class LogFileTests
    {
        [Fact]
        public void WritesItsHeaderOnce()
        {
            using (var dir = new TempDir())
            {
                foreach (string line in new[] { "1,2", "3,4" })
                {
                    using (var log = new LogFile(dir.Path, "a.csv", "x,y"))
                    {
                        log.Write(line);
                    }
                }
                Assert.Equal("x,y\n1,2\n3,4\n", File.ReadAllText(dir.File("a.csv")));
            }
        }

        [Fact]
        public void SetsAsideAFileWithOtherColumns()
        {
            using (var dir = new TempDir())
            {
                dir.File("a.csv", "old\n1\n");
                using (var log = new LogFile(dir.Path, "a.csv", "x,y"))
                {
                    log.Write("1,2");
                }
                Assert.Equal("x,y\n1,2\n", File.ReadAllText(dir.File("a.csv")));
                Assert.Equal("old\n1\n", File.ReadAllText(Directory.GetFiles(dir.Path, "a-*.csv").Single()));
            }
        }

        [Fact]
        public void ALockedFileOnlyLosesLines()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("a.log", "before\n");
                using (var log = new LogFile(dir.Path, "a.log", null))
                {
                    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        log.Write("lost");
                    }
                    log.Write("lost, too");
                    log.Retry();
                    log.Write("after");
                }
                Assert.Equal("before\nafter\n", File.ReadAllText(path));
            }
        }

        [Fact]
        public void AMissingFolderOnlyLosesLines()
        {
            using (var dir = new TempDir())
            using (var log = new LogFile(Path.Combine(dir.Path, "none"), "a.csv", "x,y"))
            {
                log.Write("lost");
            }
        }
    }
}
