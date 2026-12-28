using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class PressureGaugeTests
    {
        const float Dt = 0.05f;
        static readonly HeatConfig Config = HeatSettings.From("");
        static readonly PressureView Behind = new PressureView { Behind = true, Gap = 30f }, Slip = new PressureView { Behind = true, Gap = 8f, Side = 1f }, Away = default;

        static PressureGauge New(string settings = "", float composure = 1f, int seed = 1) => new PressureGauge(HeatSettings.From(settings), new Random(seed), composure);

        /// <summary>Time until the gauge is full, s.</summary>
        static float TimeToFill(PressureView view, float composure)
        {
            PressureGauge gauge = New("", composure);
            int frames = 1;
            while (gauge.Update(Dt, view) != PressureChange.Rattled && frames < 10000)
            {
                frames++;
            }
            return frames * Dt;
        }

        static PressureGauge Rattled(string settings = "", int seed = 1)
        {
            PressureGauge gauge = New(settings, 1f, seed);
            Assert.Equal(PressureChange.Rattled, gauge.Update(1000f, Behind));
            return gauge;
        }

        [Theory]
        [InlineData(0.5f)]
        [InlineData(1f)]
        [InlineData(2f)]
        public void FillsByComposureAndFasterInTheSlipstream(float composure)
        {
            float usual = Config.PressureTime * composure;
            Assert.InRange(TimeToFill(Behind, composure), usual - 0.2f, usual + 0.2f);
            Assert.InRange(TimeToFill(Slip, composure), usual / Config.SlipFactor - 0.2f, usual / Config.SlipFactor + 0.2f);
        }

        [Fact]
        public void TheSlipstreamIsCloseAndInLine()
        {
            Assert.True(PressureGauge.IsInSlipstream(Slip, Config));
            Assert.False(PressureGauge.IsInSlipstream(Behind, Config));
            Assert.False(PressureGauge.IsInSlipstream(new PressureView { Behind = true, Gap = 8f, Side = -3f }, Config));
            Assert.False(PressureGauge.IsInSlipstream(new PressureView { Gap = 8f }, Config));
        }

        [Fact]
        public void EmptiesWithThePlayerAway()
        {
            PressureGauge gauge = New();
            gauge.Update(Config.PressureTime / 2f, Behind);
            Assert.Equal(0.5f, gauge.Level, 3);
            gauge.Update(Config.PressureFade / 4f, Away);
            Assert.Equal(0.25f, gauge.Level, 3);
            gauge.Update(1000f, Away);
            Assert.Equal(0f, gauge.Level);
        }

        [Fact]
        public void ACalmRivalMakesNoMistakes()
        {
            PressureGauge gauge = New("[Pressure]\nRattledSpin = 100\n");
            Assert.All(Enumerable.Range(0, 100), i => Assert.Equal(PressureChange.None, gauge.Update(Dt, new PressureView { Behind = true, Gap = 30f, Grip = i % 2 })));
            Assert.False(gauge.IsKnockedBy(200f));
        }

        [Fact]
        public void EachHardCurveIsOneChance()
        {
            // Two curves, the first with a dip in it.
            float[] grips = { 0.2f, 1f, 1.2f, 0.7f, 1f, 0.2f, 0.95f, 0.3f };
            int[] spins = Enumerable.Range(0, 2000).Select(seed =>
            {
                PressureGauge gauge = Rattled("[Pressure]\nRattledSpin = 60\n", seed);
                return Array.FindIndex(grips, g => gauge.Update(Dt, new PressureView { Behind = true, Grip = g }) == PressureChange.SpinsOut);
            }).ToArray();
            Assert.Equal(new[] { -1, 1, 6 }, spins.Distinct().OrderBy(s => s));
            Assert.InRange(spins.Count(s => s == 1), 1100, 1300);
            Assert.InRange(spins.Count(s => s == 6), 400, 560);
        }

        [Theory]
        [InlineData(100, false)]
        [InlineData(0, true)]
        public void ItEndsWithFallingBackOrCalmingDown(int chance, bool calms)
        {
            PressureGauge gauge = Rattled($"[Pressure]\nRattledFallBack = {chance}\n");
            var changes = new List<PressureChange>();
            float time = 0f;
            while (changes.Count == 0 && time < 100f)
            {
                time += Dt;
                changes.AddRange(new[] { gauge.Update(Dt, Away) }.Where(c => c != PressureChange.None));
            }
            Assert.Equal(calms ? PressureChange.Calmed : PressureChange.FallsBack, Assert.Single(changes));
            Assert.InRange(time, Config.RattledTime - 0.2f, Config.RattledTime + 0.2f);
            Assert.False(gauge.IsRattled);
            Assert.Equal(calms ? 0.5f : 0f, gauge.Level);
        }

        [Fact]
        public void EachDodgeIsOneChance()
        {
            // One dodge with a short break in it, then another.
            bool[] dodges = Enumerable.Range(0, 100).Select(i => (i >= 5 && i < 15) || (i >= 20 && i < 25) || i >= 60).ToArray();
            int[] spins = Enumerable.Range(0, 2000).Select(seed =>
            {
                PressureGauge gauge = Rattled("[Pressure]\nRattledDodge = 80\n", seed);
                return Array.FindIndex(dodges, d => gauge.Update(Dt, new PressureView { Behind = true, Dodging = d }) == PressureChange.SpinsOut);
            }).ToArray();
            Assert.Equal(new[] { -1, 5, 60 }, spins.Distinct().OrderBy(s => s));
            Assert.InRange(spins.Count(s => s == 5), 1500, 1700);
            Assert.Equal(PressureChange.None, New("[Pressure]\nRattledDodge = 100\n").Update(Dt, new PressureView { Behind = true, Dodging = true }));
        }

        [Fact]
        public void AfterASpinTheGaugeStartsOver()
        {
            PressureGauge gauge = Rattled("[Pressure]\nRattledSpin = 100\n");
            Assert.Equal(PressureChange.SpinsOut, gauge.Update(Dt, new PressureView { Behind = true, Grip = 1f }));
            Assert.Equal((0f, false), (gauge.Level, gauge.IsRattled));
        }

        [Fact]
        public void ARivalFallsBackForAShortTimeAndThenDrivesOn()
        {
            var fall = new FallBack(3f, 70f, 75f);
            float?[] speeds = Enumerable.Range(1, 80).Select(i => fall.Update(Dt)).ToArray();
            Assert.InRange(speeds.Count(s => s.HasValue) * Dt, 2.9f, 3.05f);
            Assert.All(speeds.Skip(60), s => Assert.Null(s));
            float[] slow = speeds.Where(s => s.HasValue).Select(s => s.Value).ToArray();
            Assert.InRange(slow[0], 69f, 70f);
            Assert.Equal(slow.OrderByDescending(s => s), slow);
            Assert.True(slow.Last() >= 45f && slow.Last() < 60f, $"{slow.Last()} m/s");
        }

        [Fact]
        public void OnlyHardHitsKnockARattledRivalLoose()
        {
            PressureGauge gauge = Rattled();
            Assert.True(gauge.IsKnockedBy(Config.BumpSpeed));
            Assert.False(gauge.IsKnockedBy(Config.BumpSpeed - 1f));
        }

        /// <summary>The rival goes north. The other car is x to the right and y ahead, m, and drives at it with a speed east and north, m/s.</summary>
        [Theory]
        [InlineData(-0.8f, -5f, 0f, 8f, -1)]
        [InlineData(0.8f, -5f, 0f, 8f, 1)]
        [InlineData(-2f, -2f, 6f, 0f, 1)]
        [InlineData(2f, -2f, -6f, 0f, -1)]
        [InlineData(-2f, 2f, 6f, 0f, -1)]
        public void AHitTurnsTheCarByWhereItLands(float x, float y, float east, float north, int turn)
        {
            foreach (float heading in new[] { 0f, 90f, 200f })
            {
                double a = heading * Math.PI / 180.0;
                Vector3 way = new Vector3((float)-Math.Sin(a), (float)Math.Cos(a), 0f), right = Flatland.Right(way);
                Assert.Equal(turn, PressureGauge.TurnOf(way, right * x + way * y, right * east + way * north, 1f, 2.4f));
            }
        }
    }
}
