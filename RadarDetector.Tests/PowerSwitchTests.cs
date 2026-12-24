using Xunit;

namespace RadarDetector.Tests
{
    public class PowerSwitchTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void IsOnForARunAndThenAsBefore(bool before)
        {
            var power = new PowerSwitch(before);
            Assert.Equal(before, power.On);
            power.SetRun(true);
            Assert.True(power.On);
            power.SetRun(false);
            Assert.Equal(before, power.On);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void StaysOffAfterTheKeyInARunUntilTheNextRun(bool before)
        {
            var power = new PowerSwitch(before);
            power.SetRun(true);
            power.Toggle();
            Assert.False(power.On);
            power.SetRun(false);
            Assert.False(power.On);
            power.SetRun(true);
            Assert.True(power.On);
        }

        [Fact]
        public void StaysOnWhenTurnedOnAgainInARun()
        {
            var power = new PowerSwitch(false);
            power.SetRun(true);
            power.Toggle();
            power.Toggle();
            power.SetRun(false);
            Assert.True(power.On);
        }
    }
}
