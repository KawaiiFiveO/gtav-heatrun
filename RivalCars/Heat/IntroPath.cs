using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>The way both cars take in the start animation of a duel: one lane, at an even speed. No game calls.</summary>
    sealed class IntroPath
    {
        /// <summary>Before the player, so that a car's place is always on the line, m; and between places looked up.</summary>
        const float Behind = 40f, Spacing = 10f;
        /// <summary>Lanes that begin or end are eased over this far each way, m.</summary>
        const float Ease = 60f;
        /// <summary>Most sideways acceleration in curves, m/s².</summary>
        const float SideAccel = 9f;
        /// <summary>How fast a car gets to its place, 1/s, and the most, m/s, along the road and to its side.</summary>
        const float Rate = 3f, MostAlong = 8f, MostAside = 4f;
        /// <summary>Of a car that's settled, along the road, this close to its place, m: frame times that differ would show on a speedometer.</summary>
        const float SlowRate = 0.4f, Close = 0.6f;
        const float Wheelbase = 2.7f, TurnRate = 6f, MostTurn = 2.5f, MostSteering = 30f;

        readonly Line line;

        IntroPath(Line line, float start)
        {
            this.line = line;
            Start = start;
        }

        /// <summary>The player's place at the start; places are from the line's start, m.</summary>
        public float Start { get; }

        public float Length => line.Length;

        /// <summary>
        /// nodeAt gives the node a distance ahead of the player, below 0 behind, and null where there's none. The lane is the one the
        /// player is in or closest to. Null where the road doesn't go on for length, m.
        /// </summary>
        public static IntroPath Make(Func<float, RoadNode?> nodeAt, Vector3 player, float length)
        {
            var nodes = new List<(RoadNode Node, float At)>();
            for (float d = -Behind; d <= length; d += Spacing)
            {
                RoadNode? node = nodeAt(d);
                if (node == null)
                {
                    if (d < 0f)
                    {
                        continue;
                    }
                    return null;
                }
                if (nodes.Count == 0 || node.Value.Position.DistanceTo(nodes[nodes.Count - 1].Node.Position) > 1f)
                {
                    float gap = nodes.Count == 0 ? 0f : node.Value.Position.DistanceTo(nodes[nodes.Count - 1].Node.Position);
                    nodes.Add((node.Value, nodes.Count == 0 ? 0f : nodes[nodes.Count - 1].At + gap));
                }
            }
            if (nodes.Count < 3)
            {
                return null;
            }
            int here = Enumerable.Range(0, nodes.Count).OrderBy(i => nodes[i].Node.Position.DistanceTo(player)).First();
            var points = new Vector3[nodes.Count];
            points[here] = LaneNear(nodes[here].Node, player);
            for (int i = here + 1; i < points.Length; i++)
            {
                points[i] = LaneNear(nodes[i].Node, points[i - 1]);
            }
            for (int i = here - 1; i >= 0; i--)
            {
                points[i] = LaneNear(nodes[i].Node, points[i + 1]);
            }
            points = Eased(points, nodes);
            var line = new Line(points.ToList());
            return new IntroPath(line, line.Locate(player).Along);
        }

        /// <summary>The middle of the lane closest to a place, sideways.</summary>
        static Vector3 LaneNear(RoadNode node, Vector3 place)
        {
            float side = Vector3.Dot(place - node.Position, Flatland.Right(node.Direction));
            return node.Beside(Enumerable.Range(0, node.Lanes.Count).Select(node.Lanes.Offset).OrderBy(o => Math.Abs(o - side)).First());
        }

        /// <summary>Spreads steps to the side, where lanes begin or end, over Ease; a curve has none.</summary>
        static Vector3[] Eased(Vector3[] points, List<(RoadNode Node, float At)> nodes)
        {
            var steps = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
            {
                steps[i] = steps[i - 1] + Vector3.Dot(points[i] - points[i - 1], Flatland.Right(Flatland.Flat(nodes[i].Node.Direction + nodes[i - 1].Node.Direction)));
            }
            var eased = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float sum = 0f, weights = 0f;
                for (int j = 0; j < points.Length; j++)
                {
                    float weight = Math.Max(0f, 1f - Math.Abs(nodes[j].At - nodes[i].At) / Ease);
                    sum += steps[j] * weight;
                    weights += weight;
                }
                eased[i] = points[i] + Flatland.Right(nodes[i].Node.Direction) * (sum / weights - steps[i]);
            }
            return eased;
        }

        static float Pull(float gap, bool settled) => !settled ? Rate * gap : SlowRate * gap + (Rate - SlowRate) * Math.Sign(gap) * Math.Max(0f, Math.Abs(gap) - Close);

        /// <summary>
        /// The highest even speed up to wanted, m/s, for a time, s, for a car up to gap in front of the player, m. It's a whole
        /// number of km/h, for a speedometer that rounds to stay at one.
        /// </summary>
        public float SpeedFor(float wanted, float time, float gap)
        {
            const float Least = 10f, Step = 0.5f;
            float speed = wanted;
            // Slower cars come to fewer curves.
            while (speed > Least)
            {
                float bend = 0f;
                for (float to = Start; to <= Start + gap + speed * time; to += Line.Step)
                {
                    bend = Math.Max(bend, Math.Abs(line.CurvatureAt(to)));
                }
                if (speed * speed * bend <= SideAccel)
                {
                    break;
                }
                speed -= Step;
            }
            const float Whole = 0.01f;
            return (float)Math.Floor(speed * Rival.ToKmh + Whole) / Rival.ToKmh;
        }

        public Vector3 At(float along) => line.At(along);

        public Vector3 WayAt(float along) => line.TangentAt(along);

        public Spot Locate(Vector3 place) => line.Locate(place);

        /// <summary>For a car whose place now is along, m, at a speed, m/s, until the next frame, dt later, s.</summary>
        public Motion Step(float along, float speed, float dt, Vector3 position, Vector3 forward, bool settled)
        {
            Vector3 way = line.TangentAt(along), right = Flatland.Right(way), gap = line.At(along) - position;
            float ahead = Limit(Pull(Vector3.Dot(gap, way), settled), MostAlong), aside = Limit(Rate * Vector3.Dot(gap, right), MostAside);
            float curve = line.CurvatureAt(along), yaw = Limit(speed * curve + TurnRate * Flatland.Turn(Flatland.Flat(forward), way), MostTurn);
            Vector3 next = line.At(along + 8f), at = line.At(along);
            float flat = Flatland.Flatten(next - at).Length();
            return new Motion
            {
                // To its place in the next frame: along the road's direction, it would run wide in curves.
                Velocity = Flatland.Flatten(line.At(along + speed * dt) - line.At(along)) / dt + way * ahead + right * aside,
                Climb = flat < 1f ? 0f : speed * (next.Z - at.Z) / flat,
                YawRate = yaw,
                Steering = Limit((float)(Math.Atan(Wheelbase * yaw / Math.Max(speed, 5f)) * 180.0 / Math.PI), MostSteering),
            };
        }

        static float Limit(float value, float most) => Math.Max(-most, Math.Min(most, value));
    }
}
