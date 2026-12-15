using System;
using GTA.Math;
using Xunit;

namespace RadarDetector.Tests
{
    public class LaserGunTests
    {
        const float Step = 0.02f;
        static readonly Vector3 Approaching = new Vector3(0f, -40f, 0f);

        /// <summary>
        /// Runs the shot on a target 200 m ahead with velocity at time t; returns when it stopped, whether it read, and
        /// whether the aim was lost.
        /// </summary>
        static float Run(LaserGun gun, Func<float, Vector3> velocity, out bool reading, out bool wasOff)
        {
            reading = wasOff = false;
            var at = new Vector3(0f, 200f, 0f);
            float t = 0f;
            while (gun.Shooting && t < 10f)
            {
                Vector3 v = velocity(t);
                at += v * Step;
                t += Step;
                gun.Update(Step, at, v);
                reading |= gun.Reading;
                wasOff |= gun.Shooting && !gun.On;
            }
            return t;
        }

        static Vector3 Turning(float t, float accel)
        {
            float rate = accel / Approaching.Length();
            return new Vector3((float)Math.Sin(rate * t), -(float)Math.Cos(rate * t), 0f) * Approaching.Length();
        }

        [Fact]
        public void SteadyTargetReadsAfterHold()
        {
            var gun = new LaserGun();
            gun.Start();
            Assert.True(gun.On);
            float t = Run(gun, _ => Approaching, out bool reading, out bool wasOff);
            Assert.True(reading);
            Assert.False(wasOff);
            Assert.Equal(LaserGun.Hold, t, 1);
        }

        [Fact]
        public void BrakingAndHardCurvesKeepTheAim()
        {
            var gun = new LaserGun();
            gun.Start();
            Run(gun, t => Approaching * (1f - t), out bool reading, out bool wasOff);
            Assert.True(reading && !wasOff);
            gun = new LaserGun();
            gun.Start();
            Run(gun, t => Turning(t, 16f), out reading, out wasOff);
            Assert.True(reading && !wasOff);
        }

        [Fact]
        public void SnapSidewaysLosesTheAimThenReadsAfterReaim()
        {
            var gun = new LaserGun();
            gun.Start();
            var sideways = new Vector3(20f, -40f, 0f);
            float t = Run(gun, time => time < 0.2f ? Approaching : sideways, out bool reading, out bool wasOff);
            Assert.True(wasOff);
            Assert.True(reading);
            Assert.True(t > 0.2f + LaserGun.Reaim + LaserGun.Hold, $"{t}");
        }

        [Fact]
        public void SpinningTargetNeverReadsAndStopsAtMaxShot()
        {
            var gun = new LaserGun();
            gun.Start();
            float t = Run(gun, time => time < 0.2f ? Approaching : Turning(time, 200f), out bool reading, out _);
            Assert.False(reading);
            Assert.Equal(LaserGun.MaxShot, t, 1);
        }

        [Fact]
        public void NextShotWaitsForInterval()
        {
            var gun = new LaserGun();
            Assert.True(gun.Ready(4f));
            gun.Start();
            Assert.False(gun.Ready(4f));
            float t = Run(gun, _ => Approaching, out _, out _);
            Assert.False(gun.Ready(4f));
            gun.Update(4f - t - 0.01f, Vector3.Zero, Vector3.Zero);
            Assert.False(gun.Ready(4f));
            gun.Update(0.02f, Vector3.Zero, Vector3.Zero);
            Assert.True(gun.Ready(4f));
        }
    }
}
