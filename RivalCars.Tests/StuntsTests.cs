using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class StuntsTests
    {
        const float Dt = 0.05f;

        /// <summary>On the road at a speed, m/s, with a slide, deg.</summary>
        static StuntView Sliding(float angle, float speed) => new StuntView
        {
            OnWheels = true, Speed = speed, Forward = speed * (float)Math.Cos(angle * Math.PI / 180.0), Side = speed * (float)Math.Sin(angle * Math.PI / 180.0),
        };

        static StuntView Flying(float speed) => new StuntView { InAir = true, Forward = speed, Speed = speed };

        /// <summary>Kinds that count, frame by frame.</summary>
        static List<StuntKind> Kinds(string settings, params (float Time, StuntView Car)[] parts)
        {
            var stunts = new Stunts(HeatSettings.From(settings));
            return parts.SelectMany(p => Enumerable.Repeat(p.Car, (int)Math.Round(p.Time / Dt))).ToList().Select(v => stunts.Update(Dt, v)?.Kind ?? StuntKind.None).ToList();
        }

        [Theory]
        [InlineData(20f, 20f, true)]
        [InlineData(-20f, 20f, true)]
        [InlineData(10f, 20f, false)]
        [InlineData(20f, 5f, false)]
        [InlineData(170f, 20f, false)]
        public void ADriftNeedsAngleAndSpeedForward(float angle, float speed, bool drift) =>
            Assert.Equal(drift ? StuntKind.Drift : StuntKind.None, Kinds("", (Dt, Sliding(angle, speed))).Single());

        [Fact]
        public void ADriftNeedsAllWheelsDown()
        {
            StuntView lifted = Sliding(30f, 20f);
            lifted.OnWheels = false;
            Assert.Equal(StuntKind.None, Kinds("", (Dt, lifted)).Single());
        }

        [Fact]
        public void AJumpCountsAfterItsLeastTimeUntilLanding()
        {
            List<StuntKind> kinds = Kinds("[Stunts]\nAirMinTime = 0.3\n", (1f, Flying(30f)), (0.2f, Sliding(0f, 30f)));
            Assert.InRange(kinds.Count(k => k == StuntKind.AirTime) * Dt, 0.65f, 0.8f);
            Assert.All(kinds.Skip(20), k => Assert.Equal(StuntKind.None, k));
            Assert.All(Kinds("", (1f, Flying(5f))), k => Assert.Equal(StuntKind.None, k));
        }

        [Fact]
        public void NearMissesAddUp()
        {
            StuntView Passing(int misses) => new StuntView { OnWheels = true, Forward = 40f, Speed = 40f, NearMisses = misses };
            float TimeOf(int misses) => Kinds("[Stunts]\nNearMissTime = 0.5\n", (Dt, Passing(misses)), (3f, Passing(0))).Count(k => k == StuntKind.NearMiss) * Dt;
            Assert.InRange(TimeOf(1), 0.45f, 0.6f);
            Assert.InRange(TimeOf(2), 0.95f, 1.1f);
        }

        [Fact]
        public void OneCountsAtATimeAndEachCanBeOff()
        {
            StuntView drift = Sliding(30f, 30f);
            drift.NearMisses = 1;
            Assert.Equal(StuntKind.Drift, Kinds("", (Dt, drift)).Single());
            Assert.Equal(StuntKind.NearMiss, Kinds("[Stunts]\nDrift = false\n", (Dt, drift)).Single());
            Assert.Equal(StuntKind.None, Kinds("[Stunts]\nDrift = false\nNearMiss = false\n", (Dt, drift)).Single());
            Assert.All(Kinds("[Stunts]\nAirTime = false\n", (1f, Flying(30f))), k => Assert.Equal(StuntKind.None, k));
        }

        [Fact]
        public void OnlyStuntsWorthEnoughHaveAMessageAndNoNearMiss()
        {
            Stunt Of(StuntKind kind, int points) => new Stunt { Kind = kind, Points = points };
            Assert.Equal(new[] { false, true, true, false }, new[] { Of(StuntKind.Drift, 24), Of(StuntKind.Drift, 25), Of(StuntKind.AirTime, 90), Of(StuntKind.NearMiss, 90) }.Select(s => s.Shows(25)));
            Assert.False(Of(StuntKind.Drift, 0).Shows(0));
        }

        [Fact]
        public void ADriftThatChangesSidesIsOneStunt()
        {
            var stunts = new Stunts(HeatSettings.From(""));
            var seen = new HashSet<Stunt>();
            foreach (float angle in new[] { 30f, 0f, -30f }.SelectMany(a => Enumerable.Repeat(a, 10)))
            {
                seen.Add(stunts.Update(Dt, Sliding(angle, 20f)));
                Assert.Empty(stunts.Ended);
            }
            Stunt drift = Assert.Single(seen, s => s != null);
            Assert.Equal(1f, drift.Time, 2);
            int ended = Enumerable.Range(0, 40).Count(i =>
            {
                stunts.Update(Dt, Sliding(0f, 20f));
                return stunts.Ended.Contains(drift);
            });
            Assert.Equal(1, ended);
            Assert.NotSame(drift, stunts.Update(Dt, Sliding(30f, 20f)));
        }
    }

    public class NearMissesTests
    {
        static CarBox Box(float x, float y, float heading = 0f, float z = 0f)
        {
            double turn = heading * Math.PI / 180.0;
            return new CarBox { Middle = new Vector3(x, y, z), Way = new Vector3((float)-Math.Sin(turn), (float)Math.Cos(turn), 0f), HalfWidth = 1f, HalfLength = 2.5f, HalfHeight = 0.7f };
        }

        [Theory]
        [InlineData(3f, 0f, 0f, 1f)]
        [InlineData(-3f, 1f, 180f, 1f)]
        [InlineData(0f, 7f, 0f, 2f)]
        [InlineData(1.5f, 2f, 0f, 0f)]
        [InlineData(0f, 4.5f, 90f, 1f)]
        [InlineData(5f, 9f, 0f, 5f)]
        public void TheGapIsBetweenTheClosestSides(float x, float y, float heading, float gap)
        {
            Assert.Equal(gap, CarBox.Gap(Box(0f, 0f), Box(x, y, heading)), 3);
            Assert.Equal(gap, CarBox.Gap(Box(x, y, heading), Box(0f, 0f)), 3);
        }

        [Fact]
        public void RoadsAboveAreFarAway() => Assert.Equal(float.MaxValue, CarBox.Gap(Box(0f, 0f), Box(0f, 0f, 0f, 6f)));

        /// <summary>A vehicle that goes by, with its closest gap, m.</summary>
        static int Pass(float gap, float speed, bool touching = false, bool vanishes = false)
        {
            var passes = new NearMisses(HeatSettings.From(""));
            int misses = 0;
            foreach (float more in new[] { 5f, 0.4f, 0f, 0.4f, 5f }.Take(vanishes ? 3 : 5))
            {
                misses += passes.Update(new[] { new NearCar { Id = 7, Gap = gap + more, Speed = speed, Touching = touching && more == 0f } });
            }
            return misses + passes.Update(Array.Empty<NearCar>());
        }

        [Fact]
        public void APassIsClosestFastAndWithoutContact()
        {
            Assert.Equal(1, Pass(0.3f, 30f));
            Assert.Equal(1, Pass(0.3f, 30f, false, true));
            Assert.Equal(0, Pass(1.2f, 30f));
            Assert.Equal(0, Pass(0.3f, 5f));
            Assert.Equal(0, Pass(0f, 30f, true));
        }
    }
}
