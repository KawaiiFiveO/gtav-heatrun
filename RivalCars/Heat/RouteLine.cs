using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A race's route as a line for the map, with few points. No game calls.</summary>
    static class RouteLine
    {
        /// <summary>Farthest that points left out are from the line, m; doubled until there are few enough.</summary>
        const float Off = 3f;

        /// <summary>The first and the last point stay. most is 2 or more.</summary>
        public static List<Vector3> Of(IReadOnlyList<Vector3> points, int most)
        {
            List<Vector3> line = Thin(points, Off);
            for (float off = Off * 2f; line.Count > most; off *= 2f)
            {
                line = Thin(points, off);
            }
            return line;
        }

        /// <summary>Douglas-Peucker, on the ground plane; points left out are up to off from the line, m.</summary>
        public static List<Vector3> Thin(IReadOnlyList<Vector3> points, float off)
        {
            var kept = new List<Vector3>();
            if (points.Count == 0)
            {
                return kept;
            }
            kept.Add(points[0]);
            var parts = new Stack<(int From, int To)>();
            parts.Push((0, points.Count - 1));
            while (parts.Count > 0)
            {
                (int from, int to) = parts.Pop();
                int farthest = -1;
                float most = off;
                for (int i = from + 1; i < to; i++)
                {
                    float far = Away(points[i], points[from], points[to]);
                    if (far > most)
                    {
                        most = far;
                        farthest = i;
                    }
                }
                if (farthest < 0)
                {
                    if (to > from)
                    {
                        kept.Add(points[to]);
                    }
                    continue;
                }
                // The first part comes off the stack first.
                parts.Push((farthest, to));
                parts.Push((from, farthest));
            }
            return kept;
        }

        /// <summary>From a point to a line between two others, m.</summary>
        static float Away(Vector3 point, Vector3 from, Vector3 to)
        {
            Vector3 line = Flatland.Flatten(to - from), gap = Flatland.Flatten(point - from);
            float part = Math.Max(0f, Math.Min(1f, Vector3.Dot(gap, line) / Math.Max(0.01f, line.LengthSquared())));
            return (gap - line * part).Length();
        }
    }
}
