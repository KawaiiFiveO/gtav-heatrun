using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A car of a roadblock: its middle to the right of the road's node and past it, m, and its turn from the road's way, deg to the left.</summary>
    struct BlockCar
    {
        public float Side, Past, Turn;
    }

    /// <summary>A roadblock's cars, and the gap between them to drive through, to the right of the road's node, m.</summary>
    sealed class BlockLayout
    {
        public readonly List<BlockCar> Cars = new List<BlockCar>();
        public float GapLeft, GapRight;
        /// <summary>Side of the road the gap is on, -1 for left, 0 for the middle, and 1 for right.</summary>
        public int GapSide;
    }

    /// <summary>Where a roadblock can be, and how its cars stand. There's always a gap to drive through. No game calls.</summary>
    static class RoadblockPlan
    {
        /// <summary>Largest police cars, m.</summary>
        public const float CarLength = 5.6f, CarWidth = 2.2f;
        /// <summary>Lanes needed for cars and a gap.</summary>
        const int LeastLanes = 2;
        /// <summary>Cars stand up to this far beside the lanes, and the least width of a part that's blocked, m.</summary>
        const float Edge = 0.5f, LeastBlocked = 4.4f;
        /// <summary>The player sees it from this far, m, over a road that bends and rises by at most this much, m.</summary>
        const float Seen = 280f, MostBend = 12f, MostRise = 2f;
        /// <summary>Another car stands this far past the others, m, behind the wider part.</summary>
        const float Behind = 7f;
        const float SupportTurn = 35f;
        /// <summary>The gap is up to this far from the middle, m, on three lanes or more.</summary>
        const float MostShift = 2.5f;

        /// <summary>
        /// The first place from from to to, m, that the player sees in time, with the same lanes before and after; null for
        /// none. ahead gives the node a distance ahead on the player's road, null past its end.
        /// </summary>
        public static float? Find(Func<float, RoadNode?> ahead, float from, float to)
        {
            const float Step = 50f, Same = 40f;
            for (float at = from; at <= to; at += Step)
            {
                if (ahead(at) is RoadNode node && node.Highway && node.Lanes.Count >= LeastLanes
                    && ahead(at - Same) is RoadNode before && ahead(at + Same) is RoadNode after && before.Lanes.Count == node.Lanes.Count && after.Lanes.Count == node.Lanes.Count
                    && IsOpen(ahead, at))
                {
                    return at;
                }
            }
            return null;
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
        /// Cars over a road's lanes, with a gap of gap, m, or the most that leaves room for a car. It's on a side of two lanes, and
        /// about in the middle of more: from the far side, it's too far to get there at speed.
        /// </summary>
        public static BlockLayout Make(Lanes lanes, float gap, Random random)
        {
            float left = lanes.First - Lanes.Width / 2f, right = lanes.Last + Lanes.Width / 2f;
            // Not over the middle of a two-way road.
            float edge = lanes.TwoWay ? 0f : Edge, from = left - edge, to = right + Edge;
            bool middle = lanes.Count > LeastLanes;
            gap = Math.Min(gap, to - from - (middle ? 2f * LeastBlocked : LeastBlocked + Edge));
            float spare = right - left - gap;
            float most = Math.Max(0f, Math.Min(MostShift, spare / 2f + edge - LeastBlocked));
            var layout = new BlockLayout { GapSide = middle ? 0 : random.Next(2) * 2 - 1 };
            layout.GapLeft = left + (middle ? spare / 2f + most * (2f * (float)random.NextDouble() - 1f) : layout.GapSide < 0 ? 0f : spare);
            layout.GapRight = layout.GapLeft + gap;
            Fill(layout, from, layout.GapLeft, -1);
            Fill(layout, layout.GapRight, to, 1);
            // Out of the gap, behind the wider part.
            bool onLeft = layout.GapLeft - from > to - layout.GapRight;
            float support = onLeft ? (from + layout.GapLeft) / 2f : (layout.GapRight + to) / 2f, wide = onLeft ? layout.GapLeft - from : to - layout.GapRight;
            layout.Cars.Add(new BlockCar { Side = support, Past = Behind, Turn = Math.Min(SupportTurn, TurnFor(wide)) });
            return layout;
        }

        /// <summary>Cars next to each other over a part of the road, from the gap outward, side is the part's.</summary>
        static void Fill(BlockLayout layout, float from, float to, int side)
        {
            float wide = to - from;
            if (wide < LeastBlocked)
            {
                return;
            }
            int count = Math.Max(1, (int)Math.Round(wide / CarLength));
            float each = Math.Min(wide / count, WidthAt(90f));
            for (int i = 0; i < count; i++)
            {
                float away = (i + 0.5f) * each;
                layout.Cars.Add(new BlockCar { Side = side < 0 ? to - away : from + away, Turn = TurnFor(each) * ((i + (side < 0 ? 0 : 1)) % 2 == 0 ? 1f : -1f) });
            }
        }

        /// <summary>Road's width a car takes up, turned by turn, deg, m.</summary>
        public static float WidthAt(float turn)
        {
            double angle = turn * Math.PI / 180.0;
            return (float)(Math.Abs(Math.Sin(angle)) * CarLength + Math.Abs(Math.Cos(angle)) * CarWidth);
        }

        /// <summary>The most turned a car can be to take up no more than wide, m, 0 to 90 deg.</summary>
        static float TurnFor(float wide)
        {
            const float Step = 2f;
            if (wide >= CarLength)
            {
                return 90f;
            }
            float turn = 0f;
            while (turn + Step <= 60f && WidthAt(turn + Step) <= wide)
            {
                turn += Step;
            }
            return turn;
        }
    }

    /// <summary>When the next roadblock comes. No game calls.</summary>
    sealed class RoadblockTimer
    {
        /// <summary>From the start of a chase, at least, s.</summary>
        const float First = 20f;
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
