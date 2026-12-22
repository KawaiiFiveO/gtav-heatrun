using System;
using System.Globalization;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Places on the compass strip, which shows what's up to HalfField to each side. No game calls.</summary>
    static class Compass
    {
        public const float HalfField = 90f;

        /// <summary>Direction to a place from the view's heading, deg, positive to the right, -180 to 180.</summary>
        public static float Bearing(Vector3 from, float heading, Vector3 to)
        {
            double way = Math.Atan2(-(to.X - from.X), to.Y - from.Y) * 180.0 / Math.PI;
            return (float)Math.IEEERemainder(heading - way, 360.0);
        }

        /// <summary>Across the strip, -1 to 1; places to the back are at the end on their side.</summary>
        public static float Across(float bearing) => Math.Max(-1f, Math.Min(1f, bearing / HalfField));

        /// <summary>"450 m" or "1.2 km".</summary>
        public static string Distance(float meters) => meters < 995f
            ? string.Format(CultureInfo.InvariantCulture, "{0:0} m", Math.Round(meters / 10f) * 10f)
            : string.Format(CultureInfo.InvariantCulture, "{0:0.0} km", meters / 1000f);
    }
}
