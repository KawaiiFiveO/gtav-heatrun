using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>The camera that's on the screen.</summary>
    struct CameraView
    {
        public Vector3 Position;
        /// <summary>Pitch and heading, deg.</summary>
        public float Pitch, Heading;
        /// <summary>From top to bottom, deg.</summary>
        public float Fov;
        /// <summary>The screen's width by its height.</summary>
        public float Aspect;
    }

    /// <summary>Arrow at the bottom of the screen for a rival out of view. No game calls.</summary>
    sealed class EdgeArrow
    {
        /// <summary>Distance with the largest arrow, m; smallest size, at the range; and where it's gone, by the range.</summary>
        const float Near = 10f, Smallest = 0.5f, Gone = 1.2f;
        /// <summary>Share of the way to its place covered per s, and of a fade.</summary>
        const float Slide = 12f, Fade = 5f;

        public string Name;
        /// <summary>The player is ahead of the rival.</summary>
        public bool Leading;

        /// <summary>-1 for the left end of its way, 1 for the right one.</summary>
        public float Across { get; private set; }

        /// <summary>1 for a rival close by.</summary>
        public float Size { get; private set; }

        /// <summary>Opacity, 0 to 1.</summary>
        public float Shown => fade * inRange;

        /// <summary>As it comes into view or out of it, and by distance, 0 to 1.</summary>
        float fade, inRange;

        /// <summary>place is PlaceOf's; distance is from the player, and past range the arrow fades out, m.</summary>
        public void Update(float dt, float? place, float distance, float range)
        {
            Size = SizeAt(distance, range);
            inRange = InRangeAt(distance, range);
            if (place is float to)
            {
                Across = fade <= 0f ? to : Across + (to - Across) * (1f - (float)Math.Exp(-Slide * dt));
            }
            fade = Math.Max(0f, Math.Min(1f, fade + (place.HasValue ? Fade : -Fade) * dt));
        }

        public static float InRangeAt(float distance, float range) => Math.Max(0f, Math.Min(1f, (range * Gone - distance) / (range * (Gone - 1f))));

        public static float SizeAt(float distance, float range)
        {
            float part = Math.Max(0f, Math.Min(1f, (distance - Near) / (range - Near)));
            return 1f - (1f - Smallest) * (float)Math.Sqrt(part);
        }

        /// <summary>
        /// -1 to 1 across for a place out of view, null for one in view: the middle for right behind the camera, and an end for
        /// where it comes into view at that side.
        /// </summary>
        public static float? PlaceOf(CameraView view, Vector3 place)
        {
            const double Rad = Math.PI / 180.0;
            Vector3 gap = place - view.Position;
            double heading = view.Heading * Rad, pitch = view.Pitch * Rad;
            double flat = -Math.Sin(heading) * gap.X + Math.Cos(heading) * gap.Y, right = Math.Cos(heading) * gap.X + Math.Sin(heading) * gap.Y;
            double ahead = flat * Math.Cos(pitch) + gap.Z * Math.Sin(pitch), up = gap.Z * Math.Cos(pitch) - flat * Math.Sin(pitch);
            double high = Math.Tan(view.Fov / 2.0 * Rad), wide = high * view.Aspect;
            bool within = ahead > 0.0 && Math.Abs(right) < ahead * wide;
            if (within)
            {
                return Math.Abs(up) < ahead * high ? (float?)null : (float)(right / (ahead * wide));
            }
            double angle = Math.Atan2(right, ahead), side = Math.Atan(wide);
            return (float)(Math.Sign(angle) * (Math.PI - Math.Abs(angle)) / (Math.PI - side));
        }
    }
}
