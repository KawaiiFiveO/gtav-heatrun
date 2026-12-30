using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class PursuitStateTests
    {
        const float Dt = 0.1f, LostAfter = 1f, EscapeTime = 8f, SearchTime = 60f;

        static PursuitChange Run(PursuitState pursuit, float seconds, bool seen)
        {
            var last = PursuitChange.None;
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
            {
                PursuitChange change = pursuit.Update(Dt, seen, LostAfter, EscapeTime, SearchTime);
                last = change == PursuitChange.None ? last : change;
            }
            return last;
        }

        [Fact]
        public void SightStartsAChaseAndLosingItAnEscape()
        {
            var pursuit = new PursuitState();
            Assert.Equal(PursuitChange.None, Run(pursuit, 5f, false));
            Assert.Equal(Pursuit.Patrol, pursuit.State);
            Assert.Equal(PursuitChange.Started, Run(pursuit, 3f, true));
            Assert.Equal(PursuitChange.None, Run(pursuit, 0.8f, false));
            Assert.Equal(Pursuit.Chase, pursuit.State);
            Assert.Equal(PursuitChange.Lost, Run(pursuit, 0.5f, false));
            Assert.Equal(Pursuit.Escaping, pursuit.State);
        }

        [Fact]
        public void EscapesAfterTheWholeTimeOnly()
        {
            var pursuit = new PursuitState();
            Run(pursuit, 10f, true);
            Run(pursuit, 6f, false);
            Assert.InRange(pursuit.Escape, 0.5f, 0.75f);
            Assert.Equal(PursuitChange.Found, Run(pursuit, 0.1f, true));
            Assert.Equal(0f, pursuit.Escape);
            Assert.Equal(PursuitChange.Lost, Run(pursuit, 8f, false));
            Assert.False(pursuit.Free);
            Assert.Equal(PursuitChange.Escaped, Run(pursuit, 1.5f, false));
            Assert.Equal(Pursuit.Searching, pursuit.State);
            Assert.True(pursuit.Free);
        }

        [Fact]
        public void PoliceSearchForAWhileAfterAnEscapeThenGiveUp()
        {
            var pursuit = new PursuitState();
            Run(pursuit, 10f, true);
            Assert.Equal(PursuitChange.Escaped, Run(pursuit, 50f, false));
            Assert.Equal(Pursuit.Searching, pursuit.State);
            Assert.Equal(PursuitChange.GaveUp, Run(pursuit, 12f, false));
            Assert.Equal(Pursuit.Patrol, pursuit.State);
        }

        [Fact]
        public void BeingFoundInTheSearchStartsAnotherChase()
        {
            var pursuit = new PursuitState();
            Run(pursuit, 10f, true);
            Run(pursuit, 20f, false);
            Assert.Equal(PursuitChange.Started, Run(pursuit, Dt, true));
            Assert.Equal(Dt, pursuit.ChaseTime, 3);
            Assert.Equal(PursuitChange.Escaped, Run(pursuit, 50f, false));
            Assert.Equal(Pursuit.Searching, pursuit.State);
        }

        [Fact]
        public void KeepsTheChaseForItsScoreUntilTheNext()
        {
            var pursuit = new PursuitState();
            pursuit.Takedown();
            Run(pursuit, 10f, true);
            pursuit.Takedown();
            pursuit.Takedown();
            Run(pursuit, 10f, false);
            pursuit.Takedown();
            Assert.Equal(2, pursuit.Takedowns);
            Assert.InRange(pursuit.ChaseTime, 10.9f, 11.1f);
            Run(pursuit, Dt, true);
            Assert.Equal(0, pursuit.Takedowns);
            Assert.Equal(Dt, pursuit.ChaseTime, 3);
        }
    }

    public class BustMeterTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static bool Run(BustMeter bust, float seconds, float kmh, float nearest)
        {
            bool busted = false;
            for (int i = 0; i < (int)Math.Round(seconds / 0.1f); i++)
            {
                busted |= bust.Update(0.1f, kmh, nearest, Config);
            }
            return busted;
        }

        [Fact]
        public void FillsWhileCaughtAndEmptiesAfter()
        {
            var bust = new BustMeter();
            Assert.False(Run(bust, 3f, 5f, 8f));
            Assert.Equal(0.75f, bust.Level, 2);
            Assert.False(Run(bust, 1f, 60f, 8f));
            Assert.Equal(0.5f, bust.Level, 2);
            Assert.True(Run(bust, 2.2f, 5f, 8f));
        }

        [Theory]
        [InlineData(20f, 5f)]
        [InlineData(5f, 11f)]
        [InlineData(0f, float.MaxValue)]
        public void NeedsLowSpeedAndPoliceClose(float kmh, float nearest)
        {
            var bust = new BustMeter();
            Assert.False(Run(bust, 20f, kmh, nearest));
            Assert.Equal(0f, bust.Level);
        }
    }

    public class CopConditionTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static bool Run(CopCondition cop, float seconds, float body, float speed, bool roof = false, bool holding = false)
        {
            bool disabled = false;
            for (int i = 0; i < (int)Math.Round(seconds / 0.1f); i++)
            {
                disabled |= cop.Update(0.1f, body, speed, roof, holding, false, Config);
            }
            return disabled;
        }

        [Fact]
        public void LowBodyHealthDisablesOnce()
        {
            var cop = new CopCondition(1000f);
            cop.Contact(false);
            Assert.False(Run(cop, 1f, 410f, 30f));
            Assert.True(Run(cop, 0.1f, 390f, 30f));
            Assert.True(cop.IsTakedown(Config));
            Assert.False(Run(cop, 1f, 0f, 0f));
        }

        [Fact]
        public void CountsOnlySoonAfterThePlayersHit()
        {
            var late = new CopCondition(1000f);
            late.Contact(false);
            Run(late, 11f, 1000f, 30f);
            Assert.True(Run(late, 0.1f, 0f, 30f));
            Assert.False(late.IsTakedown(Config));
            var alone = new CopCondition(1000f);
            Assert.True(Run(alone, 0.1f, 0f, 30f));
            Assert.False(alone.IsTakedown(Config));
        }

        [Theory]
        [InlineData(700f, 300f, false)]
        [InlineData(300f, 700f, true)]
        public void TheLargerPartOfTheDamageDecidesWhatDidIt(float rammed, float shot, bool weapon)
        {
            var cop = new CopCondition(1000f);
            cop.Contact(false);
            Run(cop, 0.1f, 1000f - rammed * 0.9f, 30f);
            cop.Contact(true);
            Run(cop, 0.1f, 1000f - rammed * 0.9f - shot, 30f);
            Assert.Equal(weapon, cop.ByWeapon);
        }

        [Fact]
        public void DamageOfItsOwnIsNobodys()
        {
            var cop = new CopCondition(1000f);
            cop.Contact(false);
            Run(cop, 0.1f, 950f, 30f);
            Run(cop, 0.1f, 300f, 30f);
            Assert.False(cop.ByWeapon);
        }

        [Fact]
        public void AnOfficerShotIsByWeapon()
        {
            var cop = new CopCondition(1000f);
            cop.Contact(false);
            Run(cop, 0.1f, 600f, 30f);
            cop.Contact(true);
            Assert.True(cop.Update(0.1f, 600f, 30f, false, false, true, Config));
            Assert.True(cop.ByWeapon);
        }

        [Fact]
        public void StoppingAfterACrashDisables()
        {
            var cop = new CopCondition(1000f);
            Assert.False(Run(cop, 10f, 1000f, 0f));
            Assert.False(Run(cop, 2.5f, 900f, 0f));
            Assert.True(Run(cop, 1f, 900f, 0f));
        }

        [Fact]
        public void DrivingOnOrHoldingAfterACrashDoesNot()
        {
            var driving = new CopCondition(1000f);
            Run(driving, 1f, 900f, 0f);
            Run(driving, 3f, 900f, 20f);
            Assert.False(Run(driving, 10f, 900f, 0f));
            Assert.False(Run(new CopCondition(1000f), 10f, 900f, 0f, holding: true));
        }

        [Fact]
        public void RoofADeadOfficerAndAHardCrashDisable()
        {
            var broken = new CopCondition(1000f);
            broken.Break();
            Assert.True(Run(broken, 0.1f, 1000f, 30f));
            Assert.True(Run(new CopCondition(1000f), 1.2f, 1000f, 5f, roof: true));
            Assert.True(new CopCondition(1000f).Update(0.1f, 1000f, 20f, false, false, true, Config));
        }
    }

    public class LifeTests
    {
        [Fact]
        public void RunsOutByTheUsualHealth()
        {
            var life = new Life(100f);
            life.Update(0.1f, 60f);
            Assert.Equal(0.4f, life.Left, 3);
            Assert.False(life.IsOut);
            life.Update(0.1f, 900f);
            Assert.True(life.IsOut);
            life.Fill();
            Assert.Equal(1f, life.Left);
        }

        [Fact]
        public void RechargesToHalfAfterAWhile()
        {
            var life = new Life(100f);
            life.Update(0.1f, 80f);
            life.Update(4f, 0f);
            Assert.Equal(0.2f, life.Left, 3);
            for (int i = 0; i < 100; i++)
            {
                life.Update(0.5f, 0f);
            }
            Assert.Equal(0.5f, life.Left, 3);
        }

        [Fact]
        public void DoesNotRechargeWhenOut()
        {
            var life = new Life(100f);
            life.Update(0.1f, 100f);
            life.Update(60f, 0f);
            Assert.True(life.IsOut);
        }
    }

    public class StationListTests
    {
        static string Shipped => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stations.csv");

        [Fact]
        public void ReadsTheShippedFileInAnyCulture() => Culture.Run("pt-BR", () =>
        {
            StationList stations = StationList.Load(Shipped);
            Assert.Equal(32, stations.Count);
            Assert.Equal(new[] { 27, 28, 29, 30, 31 }, Enumerable.Range(0, stations.Count).Where(stations.IsGarage));
            // Mission Row police station.
            Vector3 node = stations.Nearest(new Vector3(399f, -990f, 28f)).Value;
            Assert.Equal(new[] { 260.5f, -1260.5f }, new[] { node.X, node.Y });
            // At a garage's door.
            Assert.True(stations.Nearest(stations.Middle(29)).Value.DistanceTo(stations.Middle(29)) > 100f);
        });

        [Fact]
        public void SkipsBadLinesAndMissingFiles()
        {
            using (var dir = new TempDir())
            {
                Assert.Equal(1, StationList.Load(dir.File("a.csv", "x,y\n1,2,3,4,5,6,gas\n1,2,3,4,5,six,gas\n1,2,3,4,5,6\n\n")).Count);
                StationList none = StationList.Load(dir.File("missing.csv"));
                Assert.Equal(0, none.Count);
                Assert.Null(none.Nearest(Vector3.Zero));
            }
        }
    }

    public class StationVisitTests
    {
        [Fact]
        public void PointsOfADriftAreOneSum()
        {
            var visit = new StationVisit(3);
            Assert.False(visit.Used);
            Assert.Equal(new[] { true, false, false }, new[] { 2667, 1, 2 }.Select(visit.Cash));
            Assert.Equal(2670, visit.Cashed);
            Assert.True(visit.Used);
        }

        [Fact]
        public void AMomentOutOfReachIsTheSameVisit()
        {
            var visit = new StationVisit(3);
            Assert.False(visit.IsOver(2f, -1));
            Assert.False(visit.IsOver(0.1f, 3));
            Assert.False(visit.IsOver(2f, -1));
            Assert.True(visit.IsOver(2f, -1));
        }

        [Fact]
        public void AnotherStationIsAnotherVisit() => Assert.True(new StationVisit(3).IsOver(0.01f, 4));

        [Fact]
        public void SaysEachThingOnceAndKeepsTheLowestSpeed()
        {
            var visit = new StationVisit(3);
            Assert.Equal(new[] { true, false, true }, new[] { "police", "police", "cooldown" }.Select(visit.IsNew));
            visit.Pass(90f);
            visit.Pass(72f);
            visit.Pass(80f);
            Assert.Equal(72f, visit.Slowest);
        }
    }

    public class RepairUnderTests
    {
        [Theory]
        [InlineData("80", 0.8f)]
        [InlineData("0", 0f)]
        [InlineData("-5", 0f)]
        [InlineData("250", 0.995f)]
        public void IsAShareUpToUndamaged(string percent, float share) =>
            Assert.Equal(share, HeatSettings.From("[Stations]\nRepairUnder = " + percent + "\n").RepairUnder, 4);
    }

    public class PoliceRadioTests
    {
        static readonly Vector3 Player = new Vector3(1000f, 500f, 20f), Way = new Vector3(0f, 60f, 0f);

        static PoliceRadio Heard(int seed = 1)
        {
            var radio = new PoliceRadio(new Random(seed));
            radio.Update(0, true, Player, Way, 5f, 60f);
            radio.Update(2000, true, Player, Way, 5f, 60f);
            return radio;
        }

        [Fact]
        public void ReportsLateAndNowAndThen()
        {
            var radio = new PoliceRadio(new Random(1));
            int[] reports = Enumerable.Range(0, 200).Select(i => i * 100).Where(t => radio.Update(t, true, Player, Way, 5f, 60f)).ToArray();
            Assert.Equal(new[] { 1500, 6500, 11500, 16500 }, reports);
        }

        [Fact]
        public void NothingNewWithNoOneSeeingThePlayer()
        {
            PoliceRadio radio = Heard();
            Assert.False(radio.Update(60000, false, Player * 2f, Way, 5f, 60f));
            Assert.Equal(Player, radio.Seen);
            radio.Clear();
            Assert.False(radio.Heard);
            Assert.False(radio.Update(60000, true, Player, Way, 5f, 60f));
        }

        [Fact]
        public void PlacesAreOffByUpToTheError()
        {
            for (int seed = 1; seed < 30; seed++)
            {
                PoliceRadio radio = Heard(seed);
                Assert.True(radio.Heard);
                Assert.InRange(radio.Place.DistanceTo(Player), 17.9f, 60.1f);
                Assert.True(radio.PlaceFor(3).DistanceTo(radio.PlaceFor(4)) > 20f);
            }
        }
    }

    public class SearchAreaTests
    {
        static readonly Vector3 Lost = new Vector3(200f, -300f, 30f);

        [Fact]
        public void StartsWhereThePlayerWasHeaded()
        {
            var area = new SearchArea(new Random(1));
            area.Begin(0, Lost, new Vector3(20f, 0f, 0f));
            Assert.Equal(Lost + new Vector3(80f, 0f, 0f), area.Middle);
            area.Begin(0, Lost, new Vector3(0f, 90f, 0f));
            Assert.Equal(200f, area.Middle.DistanceTo(Lost), 1);
        }

        [Fact]
        public void KnowsRoughlyWhereThePlayerIsAndNotExactly()
        {
            var area = new SearchArea(new Random(3));
            area.Begin(0, Lost, Vector3.Zero);
            Vector3 player = Lost;
            float before = area.Radius;
            for (int t = 0; t <= 60000; t += 100)
            {
                player += new Vector3(1.5f, 0f, 0f);
                area.Update(t, 0.1f, player);
                if (t > 0 && t % 9000 == 0)
                {
                    Assert.InRange(area.Middle.DistanceTo(player), area.Radius * 0.29f, area.Radius * 0.81f);
                }
            }
            Assert.InRange(area.Radius, before * 2f, 400f);
        }

        [Fact]
        public void PoliceSpreadOutInTheArea()
        {
            for (int seed = 1; seed < 20; seed++)
            {
                var area = new SearchArea(new Random(seed));
                area.Begin(0, Lost, Vector3.Zero);
                area.Update(1000, 30f, Lost);
                var places = new System.Collections.Generic.List<Vector3>();
                for (int cop = 0; cop < 5; cop++)
                {
                    places.Add(area.Pick(places));
                }
                Assert.All(places, p => Assert.True(p.DistanceTo2D(area.Middle) <= area.Radius + 0.1f));
                Assert.True(places.SelectMany((p, i) => places.Skip(i + 1).Select(o => o.DistanceTo2D(p))).Min() > area.Radius * 0.25f);
            }
        }

        [Fact]
        public void DoesNotSearchTheSamePlaceAgain()
        {
            var area = new SearchArea(new Random(7));
            area.Begin(0, Lost, Vector3.Zero);
            Vector3 first = area.Pick(Array.Empty<Vector3>());
            area.Done(first);
            Assert.True(area.Pick(Array.Empty<Vector3>()).DistanceTo2D(first) > 60f);
        }
    }

    public class CopSightTests
    {
        static readonly Vector3 North = new Vector3(0f, 1f, 0f);

        // Range 100 m to the front, 40 to the sides, half more in a chase, and 12 all around.
        [Theory]
        [InlineData(0f, 95f, false, true)]
        [InlineData(0f, 120f, false, false)]
        [InlineData(0f, 140f, true, true)]
        [InlineData(0f, 160f, true, false)]
        [InlineData(35f, 0f, false, true)]
        [InlineData(60f, 0f, false, false)]
        [InlineData(55f, 0f, true, true)]
        [InlineData(0f, -8f, false, true)]
        [InlineData(0f, -14f, false, false)]
        [InlineData(0f, -30f, true, false)]
        [InlineData(10f, -40f, true, false)]
        [InlineData(0f, -8f, true, true)]
        public void SeesTheFrontMostAndOnlyNearBehind(float x, float y, bool chasing, bool sees) =>
            Assert.Equal(sees, CopSight.Reaches(Vector3.Zero, North, new Vector3(x, y, 0f), 100f, 12f, chasing));
    }

    public class HeliShiftTests
    {
        const float Dt = 0.1f, Time = 60f, Every = 120f;

        static void Run(HeliShift heli, float seconds, bool chase, bool looking = true, float delay = 0f)
        {
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
            {
                heli.Update(Dt, chase, looking, Time, Every, delay);
            }
        }

        [Fact]
        public void ComesAWhileIntoAChaseForALimitedTime()
        {
            var heli = new HeliShift();
            Run(heli, 100f, false);
            Assert.False(heli.On);
            Run(heli, 14f, true);
            Assert.False(heli.On);
            Run(heli, 2f, true);
            Assert.True(heli.On);
            Assert.InRange(heli.Left, 58f, 60f);
            Run(heli, 58f, true);
            Assert.True(heli.On);
            Run(heli, 2f, true);
            Assert.False(heli.On);
        }

        [Fact]
        public void ComesBackOnlyAfterARest()
        {
            var heli = new HeliShift();
            Run(heli, 76f, true);
            Run(heli, 118f, true);
            Assert.False(heli.On);
            Run(heli, 4f, true);
            Assert.True(heli.On);
        }

        [Fact]
        public void SearchesAfterAChaseAndLeavesWithThePolice()
        {
            var heli = new HeliShift();
            Run(heli, 20f, true);
            Run(heli, 20f, false);
            Assert.True(heli.On);
            Run(heli, 1f, false, false);
            Assert.False(heli.On);
            heli.Reset();
            Run(heli, 16f, true);
            Assert.True(heli.On);
        }

        [Fact]
        public void ComesAWhileAfterItsCalled()
        {
            var heli = new HeliShift();
            Run(heli, 16f, true, delay: 10f);
            Assert.True(heli.Coming && !heli.On);
            // It comes with the player out of sight, too.
            Run(heli, 8f, false, delay: 10f);
            Assert.True(heli.Coming && !heli.On);
            Run(heli, 2f, false, delay: 10f);
            Assert.True(heli.On && !heli.Coming);
        }

        [Fact]
        public void IsCalledOffWithThePolice()
        {
            var heli = new HeliShift();
            Run(heli, 16f, true, delay: 10f);
            Run(heli, 1f, false, false, 10f);
            Assert.False(heli.Coming || heli.On);
            // Called again a while into the next chase.
            Run(heli, 14f, true, delay: 10f);
            Assert.False(heli.Coming);
            Run(heli, 2f, true, delay: 10f);
            Assert.True(heli.Coming);
        }
    }

    public class BackupPlanTests
    {
        static readonly Vector3 North = new Vector3(0f, 1f, 0f);

        [Fact]
        public void MeetsFastPlayersFartherAhead()
        {
            Assert.InRange(BackupPlan.MeetAhead(60f, 0.0), 500f, 700f);
            Assert.InRange(BackupPlan.MeetAhead(60f, 1.0), 900f, 1050f);
            Assert.True(BackupPlan.MeetAhead(30f, 0.5) < BackupPlan.MeetAhead(60f, 0.5));
            Assert.Equal(BackupPlan.MeetAhead(65f, 0.5), BackupPlan.MeetAhead(120f, 0.5));
        }

        [Theory]
        [InlineData(30f)]
        [InlineData(45f)]
        [InlineData(65f)]
        public void WaysAreShortEnoughToGetThereAboutInTime(float speed)
        {
            float ahead = BackupPlan.MeetAhead(speed, 0.6), way = BackupPlan.MostTravel(ahead, speed);
            Assert.InRange(way, 250f, 700f);
            // At 24 m/s, no more than 8 s behind the player.
            Assert.True(way / 24f < ahead / speed + 8f);
        }

        [Fact]
        public void TellsPlacesBesideAndAhead()
        {
            Assert.True(BackupPlan.IsBeside(new Vector3(-90f, 400f, 0f), Vector3.Zero, North));
            Assert.False(BackupPlan.IsBeside(new Vector3(20f, 400f, 0f), Vector3.Zero, North));
            Assert.True(BackupPlan.IsAhead(new Vector3(50f, 300f, 0f), Vector3.Zero, North, 200f));
            Assert.False(BackupPlan.IsAhead(new Vector3(50f, 100f, 0f), Vector3.Zero, North, 200f));
        }
    }

    public class RoadblockTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static readonly CarSize Truck = new CarSize(8f, 2.9f), Van = new CarSize(6.3f, 2.4f);

        /// <summary>Roads and places where laps drove, all widths a roadblock can be on.</summary>
        static IEnumerable<((float Left, float Right) Road, (float From, float To) Driven, CarSize Front, BlockLayout Block)> Layouts()
        {
            for (int seed = 0; seed < 600; seed++)
            {
                var random = new Random(seed);
                float wide = RoadblockPlan.LeastWide + (RoadblockPlan.MostWide - RoadblockPlan.LeastWide) * (float)random.NextDouble(), left = -wide * (0.3f + 0.4f * (float)random.NextDouble());
                float from = left + wide * (0.3f + 0.2f * (float)random.NextDouble());
                (float, float) road = (left, left + wide), driven = (from, from + wide * 0.2f);
                CarSize front = new[] { RoadblockPlan.Usual, Van, Truck }[seed % 3];
                yield return (road, driven, front, RoadblockPlan.Make(road, driven, Config.RoadblockGap, random, front, RoadblockPlan.Usual));
            }
        }

        [Fact]
        public void CarsStandOnBothSidesOfAGapWhereLapsDrove()
        {
            var sides = new HashSet<int>();
            foreach (((float left, float right), (float from, float to), CarSize front, BlockLayout block) in Layouts())
            {
                if (block == null)
                {
                    Assert.NotEqual(RoadblockPlan.Usual.Length, front.Length);
                    continue;
                }
                string where = $"{front.Length} m cars, road {left} to {right}, gap {block.GapLeft} to {block.GapRight}";
                Assert.True(block.Gap >= Config.RoadblockGap - 0.01f && block.Gap <= Config.RoadblockGap + 1.51f, where);
                Assert.InRange((block.GapLeft + block.GapRight) / 2f, from - 3.01f, to + 3.01f);
                foreach ((List<BlockPart> row, CarSize size) in new[] { (block.Front, front), (block.Back, RoadblockPlan.Usual) })
                {
                    Assert.Contains(row, c => c.Side < block.GapLeft);
                    Assert.Contains(row, c => c.Side > block.GapRight);
                    foreach (BlockPart car in row)
                    {
                        float half = RoadblockPlan.WidthAt(car.Turn, size) / 2f;
                        Assert.True(car.Side + half <= block.GapLeft + 0.01f || car.Side - half >= block.GapRight - 0.01f, "a car in the gap, " + where);
                        Assert.True(car.Side - half >= left - 0.01f && car.Side + half <= right + 0.01f, "a car off the road, " + where);
                    }
                }
                Assert.All(block.Cones.Concat(block.Barriers), c => Assert.True((c.Side < block.GapLeft || c.Side > block.GapRight) && c.Past < 0f, where));
                sides.Add(block.GapSide);
            }
            Assert.Equal(3, sides.Count);
        }

        [Fact]
        public void TheWholeRoadIsClosedAsideFromTheGap()
        {
            // Of a car.
            const float Wide = 1.8f, Step = 0.1f;
            int closed = 0, all = 0;
            foreach (((float left, float right), _, CarSize front, BlockLayout block) in Layouts().Where(l => l.Block != null))
            {
                bool open = false;
                for (float x = left; x + Wide <= right; x += Step)
                {
                    bool inGap = x + Wide > block.GapLeft && x < block.GapRight;
                    open |= !inGap && !block.Front.Any(c => Math.Abs(c.Side - (x + Wide / 2f)) < (RoadblockPlan.WidthAt(c.Turn, front) + Wide) / 2f);
                }
                Assert.True(!open || block.Open > 0f, $"open, {front.Length} m cars, road {left} to {right}, gap {block.GapLeft} to {block.GapRight}");
                closed += open ? 0 : 1;
                all++;
            }
            Assert.True(closed > all * 0.9f, $"{closed} of {all}");
        }

        [Fact]
        public void ConesLeadToTheGap()
        {
            BlockLayout block = RoadblockPlan.Make((-11f, 11f), (-1f, 1f), Config.RoadblockGap, new Random(1), RoadblockPlan.Usual, RoadblockPlan.Usual);
            List<BlockPart> left = block.Cones.Where(c => c.Side < block.GapLeft).OrderBy(c => c.Past).ToList();
            Assert.Equal(6, left.Count);
            Assert.True(left.Zip(left.Skip(1), (far, near) => far.Side < near.Side).All(closer => closer));
            Assert.Equal(12, block.Cones.Count);
            Assert.Equal(block.Front.Count, block.Barriers.Count);
        }

        static RoadNode Node(float along, float side = 0f, int lanes = 3, float height = 0f, bool highway = true) =>
            new RoadNode(new Vector3(side, along, height), new Vector3(0f, 1f, 0f), highway ? RoadNode.HighwayFlag : 0).With(Lanes.OneWay(lanes));

        /// <summary>On a road recorded 3 m to the right of the node, by a lap at 1 m and the computed line.</summary>
        static RoadNode Recorded(float along, float left, float right)
        {
            var course = new Course
            {
                Step = 5f, Names = new[] { "FXX", "computed" }, Grips = new[] { 20f, 0f }, Points = new[] { new Vector3(3f, along, 0f) }, Ways = new[] { new Vector3(0f, 1f, 0f) },
                Left = new[] { left }, Right = new[] { right }, TwoWay = new[] { false }, Side = new[] { new[] { 1f }, new[] { 5f } }, Speed = new[] { new float[1], new float[1] }, Slide = new[] { new float[1], new float[1] },
            };
            return Node(along, lanes: 2).On(course, 0);
        }

        [Fact]
        public void KnowsTheEdgesFromLapsOrLanes()
        {
            Assert.Equal((-7f, 14f), RoadblockPlan.EdgesAt(Recorded(0f, -10f, 11f)));
            Assert.Equal((4f, 4f), RoadblockPlan.DrivenAt(Recorded(0f, -10f, 11f)));
            (float left, float right) = RoadblockPlan.EdgesAt(Node(0f, lanes: 2)).Value;
            Assert.Equal(new[] { -7.4f, 7.4f }, new[] { left, right });
            Assert.Null(RoadblockPlan.EdgesAt(Node(0f, lanes: 1)));
            Assert.Null(RoadblockPlan.EdgesAt(Node(0f).With(Lanes.Two(3, 2f))));
        }

        [Fact]
        public void ComesWhereThePlayerSeesItInTime()
        {
            Assert.Equal(550f, RoadblockPlan.Find(d => Node(d), 550f, 1050f));
            // On an easy bend, and past a corner at 500 m, and a hill that ends at 600 m.
            Assert.Equal(550f, RoadblockPlan.Find(d => Node(d, d * d / 3000f), 550f, 1050f));
            Assert.InRange(RoadblockPlan.Find(d => Node(d, Math.Abs(500f - d)), 550f, 1050f).Value, 600f, 675f);
            Assert.InRange(RoadblockPlan.Find(d => Node(d, height: d > 300f && d < 600f ? (float)Math.Sin((d - 300f) / 300f * Math.PI) * 25f : 0f), 550f, 1050f).Value, 625f, 800f);
        }

        [Fact]
        public void NeedsARoadOfTheSameWidth()
        {
            Assert.Null(RoadblockPlan.Find(d => Node(d, lanes: 1), 550f, 1050f));
            Assert.Null(RoadblockPlan.Find(d => Node(d, highway: false), 550f, 1050f));
            Assert.Null(RoadblockPlan.Find(d => d > 500f ? (RoadNode?)null : Node(d), 550f, 1050f));
            Assert.Null(RoadblockPlan.Find(d => Recorded(d, -6f, 6f), 550f, 1050f));
            Assert.Null(RoadblockPlan.Find(d => Recorded(d, -20f, 20f), 550f, 1050f));
            // Not where a lane ends, or an exit does, at 660 m.
            Assert.Equal(700f, RoadblockPlan.Find(d => Node(d, lanes: d < 660f ? 4 : 3), 650f, 1050f));
            Assert.Equal(700f, RoadblockPlan.Find(d => Recorded(d, -9f, d < 660f ? 17f : 9f), 650f, 1050f));
        }

        [Fact]
        public void OneAtATimeWithTimeBetween()
        {
            var timer = new RoadblockTimer();
            bool Due(float seconds, bool chase) => Enumerable.Range(0, (int)(seconds * 10f)).Select(i => timer.IsDue(0.1f, chase)).Last();
            Assert.False(Due(100f, false));
            Assert.False(Due(7f, true));
            Assert.True(Due(2f, true));
            timer.Done(60f);
            Assert.False(Due(59f, true));
            Assert.True(Due(2f, true));
            timer.Reset();
            Assert.False(Due(7f, true));
        }

        [Fact]
        public void CarsAcrossTheRoadTakeUpMoreOfIt()
        {
            Vector3 north = new Vector3(0f, 1f, 0f), east = new Vector3(1f, 0f, 0f);
            Assert.Equal((1f, 2.5f), Obstacle.Turned(1f, 2.5f, north, north));
            Assert.Equal((2.5f, 1f), Obstacle.Turned(1f, 2.5f, -east, north));
            (float width, _) = Obstacle.Turned(1f, 2.5f, Flatland.Flat(north + east), north);
            Assert.Equal(2.475f, width, 2);
        }
    }

    public class RoadPatrolsTests
    {
        const float Speed = 70f, Dt = 0.1f;

        /// <summary>Where they're put along the player's way, m, over a drive of length, m; the last race's goal is at its end.</summary>
        static List<float> Drive(RoadPatrols patrols, float length, bool race, float every = 1e6f)
        {
            var at = new List<float>();
            for (float driven = 0f; driven < length; driven += Speed * Dt)
            {
                patrols.Drive(Speed * Dt);
                if (patrols.Due(Speed, race ? length - driven : (float?)null) is float ahead)
                {
                    Assert.True(ahead >= 550f);
                    at.Add(driven + ahead);
                    patrols.Rest(every, ahead);
                }
            }
            return at;
        }

        [Fact]
        public void AreAroundTheMiddleOfARace()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var patrols = new RoadPatrols(new Random(seed));
                patrols.StartRace(5000f);
                Assert.InRange(Assert.Single(Drive(patrols, 5000f, true)), 1990f, 3010f);
            }
        }

        [Fact]
        public void ComeEveryFewKmWithNoRace()
        {
            var patrols = new RoadPatrols(new Random(3));
            patrols.Rest(3000f);
            List<float> at = Drive(patrols, 60000f, false, 3000f);
            Assert.InRange(at.Count, 20, 40);
            Assert.All(at.Zip(at.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 1400f, 3100f));
        }

        [Fact]
        public void AreNotPutByTheGoal()
        {
            var patrols = new RoadPatrols(new Random(3));
            patrols.StartRace(5000f);
            // A chase went on past the middle: they're next, as soon as there's room.
            patrols.Drive(4000f);
            Assert.Equal(550f, patrols.Due(Speed, 2000f));
            Assert.Null(patrols.Due(Speed, 1200f));
            Assert.Equal(630f, patrols.Due(90f, null));
        }
    }

    public class BackupWavesTests
    {
        /// <summary>Times cars came at, s, with most police and one lost every lost s; a car comes a second.</summary>
        static System.Collections.Generic.List<(float At, bool First)> Run(int most, int start, float lost, float seconds, int seed = 1, Func<float, bool> chase = null)
        {
            var waves = new BackupWaves(new Random(seed));
            var came = new System.Collections.Generic.List<(float, bool)>();
            int police = start;
            float nextCar = 0f, nextLost = lost;
            for (float t = 0f; t < seconds; t += 0.1f)
            {
                waves.Update(0.1f, chase == null || chase(t), police, most, 35f, 55f);
                if (t >= nextLost)
                {
                    nextLost += lost;
                    police = Math.Max(0, police - 1);
                }
                if (waves.Left > 0 && t >= nextCar)
                {
                    nextCar = t + 1f;
                    came.Add((t, waves.Came(35f, 55f)));
                    police++;
                }
            }
            return came;
        }

        [Fact]
        public void ComeTogetherWithQuietBetween()
        {
            for (int seed = 1; seed < 20; seed++)
            {
                var came = Run(8, 3, 8f, 300f, seed);
                float[] waves = came.Where(c => c.First).Select(c => c.At).ToArray();
                Assert.InRange(waves[0], 9.5f, 11f);
                Assert.InRange(waves.Length, 5, 8);
                Assert.All(waves.Zip(waves.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 35f, 66f));
                // The first fills up to the Heat level's number.
                Assert.InRange(came.Count(c => c.At < 25f), 5, 7);
                Assert.DoesNotContain(came, c => waves.All(w => c.At < w - 0.05f || c.At > w + 12f));
            }
        }

        [Fact]
        public void OneMissingIsNoWaveUnlessThereAreFew()
        {
            Assert.Empty(Run(6, 5, 1000f, 200f));
            Assert.Single(Run(3, 2, 1000f, 200f));
            Assert.Empty(Run(6, 6, 1000f, 200f));
        }

        [Fact]
        public void StartOverWithEachChase()
        {
            var came = Run(5, 1, 10f, 200f, chase: t => t < 60f || t > 100f);
            Assert.DoesNotContain(came, c => c.At > 60f && c.At < 109f);
            Assert.Contains(came, c => c.First && c.At > 109f && c.At < 112f);
        }

        [Fact]
        public void CarsWithNoPlaceDontKeepAWaveOpen()
        {
            var waves = new BackupWaves(new Random(1));
            for (float t = 0f; t < 12f; t += 0.1f)
            {
                waves.Update(0.1f, true, 2, 6, 35f, 55f);
            }
            Assert.Equal(4, waves.Left);
            for (float t = 0f; t < 26f; t += 0.1f)
            {
                waves.Update(0.1f, true, 2, 6, 35f, 55f);
            }
            Assert.Equal(0, waves.Left);
        }
    }

    public class HeliFlightTests
    {
        const float Dt = 1f / 60f, Top = 350f / 3.6f;

        /// <summary>After a player who drives by drive, s to m/s, from 400 m behind: time to catch up, s; gap at the end, and most of it from then on, m; and highest speed, m/s.</summary>
        static (float Time, float Gap, float Most, float Fastest) Follow(float seconds, Func<float, Vector3> drive)
        {
            Vector3 player = Vector3.Zero, heli = new Vector3(0f, -400f, 90f), velocity = drive(0f);
            float caught = -1f, fastest = 0f, gap = 0f, most = 0f;
            for (float t = 0f; t < seconds; t += Dt)
            {
                Vector3 way = drive(t);
                player += way * Dt;
                velocity = HeliFlight.Next(velocity, player + new Vector3(0f, 0f, 45f) - heli, way, Top, Dt);
                heli += velocity * Dt;
                fastest = Math.Max(fastest, Flatland.Flatten(velocity).Length());
                gap = Flatland.Flatten(player - heli).Length();
                caught = caught < 0f && gap < 100f ? t : caught;
                most = caught < 0f ? 0f : Math.Max(most, gap);
            }
            return (caught, gap, most, fastest);
        }

        [Theory]
        [InlineData(0f, 12f)]
        [InlineData(240f, 12f)]
        [InlineData(300f, 25f)]
        public void CatchesUpWithAFastPlayer(float kmh, float within)
        {
            (float time, float gap, _, float fastest) = Follow(40f, t => new Vector3(0f, kmh / 3.6f, 0f));
            Assert.InRange(time, 1f, within);
            Assert.True(gap < 15f, $"{gap} m behind");
            Assert.True(fastest <= Top + 0.1f);
        }

        [Fact]
        public void KeepsThePlayerInViewThroughTurnsAndStops()
        {
            // Turns by 90 deg at once every 6 s, at 200 km/h.
            (float time, _, float turning, _) = Follow(80f, t => (int)(t / 6f) % 2 == 0 ? new Vector3(0f, 55f, 0f) : new Vector3(55f, 0f, 0f));
            Assert.True(time > 0f && turning < HeatSettings.From("").HeliView * 0.8f, $"{turning} m away in turns");
            (_, float stopped, _, _) = Follow(40f, t => t < 25f ? new Vector3(0f, 70f, 0f) : Vector3.Zero);
            Assert.True(stopped < 10f, $"{stopped} m from a stopped player");
        }

        [Fact]
        public void ClimbsAndSinksGently()
        {
            Vector3 up = Vector3.Zero, down = Vector3.Zero;
            for (int i = 0; i < 180; i++)
            {
                up = HeliFlight.Next(up, new Vector3(0f, 0f, 200f), Vector3.Zero, Top, Dt);
                down = HeliFlight.Next(down, new Vector3(0f, 0f, -200f), Vector3.Zero, Top, Dt);
            }
            Assert.Equal(new[] { 22f, -12f }, new[] { up.Z, down.Z });
        }
    }

    public class SpinOutsTests
    {
        static int Count(float times, float heavy, float grip)
        {
            var spins = new SpinOuts(new Random(5), times, heavy);
            return Enumerable.Range(0, 1000000).Count(i => spins.Update(2f, grip));
        }

        [Fact]
        public void HappenInHardCurvesAtTheRate()
        {
            // 2000 km.
            Assert.InRange(Count(0.6f, 0f, 0.8f), 100, 140);
            Assert.InRange(Count(0.6f, 1f, 0.8f), 210, 270);
            Assert.Equal(0, Count(0.6f, 1f, 0.3f));
            Assert.Equal(0, Count(0f, 1f, 1f));
        }
    }

    public class RoofTimerTests
    {
        static int Flips(float seconds, float up, float speed, float after = 1.5f)
        {
            var roof = new RoofTimer();
            int flips = 0;
            for (int i = 0; i < (int)Math.Round(seconds / 0.1f); i++)
            {
                flips += roof.Update(0.1f, up, speed, after) ? 1 : 0;
            }
            return flips;
        }

        [Theory]
        [InlineData(-1f, 0f, 1)]
        [InlineData(0.1f, 0f, 1)]
        [InlineData(0.9f, 0f, 0)]
        [InlineData(-1f, 20f, 0)]
        public void FlipsACarAtRestOnItsRoofOrSide(float up, float speed, int flips) => Assert.Equal(flips, Flips(2f, up, speed));

        [Fact]
        public void TriesAgainAndCanBeOff()
        {
            Assert.Equal(0, Flips(1f, -1f, 0f));
            Assert.Equal(2, Flips(3.5f, -1f, 0f));
            Assert.Equal(0, Flips(60f, -1f, 0f, 0f));
        }
    }

    public class CleanupTests
    {
        [Fact]
        public void RunsEveryStepAfterOneFails()
        {
            string done = "";
            int failed = 0;
            Cleanup.Run(e => failed++, () => done += "a", () => throw new InvalidOperationException(), () => done += "b", () => throw new InvalidOperationException(), () => done += "c");
            Assert.Equal("abc", done);
            Assert.Equal(2, failed);
        }
    }

    public class HitDamageTests
    {
        static float Factor(float playerKmh, float playerClosing, float copClosing) => HitDamage.Factor(3f, 0.25f, playerKmh, playerClosing, copClosing);

        /// <summary>Top speeds of a fast add-on car, the slowest one with full health, a supercar, a sports car, and slow cars.</summary>
        [Theory]
        [InlineData(331f, 1f)]
        [InlineData(285f, 1f)]
        [InlineData(205f, 0.822f)]
        [InlineData(195f, 0.8f)]
        [InlineData(150f, 0.7f)]
        [InlineData(105f, 0.6f)]
        [InlineData(40f, 0.6f)]
        public void PoliceHaveLessHealthAgainstSlowerCars(float topKmh, float health)
        {
            Assert.Equal(health, HitDamage.Health(topKmh / 3.6f, 0.8f), 3);
            Assert.Equal(1f, HitDamage.Health(topKmh / 3.6f, 1f), 3);
            Assert.InRange(HitDamage.Health(topKmh / 3.6f, 0.5f), 0.25f, 1f);
        }

        [Fact]
        public void PoliceRammingAStoppedPlayerTakeLittle() => Assert.Equal(0.75f, Factor(0f, 0f, 30f), 3);

        [Theory]
        [InlineData(150f, 40f, 0f)]
        [InlineData(20f, 5f, -10f)]
        [InlineData(0f, 0f, 0f)]
        public void PlayersOwnHitsDoAllTheDamage(float playerKmh, float playerClosing, float copClosing) =>
            Assert.Equal(3f, Factor(playerKmh, playerClosing, copClosing), 3);

        [Fact]
        public void AFastPlayerDoesAllTheDamageEitherWay() => Assert.Equal(3f, Factor(120f, 10f, 40f), 3);

        [Fact]
        public void PlayersHardHitsKnockPoliceOffTheirLine()
        {
            Assert.Equal(0f, HitDamage.Knock(2f, 0f));
            Assert.Equal(0f, HitDamage.Knock(6f, 9f));
            Assert.True(HitDamage.Knock(15f, 0f) > HitDamage.Knock(5f, 0f) && HitDamage.Knock(5f, 0f) > 0.4f);
        }

        [Fact]
        public void RisesWithThePlayersPart()
        {
            Assert.InRange(Factor(20f, 5f, 15f), 0.76f, 2.9f);
            Assert.True(Factor(20f, 5f, 15f) < Factor(20f, 5f, 5f));
            Assert.True(Factor(40f, 5f, 15f) < Factor(70f, 5f, 15f));
        }
    }

    public class ChaseOrderTests
    {
        /// <summary>A chase on the freeway, with the police car behind the player, in sight of them.</summary>
        static ChaseView Behind() => new ChaseView
        {
            Chase = true, InCar = true, OnRoad = true, PlayerOnRoad = true, Sees = true, Knows = true, PlayerSeen = true, RadioHeard = true, Distance = 60f, MostAttackers = 1,
        };

        /// <summary>The same, with the police car in front of the player and no sight of them.</summary>
        static ChaseView InFront(float distance)
        {
            ChaseView view = Behind();
            view.InFront = true;
            view.Sees = view.Knows = false;
            view.Distance = distance;
            return view;
        }

        [Fact]
        public void ChasesThePlayerItKnowsOf()
        {
            ChaseOrder order = ChaseOrder.From(Behind());
            Assert.True(order.Chases && order.Knows && order.CanAttack);
            Assert.False(order.Told || order.Waits || order.CatchesUp);
        }

        [Fact]
        public void OnlySomeAttackAtOnce()
        {
            ChaseView view = Behind();
            view.Attackers = 1;
            Assert.False(ChaseOrder.From(view).CanAttack);
            view.Attacking = true;
            Assert.True(ChaseOrder.From(view).CanAttack);
        }

        [Fact]
        public void CatchesUpByRadioOnTheFreewayWithNoAttack()
        {
            ChaseView view = Behind();
            view.Sees = view.Knows = false;
            ChaseOrder order = ChaseOrder.From(view);
            Assert.True(order.Chases && order.CatchesUp);
            Assert.False(order.Knows || order.CanAttack);
            view.PlayerOnRoad = false;
            Assert.False(ChaseOrder.From(view).Chases);
            view.PlayerOnRoad = true;
            view.RadioHeard = false;
            Assert.False(ChaseOrder.From(view).Chases);
        }

        [Fact]
        public void WaitsInFrontUntilThePlayerIsCloseAndSeen()
        {
            ChaseOrder far = ChaseOrder.From(InFront(200f)), close = ChaseOrder.From(InFront(100f));
            Assert.True(far.Waits);
            Assert.False(far.Told || far.Chases);
            Assert.True(close.Told && close.Chases && close.CanAttack);
            Assert.False(close.Waits);
            ChaseView unseen = InFront(100f);
            unseen.PlayerSeen = false;
            Assert.True(ChaseOrder.From(unseen).Waits);
        }

        [Fact]
        public void GoesOnToAPlaceAheadThePlayerIsStillComingTo()
        {
            ChaseView view = Behind();
            view.Sees = false;
            view.Ahead = view.Coming = true;
            view.Distance = 300f;
            Assert.False(ChaseOrder.From(view).Chases);
            view.Sees = true;
            Assert.True(ChaseOrder.From(view).Chases);
        }

        [Fact]
        public void EndsAnAttackInItsBlindSpot()
        {
            ChaseView view = InFront(100f);
            view.PlayerSeen = false;
            view.Attacking = true;
            ChaseOrder order = ChaseOrder.From(view);
            Assert.True(order.Chases && order.CanAttack);
            Assert.False(order.Waits);
        }

        [Fact]
        public void GoesAfterItsRivalInAChaseOnly()
        {
            var view = new ChaseView { Chase = true, HasPrey = true };
            ChaseOrder order = ChaseOrder.From(view);
            Assert.True(order.Chases && order.CanAttack);
            Assert.False(order.Knows);
            view.Chase = false;
            Assert.False(ChaseOrder.From(view).Chases);
        }

        [Fact]
        public void APlayerOnFootIsNotChasedByCar()
        {
            ChaseView view = Behind();
            view.InCar = false;
            ChaseOrder order = ChaseOrder.From(view);
            Assert.True(order.Knows);
            Assert.False(order.Chases);
        }

        [Fact]
        public void NoOneChasesWithNoChaseOn()
        {
            ChaseView view = Behind();
            view.Chase = false;
            ChaseOrder order = ChaseOrder.From(view);
            Assert.False(order.Chases || order.Knows || order.CanAttack || order.Waits || order.Told);
        }
    }

    public class ChaseCallsTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        /// <summary>A chase with nothing to say.</summary>
        static CallView Quiet() => new CallView { Chase = true, Car = 1f, Nearest = 200f };

        static List<CopLine> Next(ChaseCalls calls, CallView view, float dt = 0.1f) => calls.Update(dt, view, Config);

        [Fact]
        public void SaysNothingWithNoReason() => Assert.Empty(Next(new ChaseCalls(), Quiet()));

        [Fact]
        public void SaysOnceThatTheHelicopterSeesThePlayer()
        {
            var calls = new ChaseCalls();
            CallView view = Quiet();
            view.Helicopter = view.HelicopterSees = true;
            Assert.Equal(new[] { CopLine.HelicopterThere }, Next(calls, view));
            Assert.Empty(Next(calls, view));
            Next(calls, Quiet());
            Assert.Equal(new[] { CopLine.HelicopterThere }, Next(calls, view));
        }

        [Fact]
        public void CallsOutAnArrestAndItsFailure()
        {
            var calls = new ChaseCalls();
            CallView view = Quiet();
            view.Bust = 0.05f;
            Assert.Empty(Next(calls, view));
            view.Bust = 0.2f;
            Assert.Equal(new[] { CopLine.Busting }, Next(calls, view));
            view.Bust = 0.05f;
            Assert.Empty(Next(calls, view));
            view.Bust = 0f;
            Assert.Equal(new[] { CopLine.BustFailed }, Next(calls, view));
        }

        [Fact]
        public void ALostRunHasNoFailedArrest()
        {
            var calls = new ChaseCalls();
            CallView view = Quiet();
            view.Bust = 1f;
            Next(calls, view);
            calls.Lose();
            Assert.Empty(Next(calls, Quiet()));
        }

        [Fact]
        public void CallsOutALongJumpWhenItLands()
        {
            var calls = new ChaseCalls();
            CallView view = Quiet();
            view.InAir = true;
            Next(calls, view, 1f);
            Assert.Empty(Next(calls, Quiet()));
            Next(calls, view, 1.3f);
            Assert.Equal(new[] { CopLine.Landed }, Next(calls, Quiet()));
        }

        [Fact]
        public void CallsOutALowCarAndARaceOnce()
        {
            var calls = new ChaseCalls();
            CallView view = Quiet();
            view.Car = 0.2f;
            view.Race = view.PlayerSeen = true;
            Assert.Equal(new[] { CopLine.CarLow, CopLine.Race }, Next(calls, view));
            Assert.Empty(Next(calls, view));
        }

        [Fact]
        public void CallsOutAttacks()
        {
            CallView view = Quiet();
            foreach ((CopMove move, CopLine line) in new[] { (CopMove.Pit, CopLine.Pit), (CopMove.Block, CopLine.Block), (CopMove.Swipe, CopLine.Swipe), (CopMove.Ram, CopLine.Ram) })
            {
                view.Attack = move;
                Assert.Equal(new[] { line }, Next(new ChaseCalls(), view));
            }
        }

        [Fact]
        public void OrdersToStopFromCloseAndAsksForStatusLater()
        {
            CallView view = Quiet();
            view.PlayerSeen = true;
            view.Nearest = 50f;
            view.ChaseTime = Config.VoiceStatus + 1f;
            Assert.Equal(new[] { CopLine.Order, CopLine.Status }, Next(new ChaseCalls(), view));
            Assert.Empty(new ChaseCalls().Update(0.1f, view, HeatSettings.From("[Voices]\nOrders = 0\nStatus = 0\n")));
        }

        [Fact]
        public void NothingIsSaidOnPatrol()
        {
            var view = new CallView { Contact = true, Rammed = true, Attack = CopMove.Ram, PlayerSeen = true, Race = true, Car = 0.1f };
            Assert.Empty(Next(new ChaseCalls(), view));
        }

        [Fact]
        public void TellsTheFirstChaseFromLaterOnes()
        {
            var calls = new ChaseCalls();
            Assert.Equal(new CopLine?[] { CopLine.Chase, CopLine.Lost, CopLine.Found, null, CopLine.GaveUp, CopLine.ChaseAgain, null },
                new[] { PursuitChange.Started, PursuitChange.Lost, PursuitChange.Found, PursuitChange.Escaped, PursuitChange.GaveUp, PursuitChange.Started, PursuitChange.None }.Select(calls.Of));
            calls.Reset();
            Assert.Equal(CopLine.Chase, calls.Of(PursuitChange.Started));
        }

        [Fact]
        public void FitsBackupAndTakedowns()
        {
            Assert.Equal(new[] { CopLine.Backup, CopLine.BackupStrong }, new[] { ChaseCalls.Backup(3), ChaseCalls.Backup(4) });
            Assert.Equal(CopLine.BackupDenied, ChaseCalls.Takedown(1, true, 20f));
            Assert.Equal(CopLine.LeadTakedown, ChaseCalls.Takedown(1, true, 5f));
            Assert.Equal(CopLine.LeadTakedown, ChaseCalls.Takedown(2, true, 20f));
            Assert.Equal(CopLine.Takedown, ChaseCalls.Takedown(0, true, 20f));
        }
    }

    public class CopTacticsTests
    {
        const float Dt = 1f / 30f;
        static readonly HeatConfig Config = HeatSettings.From("");

        static CopView View(float ahead, float side = 0f, bool attacker = true, int slot = 0, bool touching = false, float room = 10f) =>
            new CopView { Ahead = ahead, Side = side, PlayerSpeed = 60f, LeftRoom = room, RightRoom = room, Attacker = attacker, Slot = slot, Touching = touching };

        static CopTactics Rested(int heat, CopView view, int seed = 1)
        {
            var cop = new CopTactics(Config, heat, new Random(seed));
            for (float t = 0f; t < 15f && !cop.Attacking; t += Dt)
            {
                cop.Update(Dt, view);
            }
            return cop;
        }

        [Fact]
        public void CatchesUpFasterFromFartherBack()
        {
            var cop = new CopTactics(Config, 3, new Random(1));
            cop.Update(Dt, View(-60f));
            float close = cop.Speed;
            cop.Update(Dt, View(-250f));
            Assert.Equal(CopMove.Catch, cop.Move);
            Assert.True(cop.Speed > close && close > 60f);
            Assert.False(cop.Aim.HasValue || cop.Hitting);
        }

        [Fact]
        public void OthersHoldBehindInLine()
        {
            CopTactics first = Rested(5, View(-12f, attacker: false)), third = Rested(5, View(-12f, attacker: false, slot: 2));
            Assert.Equal(new[] { CopMove.Hold, CopMove.Hold }, new[] { first.Move, third.Move });
            Assert.Equal(60f, first.Speed, 3);
            Assert.True(third.Speed < first.Speed);
        }

        [Fact]
        public void AttacksFromCloseOnly()
        {
            Assert.False(Rested(5, View(-45f)).Attacking);
            Assert.True(Rested(5, View(-30f)).Attacking);
        }

        [Fact]
        public void AcceleratesHarderFartherBackAndWhileAttacking()
        {
            var cop = new CopTactics(Config, 3, new Random(1));
            cop.Update(Dt, View(-12f, attacker: false));
            float close = cop.Boost;
            cop.Update(Dt, View(-200f, attacker: false));
            Assert.Equal(Config.CatchPower[3], cop.Boost);
            Assert.InRange(close, 0.01f, cop.Boost / 2f);
            Assert.Equal(Config.CatchPower[5], Rested(5, View(-20f)).Boost);
            Assert.Equal(0f, CopTactics.BoostAt(Config, 3, -30f));
        }

        [Fact]
        public void RamsUntilItTouchesThenRests()
        {
            CopTactics cop = Rested(5, View(-20f, room: 2f));
            Assert.Equal(CopMove.Ram, cop.Move);
            Assert.True(cop.Hitting && cop.Speed > 60f && cop.Aim.HasValue);
            cop.Update(Dt, View(-5f, touching: true, room: 2f));
            Assert.Equal(CopMove.Hold, cop.Move);
            cop.Update(Dt, View(-12f, room: 2f));
            Assert.Equal(CopMove.Hold, cop.Move);
        }

        /// <summary>A police car that chose a move from 20 m behind; with room on the right only when right is set.</summary>
        static CopTactics Choosing(CopMove move, CopView from)
        {
            for (int seed = 1; seed < 200; seed++)
            {
                CopTactics cop = Rested(5, from, seed);
                if (cop.Move == move)
                {
                    return cop;
                }
            }
            throw new InvalidOperationException("never " + move);
        }

        [Fact]
        public void PitsAtThePlayersRearWheel()
        {
            CopView back = View(-20f, 1f);
            bool pits = false;
            for (int seed = 1; seed < 50 && !pits; seed++)
            {
                CopTactics cop = Rested(5, back, seed);
                if (cop.Move != CopMove.PullUp)
                {
                    continue;
                }
                cop.Update(Dt, View(-3.5f, 3.2f));
                pits = cop.Move == CopMove.Pit;
                if (pits)
                {
                    Assert.True(cop.Hitting && cop.Side == 1 && cop.Aim == 0f);
                    cop.Update(Dt, View(-3.5f, 2f, touching: true));
                    Assert.Equal(CopMove.Pit, cop.Move);
                    for (float t = 0f; t < 0.6f; t += Dt)
                    {
                        cop.Update(Dt, View(-3.5f, 2f));
                    }
                    Assert.Equal(CopMove.Hold, cop.Move);
                }
            }
            Assert.True(pits);
        }

        [Fact]
        public void PassesThenBlocksInFront()
        {
            CopTactics cop = Choosing(CopMove.Pass, View(-20f, -1f));
            Assert.True(cop.Speed > 70f && cop.Aim < 0f && !cop.Hitting && cop.Attacking);
            cop.Update(Dt, View(5f, -3f));
            Assert.Equal(CopMove.Pass, cop.Move);
            cop.Update(Dt, View(14f, -3f));
            Assert.Equal(CopMove.Block, cop.Move);
            cop.Update(Dt, View(20f, -3f));
            Assert.True(cop.Speed < 60f && cop.Aim == 0f);
        }

        [Fact]
        public void PullsUpOnTheSideWithRoomThenSwipes()
        {
            CopTactics cop = null;
            CopView view = View(-20f, 1f);
            view.RightRoom = 2f;
            // Some pull up for a PIT.
            for (int seed = 1; seed < 200 && cop?.Move != CopMove.Swipe; seed++)
            {
                cop = Rested(5, view, seed);
                if (cop.Move == CopMove.PullUp)
                {
                    Assert.True(cop.Aim < 0f && !cop.Hitting);
                    cop.Update(Dt, View(0f, -3.2f));
                }
            }
            Assert.Equal(CopMove.Swipe, cop.Move);
            Assert.True(cop.Hitting);
            Assert.Equal(0f, cop.Aim);
        }

        [Fact]
        public void BlocksInFront()
        {
            CopTactics cop = Rested(5, View(15f));
            Assert.Equal(CopMove.Block, cop.Move);
            Assert.True(cop.Speed < 60f && !cop.Hitting);
        }
    }

    public class SlowTacticsTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        static SlowTactics Run(float seconds, float kmh, float distance, bool attacker = true, int seed = 1, Action<SlowTactics> each = null)
        {
            var cop = new SlowTactics(Config, new Random(seed));
            for (float t = 0f; t < seconds; t += 0.1f)
            {
                cop.Update(0.1f, kmh, distance, attacker, false, 3);
                each?.Invoke(cop);
            }
            return cop;
        }

        [Fact]
        public void RamsAndBlocksASlowPlayerInTurns()
        {
            var seen = new System.Collections.Generic.HashSet<SlowMove>();
            Run(120f, 40f, 20f, each: c => seen.Add(c.Move));
            Assert.Equal(3, seen.Count);
        }

        [Fact]
        public void NeverRamsAStoppedPlayer()
        {
            for (int seed = 1; seed < 10; seed++)
            {
                Run(60f, 3f, 10f, seed: seed, each: c => Assert.NotEqual(SlowMove.Ram, c.Move));
            }
            Assert.Equal(SlowMove.Block, Run(20f, 3f, 10f).Move);
        }

        [Fact]
        public void RestsAfterAHit()
        {
            SlowTactics cop = null;
            for (int seed = 1; seed < 50 && cop?.Move != SlowMove.Ram; seed++)
            {
                cop = Run(0.1f, 40f, 15f, seed: seed);
            }
            Assert.Equal(SlowMove.Ram, cop.Move);
            cop.Update(0.1f, 40f, 4f, true, true, 3);
            Assert.False(cop.Attacking);
            cop.Update(1f, 40f, 15f, true, false, 3);
            Assert.False(cop.Attacking);
            cop.Update(2f, 40f, 15f, true, false, 3);
            Assert.True(cop.Attacking);
        }

        [Fact]
        public void FarOrOtherCarsOnlyFollow()
        {
            Assert.False(Run(30f, 40f, 100f).Attacking);
            Assert.False(Run(30f, 40f, 15f, attacker: false).Attacking);
        }
    }

    public class RoadChoiceTests
    {
        static bool Run(RoadChoice choice, float seconds, bool cop = true, bool player = true, float kmh = 150f, float ahead = 50f, float way = 1f)
        {
            for (float t = 0f; t < seconds; t += 0.05f)
            {
                choice.Update(0.05f, cop, player, kmh, ahead, way);
            }
            return choice.Road;
        }

        [Fact]
        public void TakesTheRoadAfterAMomentAndKeepsItThroughGaps()
        {
            var choice = new RoadChoice();
            Assert.False(Run(choice, 0.1f));
            Assert.True(Run(choice, 0.5f));
            Assert.True(Run(choice, 2f, player: false));
            Assert.True(Run(choice, 0.1f));
            Assert.False(Run(choice, 3f, player: false));
            Run(choice, 1f);
            Assert.False(Run(choice, 1.2f, cop: false));
        }

        [Fact]
        public void GetsGoingAheadOfAFastPlayer() => Assert.True(Run(new RoadChoice(), 1f, kmh: 220f, ahead: -120f));

        [Fact]
        public void LeavesSlowOrTurnedPlayersToTheGame()
        {
            var choice = new RoadChoice();
            Assert.False(Run(choice, 2f, kmh: 50f));
            Run(choice, 1f);
            Assert.True(Run(choice, 2f, kmh: 50f));
            Assert.False(Run(choice, 2f, kmh: 30f));
            Run(choice, 1f);
            Assert.False(Run(choice, 2f, kmh: 80f, ahead: -80f));
            Run(choice, 1f);
            Assert.False(Run(choice, 2f, ahead: -200f));
            Run(choice, 1f);
            Assert.False(Run(choice, 2f, way: -1f));
            Assert.False(Run(choice, 2f, cop: false));
        }
    }

    public class CopStyleTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");
        static readonly CarLimits Usual = new CarLimits { Top = 53f, Accel = 8f, Brake = 18f, Grip = 20f };

        [Fact]
        public void PoliceDriveAProfileHarderByHeat()
        {
            Style smooth = Style.Presets.First(s => s.Name == "smooth"), low = CopStyle.From(smooth, 0, Config), high = CopStyle.From(smooth, 5, Config);
            Assert.Equal(0.75f, smooth.Cornering);
            Assert.True(low.Cornering > smooth.Cornering && high.Cornering > low.Cornering);
            Assert.True(low.Clearance < smooth.Clearance && low.Weaving > smooth.Weaving);
        }

        [Fact]
        public void KeepsWhatElseAProfileHas()
        {
            Style fast = Style.Presets.First(s => s.Name == "fast-straights");
            Assert.Equal(fast.Lane, CopStyle.From(fast, 3, Config).Lane);
        }

        [Fact]
        public void BoostRaisesAccelerationMoreThanTopSpeed()
        {
            CarLimits usual = new CarLimits { Top = 80f, Accel = 8f, Brake = 18f, Grip = 21f }, car = usual.Boosted(1f), fastest = new CarLimits { Top = 125f }.Boosted(1f);
            Assert.Equal(new[] { 92f, 16f, 18f, 21f }, new[] { car.Top, car.Accel, car.Brake, car.Grip });
            Assert.True(car.AccelAt(60f) > 2f * usual.AccelAt(60f));
            Assert.Equal(125f, fastest.Top);
            Assert.Equal(8f, usual.Boosted(0f).Accel);
        }

        [Fact]
        public void PoliceMakeMoreMistakesThanAnyRival()
        {
            foreach (Style style in Style.Presets)
            {
                Style cop = CopStyle.From(style, 5, Config);
                Assert.True(cop.CarHits > Style.Presets.Max(s => s.CarHits) && cop.WallHits > Style.Presets.Max(s => s.WallHits));
            }
        }

        [Theory]
        [InlineData(85f, 0, 85f * 0.9f)]
        [InlineData(85f, 5, 85f * 1.06f)]
        [InlineData(30f, 0, 200f / 3.6f)]
        [InlineData(30f, 5, 200f / 3.6f)]
        public void TopSpeedGoesByThePlayersCarWithAFloor(float player, int heat, float top) =>
            Assert.Equal(top, CopStyle.Limits(Usual, 0f, player, Config, heat).Top, 2);

        [Fact]
        public void TrucksAreWorseAndModelsDiffer()
        {
            CarLimits car = CopStyle.Limits(Usual, 0f, 85f, Config, 3), truck = CopStyle.Limits(Usual, 1f, 85f, Config, 3);
            Assert.True(truck.Top < car.Top && truck.Accel < car.Accel && truck.Brake < car.Brake);
            Assert.Equal(0.75f, truck.Grip / car.Grip, 3);
            float fast = CopStyle.Limits(new CarLimits { Top = 90f, Accel = 8f, Brake = 18f, Grip = 20f }, 0f, 85f, Config, 3).Top;
            Assert.Equal(1.07f, fast / car.Top, 3);
            Assert.Equal(new[] { 0f, 0.5f, 1f }, new[] { 1800f, 2200f, 8000f }.Select(CopStyle.Heaviness));
        }

        [Fact]
        public void PowerRaisesTheRest()
        {
            CarLimits low = CopStyle.Limits(Usual, 0f, 85f, Config, 0), high = CopStyle.Limits(Usual, 0f, 85f, Config, 5);
            Assert.Equal(new[] { 8.8f, 12.8f }, new[] { low.Accel, high.Accel });
            Assert.True(high.Grip > low.Grip && high.Brake > low.Brake);
        }
    }

    public class RivalChaseTests
    {
        static Vector3[] At(params float[] along) => along.Select(y => new Vector3(0f, y, 0f)).ToArray();

        [Fact]
        public void TheClosestGoesAfterEachRival() =>
            Assert.Equal(new[] { (2, 0), (1, 1) }, RivalChase.Share(At(0f, 50f, 100f), At(110f, 30f), 2).OrderBy(s => s.Rival));

        [Fact]
        public void LeavesTheRestToThePlayer()
        {
            Assert.Single(RivalChase.Share(At(0f, 50f), At(10f, 60f, 90f), 1));
            Assert.Empty(RivalChase.Share(At(0f), At(10f), 0));
            Assert.Equal(2, RivalChase.Share(At(0f, 10f, 20f, 30f), At(10f, 60f), 3).Count);
        }

        [Fact]
        public void FarRivalsGetNone() => Assert.Empty(RivalChase.Share(At(0f), At(RivalChase.Range + 1f), 5));
    }

    public class OffenseTests
    {
        static readonly HeatConfig Config = HeatSettings.From("");

        [Theory]
        [InlineData(95f, false, null)]
        [InlineData(110f, false, "speeding")]
        [InlineData(140f, true, null)]
        [InlineData(160f, true, "speeding")]
        public void SpeedingDependsOnTheRoad(float kmh, bool highway, string offense) =>
            Assert.Equal(offense, Offense.Of(0, kmh, highway, false, false, -1, -1, Config));

        [Fact]
        public void SpeedingCanCountAtHeat0Only()
        {
            HeatConfig only = HeatSettings.From("[Police]\nSpeedingAnyHeat = false\n");
            Assert.Equal("speeding", Offense.Of(5, 160f, true, false, false, -1, -1, Config));
            Assert.Null(Offense.Of(5, 140f, true, false, false, -1, -1, Config));
            Assert.Equal("speeding", Offense.Of(0, 160f, true, false, false, -1, -1, only));
            Assert.Null(Offense.Of(1, 300f, true, false, false, -1, -1, only));
        }

        [Fact]
        public void RacesAndCrimesCountAtAnyHeat()
        {
            Assert.Equal("racing", Offense.Of(5, 80f, true, true, false, -1, -1, Config));
            Assert.Equal("shooting", Offense.Of(5, 80f, true, false, true, -1, -1, Config));
        }

        [Fact]
        public void CrimesCountAtAnySpeedWhileFresh()
        {
            Assert.Equal("shooting", Offense.Of(0, 0f, false, false, true, -1, -1, Config));
            Assert.Equal("hit someone", Offense.Of(0, 50f, false, false, false, 100, -1, Config));
            Assert.Equal("hit a vehicle", Offense.Of(0, 50f, false, false, false, 60000, 100, Config));
            Assert.Null(Offense.Of(0, 50f, false, false, false, 60000, 60000, Config));
        }
    }

    public class HeatLinkTests
    {
        [Fact]
        public void SharesClocksInOrderAndClearsThemWithTheRun()
        {
            RadarDetector.HeatLink.Active = true;
            Assert.True(RadarDetector.HeatLink.Active);
            RadarDetector.HeatLink.Clocked(214.6f, 7);
            RadarDetector.HeatLink.Clocked(160f, 0);
            Assert.True(RadarDetector.HeatLink.Next(out int kmh, out int car));
            Assert.Equal(new[] { 215, 7 }, new[] { kmh, car });
            RadarDetector.HeatLink.Blips = true;
            RadarDetector.HeatLink.Settings = new System.Collections.Generic.Dictionary<string, string> { ["Placement"] = "Adversarial" };
            Assert.Equal("Adversarial", RadarDetector.HeatLink.Settings["Placement"]);
            RadarDetector.HeatLink.ShareCops(2, new[] { 11, 12, 13 });
            Assert.Equal(new[] { 11, 12, 13 }, RadarDetector.HeatLink.Cops(out int chasing));
            Assert.Equal(2, chasing);
            RadarDetector.HeatLink.Active = false;
            Assert.False(RadarDetector.HeatLink.Active || RadarDetector.HeatLink.Blips);
            Assert.Null(RadarDetector.HeatLink.Settings);
            Assert.Empty(RadarDetector.HeatLink.Cops(out chasing));
            Assert.Equal(0, chasing);
            Assert.False(RadarDetector.HeatLink.Next(out _, out _));
        }
    }

    public class OfficerTests
    {
        [Theory]
        [InlineData("police3", "s_m_y_cop_01")]
        [InlineData("Sheriff2", "s_m_y_sheriff_01")]
        [InlineData("FBI2", "s_m_m_fibsec_01")]
        [InlineData("addonpolice", "s_m_y_cop_01")]
        public void MatchesTheCar(string car, string officer) => Assert.Equal(officer, CopFleet.OfficerFor(car));
    }
}
