using System;

namespace RivalCars
{
    /// <summary>A rival's reaction to its detector: brakes for an alert after a moment, and speeds up once it's over. No game calls.</summary>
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
        float react = -1f, quiet;

        public RadarBrake(Random random)
        {
            this.random = random;
        }

        public bool Braking { get; private set; }
        /// <summary>The rival's highest speed now, m/s.</summary>
        public float Cap { get; private set; } = float.MaxValue;

        /// <summary>alert is a band and its segments, or null; speeds are m/s. True when it starts or stops braking.</summary>
        public bool Update(float dt, int[] alert, float speed, float slowSpeed)
        {
            bool before = Braking, heard = alert != null && Counts(alert[0], alert[1], Braking ? float.MaxValue : speed);
            quiet = heard ? 0f : quiet + dt;
            if (heard && react < 0f)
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
            return Braking != before;
        }

        public static bool Counts(int band, int segments, float speed) =>
            segments >= (band == Ka ? (speed > FastSpeed ? KaSegmentsFast : KaSegments) : 1);
    }
}
