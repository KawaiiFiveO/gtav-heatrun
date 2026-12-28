using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    enum TurnKind { Straight, KeepLeft, KeepRight, Left, Right, SharpLeft, SharpRight, UTurn }

    /// <summary>What to do at a junction.</summary>
    struct GpsTurn
    {
        /// <summary>To it, m.</summary>
        public float Distance;
        /// <summary>From it to the goal, m.</summary>
        public float Left;
        public TurnKind Kind;
        /// <summary>Hash of the name of the road to take; 0 for none.</summary>
        public uint Street;

        public bool IsFork => Kind <= TurnKind.KeepRight;
    }

    /// <summary>A way over the street map to a goal, with its turns. No game calls.</summary>
    sealed class StreetRoute
    {
        readonly StreetMap map;
        readonly IReadOnlyList<StreetArc> roads;
        /// <summary>Distance of each road's start from the first one's, m; and time, s.</summary>
        readonly float[] starts, times;
        readonly List<Vector3> points = new List<Vector3>();
        /// <summary>Of each point, from the first road's start, m.</summary>
        readonly List<float> along = new List<float>();
        readonly List<GpsTurn> turns = new List<GpsTurn>();
        readonly float goalAlong, goalTime;
        /// <summary>startAlong and endAlong are on the first and the last road, m. around is for a player who has to turn around first; off is how far they are from the road; joins is for one off all roads.</summary>
        public StreetRoute(StreetMap map, IReadOnlyList<StreetArc> roads, float startAlong, float endAlong, GpsGoal goal, bool around, float off, bool joins = false)
        {
            this.map = map;
            this.roads = roads;
            Start = startAlong;
            Goal = goal;
            StartOff = off;
            Joins = joins;
            Around = around;
            starts = new float[roads.Count];
            times = new float[roads.Count];
            for (int r = 0; r < roads.Count; r++)
            {
                if (r > 0)
                {
                    starts[r] = starts[r - 1] + roads[r - 1].Length;
                    times[r] = times[r - 1] + roads[r - 1].Time + StreetSearch.TurnTime(roads[r - 1], roads[r]);
                }
                for (int i = r == 0 ? 0 : 1; i < roads[r].Points.Length; i++)
                {
                    points.Add(roads[r].Points[i]);
                    along.Add(starts[r] + roads[r].Along[i]);
                }
            }
            goalAlong = starts[roads.Count - 1] + endAlong;
            goalTime = TimeAt(goalAlong);
            if (around)
            {
                turns.Add(new GpsTurn { Distance = startAlong, Kind = TurnKind.UTurn, Street = roads[0].Street });
            }
            FindTurns();
        }

        public GpsGoal Goal { get; }

        /// <summary>Where the player was on it, from the first road's start, m, and how far from it.</summary>
        public float Start { get; }
        public float StartOff { get; }

        /// <summary>The player was off all roads, and has to get to its start first.</summary>
        public bool Joins { get; }

        /// <summary>The player has to turn around at its start.</summary>
        public bool Around { get; }

        public IReadOnlyList<StreetArc> Roads => roads;

        /// <summary>From a place on it to the goal, m, and s.</summary>
        public float Left(float at) => Math.Max(0f, goalAlong - at);

        public float TimeLeft(float at) => Math.Max(0f, goalTime - TimeAt(at)) + (Around && at <= Start ? StreetSearch.Around : 0f);

        public bool HasTurnAround => turns.Any(t => t.Kind == TurnKind.UTurn);

        float TimeAt(float at)
        {
            int r = RoadAt(at);
            return times[r] + roads[r].Time * Math.Min(1f, (at - starts[r]) / roads[r].Length);
        }

        int RoadAt(float at) => Math.Max(0, Array.FindLastIndex(starts, s => s <= at));

        /// <summary>
        /// The nearest place on it, not far from the last one, last; off is m to it, and way the route's direction. Where the route
        /// comes back along a road, facing, the player's direction, tells which way they're on; zero for not known.
        /// </summary>
        public float Follow(Vector3 position, float last, Vector3 facing, out float off, out Vector3 way)
        {
            // Going the other way, and far along from the last place, count as this much farther, m.
            const float Behind = 60f, Ahead = 400f, Level = 8f, Opposite = 30f, Jump = 30f, Jumped = 10f;
            float at = last, least = float.MaxValue;
            off = float.MaxValue;
            way = Vector3.Zero;
            for (int i = Math.Max(1, along.FindIndex(a => a >= last - Behind)); i < points.Count && along[i - 1] <= last + Ahead; i++)
            {
                Vector3 link = points[i] - points[i - 1];
                float far = StreetMap.Away(position, points[i - 1], link, out float part, out float rise);
                far += rise > Level ? rise : 0f;
                float place = along[i - 1] + part * (along[i] - along[i - 1]);
                Vector3 toward = Flatland.Flat(link);
                float cost = far + Opposite * Math.Max(0f, -Vector3.Dot(toward, facing)) + (Math.Abs(place - last) > Jump ? Jumped : 0f);
                if (cost < least)
                {
                    least = cost;
                    off = far;
                    at = place;
                    way = toward;
                }
            }
            return at;
        }

        /// <summary>The next turns from a place on it. Turning around at its start is the first until turned.</summary>
        public List<GpsTurn> Turns(float at, int most, bool turned = false) =>
            turns.Where((t, i) => Around && i == 0 ? !turned : t.Distance >= at).Take(most)
                .Select(t => new GpsTurn { Distance = t.Distance <= Start ? 0f : t.Distance - at, Left = goalAlong - t.Distance, Kind = t.Kind, Street = t.Street }).ToList();

        /// <summary>From a place on it, over reach, m, or up to the goal.</summary>
        public List<Vector3> Line(float at, float reach)
        {
            float end = Math.Min(goalAlong, at + reach);
            var line = new List<Vector3> { PointAt(at) };
            for (int i = 0; i < points.Count; i++)
            {
                if (along[i] > at && along[i] < end)
                {
                    line.Add(points[i]);
                }
            }
            line.Add(PointAt(end));
            return line;
        }

        public Vector3 PointAt(float at)
        {
            int r = RoadAt(at);
            return roads[r].PointAt(at - starts[r]);
        }

        /// <summary>From a direction to another, below 0 to the left, deg.</summary>
        public static float Angle(Vector3 from, Vector3 to) =>
            (float)(Math.Atan2(Vector3.Dot(to, Flatland.Right(from)), Vector3.Dot(to, from)) * 180.0 / Math.PI);

        void FindTurns()
        {
            // Junctions this close are one, as with a street that has a median, m.
            const float Together = 30f;
            var group = new List<int>();
            for (int r = 1; r <= roads.Count; r++)
            {
                bool counts = r < roads.Count && starts[r] < goalAlong && starts[r] > Start && (roads[r].Index == roads[r - 1].Back || Others(r).Any());
                if (group.Count > 0 && (r == roads.Count || (counts && starts[r] - starts[group[group.Count - 1]] > Together)))
                {
                    AddTurn(group);
                    group.Clear();
                }
                if (counts)
                {
                    group.Add(r);
                }
            }
        }

        /// <summary>Roads that part from the route where a road of it starts.</summary>
        IEnumerable<StreetArc> Others(int r) => map.Leaving(roads[r].From).Where(a => a != roads[r] && a.Index != roads[r - 1].Back && !a.LaneChange);

        void AddTurn(List<int> group)
        {
            // Clear of the junction itself, m; and angles, deg.
            const float Near = 5f, Far = 30f, Turning = 40f, Sharp = 115f, Back = 155f, Clear = 60f;
            int first = group[0], last = group[group.Count - 1];
            if (group.FirstOrDefault(r => roads[r].Index == roads[r - 1].Back) is int around && around > 0)
            {
                Add(around, TurnKind.UTurn);
                return;
            }
            Vector3 before = Flatland.Flat(PointAt(starts[first] - Near) - PointAt(starts[first] - Far)), after = Flatland.Flat(PointAt(starts[last] + Far) - PointAt(starts[last] + Near));
            float angle = Angle(before, after);
            if (Math.Abs(angle) >= Back)
            {
                Add(first, TurnKind.UTurn, last);
            }
            else if (Math.Abs(angle) >= Sharp)
            {
                Add(first, angle < 0f ? TurnKind.SharpLeft : TurnKind.SharpRight, last);
            }
            else if (Math.Abs(angle) >= Turning)
            {
                Add(first, angle < 0f ? TurnKind.Left : TurnKind.Right, last);
            }
            else if (group.Any(r => Math.Abs(Own(r)) >= Clear))
            {
                // Left and right again, or the other way around.
                foreach (int r in group.Where(r => Math.Abs(Own(r)) >= Turning))
                {
                    Add(r, Own(r) < 0f ? TurnKind.Left : TurnKind.Right);
                }
            }
            else
            {
                foreach (int r in group)
                {
                    if (Fork(r, before, angle) is TurnKind kind)
                    {
                        Add(r, kind);
                        return;
                    }
                }
            }
        }

        float Own(int r) => Angle(roads[r - 1].WayOut, roads[r].WayIn);

        /// <summary>named is the road whose name to give, or the first after it that has one.</summary>
        void Add(int r, TurnKind kind, int named = -1)
        {
            const float Unnamed = 1200f;
            uint street = 0;
            for (int n = Math.Max(r, named); n < roads.Count && street == 0 && starts[n] < starts[r] + Unnamed; n++)
            {
                street = roads[n].Street;
            }
            turns.Add(new GpsTurn { Distance = starts[r], Kind = kind, Street = street });
        }

        /// <summary>Side to keep to where another road goes on about the same way; null where the way is clear.</summary>
        TurnKind? Fork(int r, Vector3 before, float angle)
        {
            const float Beside = 50f, Straighter = 5f;
            bool left = false, right = false;
            foreach (StreetArc other in Others(r))
            {
                float turn = Angle(before, other.WayIn);
                // Going on along the better road needs no word.
                if (Math.Abs(turn) > Beside || roads[r].Kind < other.Kind || (roads[r].Kind == other.Kind && !other.Highway && Math.Abs(turn) > Math.Abs(angle) + Straighter))
                {
                    continue;
                }
                float side = Parting(starts[r], other);
                left |= side < 0f;
                right |= side > 0f;
            }
            return left && right ? TurnKind.Straight : left ? TurnKind.KeepRight : right ? TurnKind.KeepLeft : (TurnKind?)null;
        }

        /// <summary>Side another road leaves the route on, below 0 for left; 0 where it doesn't, or soon joins it again.</summary>
        float Parting(float at, StreetArc other)
        {
            const float Apart = 8f, Step = 20f, Farthest = 240f, Later = 300f;
            for (float d = Step; d <= Farthest; d += Step)
            {
                Vector3 gap = Between(at, other, d);
                if (gap.Length() >= Apart)
                {
                    return Between(at, other, Later).Length() < Apart ? 0f : Vector3.Dot(gap, Flatland.Right(Flatland.Flat(PointAt(at + d + Step) - PointAt(at + d - Step))));
                }
            }
            return 0f;
        }

        /// <summary>From the route to a place on a road that leaves it, m from there.</summary>
        Vector3 Between(float at, StreetArc other, float distance)
        {
            const float Around = 80f, Step = 4f;
            Vector3 place = StraightOn(other, distance), best = Vector3.Zero;
            float nearest = float.MaxValue;
            for (float d = Math.Max(0f, distance - Around); d <= distance + Around; d += Step)
            {
                Vector3 gap = Flatland.Flatten(place - PointAt(at + d));
                if (gap.Length() < nearest)
                {
                    nearest = gap.Length();
                    best = gap;
                }
            }
            return best;
        }

        /// <summary>m from a road's start, straight on at junctions.</summary>
        Vector3 StraightOn(StreetArc road, float distance)
        {
            while (distance > road.Length)
            {
                StreetArc next = map.Leaving(road.To).Where(a => a.Index != road.Back && !a.LaneChange).OrderByDescending(a => Vector3.Dot(a.WayIn, road.WayOut)).FirstOrDefault();
                if (next == null)
                {
                    break;
                }
                distance -= road.Length;
                road = next;
            }
            return road.PointAt(distance);
        }
    }
}
