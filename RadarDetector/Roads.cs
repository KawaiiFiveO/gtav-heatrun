using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>Whether a spot has traffic both ways beside it, from road links and nodes. No game calls.</summary>
    static class Roads
    {
        /// <summary>A link farther than this off traffic's direction, deg, is a turnaround across the median.</summary>
        const float MaxLinkAngle = 20f;
        /// <summary>Median: distance to a road beside the spot, m, and to its node along the road and up or down, m.</summary>
        const float MinSide = 3f, MaxSide = 45f, MaxAlong = 30f, MaxClimb = 5f;
        /// <summary>Median: least angle between traffic on its sides, deg.</summary>
        const float OppositeAngle = 165f;

        /// <summary>The link has lanes both ways and runs along the road; traffic is the direction of either side's.</summary>
        public static bool TwoWay(int lanesForward, int lanesBack, Vector3 link, Vector3 traffic)
        {
            Vector3 flat = Signal.Flat(link);
            if (lanesForward <= 0 || lanesBack <= 0 || flat == Vector3.Zero)
            {
                return false;
            }
            float angle = Signal.Angle(flat, traffic);
            return angle <= MaxLinkAngle || angle >= 180f - MaxLinkAngle;
        }

        /// <summary>Traffic runs opposite ways on either side, keeping right; nodes with traffic's heading at each.</summary>
        public static bool OnMedian(Vector3 position, IEnumerable<(Vector3 Position, float Heading)> nodes)
        {
            List<Vector3> beside = nodes.Select(n => (Offset: position - n.Position, Way: Signal.HeadingVector(n.Heading)))
                .Where(n => IsBeside(n.Offset, n.Way)).Select(n => n.Way).ToList();
            return beside.Any(a => beside.Any(b => Signal.Angle(a, b) >= OppositeAngle));
        }

        /// <summary>Offset from a node is to the left of its traffic, about level with it.</summary>
        static bool IsBeside(Vector3 offset, Vector3 way)
        {
            float left = way.X * offset.Y - way.Y * offset.X, along = way.X * offset.X + way.Y * offset.Y;
            return left >= MinSide && left <= MaxSide && Math.Abs(along) <= MaxAlong && Math.Abs(offset.Z) <= MaxClimb;
        }
    }
}
