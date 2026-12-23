using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>A solid arrow made of thin rows, as the game's scripts can only draw upright rectangles. No game calls.</summary>
    static class ArrowShape
    {
        const int Rows = 44;
        /// <summary>Points up, with its middle at 0, 0 and y upward, in a box of 1 by 1. The head's edges are upright and level once it's turned by 45 deg.</summary>
        static readonly (float X, float Y)[] Up = { (0f, 0.5f), (0.42f, 0.08f), (0.13f, 0.08f), (0.13f, -0.5f), (-0.13f, -0.5f), (-0.13f, 0.08f), (-0.42f, 0.08f) };
        static readonly Dictionary<(int, float), List<(float X, float Y, float Width)>> Made = new Dictionary<(int, float), List<(float, float, float)>>();

        /// <summary>Height of a row.</summary>
        public static float RowHeight(float edge) => (1f + 2f * edge) / Rows;

        /// <summary>
        /// Rows from their left end and top, from the arrow's middle with y downward. side is -1 for up and to the left, 0 for
        /// up, and 1 for up and to the right; edge makes it larger all around, for an outline.
        /// </summary>
        public static List<(float X, float Y, float Width)> Of(int side, float edge)
        {
            if (!Made.TryGetValue((side, edge), out List<(float, float, float)> rows))
            {
                Made[(side, edge)] = rows = Fill(Turned(Grown(Up, edge), side * Math.PI / 4.0), edge);
            }
            return rows;
        }

        /// <summary>Each corner moved outward, so that every side is edge farther out; corners go clockwise.</summary>
        static (float X, float Y)[] Grown((float X, float Y)[] shape, float edge)
        {
            var grown = new (float, float)[shape.Length];
            for (int i = 0; i < shape.Length; i++)
            {
                (float X, float Y) before = shape[(i + shape.Length - 1) % shape.Length], at = shape[i], after = shape[(i + 1) % shape.Length];
                (double ax, double ay) = Outward(before, at);
                (double bx, double by) = Outward(at, after);
                double both = 1.0 + ax * bx + ay * by;
                grown[i] = ((float)(at.X + edge * (ax + bx) / both), (float)(at.Y + edge * (ay + by) / both));
            }
            return grown;
        }

        static (double X, double Y) Outward((float X, float Y) from, (float X, float Y) to)
        {
            double x = to.X - from.X, y = to.Y - from.Y, length = Math.Sqrt(x * x + y * y);
            return (-y / length, x / length);
        }

        static (float X, float Y)[] Turned((float X, float Y)[] shape, double angle)
        {
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            return Array.ConvertAll(shape, p => ((float)(p.X * cos + p.Y * sin), (float)(p.Y * cos - p.X * sin)));
        }

        static List<(float X, float Y, float Width)> Fill((float X, float Y)[] shape, float edge)
        {
            var rows = new List<(float, float, float)>();
            float height = RowHeight(edge), top = 0.5f + edge;
            for (int row = 0; row < Rows; row++)
            {
                float y = top - (row + 0.5f) * height;
                var crossings = new List<float>();
                for (int i = 0; i < shape.Length; i++)
                {
                    (float X, float Y) a = shape[i], b = shape[(i + 1) % shape.Length];
                    if (a.Y > y != b.Y > y)
                    {
                        crossings.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                    }
                }
                crossings.Sort();
                for (int i = 0; i + 1 < crossings.Count; i += 2)
                {
                    rows.Add((crossings[i], -top + row * height, crossings[i + 1] - crossings[i]));
                }
            }
            return rows;
        }
    }
}
