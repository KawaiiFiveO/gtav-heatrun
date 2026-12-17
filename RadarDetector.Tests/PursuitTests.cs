using Xunit;

namespace RadarDetector.Tests
{
    public class PursuitTests
    {
        const float Dt = 1f / 60f;

        /// <summary>Updates for seconds, or until it ends; returns why.</summary>
        static string Run(Pursuit p, float seconds, float distance, float closing, float speed = 60f, float player = 100f)
        {
            string end = null;
            for (float t = 0f; t < seconds && end == null; t += Dt)
            {
                end = p.Update(Dt, distance, closing, speed, player);
            }
            return end;
        }

        [Fact]
        public void WaitsForTheTargetToPass()
        {
            var p = new Pursuit();
            Assert.Null(Run(p, 5f, 350f, 60f));
            Assert.False(p.Chasing);
            Assert.Null(Run(p, 0.1f, 30f, -60f));
            Assert.True(p.Chasing);
        }

        [Fact]
        public void StartsAtOnceOnATargetMovingAway()
        {
            var p = new Pursuit();
            p.Update(Dt, 200f, -60f, 60f, 100f);
            Assert.True(p.Chasing);
        }

        [Theory]
        [InlineData(501f, 60f, 100f, "target got away")]
        [InlineData(100f, 1f, 100f, "target stopped")]
        [InlineData(100f, 60f, 701f, "player far away")]
        [InlineData(100f, 60f, 100f, "time")]
        public void EndsForAReason(float distance, float speed, float player, string why) =>
            Assert.Equal(why, Run(new Pursuit(), 100f, distance, -1f, speed, player));

        [Fact]
        public void ATargetFarAheadOfItsTrapIsntAway()
        {
            var p = new Pursuit();
            Assert.Null(Run(p, 1f, 550f, 60f));
        }
    }

    public class ContinuousDrivingTests
    {
        const float Dt = 1f / 60f;

        /// <summary>Updates for seconds, or until it acts.</summary>
        static WantedAction Run(ContinuousDriving c, float seconds, int wanted, float kmh = 220f, bool crime = false, float dropAfter = 60f, bool raised = false)
        {
            var action = WantedAction.None;
            for (float t = 0f; t < seconds && action == WantedAction.None; t += Dt)
            {
                action = c.Update(Dt, wanted, raised, kmh / 3.6f, crime, dropAfter, 200f / 3.6f);
            }
            return action;
        }

        static ContinuousDriving Held()
        {
            var c = new ContinuousDriving();
            c.Clocked();
            Assert.Equal(WantedAction.None, Run(c, 3f, 0));
            Assert.Equal(WantedAction.Hold, Run(c, 1f, 1));
            return c;
        }

        [Fact]
        public void HoldsTheLevelThenDropsIt()
        {
            ContinuousDriving c = Held();
            Assert.Equal(WantedAction.None, Run(c, 59f, 1));
            Assert.Equal(WantedAction.Drop, Run(c, 3f, 1));
            Assert.False(c.Holding);
            Assert.Equal(WantedAction.None, Run(c, 30f, 1));
        }

        [Fact]
        public void NeedsTheAverageSpeedOverTheWholeTime()
        {
            ContinuousDriving c = Held();
            Assert.Equal(WantedAction.None, Run(c, 300f, 1, 190f));
            Assert.Equal(WantedAction.None, Run(c, 15f, 1, 220f));
            Assert.Equal(WantedAction.Drop, Run(c, 30f, 1, 220f));
        }

        [Fact]
        public void SlowingForACurveIsFine()
        {
            ContinuousDriving c = Held();
            Assert.Equal(WantedAction.None, Run(c, 25f, 1, 260f));
            Assert.Equal(WantedAction.None, Run(c, 5f, 1, 100f));
            Assert.Equal(WantedAction.Drop, Run(c, 33f, 1, 260f));
        }

        [Fact]
        public void StoppingStartsItOver()
        {
            ContinuousDriving c = Held();
            Run(c, 50f, 1, 220f);
            Assert.Equal(WantedAction.None, Run(c, 60f, 1, 0f));
            Assert.Equal(WantedAction.None, Run(c, 50f, 1, 220f));
            Assert.Equal(WantedAction.Drop, Run(c, 10f, 1, 220f));
        }

        [Fact]
        public void OtherWantedLevelsAreTheGames()
        {
            Assert.Equal(WantedAction.None, Run(new ContinuousDriving(), 100f, 1));
            var late = new ContinuousDriving();
            late.Clocked();
            Assert.Equal(WantedAction.None, Run(late, 21f, 0));
            Assert.Equal(WantedAction.None, Run(late, 100f, 1));
            var higher = new ContinuousDriving();
            higher.Clocked();
            Assert.Equal(WantedAction.None, Run(higher, 1f, 2));
            Assert.Equal(WantedAction.None, Run(higher, 100f, 1));
        }

        [Fact]
        public void IsOffByDefault()
        {
            var c = new ContinuousDriving();
            c.Clocked();
            Assert.Equal(WantedAction.None, Run(c, 100f, 1, dropAfter: 0f));
        }

        [Fact]
        public void AnotherCrimeOrLevelGivesItBack()
        {
            Assert.Equal(WantedAction.Release, Run(Held(), 1f, 1, crime: true));
            Assert.Equal(WantedAction.Release, Run(Held(), 1f, 2));
            Assert.Equal(WantedAction.Release, Run(Held(), 1f, 0));
            ContinuousDriving c = Held();
            Run(c, 1f, 1, crime: true);
            Assert.Equal(WantedAction.None, Run(c, 100f, 1));
        }

        [Fact]
        public void ALevelRaisedWithTheHighestIsPutBack()
        {
            ContinuousDriving c = Held();
            Run(c, 30f, 1);
            Assert.Equal(WantedAction.PutBack, c.Update(Dt, 2, true, 60f, false, 60f, 55f));
            // The game can take a few frames.
            Assert.Equal(WantedAction.PutBack, c.Update(Dt, 2, false, 60f, false, 60f, 55f));
            Assert.True(c.Holding);
            Assert.Equal(WantedAction.None, Run(c, 28f, 1));
            Assert.Equal(WantedAction.Drop, Run(c, 4f, 1));
        }

        [Fact]
        public void ALevelThatStaysHigherOrComesWithACrimeIsTheGames()
        {
            Assert.Equal(WantedAction.Release, Run(Held(), 1f, 2, crime: true, raised: true));
            ContinuousDriving c = Held();
            int frames = 0;
            while (c.Update(Dt, 2, true, 60f, false, 60f, 55f) == WantedAction.PutBack)
            {
                frames++;
            }
            Assert.InRange(frames, 25, 35);
            Assert.False(c.Holding);
        }

        [Fact]
        public void TheHighestLevelIsSetBackOnlyWhileHeld()
        {
            ContinuousDriving c = Held();
            Assert.True(c.Raised(5));
            Assert.False(c.Raised(1));
            Assert.False(c.Raised(0));
            c.End();
            Assert.False(c.Raised(5));
        }

        [Fact]
        public void EndTellsIfItWasHeld()
        {
            Assert.False(new ContinuousDriving().End());
            Assert.True(Held().End());
        }
    }
}
