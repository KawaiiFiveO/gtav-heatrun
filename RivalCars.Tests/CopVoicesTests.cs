using System;
using System.Collections.Generic;
using System.Linq;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class CopVoicesTests
    {
        static readonly HeatConfig Config = HeatSettings.From("[Voices]\nPause = 1\nRepeat = 15\nOrders = 25\n");

        static CopVoices With(params string[] names) => new CopVoices(names, new Random(1));

        static string[] Files(string kind, int count) => Enumerable.Range(1, count).Select(i => kind + "_Track #" + i).ToArray();

        [Fact]
        public void WithNoFilesNothingPlays()
        {
            CopVoices voices = With();
            Assert.Equal(0, voices.Count);
            voices.Want(1000, CopLine.Busted);
            Assert.Null(voices.Next(1000, false, Config));
        }

        [Fact]
        public void EventsWithNoFilesAreSilentAndDontHoldUpOthers()
        {
            CopVoices voices = With(Files("bESCALATION", 1));
            voices.Want(5000, CopLine.Chase);
            voices.Want(5000, CopLine.HeatUp);
            Assert.Null(voices.Next(5000, false, Config));
            Assert.Equal("bESCALATION_Track #1", voices.Next(5010, false, Config));
        }

        [Fact]
        public void LeavesOutLinesThatNameStreetsPlacesOrCars()
        {
            CopVoices voices = With("bPURSUIT_START_STREET_ST_Track #1", "vPURSUIT_START_VEHICLE_Track #1", "bPURSUIT_START_LOCATION_TH_Track #2", "bPURSUIT_START_DIRECTION_ST_Track #4", "SILENCE_100ms");
            Assert.Equal(0, voices.Count);
            string[] names = { "STREET", "VEHICLE", "MAKE", "LOCATION", "DISTRICT", "DIRECTION" };
            Assert.All(CopVoices.Kinds, k => Assert.False(names.Any(k.Contains), k));
        }

        [Fact]
        public void EveryLineHasItsOwnFiles()
        {
            foreach (CopLine line in Enum.GetValues(typeof(CopLine)))
            {
                CopVoices voices = With(CopVoices.Kinds.SelectMany(k => Files(k, 1)).ToArray());
                voices.Want(5000, line);
                Assert.NotNull(voices.Next(5000, false, Config));
            }
        }

        [Fact]
        public void PlaysEachFileOnceBeforeAnyAgain()
        {
            CopVoices voices = With(Files("bESCALATION", 5));
            var played = new List<string>();
            for (int i = 1; i <= 10; i++)
            {
                voices.Want(i * 10000, CopLine.HeatUp);
                played.Add(voices.Next(i * 10000, false, Config));
            }
            Assert.Equal(5, played.Take(5).Distinct().Count());
            Assert.Equal(5, played.Skip(5).Distinct().Count());
        }

        [Fact]
        public void KindsWithMoreFilesComeMoreOften()
        {
            CopVoices voices = With(Files("bRAM_ATTEMPT_FINISHED", 90).Concat(Files("bCOLLISION_COP_TO_PLAYER_AGGRESSION", 10)).ToArray());
            int often = Enumerable.Range(1, 300).Count(i =>
            {
                voices.Want(i * 20000, CopLine.Contact);
                return voices.Next(i * 20000, false, Config).StartsWith("bRAM", StringComparison.Ordinal);
            });
            Assert.InRange(often, 250, 290);
        }

        [Fact]
        public void OneAtATimeTheMostImportantFirst()
        {
            CopVoices voices = With(Files("bESCALATION", 1).Concat(Files("bPIT_ATTEMPT_STARTED", 1)).ToArray());
            voices.Want(5000, CopLine.Pit);
            voices.Want(5000, CopLine.HeatUp);
            Assert.StartsWith("bESCALATION", voices.Next(5000, false, Config));
            Assert.Null(voices.Next(6000, true, Config));
            Assert.Null(voices.Next(7000, false, Config));
            Assert.Null(voices.Next(7900, false, Config));
            Assert.StartsWith("bPIT", voices.Next(8000, false, Config));
        }

        [Fact]
        public void LateLinesAreLeftOut()
        {
            CopVoices voices = With(Files("bPIT_ATTEMPT_STARTED", 1));
            voices.Want(5000, CopLine.Pit);
            Assert.Null(voices.Next(5100, true, Config));
            Assert.Null(voices.Next(9500, false, Config));
            Assert.Null(voices.Next(11000, false, Config));
        }

        [Fact]
        public void AnswersFollowBeforeLessImportantLines()
        {
            CopVoices voices = With(new[] { "bPATROL_CAR_DISABLED_GENERIC", "bCONTROL_NEW_LEAD_CAR_REQUIRED", "bNEW_LEAD_CAR_AVAILABLE", "bPIT_ATTEMPT_STARTED" }.SelectMany(k => Files(k, 1)).ToArray());
            voices.Want(5000, CopLine.LeadTakedown);
            Assert.StartsWith("bPATROL_CAR_DISABLED", voices.Next(5000, false, Config));
            Assert.Null(voices.Next(5100, true, Config));
            voices.Want(7000, CopLine.Pit);
            Assert.Null(voices.Next(7000, false, Config));
            Assert.StartsWith("bCONTROL_NEW_LEAD", voices.Next(7300, false, Config));
            Assert.Null(voices.Next(7400, true, Config));
            Assert.Null(voices.Next(8000, false, Config));
            Assert.StartsWith("bNEW_LEAD", voices.Next(8300, false, Config));
            Assert.Null(voices.Next(8400, true, Config));
            Assert.Null(voices.Next(9000, false, Config));
            Assert.StartsWith("bPIT", voices.Next(10000, false, Config));
        }

        [Fact]
        public void MoreImportantLineComesInsteadOfAnAnswer()
        {
            CopVoices voices = With(new[] { "bBACKUP_REQUEST", "bCONTROL_BACKUP_REQUEST_AFFIRMATIVE", "bLOST_GENERIC" }.SelectMany(k => Files(k, 1)).ToArray());
            voices.Want(5000, CopLine.Backup);
            Assert.NotNull(voices.Next(5000, false, Config));
            Assert.Null(voices.Next(5100, true, Config));
            voices.Want(7000, CopLine.Lost);
            Assert.Null(voices.Next(7000, false, Config));
            Assert.StartsWith("bLOST", voices.Next(8000, false, Config));
            Assert.Null(voices.Next(8100, true, Config));
            Assert.Null(voices.Next(9000, false, Config));
            Assert.Null(voices.Next(11000, false, Config));
        }

        [Fact]
        public void DispatcherAsksAndAnOfficerAnswers()
        {
            CopVoices voices = With(CopVoices.Kinds.SelectMany(k => Files(k, 2)).ToArray());
            voices.Want(5000, CopLine.Status);
            Assert.StartsWith("bCONTROL_BUSTING_FAILED_STATUS", voices.Next(5000, false, Config));
            Assert.Null(voices.Next(5100, true, Config));
            Assert.Null(voices.Next(7000, false, Config));
            Assert.StartsWith("bBUSTING_FAILED_STATUS", voices.Next(7300, false, Config));
        }

        [Fact]
        public void ReadsAWavFile()
        {
            var wav = new System.IO.MemoryStream();
            var writer = new System.IO.BinaryWriter(wav);
            short[] samples = { 0, 16384, -16384 };
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + samples.Length * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(48000);
            writer.Write(96000);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(samples.Length * 2);
            samples.ToList().ForEach(writer.Write);
            RadarDetector.SoundClip clip = RadarDetector.ScriptAudio.Read("line", wav.ToArray());
            Assert.Equal(new[] { 0f, 0f, 0.5f, 0.5f, -0.5f, -0.5f }, clip.Samples);
        }

        [Fact]
        public void ArrestCutsOffOtherLines()
        {
            CopVoices voices = With(Files("bBUSTED", 1).Concat(Files("bBACKUP_REQUEST", 1)).Concat(Files("bCONTROL_BACKUP_REQUEST_AFFIRMATIVE", 1)).ToArray());
            voices.Want(5000, CopLine.Backup);
            Assert.NotNull(voices.Next(5000, false, Config));
            voices.Clear();
            voices.Want(5500, CopLine.Busted);
            Assert.StartsWith("bBUSTED", voices.Next(5500, true, Config));
            Assert.Null(voices.Next(8000, false, Config));
        }

        [Theory]
        [InlineData(CopLine.Ram, 14000, false)]
        [InlineData(CopLine.Ram, 16000, true)]
        [InlineData(CopLine.Order, 24000, false)]
        [InlineData(CopLine.Order, 26000, true)]
        [InlineData(CopLine.Lost, 2000, true)]
        public void SomeLinesWaitBeforeTheyComeAgain(object line, int after, bool said)
        {
            CopVoices voices = With(CopVoices.Kinds.SelectMany(k => Files(k, 3)).ToArray());
            voices.Want(5000, (CopLine)line);
            Assert.NotNull(voices.Next(5000, false, Config));
            voices.Want(5000 + after, (CopLine)line);
            Assert.Equal(said, voices.Next(5000 + after, false, Config) != null);
        }

        [Fact]
        public void GoesOnAfterTheGamesTimeStartsOver()
        {
            CopVoices voices = With(Files("bRAM_ATTEMPT_STARTED", 2));
            voices.Want(900000, CopLine.Ram);
            Assert.NotNull(voices.Next(900000, false, Config));
            Assert.Null(voices.Next(900100, true, Config));
            Assert.Null(voices.Next(902000, false, Config));
            voices.Want(1000, CopLine.Ram);
            Assert.NotNull(voices.Next(1000, false, Config));
        }
    }
}
