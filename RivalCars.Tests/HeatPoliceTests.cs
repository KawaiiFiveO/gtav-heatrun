using System;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class PursuitStateTests
    {
        const float Dt = 0.1f, CooldownTime = 8f;

        static PursuitChange Run(PursuitState pursuit, float seconds, bool seen)
        {
            var last = PursuitChange.None;
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
            {
                PursuitChange change = pursuit.Update(Dt, seen, CooldownTime);
                last = change == PursuitChange.None ? last : change;
            }
            return last;
        }

        [Fact]
        public void SightStartsAChaseAndLosingItACooldown()
        {
            var pursuit = new PursuitState();
            Assert.Equal(PursuitChange.None, Run(pursuit, 5f, false));
            Assert.Equal(Pursuit.Patrol, pursuit.State);
            Assert.Equal(PursuitChange.Started, Run(pursuit, 3f, true));
            Assert.Equal(PursuitChange.None, Run(pursuit, 0.8f, false));
            Assert.Equal(Pursuit.Chase, pursuit.State);
            Assert.Equal(PursuitChange.Lost, Run(pursuit, 0.5f, false));
            Assert.Equal(Pursuit.Cooldown, pursuit.State);
        }

        [Fact]
        public void EscapesAfterTheWholeCooldownOnly()
        {
            var pursuit = new PursuitState();
            Run(pursuit, 10f, true);
            Run(pursuit, 6f, false);
            Assert.InRange(pursuit.Cooldown, 0.5f, 0.75f);
            Assert.Equal(PursuitChange.Found, Run(pursuit, 0.1f, true));
            Assert.Equal(0f, pursuit.Cooldown);
            Assert.Equal(PursuitChange.Lost, Run(pursuit, 8f, false));
            Assert.Equal(PursuitChange.Escaped, Run(pursuit, 1.5f, false));
            Assert.Equal(Pursuit.Patrol, pursuit.State);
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
            Assert.Equal(Pursuit.Patrol, pursuit.State);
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
            cop.Contact();
            Assert.False(Run(cop, 1f, 410f, 30f));
            Assert.True(Run(cop, 0.1f, 390f, 30f));
            Assert.True(cop.IsTakedown(Config));
            Assert.False(Run(cop, 1f, 0f, 0f));
        }

        [Fact]
        public void CountsOnlySoonAfterThePlayersHit()
        {
            var late = new CopCondition(1000f);
            late.Contact();
            Run(late, 11f, 1000f, 30f);
            Assert.True(Run(late, 0.1f, 0f, 30f));
            Assert.False(late.IsTakedown(Config));
            var alone = new CopCondition(1000f);
            Assert.True(Run(alone, 0.1f, 0f, 30f));
            Assert.False(alone.IsTakedown(Config));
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
        public void RoofAndADeadOfficerDisable()
        {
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
            Assert.Equal(27, stations.Count);
            // Mission Row police station.
            Vector3 node = stations.Nearest(new Vector3(399f, -990f, 28f)).Value;
            Assert.Equal(new[] { 260.5f, -1260.5f }, new[] { node.X, node.Y });
        });

        [Fact]
        public void SkipsBadLinesAndMissingFiles()
        {
            using (var dir = new TempDir())
            {
                Assert.Equal(1, StationList.Load(dir.File("a.csv", "x,y\n1,2,3,4,5,6\n1,2,3,4,5,six\n\n")).Count);
                StationList none = StationList.Load(dir.File("missing.csv"));
                Assert.Equal(0, none.Count);
                Assert.Null(none.Nearest(Vector3.Zero));
            }
        }
    }

    public class PlayerTrailTests
    {
        static PlayerTrail North(float length)
        {
            var trail = new PlayerTrail();
            for (float y = 0f; y <= length; y += 4f)
            {
                trail.Add(new Vector3(0f, y, 0f), 0f);
            }
            return trail;
        }

        [Fact]
        public void GivesPlacesBehindLatestFirst()
        {
            float[] found = North(400f).Behind(new Vector3(0f, 400f, 0f), new Vector3(0f, 1f, 0f), 150f, 300f).Select(p => p.Position.Y).ToArray();
            Assert.NotEmpty(found);
            Assert.All(found, y => Assert.InRange(y, 100f, 250f));
            Assert.Equal(found.OrderByDescending(y => y), found);
        }

        [Fact]
        public void LeavesOutPlacesAheadOfAPlayerWhoTurnedBack() =>
            Assert.Empty(North(400f).Behind(new Vector3(0f, 400f, 0f), new Vector3(0f, -1f, 0f), 150f, 300f));

        [Fact]
        public void StartsOverAfterAJump()
        {
            PlayerTrail trail = North(400f);
            trail.Add(new Vector3(3000f, 0f, 0f), 0f);
            Assert.DoesNotContain(trail.Behind(new Vector3(3000f, 0f, 0f), new Vector3(1f, 0f, 0f), 0f, 5000f), p => p.Position.X < 3000f);
        }
    }

    public class HitDamageTests
    {
        static float Factor(float playerKmh, float playerClosing, float copClosing) => HitDamage.Factor(3f, 0.25f, playerKmh, playerClosing, copClosing);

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
        public void RisesWithThePlayersPart()
        {
            Assert.InRange(Factor(20f, 5f, 15f), 0.76f, 2.9f);
            Assert.True(Factor(20f, 5f, 15f) < Factor(20f, 5f, 5f));
            Assert.True(Factor(40f, 5f, 15f) < Factor(70f, 5f, 15f));
        }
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
            Assert.Equal(offense, Offense.Of(kmh, highway, false, -1, -1, Config));

        [Fact]
        public void CrimesCountAtAnySpeedWhileFresh()
        {
            Assert.Equal("shooting", Offense.Of(0f, false, true, -1, -1, Config));
            Assert.Equal("hit someone", Offense.Of(50f, false, false, 100, -1, Config));
            Assert.Equal("hit a vehicle", Offense.Of(50f, false, false, 60000, 100, Config));
            Assert.Null(Offense.Of(50f, false, false, 60000, 60000, Config));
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
            RadarDetector.HeatLink.Active = false;
            Assert.False(RadarDetector.HeatLink.Active);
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
