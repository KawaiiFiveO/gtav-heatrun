using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>One shot of a duel's start animation: the camera's way next to a car, between two cuts. No game calls.</summary>
    sealed class IntroShot
    {
        /// <summary>How far off the place it looks at is, m.</summary>
        const float Far = 20f;

        readonly Vector3 car;
        readonly bool scalesAim;
        readonly float[][] keys;

        /// <summary>
        /// car is the size of the one it was measured with, m. scalesAim keeps the same part of the car in the picture with cars of
        /// other sizes. Keys have time, s; ahead of the car's middle, beside it, and over the road, m; and its direction, from
        /// straight back to the side toward the car, and up, deg.
        /// </summary>
        public IntroShot(float fov, bool onFront, int side, Vector3 car, bool scalesAim, float[][] keys)
        {
            Fov = fov;
            OnFront = onFront;
            Side = side;
            this.car = car;
            this.scalesAim = scalesAim;
            this.keys = keys;
        }

        /// <summary>From the animation's start, s.</summary>
        public float From => keys[0][0];

        public float Until => keys[keys.Length - 1][0];

        /// <summary>From top to bottom, deg.</summary>
        public float Fov { get; }

        /// <summary>Of the car in front; otherwise of the rival's.</summary>
        public bool OnFront { get; }

        /// <summary>1 for the car's right in the end, and -1 for its left; the other shots' sides turn with it.</summary>
        public int Side { get; }

        /// <summary>From the car's middle on the road, m: to the right, ahead, and up. side is as Side; size is the car's, m.</summary>
        public Vector3 PlaceAt(float time, int side, Vector3 size) => Scaled(new Vector3(side * At(time, 2), At(time, 1), At(time, 3)), size);

        /// <summary>What it looks at, the same way.</summary>
        public Vector3 AimAt(float time, int side, Vector3 size)
        {
            const double Rad = Math.PI / 180.0;
            double turn = At(time, 4) * Rad;
            Vector3 way = new Vector3((float)(-side * Math.Sin(turn)), (float)-Math.Cos(turn), (float)Math.Tan(At(time, 5) * Rad)) * Far;
            return PlaceAt(time, side, size) + (scalesAim ? Scaled(way, size) : way);
        }

        Vector3 Scaled(Vector3 v, Vector3 size) => new Vector3(v.X * size.X / car.X, v.Y * size.Y / car.Y, v.Z * size.Z / car.Z);

        /// <summary>A smooth curve through the keys.</summary>
        float At(float time, int value)
        {
            int last = keys.Length - 1;
            time = Math.Max(keys[0][0], Math.Min(keys[last][0], time));
            int i = 0;
            while (i < last - 1 && time > keys[i + 1][0])
            {
                i++;
            }
            float length = keys[i + 1][0] - keys[i][0], t = (time - keys[i][0]) / length, t2 = t * t, t3 = t2 * t;
            return keys[i][value] * (2f * t3 - 3f * t2 + 1f) + Slope(i, value) * length * (t3 - 2f * t2 + t)
                + keys[i + 1][value] * (3f * t2 - 2f * t3) + Slope(i + 1, value) * length * (t3 - t2);
        }

        float Slope(int i, int value)
        {
            int a = Math.Max(0, i - 1), b = Math.Min(keys.Length - 1, i + 1);
            return (keys[b][value] - keys[a][value]) / (keys[b][0] - keys[a][0]);
        }
    }
}
