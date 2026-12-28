using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A vehicle from above: its middle, direction with no slope, and half its size, m.</summary>
    struct CarBox
    {
        public Vector3 Middle, Way;
        public float HalfWidth, HalfLength, HalfHeight;

        /// <summary>Top-down distance between two, m: 0 when they overlap, and MaxValue on roads above each other.</summary>
        public static float Gap(CarBox a, CarBox b)
        {
            const float MostHeight = 0.5f;
            if (Math.Abs(a.Middle.Z - b.Middle.Z) - a.HalfHeight - b.HalfHeight >= MostHeight)
            {
                return float.MaxValue;
            }
            Vector2[] first = a.Corners(), second = b.Corners();
            if (!Separates(first, second) && !Separates(second, first))
            {
                return 0f;
            }
            float best = float.MaxValue;
            for (int i = 0; i < first.Length; i++)
            {
                for (int j = 0; j < second.Length; j++)
                {
                    best = Math.Min(best, Math.Min(ToSide(first[i], second[j], second[(j + 1) % second.Length]), ToSide(second[i], first[j], first[(j + 1) % first.Length])));
                }
            }
            return best;
        }

        Vector2[] Corners()
        {
            Vector3 middle = Middle, along = Way * HalfLength, across = Flatland.Right(Way) * HalfWidth;
            Vector2 At(Vector3 offset) => new Vector2(middle.X + offset.X, middle.Y + offset.Y);
            return new[] { At(along + across), At(along - across), At(-along - across), At(across - along) };
        }

        /// <summary>A side of the first has all of the second beyond it.</summary>
        static bool Separates(Vector2[] first, Vector2[] second)
        {
            for (int i = 0; i < first.Length; i++)
            {
                Vector2 side = first[(i + 1) % first.Length] - first[i];
                float Along(Vector2 p) => p.X * -side.Y + p.Y * side.X;
                if (first.Max(Along) < second.Min(Along) || second.Max(Along) < first.Min(Along))
                {
                    return true;
                }
            }
            return false;
        }

        static float ToSide(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 side = to - from, gap = point - from;
            float along = Math.Max(0f, Math.Min(1f, (gap.X * side.X + gap.Y * side.Y) / Math.Max(1e-6f, side.LengthSquared())));
            return (gap - side * along).Length();
        }
    }

    /// <summary>A driven vehicle near the player's car: gap between both, m, and relative speed, m/s.</summary>
    struct NearCar
    {
        public int Id;
        public float Gap, Speed;
        public bool Touching;
    }

    /// <summary>Vehicles that pass the player's car closely, with no contact. No game calls.</summary>
    sealed class NearMisses
    {
        /// <summary>A pass ends this much over the largest gap, m.</summary>
        const float Leave = 1f;

        sealed class Pass
        {
            public float Speed;
            public bool Touched;
        }

        readonly HeatConfig config;
        readonly Dictionary<int, Pass> passes = new Dictionary<int, Pass>();

        public NearMisses(HeatConfig config)
        {
            this.config = config;
        }

        /// <summary>One frame, with every vehicle near. Returns the passes that ended as near misses.</summary>
        public int Update(IReadOnlyCollection<NearCar> cars)
        {
            foreach (NearCar car in cars)
            {
                if (!passes.TryGetValue(car.Id, out Pass pass))
                {
                    if (car.Gap >= config.NearMissGap)
                    {
                        continue;
                    }
                    passes[car.Id] = pass = new Pass();
                }
                pass.Speed = Math.Max(pass.Speed, car.Speed);
                pass.Touched |= car.Touching;
            }
            var close = new HashSet<int>(cars.Where(c => c.Gap <= config.NearMissGap + Leave).Select(c => c.Id));
            int misses = 0;
            foreach (int gone in passes.Keys.Where(id => !close.Contains(id)).ToList())
            {
                misses += !passes[gone].Touched && passes[gone].Speed >= config.NearMissSpeed ? 1 : 0;
                passes.Remove(gone);
            }
            return misses;
        }

        public void Clear() => passes.Clear();
    }
}
