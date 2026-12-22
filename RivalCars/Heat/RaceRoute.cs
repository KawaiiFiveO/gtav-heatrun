using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A race's roads over the road map, from the player to the goal. No game calls.</summary>
    sealed class RaceRoute
    {
        /// <summary>To a road of the map at the start, and to the route during the race, m.</summary>
        const float Join = 20f, Reach = 30f;
        /// <summary>Weights of a fork's roads: a highway's, and angle that makes one 2.7 times less likely, deg.</summary>
        const double HighwayWeight = 5.0, TurnSpread = 25.0;
        const float ForkChord = 60f;
        const int MostRoads = 200;

        readonly RoadMap map;
        readonly List<MapRoad> roads = new List<MapRoad>();
        /// <summary>Distance of each road's start from the first one's, m.</summary>
        readonly List<float> starts = new List<float>();
        float goalAlong;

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
            route.Length = route.goalAlong - along;
            return route.Length > distance / 2f ? route : null;
        }

        /// <summary>Distance to the goal along the route, below 0 past it, m; null off the route, or against it.</summary>
        public float? Left(Vector3 position, Vector3 way) =>
            map.Find(position, Flatland.Flat(way), Reach, out MapRoad road, out float along, out _, r => roads.Contains(r)) ? goalAlong - starts[roads.IndexOf(road)] - along : (float?)null;

        /// <summary>Distance from the route, up to one node's spacing too much, m.</summary>
        public float Away(Vector3 position) => roads.SelectMany(r => r.Nodes).Min(n => Flatland.Flatten(n.Position - position).Length());

        float End => starts[starts.Count - 1] + roads[roads.Count - 1].Length;

        void Add(MapRoad road)
        {
            starts.Add(roads.Count == 0 ? 0f : End);
            roads.Add(road);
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
                        return;
                    }
                }
            }
            MapRoad last = roads[roads.Count - 1];
            goalAlong = End;
            Goal = last.Nodes[last.Nodes.Length - 1].Position;
        }
    }
}
