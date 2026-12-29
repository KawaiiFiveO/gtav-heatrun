using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A fork on a race's route: distance to it, m, and the road to take, -1 for left, 0 for between others, and 1 for right.</summary>
    struct Fork
    {
        public float Distance;
        public int Side;
        /// <summary>Hash of the name of the road to take; 0 for none.</summary>
        public uint Street;
    }

    /// <summary>A fork with a road to pick on each side, and no streets.</summary>
    struct ForkChoice
    {
        /// <summary>The road that ends at the fork, and those that start there.</summary>
        public MapRoad From, LeftRoad, RightRoad;
        /// <summary>From the fork to the goal, m.</summary>
        public float Left;
        /// <summary>Of the route's own road: -1 for left, 1 for right.</summary>
        public int Side;
    }

    /// <summary>A race's roads over the road map, from the player to the goal. No game calls.</summary>
    sealed class RaceRoute
    {
        /// <summary>To a road of the map at the start, and to the route during the race, m.</summary>
        public const float Join = 20f;
        const float Reach = 30f;
        /// <summary>Weights of a fork's roads: a highway's, and angle that makes one 2.7 times less likely, deg.</summary>
        const double HighwayWeight = 5.0, TurnSpread = 25.0;
        const float ForkChord = 60f;
        const int MostRoads = 200;

        readonly RoadMap map;
        readonly List<MapRoad> roads = new List<MapRoad>();
        /// <summary>Distance of each road's start from the first one's, m.</summary>
        readonly List<float> starts = new List<float>();
        /// <summary>By distance from the first road's start, m.</summary>
        readonly List<Fork> forks = new List<Fork>();
        /// <summary>First to last.</summary>
        readonly List<ForkChoice> choices = new List<ForkChoice>();
        /// <summary>From the first road's start, m.</summary>
        float startAlong, goalAlong;
        MapRoad goalRoad;

        RaceRoute(RoadMap map)
        {
            this.map = map;
        }

        public IReadOnlyList<MapRoad> Roads => roads;

        /// <summary>From the start to the goal, m.</summary>
        public float Length { get; private set; }

        public Vector3 Goal { get; private set; }

        /// <summary>A route of at least distance, m, that ends on a highway; null with no road of the map at the start.</summary>
        public static RaceRoute Make(RoadMap map, Vector3 position, Vector3 way, float distance, Random random)
        {
            if (!map.Find(position, Flatland.Flat(way), Join, out MapRoad road, out float along))
            {
                return null;
            }
            // Forks are taken at random, and some end where every road is on the route already.
            const int Tries = 12;
            RaceRoute best = null;
            for (int i = 0; i < Tries && !(best?.Length >= distance - 1f); i++)
            {
                RaceRoute route = Try(map, road, along, distance, random);
                best = best == null || route.Length > best.Length ? route : best;
            }
            return best.Length > distance / 2f ? best : null;
        }

        static RaceRoute Try(RoadMap map, MapRoad road, float along, float distance, Random random)
        {
            var route = new RaceRoute(map);
            route.Add(road);
            route.Grow(along, distance, random);
            return route;
        }

        /// <summary>Adds roads to be distance long, m, from along on.</summary>
        void Grow(float along, float distance, Random random)
        {
            float needed = along + distance;
            while (End < needed || !roads[roads.Count - 1].Highway)
            {
                MapRoad next = roads.Count < MostRoads ? Pick(random) : null;
                if (next == null)
                {
                    break;
                }
                Add(next);
            }
            SetGoal(needed);
            Finish(along);
        }

        /// <summary>
        /// The same roads from left, m before the goal, and others after them, to be distance long, m, from there; as long as
        /// it gets where the roads end. Roads passed before can come again.
        /// </summary>
        public RaceRoute Extended(float left, float distance, Random random) => Grown(roads, left, distance, random);

        /// <summary>
        /// The same with another road from a fork on, whose choice is one of this route's. Null where the way to the fork has that
        /// road already.
        /// </summary>
        public RaceRoute Taking(ForkChoice fork, MapRoad road, float left, float distance, Random random)
        {
            List<MapRoad> kept = roads.Take(roads.IndexOf(fork.From) + 1).ToList();
            return kept.Contains(road) ? null : Grown(kept.Append(road).ToList(), left, distance, random);
        }

        /// <summary>From left, m before the goal, on; kept is the same as this route's up to there.</summary>
        RaceRoute Grown(List<MapRoad> kept, float left, float distance, Random random)
        {
            const int Tries = 12;
            float along = Math.Max(0f, goalAlong - left);
            // One road more, for a car on its way back.
            int first = Math.Max(0, starts.FindLastIndex(s => s <= along) - 1);
            RaceRoute best = null;
            for (int i = 0; i < Tries && !(best?.Length >= distance - 1f); i++)
            {
                var route = new RaceRoute(map);
                kept.Skip(first).ToList().ForEach(route.Add);
                route.Grow(along - starts[first], distance, random);
                best = best == null || route.Length > best.Length ? route : best;
            }
            return best;
        }

        /// <summary>
        /// The shortest way to the same goal from another road, such as after a missed fork; null off the map, or where it's a
        /// long way around.
        /// </summary>
        public RaceRoute Again(Vector3 position, Vector3 way)
        {
            const float Detour = 2500f;
            if (!map.Find(position, Flatland.Flat(way), Join, out MapRoad from, out float along))
            {
                return null;
            }
            float at = goalAlong - starts[roads.IndexOf(goalRoad)];
            List<MapRoad> found = map.Shortest(from, along, goalRoad, at);
            if (found == null)
            {
                return null;
            }
            var route = new RaceRoute(map) { Goal = Goal, goalRoad = goalRoad };
            found.ForEach(route.Add);
            route.goalAlong = route.starts[found.Count - 1] + at;
            route.Finish(along);
            return route.Length > Flatland.Flatten(Goal - position).Length() + Detour ? null : route;
        }

        void Finish(float along)
        {
            startAlong = along;
            Length = goalAlong - along;
            FindForks();
        }

        /// <summary>Places on it from its start to the goal, or to the end of the road until, up to most of them.</summary>
        public List<Vector3> Line(int most, MapRoad until = null)
        {
            var points = new List<Vector3>();
            float end = Math.Min(goalAlong, EndOf(until));
            for (int r = 0; r < roads.Count; r++)
            {
                for (int i = 0; i < roads[r].Nodes.Length; i++)
                {
                    float at = starts[r] + roads[r].Along[i];
                    // A road starts at the last node of the one before.
                    if (at >= startAlong && at < end && (i > 0 || r == 0))
                    {
                        points.Add(roads[r].Nodes[i].Position);
                    }
                }
            }
            points.Add(end < goalAlong ? until.Nodes[until.Nodes.Length - 1].Position : Goal);
            return RouteLine.Of(points, most);
        }

        /// <summary>Whether way, flat and of unit length, goes back along the route, or away from the goal with the route far off.</summary>
        public bool IsAgainst(Vector3 position, Vector3 way)
        {
            const float Beside = 60f, Back = -0.5f;
            float nearest = Beside;
            Vector3 along = Flatland.Flat(Goal - position);
            foreach (MapRoad road in roads)
            {
                foreach (RoadNode node in road.Nodes)
                {
                    float far = node.Position.DistanceTo(position);
                    if (far < nearest)
                    {
                        nearest = far;
                        along = node.Direction;
                    }
                }
            }
            return Vector3.Dot(way, along) < Back;
        }

        /// <summary>Distance to the goal along the route, below 0 past it, m; null off the route, or against it.</summary>
        public float? Left(Vector3 position, Vector3 way) => goalAlong - Along(position, way);

        /// <summary>
        /// The same for a car facing any way, such as after a spin. A route can have more than one road there; the one closest to
        /// before, what was left in the last frame, m, counts.
        /// </summary>
        public float? LeftFor(Vector3 position, Vector3 way, float? before = null)
        {
            const float Jump = 15f;
            Vector3 flat = Flatland.Flat(way), right = Flatland.Right(flat);
            float? best = null;
            foreach (Vector3 to in new[] { flat, -flat, right, -right })
            {
                float? left = Left(position, to);
                if (left.HasValue && (before == null || Math.Abs(left.Value - before.Value) < Jump))
                {
                    return left;
                }
                best = left.HasValue && (best == null || Math.Abs(left.Value - before.Value) < Math.Abs(best.Value - before.Value)) ? left : best;
            }
            return best;
        }

        /// <summary>Whether a place on the route is ahead of another place, by the direction of the road there; null for one off the route.</summary>
        public bool? IsAhead(Vector3 position, Vector3 way, Vector3 other)
        {
            Vector3 flat = Flatland.Flat(way), right = Flatland.Right(flat);
            foreach (Vector3 to in new[] { flat, -flat, right, -right })
            {
                if (map.Find(position, to, Reach, out MapRoad road, out float along, out _, r => roads.Contains(r)))
                {
                    return Vector3.Dot(other - position, road.Nodes[Math.Max(0, Array.FindIndex(road.Along, a => a >= along))].Direction) < 0f;
                }
            }
            return null;
        }

        /// <summary>From the first road's start to a road's end, m; the largest number for none, or one that's not on the route.</summary>
        float EndOf(MapRoad road)
        {
            int at = road == null ? -1 : roads.IndexOf(road);
            return at < 0 ? float.MaxValue : starts[at] + road.Length;
        }

        /// <summary>The forks where a road can be picked, for a car with left to go, m.</summary>
        public List<ForkChoice> Choices(float left) => choices.Where(c => c.Left < left).ToList();

        /// <summary>How far a place is to the right of the middle of the route's road, m; null off the route, or against it.</summary>
        public float? SideAt(Vector3 position, Vector3 way)
        {
            if (!map.Find(position, Flatland.Flat(way), Reach, out MapRoad road, out float along, out _, r => roads.Contains(r)))
            {
                return null;
            }
            int node = Math.Max(1, Array.FindIndex(road.Along, a => a >= along));
            Vector3 from = road.Nodes[node - 1].Position;
            return Vector3.Dot(position - from, Flatland.Right(Flatland.Flat(road.Nodes[node].Position - from)));
        }

        /// <summary>The next fork before the goal, or before the end of the road until; null for none, or off the route.</summary>
        public Fork? NextFork(Vector3 position, Vector3 way, MapRoad until = null)
        {
            float? along = Along(position, way);
            float end = EndOf(until);
            int next = along.HasValue ? forks.FindIndex(f => f.Distance > along && f.Distance < end) : -1;
            return next < 0 ? (Fork?)null : new Fork { Distance = forks[next].Distance - along.Value, Side = forks[next].Side };
        }

        /// <summary>The next forks before the goal, or before the end of the road until, for the GPS; null off the route, or against it.</summary>
        public List<GpsTurn> Turns(Vector3 position, Vector3 way, int most, MapRoad until = null) => !(Along(position, way) is float along) ? null
            : forks.Where(f => f.Distance > along && f.Distance < EndOf(until)).Take(most)
                .Select(f => new GpsTurn { Distance = f.Distance - along, Left = goalAlong - f.Distance, Kind = f.Side < 0 ? TurnKind.KeepLeft : f.Side > 0 ? TurnKind.KeepRight : TurnKind.Straight, Street = f.Street }).ToList();

        /// <summary>Gives the node a distance ahead on the route, m; null near the goal or past it. Null off the route.</summary>
        public Func<float, RoadNode?> Ahead(Vector3 position, Vector3 way)
        {
            const float LastPlace = 200f;
            if (!(Along(position, way) is float from))
            {
                return null;
            }
            return distance =>
            {
                float at = from + distance;
                if (at < 0f || at > goalAlong - LastPlace)
                {
                    return null;
                }
                int road = starts.FindLastIndex(s => s <= at), node = Array.FindIndex(roads[road].Along, a => a >= at - starts[road]);
                return roads[road].Nodes[node < 0 ? roads[road].Nodes.Length - 1 : node];
            };
        }

        /// <summary>From the first road's start, m; null off the route, or against it.</summary>
        float? Along(Vector3 position, Vector3 way) =>
            map.Find(position, Flatland.Flat(way), Reach, out MapRoad road, out float along, out _, r => roads.Contains(r)) ? starts[roads.IndexOf(road)] + along : (float?)null;

        /// <summary>Distance from the route, up to one node's spacing too much, m.</summary>
        public float Away(Vector3 position) => roads.SelectMany(r => r.Nodes).Min(n => Flatland.Flatten(n.Position - position).Length());

        float End => starts[starts.Count - 1] + roads[roads.Count - 1].Length;

        void Add(MapRoad road)
        {
            starts.Add(roads.Count == 0 ? 0f : End);
            roads.Add(road);
        }

        void FindForks()
        {
            for (int i = 1; i < roads.Count && starts[i] < goalAlong; i++)
            {
                if (SideOf(roads[i - 1], roads[i]) is int side)
                {
                    forks.Add(new Fork { Distance = starts[i], Side = side, Street = roads.Skip(i).Select(r => r.Name).FirstOrDefault(n => n != 0) });
                    if (ChoiceAt(roads[i - 1], roads[i]) is ForkChoice choice)
                    {
                        choice.Left = goalAlong - starts[i];
                        choices.Add(choice);
                    }
                }
            }
        }

        /// <summary>The road to take next and another that parts from it; null where only streets do.</summary>
        ForkChoice? ChoiceAt(MapRoad from, MapRoad to)
        {
            foreach (MapRoad other in from.Next.Select(n => map.Roads[n]).Where(r => r != to && !r.LaneChange && !r.Street && !to.Street))
            {
                float side = Parting(to, other);
                if (side != 0f)
                {
                    return new ForkChoice { From = from, LeftRoad = side < 0f ? other : to, RightRoad = side < 0f ? to : other, Side = side < 0f ? 1 : -1 };
                }
            }
            return null;
        }

        /// <summary>Side of the road to take next among those that part from it; null where none does.</summary>
        int? SideOf(MapRoad from, MapRoad to)
        {
            bool left = false, right = false;
            foreach (MapRoad other in from.Next.Select(n => map.Roads[n]).Where(r => r != to && !r.LaneChange))
            {
                float side = Parting(to, other);
                left |= side < 0f;
                right |= side > 0f;
            }
            return left && right ? 0 : left ? 1 : right ? -1 : (int?)null;
        }

        /// <summary>
        /// Side that another road leaves the one to take on, below 0 for left; 0 where it doesn't, or soon joins it again, as
        /// around a median.
        /// </summary>
        float Parting(MapRoad to, MapRoad other)
        {
            // Apart, m, for the first time up to Farthest from the fork, and still at Later, m.
            const float Apart = 8f, Step = 20f, Farthest = 240f, Later = 300f;
            for (float d = Step; d <= Farthest; d += Step)
            {
                Vector3 gap = Between(to, other, d);
                if (gap.Length() >= Apart)
                {
                    return Between(to, other, Later).Length() < Apart ? 0f : Vector3.Dot(gap, Flatland.Right(Flatland.Flat(map.PointAhead(to, d + Step) - map.PointAhead(to, d - Step))));
                }
            }
            return 0f;
        }

        /// <summary>From the nearest place on a road to a place on another, the same distance from their start or so, m.</summary>
        Vector3 Between(MapRoad to, MapRoad other, float distance)
        {
            const float Around = 80f, Step = 4f;
            Vector3 place = map.PointAhead(other, distance), best = Vector3.Zero;
            float nearest = float.MaxValue;
            for (float d = Math.Max(0f, distance - Around); d <= distance + Around; d += Step)
            {
                Vector3 gap = place - map.PointAhead(to, d);
                if (gap.Length() < nearest)
                {
                    nearest = gap.Length();
                    best = gap;
                }
            }
            return best;
        }

        /// <summary>A road after the last, at random, mostly straight on along highways; none twice, and no lane changes or streets where there are others.</summary>
        MapRoad Pick(Random random)
        {
            MapRoad last = roads[roads.Count - 1];
            List<MapRoad> next = last.Next.Select(n => map.Roads[n]).Where(r => !roads.Contains(r)).ToList();
            List<MapRoad> clear = next.Where(r => !r.LaneChange && !r.Street).ToList();
            next = clear.Count > 0 ? clear : next;
            if (next.Count == 0)
            {
                return null;
            }
            Vector3 way = map.WayOf(last.Index, ForkChord, true);
            double Weight(MapRoad r)
            {
                Vector3 to = map.WayOf(r.Index, ForkChord, false);
                double turn = Math.Acos(Math.Max(-1f, Math.Min(1f, Vector3.Dot(way, to)))) * 180.0 / Math.PI;
                return (r.Highway ? HighwayWeight : 1.0) * Math.Exp(-turn / TurnSpread) + 1e-9;
            }
            double[] weights = next.Select(Weight).ToArray();
            double pick = random.NextDouble() * weights.Sum();
            for (int i = 0; i < next.Count; i++)
            {
                pick -= weights[i];
                if (pick <= 0.0)
                {
                    return next[i];
                }
            }
            return next[next.Count - 1];
        }

        /// <summary>The first node of a highway past a distance; otherwise the last node.</summary>
        void SetGoal(float past)
        {
            for (int r = 0; r < roads.Count; r++)
            {
                for (int i = 0; i < roads[r].Nodes.Length; i++)
                {
                    float at = starts[r] + roads[r].Along[i];
                    if (at >= past && roads[r].Highway)
                    {
                        goalAlong = at;
                        Goal = roads[r].Nodes[i].Position;
                        goalRoad = roads[r];
                        return;
                    }
                }
            }
            MapRoad last = roads[roads.Count - 1];
            goalAlong = End;
            Goal = last.Nodes[last.Nodes.Length - 1].Position;
            goalRoad = last;
        }
    }
}
