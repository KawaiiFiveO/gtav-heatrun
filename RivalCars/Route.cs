using System;
using System.Collections.Generic;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    readonly struct RoadNode
    {
        public const int HighwayFlag = GameApi.HighwayFlag;
        public readonly Vector3 Position;
        /// <summary>Direction of travel past the node, flat, unit length.</summary>
        public readonly Vector3 Direction;
        public readonly int Flags;
        public readonly Lanes Lanes;
        /// <summary>The recorded road here, and the place on it; null for none.</summary>
        public readonly Course Course;
        public readonly int Place;

        public RoadNode(Vector3 position, Vector3 direction, int flags) : this(position, direction, flags, Lanes.OneWay(1), null, 0)
        {
        }

        RoadNode(Vector3 position, Vector3 direction, int flags, Lanes lanes, Course course, int place)
        {
            Course = course;
            Place = place;
            Position = position;
            Direction = direction;
            Flags = flags;
            Lanes = lanes;
        }

        public RoadNode With(Lanes lanes) => new RoadNode(Position, Direction, Flags, lanes, Course, Place);

        public RoadNode On(Course course, int place) => new RoadNode(Position, Direction, Flags, Lanes, course, place);

        public RoadNode At(Vector3 position, Vector3 direction) => new RoadNode(position, direction, Flags, Lanes, Course, Place);

        public RoadNode Facing(Vector3 direction) => new RoadNode(Position, direction, Flags, Lanes, Course, Place);

        /// <summary>The same road seen from a node this far to the right, m.</summary>
        public RoadNode Moved(float right, Vector3 way) => new RoadNode(Position + Flatland.Right(way) * right, Direction, Flags, Lanes.Moved(-right), Course, Place);

        /// <summary>The point offset m to the right of the node.</summary>
        public Vector3 Beside(float offset) => Position + new Vector3(Direction.Y, -Direction.X, 0f) * offset;

        public bool Highway => Flags >= 0 && (Flags & HighwayFlag) != 0;
    }

    /// <summary>Road node lookups.</summary>
    static class Roads
    {
        /// <summary>Nodes checked around each point.</summary>
        const int Checked = 12;
        const float MaxTurn = 45f, MaxSeedDistance = 60f;
        /// <summary>Distance from one node to the next, and the height between them, m.</summary>
        const float MinStep = 12f, MaxStep = 160f, MaxRise = 15f;
        /// <summary>A node with no highway flag must be this close to straight ahead, deg; it's used only with no highway node.</summary>
        const float MaxOffHighwayTurn = 20f;
        /// <summary>Added to the score of a node with no highway flag; above any highway node's score.</summary>
        const float OffHighwayScore = 1000f;
        static readonly float[] StepPoints = { 30f, 60f, 100f, 150f };

        public static Vector3 Flat(Vector3 v)
        {
            float length = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
            return length < 0.001f ? Vector3.Zero : new Vector3(v.X / length, v.Y / length, 0f);
        }

        /// <summary>Angle between two flat unit vectors, deg.</summary>
        public static float Angle(Vector3 a, Vector3 b) =>
            (float)(Math.Acos(Math.Max(-1.0, Math.Min(1.0, a.X * b.X + a.Y * b.Y))) * 180.0 / Math.PI);

        public static Vector3 HeadingVector(float heading)
        {
            double h = heading * Math.PI / 180.0;
            return new Vector3((float)-Math.Sin(h), (float)Math.Cos(h), 0f);
        }

        public static float HeadingOf(Vector3 direction) => (float)(Math.Atan2(-direction.X, direction.Y) * 180.0 / Math.PI);

        /// <summary>Lanes along the link from a to b, in that direction; fallback when the nearest link is another road's.</summary>
        public static Lanes LanesBetween(RoadNode a, RoadNode b, Lanes fallback)
        {
            const float SameLink = 8f, SameDirection = 25f;
            Vector3 middle = (a.Position + b.Position) * 0.5f;
            var from = new OutputArgument();
            var to = new OutputArgument();
            var forward = new OutputArgument();
            var back = new OutputArgument();
            var width = new OutputArgument();
            if (!Function.Call<bool>(Hash.GET_CLOSEST_ROAD, middle.X, middle.Y, middle.Z, 1f, 1, from, to, forward, back, width, false))
            {
                return fallback;
            }
            Vector3 start = from.GetResult<Vector3>(), link = to.GetResult<Vector3>() - start, way = Flat(b.Position - a.Position);
            float turn = Angle(Flat(link), way);
            bool reversed = turn > 180f - SameDirection;
            Vector3 off = middle - start, along = Flat(link);
            if ((turn > SameDirection && !reversed) || Math.Abs(off.X * along.Y - off.Y * along.X) > SameLink || Math.Abs(off.Z) > SameLink + Math.Abs(link.Z))
            {
                return fallback;
            }
            int mine = reversed ? back.GetResult<int>() : forward.GetResult<int>(), other = reversed ? forward.GetResult<int>() : back.GetResult<int>();
            if (mine == 0 || other == 0)
            {
                return Lanes.OneWay(Math.Max(1, Math.Min(6, mine + other)));
            }
            return Lanes.Two(Math.Min(6, mine), Math.Max(0f, Math.Min(20f, width.GetResult<float>())));
        }

        static bool Nth(Vector3 at, int n, out Vector3 position, out Vector3 heading)
        {
            var pos = new OutputArgument();
            var head = new OutputArgument();
            var lanes = new OutputArgument();
            bool found = Function.Call<bool>(Hash.GET_NTH_CLOSEST_VEHICLE_NODE_WITH_HEADING, at.X, at.Y, at.Z, n, pos, head, lanes, 1, 3f, 0f);
            position = found ? pos.GetResult<Vector3>() : Vector3.Zero;
            heading = found ? HeadingVector(head.GetResult<float>()) : Vector3.Zero;
            return found;
        }

        /// <summary>The game has a node within reach, m, on the ground plane.</summary>
        public static bool NodeAt(Vector3 at, float reach) =>
            Nth(at, 1, out Vector3 position, out _) && Flatland.Flatten(position - at).Length() < reach;

        /// <summary>The nearest highway node whose traffic runs along direction.</summary>
        public static bool Nearest(Vector3 at, Vector3 direction, out RoadNode node)
        {
            direction = Flat(direction);
            for (int n = 1; n <= Checked; n++)
            {
                if (!Nth(at, n, out Vector3 position, out Vector3 heading) || position.DistanceTo(at) > MaxSeedDistance)
                {
                    break;
                }
                if (Angle(heading, direction) > MaxTurn)
                {
                    continue;
                }
                node = new RoadNode(position, heading, GameApi.NodeFlags(position));
                if (node.Highway)
                {
                    return true;
                }
            }
            node = default;
            return false;
        }

        /// <summary>
        /// The node after last, or before it when back is set: the one most in line with the road. Nodes with no highway
        /// flag are used only when there's no other, as some highways have nodes with no flag.
        /// </summary>
        public static bool Next(RoadNode last, bool back, out RoadNode next)
        {
            Vector3 walk = back ? -last.Direction : last.Direction;
            float best = float.MaxValue;
            next = default;
            foreach (float step in StepPoints)
            {
                Vector3 at = last.Position + walk * step;
                for (int n = 1; n <= Checked; n++)
                {
                    if (!Nth(at, n, out Vector3 position, out Vector3 heading))
                    {
                        break;
                    }
                    Vector3 delta = position - last.Position;
                    float distance = delta.Length();
                    if (distance < MinStep || distance > MaxStep || Math.Abs(delta.Z) > MaxRise)
                    {
                        continue;
                    }
                    Vector3 to = Flat(delta);
                    float turn = Angle(to, walk), headingTurn = Angle(heading, last.Direction);
                    // A two-way road's node can have the other direction's heading.
                    bool opposed = headingTurn > 180f - MaxTurn;
                    if (turn > MaxTurn || (headingTurn > MaxTurn && !opposed) || (opposed && turn > MaxOffHighwayTurn))
                    {
                        continue;
                    }
                    Vector3 direction = opposed ? (back ? -to : to) : heading;
                    var node = new RoadNode(position, direction, GameApi.NodeFlags(position));
                    if (!node.Highway && turn > MaxOffHighwayTurn)
                    {
                        continue;
                    }
                    float score = turn + (opposed ? 30f : headingTurn * 0.5f) + distance * 0.1f + (node.Highway ? 0f : OffHighwayScore);
                    if (score < best)
                    {
                        best = score;
                        next = node;
                    }
                }
                if (best < OffHighwayScore)
                {
                    return true;
                }
            }
            return best < float.MaxValue;
        }

        /// <summary>The node about distance m along the road from start, or behind it when back is set.</summary>
        public static bool Walk(RoadNode start, float distance, bool back, out RoadNode end)
        {
            end = start;
            float walked = 0f;
            while (walked < distance)
            {
                if (!Next(end, back, out RoadNode next))
                {
                    return false;
                }
                walked += next.Position.DistanceTo(end.Position);
                end = next;
            }
            return true;
        }
    }

    /// <summary>Road nodes ahead of a car, found as it drives, and the speed the curves ahead allow.</summary>
    sealed class Route
    {
        const float LookAhead = 500f, OffRoute = 60f;
        /// <summary>Shorter routes aren't followed, m.</summary>
        const float MinAhead = 100f;
        /// <summary>Passed nodes kept for curvature.</summary>
        const int KeepBehind = 3;
        readonly List<RoadNode> nodes = new List<RoadNode>();
        int ahead;

        /// <summary>Length of the route ahead, m.</summary>
        public float Length { get; private set; }
        public bool Ready => Length >= MinAhead;
        public RoadNode End => nodes[nodes.Count - 1];
        public IReadOnlyList<RoadNode> Nodes => nodes;
        /// <summary>Index of the first node ahead.</summary>
        public int Ahead => ahead;

        public void Update(Vector3 position, Vector3 forward)
        {
            while (ahead < nodes.Count && Vector3.Dot(nodes[ahead].Position - position, nodes[ahead].Direction) < 0f)
            {
                ahead++;
            }
            if (ahead > KeepBehind)
            {
                nodes.RemoveRange(0, ahead - KeepBehind);
                ahead = KeepBehind;
            }
            if (nodes.Count > 0 && (ahead >= nodes.Count || SideOffset(position) > OffRoute))
            {
                nodes.Clear();
                ahead = 0;
            }
            if (nodes.Count == 0)
            {
                Length = 0f;
                if (!Roads.Nearest(position, forward, out RoadNode first))
                {
                    return;
                }
                nodes.Add(first);
            }
            Measure(position);
            while (Length < LookAhead && Roads.Next(End, false, out RoadNode next))
            {
                next = next.With(Roads.LanesBetween(End, next, End.Lanes));
                if (nodes.Count == 1)
                {
                    nodes[0] = nodes[0].With(next.Lanes);
                }
                nodes.Add(next);
                Measure(position);
            }
        }

        void Measure(Vector3 position)
        {
            Length = 0f;
            Vector3 from = position;
            for (int i = ahead; i < nodes.Count; i++)
            {
                Length += nodes[i].Position.DistanceTo(from);
                from = nodes[i].Position;
            }
        }

        /// <summary>Distance off the route's line at the next node, m.</summary>
        public float SideOffset(Vector3 position)
        {
            if (ahead >= nodes.Count)
            {
                return 0f;
            }
            RoadNode node = nodes[ahead];
            Vector3 to = position - node.Position;
            return Math.Abs(to.X * node.Direction.Y - to.Y * node.Direction.X);
        }
    }
}
