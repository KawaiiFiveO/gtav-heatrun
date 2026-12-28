using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// Way of the camera in the start animation of a duel, as in references/1v1-animation/: it looks back along the road, crosses in
    /// front of the first car, and goes back along its side, while the other one closes in. No game calls.
    /// </summary>
    static class IntroCamera
    {
        /// <summary>From top to bottom, deg.</summary>
        public const float Fov = 40f;
        /// <summary>Between both cars' middles at the start, at the camera's end, and from the race's start on, m.</summary>
        public const float FirstGap = 26f, CloseGap = 11f, LastGap = 20f;
        /// <summary>Half of the width and length, and height, of the car it was measured with, m.</summary>
        const float HalfWidth = 0.88f, HalfLength = 2.14f, Height = 1.23f;
        /// <summary>Down, deg; and how far off the place it looks at is, m.</summary>
        const float Down = 3f, Far = 20f;

        /// <summary>Time, s; ahead of the car's middle, beside it, and over the road, m; and its direction, from straight back toward the car, deg.</summary>
        static readonly float[][] Keys =
        {
            new[] { 0f, 6.9f, -0.9f, 1.35f, -4.8f },
            new[] { 0.5f, 5.2f, 0f, 1.25f, -2.5f },
            new[] { 0.85f, 4.4f, 0.55f, 1.15f, -0.5f },
            new[] { 1.15f, 3.9f, 0.95f, 1.02f, 2f },
            new[] { 1.5f, 3.45f, 1.28f, 0.93f, 4.5f },
            new[] { 1.8f, 3f, 1.5f, 0.88f, 7.5f },
            new[] { 2.3f, 2.3f, 1.8f, 0.85f, 11f },
            new[] { 2.97f, 0.9f, 1.95f, 0.85f, 20f },
            new[] { 3.5f, 0.1f, 2.02f, 0.85f, 30f },
        };

        /// <summary>
        /// From the car's middle on the road, m: to the right, ahead, and up. time is from the start, s; side is 1 for its right in the
        /// end, and -1 for its left; size is the car's, m.
        /// </summary>
        public static Vector3 PlaceAt(float time, int side, Vector3 size) =>
            new Vector3(side * At(time, 2) * size.X / 2f / HalfWidth, At(time, 1) * size.Y / 2f / HalfLength, At(time, 3) * size.Z / Height);

        /// <summary>What it looks at, the same way.</summary>
        public static Vector3 AimAt(float time, int side, Vector3 size)
        {
            const double Rad = Math.PI / 180.0;
            double turn = At(time, 4) * Rad;
            return PlaceAt(time, side, size) + new Vector3((float)(-side * Math.Sin(turn)), (float)-Math.Cos(turn), (float)-Math.Tan(Down * Rad)) * Far;
        }

        /// <summary>From one car's middle to the other's, m. time is from the start, and hold is how long both are held after the camera's end, s.</summary>
        public static float GapAt(float time, float hold)
        {
            const float Closes = 1.2f;
            float end = Keys[Keys.Length - 1][0];
            return time < end ? Mix(FirstGap, CloseGap, (time - Closes) / (end - Closes)) : Mix(CloseGap, LastGap, (time - end) / hold);
        }

        /// <summary>A smooth curve through the keys.</summary>
        static float At(float time, int value)
        {
            int last = Keys.Length - 1;
            time = Math.Max(0f, Math.Min(Keys[last][0], time));
            int i = 0;
            while (i < last - 1 && time > Keys[i + 1][0])
            {
                i++;
            }
            float length = Keys[i + 1][0] - Keys[i][0], t = (time - Keys[i][0]) / length, t2 = t * t, t3 = t2 * t;
            return Keys[i][value] * (2f * t3 - 3f * t2 + 1f) + Slope(i, value) * length * (t3 - 2f * t2 + t)
                + Keys[i + 1][value] * (3f * t2 - 2f * t3) + Slope(i + 1, value) * length * (t3 - t2);
        }

        static float Slope(int i, int value)
        {
            int a = Math.Max(0, i - 1), b = Math.Min(Keys.Length - 1, i + 1);
            return (Keys[b][value] - Keys[a][value]) / (Keys[b][0] - Keys[a][0]);
        }

        static float Mix(float a, float b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return a + (b - a) * t * t * (3f - 2f * t);
        }
    }
}
