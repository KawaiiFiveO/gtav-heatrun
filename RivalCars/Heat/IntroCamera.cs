using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Way of the camera in the start animation of a 1v1 race: from the front of the rival's car, back along its side. No game calls.</summary>
    static class IntroCamera
    {
        /// <summary>
        /// From the car's middle, m: to the right, ahead, and up. part is 0 to 1 of the time; side is 1 for its right, and -1 for its
        /// left; size is the car's, m.
        /// </summary>
        public static Vector3 PlaceAt(float part, int side, Vector3 size)
        {
            // Ahead of the front bumper, and past the middle at the end; beside the door.
            const float Front = 4.2f, Back = -0.6f, Beside = 1.3f, Low = 0.25f, High = 0.55f, First = 0.7f;
            float t = Smooth(part), out_ = Smooth(Math.Min(1f, part * 1.6f));
            return new Vector3(side * Mix(First, size.X / 2f + Beside, out_), Mix(size.Y / 2f + Front, Back, t), Mix(Low, High, t));
        }

        /// <summary>What it looks at, the same way: the rival's car first, then the player's, gap behind it, m.</summary>
        public static Vector3 AimAt(float part, float gap) => new Vector3(0f, Mix(0f, -gap, Smooth(part)), Mix(0.15f, 0.3f, part));

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static float Smooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }
    }
}
