using System;

namespace RivalCars
{
    /// <summary>A rival's reaction to its detector: brakes for an alert after a moment until it's over, or runs. No game calls.</summary>
    sealed class RadarBrake
    {
        /// <summary>RadarDetector's Band values.</summary>
        public const int K = 0, Ka = 1, Laser = 2;
        /// <summary>Time from alert to braking, and slow time after an alert, s.</summary>
        const float ReactLeast = 0.5f, ReactMost = 1.5f, Hold = 3f;
        /// <summary>Ka segments that count, and fewer over FastSpeed, m/s, which takes longer to brake from, or while braking.</summary>
        const int KaSegments = 3, KaSegmentsFast = 2;
        const float FastSpeed = 200f / 3.6f;

        readonly Random random;
        readonly float share;
        float react = -1f, quiet;

        /// <summary>share is the share of alerts it brakes for.</summary>
        public RadarBrake(Random random, float share = 1f)
        {
            this.random = random;
            this.share = share;
        }

        public bool Braking { get; private set; }
        public bool Running { get; private set; }
        /// <summary>The rival's highest speed now, m/s.</summary>
        public float Cap { get; private set; } = float.MaxValue;

        /// <summary>alert is a band and its segments, or null; speeds are m/s. True when Braking changes, or Running starts.</summary>
        public bool Update(float dt, int[] alert, float speed, float slowSpeed)
        {
            bool before = Braking, ran = Running, heard = alert != null && Counts(alert[0], alert[1], Braking || Running ? float.MaxValue : speed);
            quiet = heard ? 0f : quiet + dt;
            if (Running)
            {
                Running = quiet <= Hold;
            }
            else if (heard && react < 0f && random.NextDouble() >= share)
            {
                Running = true;
            }
            else if (heard && react < 0f)
            {
                react = ReactLeast + (ReactMost - ReactLeast) * (float)random.NextDouble();
            }
            else if (react >= 0f)
            {
                react = Math.Max(0f, react - dt);
                Braking |= react <= 0f;
            }
            if (Braking && quiet > Hold)
            {
                Braking = false;
                react = -1f;
            }
            Cap = Braking ? slowSpeed : float.MaxValue;
            return Braking != before || (Running && !ran);
        }

        public static bool Counts(int band, int segments, float speed) =>
            segments >= (band == Ka ? (speed > FastSpeed ? KaSegmentsFast : KaSegments) : 1);
    }
}
