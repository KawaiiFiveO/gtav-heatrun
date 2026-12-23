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
    }

    /// <summary>A race's roads over the road map, from the player to the goal. No game calls.</summary>
    sealed class RaceRoute
    {
        /// <summary>To a road of the map at the start, and to the route during the race, m.</summary>
        public const float Join = 20f;
        const float Reach = 30f;
        /// <summary>The way toward a destination beside the freeways goes on this much farther to get 1 m closer to it, m.</summary>
        public const float OffCost = 4f;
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
            float needed = along + distance;
            while (route.End < needed || !route.roads[route.roads.Count - 1].Highway)
            {
                MapRoad next = route.roads.Count < MostRoads ? route.Pick(random) : null;
                if (next == null)
                {
                    break;
                }
                route.Add(next);
            }
            route.SetGoal(needed);
            route.Finish(along);
            return route;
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

        /// <summary>
        /// The way over the freeways to the place nearest to a destination beside them, or about so where that's a long way
        /// around; null off the map, or with no such place far enough ahead.
        /// </summary>
        public static RaceRoute Toward(RoadMap map, Vector3 position, Vector3 way, Vector3 destination)
        {
            const float Least = 100f;
            if (!map.Find(position, Flatland.Flat(way), Join, out MapRoad from, out float along))
            {
                return null;
            }
            var route = new RaceRoute(map);
            map.Toward(from, along, destination, OffCost, out float at).ForEach(route.Add);
            route.goalRoad = route.roads[route.roads.Count - 1];
            route.goalAlong = route.starts[route.starts.Count - 1] + at;
            route.Goal = route.goalRoad.Nodes[Array.FindIndex(route.goalRoad.Along, a => a >= at)].Position;
            route.Finish(along);
            return route.Length < Least ? null : route;
        }

        void Finish(float along)
        {
            startAlong = along;
            Length = goalAlong - along;
            FindForks();
        }

        /// <summary>Places on it from its start to the goal, up to most of them.</summary>
        public List<Vector3> Line(int most)
        {
            var points = new List<Vector3>();
            for (int r = 0; r < roads.Count; r++)
            {
                for (int i = 0; i < roads[r].Nodes.Length; i++)
                {
                    float at = starts[r] + roads[r].Along[i];
                    // A road starts at the last node of the one before.
                    if (at >= startAlong && at < goalAlong && (i > 0 || r == 0))
                    {
                        points.Add(roads[r].Nodes[i].Position);
                    }
                }
            }
            points.Add(Goal);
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

        /// <summary>The next fork before the goal; null for none, or off the route.</summary>
        public Fork? NextFork(Vector3 position, Vector3 way)
        {
            float? along = Along(position, way);
            int next = along.HasValue ? forks.FindIndex(f => f.Distance > along) : -1;
            return next < 0 ? (Fork?)null : new Fork { Distance = forks[next].Distance - along.Value, Side = forks[next].Side };
        }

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
                    forks.Add(new Fork { Distance = starts[i], Side = side });
                }
            }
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
