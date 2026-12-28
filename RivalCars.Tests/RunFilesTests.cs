using System.IO;
using System.Linq;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class DuelRecordsTests
    {
        static DuelRecords Loaded(TempDir dir)
        {
            var records = new DuelRecords(dir.File("duel_records.txt"));
            records.Load();
            return records;
        }

        [Fact]
        public void CountsWinsAndLossesByName()
        {
            using (var dir = new TempDir())
            {
                DuelRecords records = Loaded(dir);
                Assert.Equal((0, 0), records.Against("Keisuke"));
                Assert.True(records.Add("Keisuke", true) && records.Add("Keisuke", false) && records.Add("keisuke", true) && records.Add("Bunta", false));
                foreach (DuelRecords each in new[] { records, Loaded(dir) })
                {
                    Assert.Equal((2, 1), each.Against("Keisuke"));
                    Assert.Equal((0, 1), each.Against("Bunta"));
                }
                Assert.Equal("Keisuke = 2 - 1\nBunta = 0 - 1\n", File.ReadAllText(dir.File("duel_records.txt")));
            }
        }

        [Fact]
        public void ARivalWithNoNameHasNoRecord()
        {
            using (var dir = new TempDir())
            {
                Assert.True(Loaded(dir).Add("", true));
                Assert.False(File.Exists(dir.File("duel_records.txt")));
            }
        }

        [Fact]
        public void RacesCountLaterWhenTheFileWasLocked()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("duel_records.txt", "Keisuke = 5 - 2\n");
                DuelRecords records;
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    records = Loaded(dir);
                    Assert.False(records.Add("Keisuke", true));
                }
                Assert.True(records.Add("Keisuke", false));
                Assert.Equal((6, 3), records.Against("Keisuke"));
                Assert.Equal((6, 3), Loaded(dir).Against("Keisuke"));
            }
        }

        [Fact]
        public void ChangesByHandCountAndOtherLinesStay()
        {
            using (var dir = new TempDir())
            {
                DuelRecords records = Loaded(dir);
                records.Add("Keisuke", true);
                dir.File("duel_records.txt", "my note\nKeisuke = 7-0\nBunta = many\n");
                Assert.True(records.Add("Keisuke", true));
                Assert.Equal((8, 0), records.Against("Keisuke"));
                Assert.Equal("my note\nBunta = many\nKeisuke = 8 - 0\n", File.ReadAllText(dir.File("duel_records.txt")));
            }
        }
    }

    public class BestScoresTests
    {
        static FileStream Lock(string path) => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        static BestScores Loaded(TempDir dir)
        {
            var scores = new BestScores(dir.File("best_scores.txt"));
            scores.Load();
            return scores;
        }

        static int[] Both(BestScores scores) => new[] { scores[RunMode.Endless], scores[RunMode.Yolo] };

        [Fact]
        public void KeepsTheMostInEachMode()
        {
            using (var dir = new TempDir())
            {
                BestScores scores = Loaded(dir);
                Assert.True(scores.Known);
                Assert.False(scores.Beat(RunMode.Endless, 0, out bool saved));
                Assert.True(saved);
                Assert.False(File.Exists(dir.File("best_scores.txt")));
                Assert.True(scores.Beat(RunMode.Endless, 500, out saved) && saved);
                Assert.False(scores.Beat(RunMode.Endless, 500, out _));
                Assert.True(scores.Beat(RunMode.Yolo, 300, out saved) && saved);
                Assert.Equal(new[] { 500, 300 }, Both(Loaded(dir)));
            }
        }

        [Fact]
        public void AScoreSetBackByHandCounts()
        {
            using (var dir = new TempDir())
            {
                BestScores scores = Loaded(dir);
                scores.Beat(RunMode.Endless, 500, out _);
                dir.File("best_scores.txt", "Endless = 0\nYOLO = 5\n");
                scores.Load();
                Assert.Equal(new[] { 0, 5 }, Both(scores));
            }
        }

        [Fact]
        public void AWorseRunNeverReplacesScoresThatCouldNotBeRead()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("best_scores.txt", "Endless = 87589\nYOLO = 121087\n");
                BestScores scores;
                using (Lock(path))
                {
                    scores = Loaded(dir);
                    Assert.False(scores.Known);
                    Assert.False(scores.Beat(RunMode.Yolo, 250, out bool kept));
                    Assert.False(kept);
                }
                Assert.False(scores.Beat(RunMode.Yolo, 300, out bool saved));
                Assert.True(saved);
                Assert.Equal(new[] { 87589, 121087 }, Both(scores));
                Assert.Equal(new[] { 87589, 121087 }, Both(Loaded(dir)));
            }
        }

        [Fact]
        public void SavesABestLaterWhenTheFileWasLocked()
        {
            using (var dir = new TempDir())
            {
                string path = dir.File("best_scores.txt", "Endless = 100\nYOLO = 0\n");
                BestScores scores = Loaded(dir);
                using (Lock(path))
                {
                    Assert.True(scores.Beat(RunMode.Endless, 900, out bool saved));
                    Assert.False(saved);
                }
                scores.Load();
                Assert.Equal(new[] { 900, 0 }, Both(scores));
                Assert.Equal(new[] { 900, 0 }, Both(Loaded(dir)));
            }
        }

        [Fact]
        public void SkipsLinesItCannotRead()
        {
            using (var dir = new TempDir())
            {
                dir.File("best_scores.txt", "note\nEndless = lots\nyolo=-3\nOther = 7\nYOLO = 42\n");
                Assert.Equal(new[] { 0, 42 }, Both(Loaded(dir)));
            }
        }
    }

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
