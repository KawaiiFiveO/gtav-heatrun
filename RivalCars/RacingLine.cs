using System;
using GTA.Math;

namespace RivalCars
{
    /// <summary>The path with the least bending between the road's edges: wide into a curve, inside at its middle, and wide out.</summary>
    static class RacingLine
    {
        /// <summary>Road points per point solved.</summary>
        const int Stride = 4;
        const int Rounds = 150;
        /// <summary>Each move as a multiple of the best one for its point, to settle sooner.</summary>
        const float Push = 1.3f;

        /// <summary>Offsets to the right of the road's line, m, at each of its points, from low to high.</summary>
        public static float[] Solve(Line road, float[] low, float[] high)
        {
            int n = road.Points.Length, count = (n - 1) / Stride + 1;
            var sides = new float[count];
            var at = new Vector3[count];
            var right = new Vector3[count];
            for (int j = 0; j < count; j++)
            {
                int i = j * Stride;
                right[j] = Flatland.Right(road.Tangents[i]);
                sides[j] = (low[i] + high[i]) / 2f;
                at[j] = road.Points[i] + right[j] * sides[j];
            }
            for (int round = 0; round < Rounds; round++)
            {
                for (int j = 1; j < count - 1; j++)
                {
                    Vector3 target = j >= 2 && j < count - 2
                        ? ((at[j - 1] + at[j + 1]) * 4f - at[j - 2] - at[j + 2]) / 6f
                        : (at[j - 1] + at[j + 1]) / 2f;
                    int i = j * Stride;
                    Vector3 move = target - at[j];
                    float side = sides[j] + Push * (move.X * right[j].X + move.Y * right[j].Y);
                    sides[j] = Math.Max(low[i], Math.Min(high[i], side));
                    at[j] = road.Points[i] + right[j] * sides[j];
                }
            }
            var result = new float[n];
            for (int i = 0; i < n; i++)
            {
                int j = Math.Min(count - 1, i / Stride);
                float part = (i % Stride) / (float)Stride;
                result[i] = j + 1 < count ? sides[j] + (sides[j + 1] - sides[j]) * part : sides[j];
            }
            return result;
        }

        /// <summary>1/m at each point of the road's line, for a path at sides, positive left.</summary>
        public static float[] Bends(Line road, float[] sides)
        {
            const int Reach = 5;
            int n = road.Points.Length;
            var path = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                path[i] = road.Points[i] + Flatland.Right(road.Tangents[i]) * sides[i];
            }
            var bends = new float[n];
            for (int i = 0; i < n; i++)
            {
                int a = Math.Max(0, i - Reach), b = Math.Min(n - 1, i + Reach);
                if (i - a < 2 || b - i < 2)
                {
                    bends[i] = road.Curvature[i];
                    continue;
                }
                Vector3 before = path[i] - path[a], after = path[b] - path[i];
                bends[i] = Flatland.Turn(Flatland.Flat(before), Flatland.Flat(after)) * 2f / Math.Max(1f, before.Length() + after.Length());
            }
            return bends;
        }
    }
}
