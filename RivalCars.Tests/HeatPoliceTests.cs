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
        const float Dt = 0.1f, LostAfter = 1f, EscapeTime = 8f;

        static PursuitChange Run(PursuitState pursuit, float seconds, bool seen)
        {
            var last = PursuitChange.None;
            for (int i = 0; i < (int)Math.Round(seconds / Dt); i++)
            {
                PursuitChange change = pursuit.Update(Dt, seen, LostAfter, EscapeTime);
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

        [Fact]
        public void PullsUpOnTheSideWithRoomThenSwipes()
        {
            CopTactics cop = null;
            CopView view = View(-20f, 1f);
            view.RightRoom = 2f;
            for (int seed = 1; seed < 50 && cop?.Move != CopMove.PullUp; seed++)
            {
                cop = Rested(5, view, seed);
            }
            Assert.Equal(CopMove.PullUp, cop.Move);
            Assert.True(cop.Aim < 0f && !cop.Hitting);
            cop.Update(Dt, View(-1f, -3.2f));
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
        public void LeavesSlowOrTurnedPlayersToTheGame()
        {
            var choice = new RoadChoice();
            Assert.False(Run(choice, 2f, kmh: 50f));
            Run(choice, 1f);
            Assert.True(Run(choice, 2f, kmh: 50f));
            Assert.False(Run(choice, 2f, kmh: 30f));
            Run(choice, 1f);
            Assert.False(Run(choice, 2f, ahead: -80f));
            Run(choice, 1f);
            Assert.False(Run(choice, 2f, way: -1f));
            Assert.False(Run(choice, 2f, cop: false));
        }
    }

    public class CopStyleTests
    {
        [Fact]
        public void PoliceDriveAProfileHarderByHeat()
        {
            Style smooth = Style.Presets.First(s => s.Name == "smooth"), low = CopStyle.From(smooth, 0), high = CopStyle.From(smooth, 5);
            Assert.Equal(0.75f, smooth.Cornering);
            Assert.True(low.Cornering > smooth.Cornering && high.Cornering > low.Cornering);
            Assert.True(low.Clearance < smooth.Clearance && low.Weaving > smooth.Weaving);
        }

        [Fact]
        public void KeepsWhatElseAProfileHas()
        {
            Style fast = Style.Presets.First(s => s.Name == "fast-straights");
            Assert.Equal(fast.Lane, CopStyle.From(fast, 3).Lane);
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
        public void PowerRaisesTheCarsLimits()
        {
            CarLimits car = CopStyle.Limits(new CarLimits { Top = 60f, Accel = 8f, Brake = 18f, Grip = 21f }, 0.5f);
            Assert.Equal(new[] { 90f, 12f, 21f, 24.5f }, new[] { car.Top, car.Accel, car.Brake, car.Grip });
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
