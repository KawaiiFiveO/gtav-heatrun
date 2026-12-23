using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Length and width of a car, m.</summary>
    readonly struct CarSize
    {
        public readonly float Length, Width;

        public CarSize(float length, float width)
        {
            Length = length;
            Width = width;
        }
    }

    /// <summary>A car, cone, or barrier of a roadblock: its middle to the right of the road's node and past it, m, and its turn from the road's way, deg to the left.</summary>
    struct BlockPart
    {
        public float Side, Past, Turn;
    }

    /// <summary>A roadblock's cars, cones, and barriers, and the gap between them to drive through, to the right of the road's node, m.</summary>
    sealed class BlockLayout
    {
        /// <summary>The first row across the road, and the one behind it.</summary>
        public readonly List<BlockPart> Front = new List<BlockPart>(), Back = new List<BlockPart>(), Cones = new List<BlockPart>(), Barriers = new List<BlockPart>();
        public CarSize FrontCar;
        public float GapLeft, GapRight;
        /// <summary>The road's edges.</summary>
        public float Left, Right;
        /// <summary>Side of the road the gap is on, -1 for left, 0 for the middle, and 1 for right.</summary>
        public int GapSide;

        public float Gap => GapRight - GapLeft;
        /// <summary>Width that's open beside the front cars, aside from the gap and openings too narrow for a car, m.</summary>
        public float Open;
    }

    /// <summary>Where a roadblock can be, and how its cars stand: across the whole road, aside from a gap to drive through. No game calls.</summary>
    static class RoadblockPlan
    {
        /// <summary>Usual police cars.</summary>
        public static readonly CarSize Usual = new CarSize(5.2f, 2.1f);
        /// <summary>The road is this wide, m; with less, there's no room for a car on each side of the gap.</summary>
        public const float LeastWide = 14.5f, MostWide = 30f;
        /// <summary>The player sees it from this far, m, over a road that bends and rises by at most this much, m; the HUD shows it sooner.</summary>
        const float Seen = 160f, MostBend = 20f, MostRise = 4f;
        /// <summary>Cars are turned at least and at most this much across the road, deg.</summary>
        const float LeastTurn = 40f, MostTurn = 85f;
        /// <summary>The second row stands this far past the first, m.</summary>
        const float Behind = 7.5f;
        /// <summary>Width left open between two cars, or a car and the road's edge, at most, m; nothing gets through.</summary>
        const float MostOpen = 1.2f;
        /// <summary>The gap can be wider than asked for by this, to fit the cars, m.</summary>
        const float MostWider = 1.5f;

        /// <summary>
        /// The first place from from to to, m, that the player sees in time, with known edges that stay the same around it; null
        /// for none. ahead gives the node a distance ahead on the player's road, null past its end.
        /// </summary>
        public static float? Find(Func<float, RoadNode?> ahead, float from, float to)
        {
            const float Step = 25f;
            for (float at = from; at <= to; at += Step)
            {
                if (ahead(at) is RoadNode node && node.Highway && IsEven(ahead, at) && IsOpen(ahead, at))
                {
                    return at;
                }
            }
            return null;
        }

        /// <summary>
        /// Paved edges at a node, to the right of it, m: those recorded, or the lanes and some of the shoulders; null where
        /// they aren't known.
        /// </summary>
        public static (float Left, float Right)? EdgesAt(RoadNode node)
        {
            // Three in four recorded places have more, m.
            const float Shoulder = 2f;
            const int LeastLanes = 2;
            if (node.Course != null)
            {
                float middle = MiddleOf(node);
                return (middle + node.Course.Left[node.Place], middle + node.Course.Right[node.Place]);
            }
            Lanes lanes = node.Lanes;
            return lanes.TwoWay || lanes.Count < LeastLanes ? ((float, float)?)null : (lanes.First - Lanes.Width / 2f - Shoulder, lanes.Last + Lanes.Width / 2f + Shoulder);
        }

        /// <summary>Where the gap's middle can be, to the right of the node, m: where recorded laps drove, as the edges don't show dividers, or on the lanes.</summary>
        public static (float From, float To) DrivenAt(RoadNode node)
        {
            const float Inside = 1.5f;
            if (node.Course == null)
            {
                return (node.Lanes.First - Lanes.Width / 2f + Inside, node.Lanes.Last + Lanes.Width / 2f - Inside);
            }
            float middle = MiddleOf(node);
            List<float> laps = Enumerable.Range(0, node.Course.Lines).Where(l => node.Course.Grips[l] > 0f).Select(l => middle + node.Course.Side[l][node.Place]).ToList();
            return laps.Count == 0 ? (middle, middle) : (laps.Min(), laps.Max());
        }

        /// <summary>The recorded road's reference line, to the right of the node, m.</summary>
        static float MiddleOf(RoadNode node) => Vector3.Dot(node.Course.Points[node.Place] - node.Position, Flatland.Right(node.Direction));

        /// <summary>No exits, dividers, or narrow spots begin or end there.</summary>
        static bool IsEven(Func<float, RoadNode?> ahead, float at)
        {
            const float Around = 40f, Step = 20f, MostChange = 2.5f;
            float least = float.MaxValue, most = float.MinValue;
            for (float d = -Around; d <= Around; d += Step)
            {
                if (!(ahead(at + d) is RoadNode node) || !(EdgesAt(node) is (float left, float right)))
                {
                    return false;
                }
                least = Math.Min(least, right - left);
                most = Math.Max(most, right - left);
            }
            return least >= LeastWide && most <= MostWide && most - least <= MostChange;
        }

        static bool IsOpen(Func<float, RoadNode?> ahead, float at)
        {
            const float Step = 20f;
            if (!(ahead(at - Seen) is RoadNode first) || !(ahead(at) is RoadNode last))
            {
                return false;
            }
            Vector3 line = last.Position - first.Position, right = Flatland.Right(Flatland.Flat(line));
            for (float back = Seen - Step; back > 0f; back -= Step)
            {
                if (!(ahead(at - back) is RoadNode node))
                {
                    return false;
                }
                Vector3 gap = node.Position - first.Position;
                if (Math.Abs(Vector3.Dot(gap, right)) > MostBend || gap.Z - line.Z * (1f - back / Seen) > MostRise)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Two rows of cars over a road between its edges, m, with a gap of gap, m, or some more, around a place from from to to,
        /// m, or close to it; cones lead to it, and barriers stand before the cars. front and back are the rows' cars. Null where
        /// there's no room for a front car on each side.
        /// </summary>
        public static BlockLayout Make((float Left, float Right) road, (float From, float To) driven, float gap, Random random, CarSize front, CarSize back)
        {
            // The gap's middle can be this far from where laps drove, m.
            const float Off = 3f, Step = 0.25f, OpenCost = 4f;
            float least = WidthAt(LeastTurn, front), widest = WidthAt(TurnFor(float.MaxValue, front), front) + MostOpen, low = float.MaxValue;
            float Open(float side) => Math.Max(0f, side - (int)(side / least) * widest);
            var best = new List<(float Left, float Right)>();
            for (float wider = 0f; wider <= MostWider; wider += 2f * Step)
            {
                for (float at = driven.From - Off; at <= driven.To + Off; at += Step)
                {
                    float left = at - (gap + wider) / 2f, right = left + gap + wider;
                    if (left - road.Left < least || road.Right - right < least)
                    {
                        continue;
                    }
                    float off = Math.Max(0f, Math.Max(driven.From - at, at - driven.To)), cost = wider + off + OpenCost * (Open(left - road.Left) + Open(road.Right - right));
                    if (cost < low - 0.01f)
                    {
                        low = cost;
                        best.Clear();
                    }
                    if (cost < low + 0.01f)
                    {
                        best.Add((left, right));
                    }
                }
            }
            if (best.Count == 0)
            {
                return null;
            }
            (float gapLeft, float gapRight) = best[random.Next(best.Count)];
            float middle = (gapLeft + gapRight - road.Left - road.Right) / 2f;
            var layout = new BlockLayout
            {
                FrontCar = front,
                Left = road.Left,
                Right = road.Right,
                GapLeft = gapLeft,
                GapRight = gapRight,
                GapSide = Math.Abs(middle) < (road.Right - road.Left) / 8f ? 0 : Math.Sign(middle),
                Open = Open(gapLeft - road.Left) + Open(road.Right - gapRight),
            };
            foreach ((float from, float to, float way) in new[] { (road.Left, gapLeft, 1f), (gapRight, road.Right, -1f) })
            {
                Fill(layout.Front, from, to, 0f, way, front);
                Fill(layout.Back, from, to, Behind, -way, back);
            }
            AddCones(layout);
            const float Before = 5.5f;
            layout.Barriers.AddRange(layout.Front.Select(c => new BlockPart { Side = c.Side, Past = c.Past - Before }));
            return layout;
        }

        /// <summary>A row of cars over a part of the road, turned to way's side, as many as there's room for.</summary>
        static void Fill(List<BlockPart> row, float from, float to, float past, float way, CarSize car)
        {
            int count = Math.Max(1, (int)((to - from) / WidthAt(LeastTurn, car)));
            float part = (to - from) / count, turn = TurnFor(part, car);
            for (int i = 0; i < count; i++)
            {
                row.Add(new BlockPart { Side = from + (i + 0.5f) * part, Past = past, Turn = turn * way });
            }
        }

        /// <summary>Two lines that lead to the gap, wider apart the farther they're from it.</summary>
        static void AddCones(BlockLayout layout)
        {
            const int Count = 6;
            const float First = 7f, Apart = 7f, Beside = 0.5f, Wider = 0.5f;
            for (int i = 0; i < Count; i++)
            {
                float past = -First - i * Apart, side = Beside + i * Wider;
                foreach (float at in new[] { layout.GapLeft - side, layout.GapRight + side })
                {
                    if (at > layout.Left && at < layout.Right)
                    {
                        layout.Cones.Add(new BlockPart { Side = at, Past = past });
                    }
                }
            }
        }

        /// <summary>Road's width a car takes up, turned by turn, deg, m.</summary>
        public static float WidthAt(float turn, CarSize car)
        {
            double angle = turn * Math.PI / 180.0;
            return (float)(Math.Abs(Math.Sin(angle)) * car.Length + Math.Abs(Math.Cos(angle)) * car.Width);
        }

        /// <summary>The turn that takes up the most of a part of the road, m, and fits, deg.</summary>
        static float TurnFor(float wide, CarSize car)
        {
            const float Step = 1f;
            float best = LeastTurn;
            for (float turn = LeastTurn; turn <= MostTurn; turn += Step)
            {
                float width = WidthAt(turn, car);
                best = width <= wide && width > WidthAt(best, car) ? turn : best;
            }
            return best;
        }
    }

    /// <summary>When the next roadblock comes. No game calls.</summary>
    sealed class RoadblockTimer
    {
        /// <summary>From the start of a chase, at least, s.</summary>
        const float First = 8f;
        float rest = First;

        /// <summary>chase is one at a Heat level with roadblocks.</summary>
        public bool IsDue(float dt, bool chase)
        {
            rest = Math.Max(chase ? 0f : First, rest - dt);
            return chase && rest <= 0f;
        }

        /// <summary>every is the time until the next one, s.</summary>
        public void Done(float every) => rest = every;

        /// <summary>For a new run.</summary>
        public void Reset() => rest = First;
    }
}
