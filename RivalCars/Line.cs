using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars
{
    /// <summary>Lanes for one direction of travel at a road node, as offsets to the right of the node, m.</summary>
    readonly struct Lanes
    {
        public const float Width = 5.4f;
        public readonly int Count;
        /// <summary>Center of the leftmost lane.</summary>
        public readonly float First;
        public readonly bool TwoWay;
        public readonly float Median;
        /// <summary>The middle of a two-way road; 0 at the game's road nodes.</summary>
        public readonly float Center;

        Lanes(int count, float first, bool twoWay, float median, float center = 0f)
        {
            Center = center;
            Count = count;
            First = first;
            TwoWay = twoWay;
            Median = median;
        }

        public static Lanes OneWay(int count) => new Lanes(count, -(count - 1) * Width / 2f, false, 0f);

        public static Lanes Two(int count, float median) => new Lanes(count, median / 2f + Width / 2f, true, median);

        /// <summary>The driver's side of a road, from its edges.</summary>
        public static Lanes Between(float left, float right, bool twoWay)
        {
            int count = Math.Max(1, (int)((right - left) / Width + 0.3f));
            return new Lanes(count, (left + right - (count - 1) * Width) / 2f, twoWay, 0f, left);
        }

        /// <summary>The same lanes, this far to the right, m.</summary>
        public Lanes Moved(float right) => new Lanes(Count, First + right, TwoWay, Median, Center + right);

        /// <summary>The left edge of the driver's side of a two-way road.</summary>
        public float Middle => Center + Median / 2f;

        public float Offset(int lane) => First + lane * Width;
        public float Last => Offset(Count - 1);
    }

    /// <summary>Math on the ground plane.</summary>
    static class Flatland
    {
        public static Vector3 Flatten(Vector3 v) => new Vector3(v.X, v.Y, 0f);

        public static Vector3 Flat(Vector3 v)
        {
            float length = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
            return length < 0.0001f ? Vector3.Zero : new Vector3(v.X / length, v.Y / length, 0f);
        }

        public static Vector3 Right(Vector3 direction) => new Vector3(direction.Y, -direction.X, 0f);

        /// <summary>Angle from a to b, rad, positive left.</summary>
        public static float Turn(Vector3 a, Vector3 b) => (float)Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y);
    }

    /// <summary>Where a point is along a line.</summary>
    struct Spot
    {
        /// <summary>Distance along the line, and to its right, m.</summary>
        public float Along, Side;
        public int Index;
    }

    /// <summary>A line along the road: smoothed points each Step m, behind and ahead of the car.</summary>
    sealed class Line
    {
        public const float Step = 5f;
        /// <summary>Points each side averaged to smooth the line, and compared for curvature.</summary>
        const int Smooth = 3, Bend = 4;

        public readonly Vector3[] Points;
        public readonly Vector3[] Tangents;
        /// <summary>1/m, positive for left.</summary>
        public readonly float[] Curvature;

        public Line(List<Vector3> nodes)
        {
            Points = Average(Average(Sample(nodes)));
            int n = Points.Length;
            Tangents = new Vector3[n];
            Curvature = new float[n];
            for (int i = 0; i < n; i++)
            {
                Tangents[i] = Flatland.Flat(Points[Math.Min(n - 1, i + 1)] - Points[Math.Max(0, i - 1)]);
            }
            for (int i = 0; i < n; i++)
            {
                int a = Math.Max(0, i - Bend), b = Math.Min(n - 1, i + Bend);
                Curvature[i] = b > a ? Flatland.Turn(Tangents[a], Tangents[b]) / ((b - a) * Step) : 0f;
            }
        }

        public float Length => (Points.Length - 1) * Step;

        /// <summary>Points each Step along a curve through the nodes.</summary>
        static Vector3[] Sample(List<Vector3> nodes)
        {
            var points = new List<Vector3> { nodes[0] };
            float left = Step;
            for (int i = 0; i + 1 < nodes.Count; i++)
            {
                Vector3 p = nodes[i], q = nodes[i + 1];
                float length = p.DistanceTo(q);
                Vector3 start = Slope(nodes, i) * length, end = Slope(nodes, i + 1) * length;
                for (; left <= length; left += Step)
                {
                    float t = left / length, t2 = t * t, t3 = t2 * t;
                    points.Add(p * (2f * t3 - 3f * t2 + 1f) + start * (t3 - 2f * t2 + t) + q * (3f * t2 - 2f * t3) + end * (t3 - t2));
                }
                left -= length;
            }
            return points.ToArray();
        }

        static Vector3 Slope(List<Vector3> nodes, int i)
        {
            Vector3 a = nodes[Math.Max(0, i - 1)], b = nodes[i], c = nodes[Math.Min(nodes.Count - 1, i + 1)];
            return (c - a) / Math.Max(1f, a.DistanceTo(b) + b.DistanceTo(c));
        }

        static Vector3[] Average(Vector3[] points)
        {
            var result = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                int reach = Math.Min(Smooth, Math.Min(i, points.Length - 1 - i));
                Vector3 sum = Vector3.Zero;
                for (int j = i - reach; j <= i + reach; j++)
                {
                    sum += points[j];
                }
                result[i] = sum / (2 * reach + 1);
            }
            return result;
        }

        public Spot Locate(Vector3 at)
        {
            int best = 0;
            float nearest = float.MaxValue;
            for (int i = 0; i < Points.Length; i++)
            {
                float x = Points[i].X - at.X, y = Points[i].Y - at.Y, d = x * x + y * y;
                if (d < nearest)
                {
                    nearest = d;
                    best = i;
                }
            }
            Vector3 to = at - Points[best], t = Tangents[best];
            float along = to.X * t.X + to.Y * t.Y;
            // From the tangent between points, as they're apart.
            Vector3 tangent = TangentAt(best * Step + along);
            return new Spot { Index = best, Along = best * Step + along, Side = to.X * tangent.Y - to.Y * tangent.X };
        }

        public Vector3 At(float along)
        {
            float f = Math.Max(0f, Math.Min(Points.Length - 1.001f, along / Step));
            int i = (int)f;
            return Points[i] + (Points[i + 1] - Points[i]) * (f - i);
        }

        public Vector3 TangentAt(float along)
        {
            float f = Math.Max(0f, Math.Min(Points.Length - 1.001f, along / Step));
            int i = (int)f;
            return Flatland.Flat(Tangents[i] + (Tangents[i + 1] - Tangents[i]) * (f - i));
        }

        public float CurvatureAt(float along)
        {
            float f = Math.Max(0f, Math.Min(Points.Length - 1.001f, along / Step));
            int i = (int)f;
            return Curvature[i] + (Curvature[i + 1] - Curvature[i]) * (f - i);
        }
    }
}
