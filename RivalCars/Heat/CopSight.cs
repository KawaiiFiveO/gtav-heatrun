using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What police can see, aside from what's in the way. No game calls.</summary>
    static class CopSight
    {
        /// <summary>Angles off the way they face, deg: the front, and the sides; behind those, they see only what's near.</summary>
        const double Front = 50.0, Sides = 110.0;
        /// <summary>Share of the range to the sides.</summary>
        const float SideShare = 0.4f;
        /// <summary>A car they chase is seen this much farther.</summary>
        const float ChaseShare = 1.5f;

        /// <summary>range is to the front, and near is all around, as with mirrors, m; chasing is for police already after the player.</summary>
        public static bool Reaches(Vector3 from, Vector3 forward, Vector3 to, float range, float near, bool chasing)
        {
            Vector3 gap = to - from;
            float distance = gap.Length();
            if (distance < near)
            {
                return true;
            }
            double angle = Math.Acos(Math.Max(-1f, Math.Min(1f, Vector3.Dot(gap, forward) / Math.Max(0.1f, distance)))) * 180.0 / Math.PI;
            float share = angle <= Front ? 1f : angle <= Sides ? SideShare : 0f;
            return distance <= range * share * (chasing ? ChaseShare : 1f);
        }
    }
}
