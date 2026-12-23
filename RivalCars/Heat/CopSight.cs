using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What police can see, aside from what's in the way. No game calls.</summary>
    static class CopSight
    {
        /// <summary>To each side of the way they face, deg, and all around within Close, m.</summary>
        const double Side = 65.0;
        const float Close = 25f;

        /// <summary>alert is for police who know the player is near, and look all around.</summary>
        public static bool Reaches(Vector3 from, Vector3 forward, Vector3 to, float range, bool alert)
        {
            Vector3 gap = to - from;
            float distance = gap.Length();
            if (distance > range)
            {
                return false;
            }
            return alert || distance < Close || Vector3.Dot(gap, forward) >= distance * Math.Cos(Side * Math.PI / 180.0);
        }
    }
}
