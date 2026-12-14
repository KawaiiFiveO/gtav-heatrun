using System.Collections.Generic;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class ShiftScheduleTests
    {
        static readonly int[] Counts = { 6, 4, 2 };
        const int Spots = 52;

        [Fact]
        public void SameDayAndTimeSameTraps()
        {
            Assert.Equal(ShiftSchedule.OnDuty(700, 600, Spots, Counts), ShiftSchedule.OnDuty(700, 600, Spots, Counts));
        }

        [Fact]
        public void DifferentDaysDiffer()
        {
            var seen = new HashSet<string>();
            for (int day = 700; day < 710; day++)
            {
                seen.Add(string.Join(",", ShiftSchedule.OnDuty(day, 600, Spots, Counts).OrderBy(i => i)));
            }
            Assert.True(seen.Count > 5, $"{seen.Count} different draws in 10 days");
        }

        [Fact]
        public void NeverMoreThanTheShiftsDrew()
        {
            for (int minute = 0; minute < 1440; minute += 10)
            {
                HashSet<int> onDuty = ShiftSchedule.OnDuty(700, minute, Spots, Counts);
                Assert.True(onDuty.Count <= Counts.Sum(), $"{onDuty.Count} at minute {minute}");
                Assert.All(onDuty, i => Assert.InRange(i, 0, Spots - 1));
            }
        }

        [Fact]
        public void MoreByDayThanAtNight()
        {
            int day = 0, night = 0;
            for (int d = 700; d < 760; d++)
            {
                day += ShiftSchedule.OnDuty(d, 10 * 60, Spots, Counts).Count;
                night += ShiftSchedule.OnDuty(d, 3 * 60, Spots, Counts).Count;
            }
            Assert.True(day > night, $"day {day}, night {night}");
        }

        [Fact]
        public void NightShiftCarriesPastMidnight()
        {
            bool any = false;
            for (int d = 700; d < 730 && !any; d++)
            {
                any = ShiftSchedule.OnDuty(d, 60, Spots, new[] { 0, 0, 2 }).Count > 0;
            }
            Assert.True(any);
        }

        [Fact]
        public void NoSpotsNoTraps()
        {
            Assert.Empty(ShiftSchedule.OnDuty(700, 600, 0, Counts));
        }

        [Fact]
        public void DayNumberCountsDays()
        {
            Assert.Equal(1, ShiftSchedule.DayNumber(2026, 0, 2) - ShiftSchedule.DayNumber(2026, 0, 1));
            Assert.Equal(1, ShiftSchedule.DayNumber(2026, 1, 1) - ShiftSchedule.DayNumber(2026, 0, 31));
            Assert.Equal(ShiftSchedule.DayNumber(2026, 1, 28), ShiftSchedule.DayNumber(2026, 1, 31));
        }
    }

    public class AdversaryTests
    {
        [Fact]
        public void ChanceGrowsWithTime()
        {
            Assert.Equal(0f, Adversary.Chance(0f, 120f));
            Assert.Equal(1f - (float)System.Math.Exp(-1), Adversary.Chance(120f, 120f), 4);
            Assert.True(Adversary.Chance(240f, 120f) > Adversary.Chance(120f, 120f));
        }

        [Fact]
        public void ChecksEachIntervalAndOnlyOnHighways()
        {
            var a = new Adversary();
            Assert.False(a.Update(Adversary.CheckInterval / 2f, true, 1f, 0.0));
            Assert.True(a.Update(Adversary.CheckInterval / 2f, true, 1f, 0.0));
            Assert.Equal(Adversary.CheckInterval, a.SinceEncounter, 3);
            a.Update(100f, false, 1f, 1.0);
            Assert.Equal(Adversary.CheckInterval, a.SinceEncounter, 3);
        }

        [Fact]
        public void EncounterResetsAndCoolsDown()
        {
            var a = new Adversary();
            a.Update(500f, true, 10f, 1.0);
            a.Encounter();
            Assert.Equal(0f, a.SinceEncounter);
            Assert.False(a.Update(Adversary.CheckInterval, true, 0.001f, 0.0));
            a.Update(Adversary.Cooldown, true, 0.001f, 0.0);
            Assert.True(a.Update(Adversary.CheckInterval, true, 0.001f, 0.0));
        }

        [Fact]
        public void PicksASpotAheadOnARoadRunningTheSameWay()
        {
            var north = new Vector3(0f, 1f, 0f);
            var spots = new List<Spot>
            {
                new Spot(new Vector3(0f, 2000f, 0f), 0f),
                new Spot(new Vector3(0f, -2000f, 0f), 0f),
                new Spot(new Vector3(0f, 500f, 0f), 0f),
                new Spot(new Vector3(0f, 2000f, 0f), 90f),
                new Spot(new Vector3(1500f, 1500f, 0f), 0f),
                new Spot(new Vector3(0f, 2500f, 0f), 180f),
            };
            var picks = new HashSet<int>();
            for (double pick = 0; pick < 1; pick += 0.1)
            {
                picks.Add(Adversary.PickAhead(spots, new HashSet<int>(), Vector3.Zero, north, pick));
            }
            Assert.Equal(new HashSet<int> { 0, 5 }, picks);
            Assert.Equal(5, Adversary.PickAhead(spots, new HashSet<int> { 0 }, Vector3.Zero, north, 0.0));
            Assert.Equal(-1, Adversary.PickAhead(spots, new HashSet<int>(), Vector3.Zero, Vector3.Zero, 0.0));
        }

        [Fact]
        public void BehindMeansPastAndFar()
        {
            var north = new Vector3(0f, 1f, 0f);
            float far = Adversary.BehindDistance + 100f;
            Assert.True(Adversary.IsBehind(new Spot(new Vector3(0f, -far, 0f), 0f), Vector3.Zero, north));
            Assert.False(Adversary.IsBehind(new Spot(new Vector3(0f, -Adversary.BehindDistance / 2f, 0f), 0f), Vector3.Zero, north));
            Assert.False(Adversary.IsBehind(new Spot(new Vector3(0f, far, 0f), 0f), Vector3.Zero, north));
        }
    }

    public class SeededRandomTests
    {
        [Fact]
        public void SameSeedSameSequenceWithinRange()
        {
            var a = new SeededRandom(42);
            var b = new SeededRandom(42);
            for (int i = 0; i < 100; i++)
            {
                int x = a.Next(10);
                Assert.Equal(x, b.Next(10));
                Assert.InRange(x, 0, 9);
            }
            Assert.Equal(0, new SeededRandom(1).Next(0));
        }
    }
}
