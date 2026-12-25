using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A place the GPS can lead to.</summary>
    struct GpsGoal
    {
        /// <summary>Tells it from the others.</summary>
        public int Id;
        public Vector3 Place;
        /// <summary>Its height isn't known, as with a waypoint.</summary>
        public bool Flat;
        /// <summary>On a freeway, on either side of it.</summary>
        public bool Freeway;
        /// <summary>Turning back for it is a last resort.</summary>
        public bool Ahead;

        public bool IsSame(GpsGoal other) => Id == other.Id && Flat == other.Flat && Freeway == other.Freeway && Ahead == other.Ahead && (Flat ? Vector3.Distance2D(Place, other.Place) < 1f : Place == other.Place);
    }

    /// <summary>The way that takes the least time over the street map. No game calls.</summary>
    static class StreetSearch
    {
        /// <summary>Time lost, s: in a turn of 90 deg, what's added up to one of 180, and turning around.</summary>
        const float RightAngle = 4.5f, Sharper = 3.5f;
        public const float Around = 12f;
        /// <summary>What a goal ahead can take longer than one to turn back for, s.</summary>
        const float TurnBack = 120f;
        /// <summary>Farther from every road than this, m, the player is off them.</summary>
        const float OffRoad = 45f;
        /// <summary>Bends up to this lose no time, deg.</summary>
        const float Bend = 20f;

        /// <summary>As Find, but to goals with Ahead that need no turning back, unless that takes much longer.</summary>
        public static StreetRoute Best(StreetMap map, Vector3 position, Vector3 way, IReadOnlyList<GpsGoal> goals, int keep, float extra)
        {
            const int Most = 8;
            if (!goals.Any(g => g.Ahead))
            {
                return Find(map, position, way, goals, keep, extra);
            }
            StreetRoute best = null;
            float least = float.MaxValue;
            foreach (GpsGoal goal in goals.OrderBy(g => Vector3.DistanceSquared2D(g.Place, position)).Take(Most))
            {
                StreetRoute route = Find(map, position, way, new[] { goal }, around: Around + TurnBack);
                float cost = route == null ? float.MaxValue : route.TimeLeft(route.Start) + (TurnsBack(route, position, way) ? TurnBack : 0f) + (goal.Id == keep ? 0f : extra);
                if (cost < least)
                {
                    least = cost;
                    best = route;
                }
            }
            return best;
        }

        /// <summary>It has the player turn around somewhere, or leads to a place behind them.</summary>
        static bool TurnsBack(StreetRoute route, Vector3 position, Vector3 way)
        {
            const float Behind = -0.5f;
            return !route.Joins && (route.HasTurnAround || Vector3.Dot(way, Flatland.Flat(route.Goal.Place - position)) < Behind);
        }

        /// <summary>
        /// To the goal reached soonest; null with no road near the player or a goal, or no way. way is the player's direction. For
        /// goals other than keep, extra is added, s. around is the time that turning around counts as, s.
        /// </summary>
        public static StreetRoute Find(StreetMap map, Vector3 position, Vector3 way, IReadOnlyList<GpsGoal> goals, int keep = -1, float extra = 0f, float around = Around)
        {
            if (!Start(map, position, way, out StreetPlace start, out bool joins))
            {
                return null;
            }
            var ends = new Dictionary<int, List<(GpsGoal Goal, float Along, float Extra)>>();
            foreach (GpsGoal goal in goals)
            {
                foreach (StreetPlace place in Beside(map, goal))
                {
                    if (!ends.TryGetValue(place.Arc.Index, out List<(GpsGoal, float, float)> list))
                    {
                        ends[place.Arc.Index] = list = new List<(GpsGoal, float, float)>();
                    }
                    list.Add((goal, place.Along, goal.Id == keep ? 0f : extra));
                }
            }
            // The road the player is on, and its other direction, count apart from the rest: a way can lead back to them.
            int count = map.Arcs.Count, ahead = count, behind = count + 1;
            StreetArc back = start.Arc.Back >= 0 ? map.Arcs[start.Arc.Back] : null;
            StreetArc ArcOf(int state) => state == ahead ? start.Arc : state == behind ? back : map.Arcs[state];
            // Time to the start of each road, s, and the road before it.
            float[] times = Enumerable.Repeat(float.MaxValue, count + 2).ToArray();
            var before = new int[count + 2];
            var open = new SortedSet<(float Time, int State)>();
            float best = float.MaxValue, bestAlong = 0f;
            int last = -1;
            GpsGoal found = default;

            void Reach(int state, float time, int from, float after)
            {
                if (time >= times[state])
                {
                    return;
                }
                open.Remove((times[state], state));
                times[state] = time;
                before[state] = from;
                open.Add((time, state));
                StreetArc arc = ArcOf(state);
                if (!ends.TryGetValue(arc.Index, out List<(GpsGoal Goal, float Along, float Extra)> list))
                {
                    return;
                }
                foreach ((GpsGoal goal, float along, float more) in list)
                {
                    float total = time + arc.Time * along / arc.Length + more;
                    if (along >= after && total < best)
                    {
                        (best, bestAlong, last, found) = (total, along, state, goal);
                    }
                }
            }

            // As if from the start of the road.
            Reach(ahead, -start.Arc.Time * start.Along / start.Arc.Length, -1, start.Along);
            if (back != null)
            {
                Reach(behind, (joins ? 0f : around) - back.Time * (back.Length - start.Along) / back.Length, -1, back.Length - start.Along);
            }
            while (open.Count > 0 && open.Min.Time < best)
            {
                (float time, int state) = open.Min;
                open.Remove(open.Min);
                StreetArc arc = ArcOf(state);
                foreach (StreetArc next in map.Leaving(arc.To))
                {
                    Reach(next.Index, time + arc.Time + (next.Index == arc.Back ? around : TurnTime(arc, next)), state, 0f);
                }
            }
            if (last < 0)
            {
                return null;
            }
            var roads = new List<StreetArc>();
            int first = last;
            for (int state = last; state >= 0; state = before[state])
            {
                roads.Add(ArcOf(state));
                first = state;
            }
            roads.Reverse();
            bool against = Vector3.Dot(start.Way, way) < 0f, turned = first == behind;
            return new StreetRoute(map, roads, turned ? back.Length - start.Along : start.Along, bestAlong, found, !joins && turned != against, start.Off, joins);
        }

        /// <summary>s, from a road into the next.</summary>
        public static float TurnTime(StreetArc from, StreetArc to)
        {
            if (to.Index == from.Back)
            {
                return Around;
            }
            float angle = Math.Abs(StreetRoute.Angle(from.WayOut, to.WayIn));
            return angle < Bend ? 0f : angle <= 90f ? RightAngle * angle / 90f : RightAngle + Sharper * (angle - 90f) / 90f;
        }

        /// <summary>A road of the map is close enough to follow from there.</summary>
        public static bool IsOnRoad(StreetMap map, Vector3 position) => map.Near(position, OffRoad).Count > 0;

        /// <summary>
        /// The road the player is on, in their direction where there is one; or, with joins, the nearest place on a road for a player
        /// off them all. False for none.
        /// </summary>
        static bool Start(StreetMap map, Vector3 position, Vector3 way, out StreetPlace start, out bool joins)
        {
            // Turned around counts as twice Turned to the side, m; and a m up or down as Steep to the side.
            const float Turned = 25f, Steep = 3f;
            joins = false;
            foreach (float reach in new[] { 30f, OffRoad })
            {
                List<StreetPlace> near = map.Near(position, reach);
                if (near.Count > 0)
                {
                    start = near.OrderBy(p => p.Off + Turned * (1f - Vector3.Dot(p.Way, way))).First();
                    return true;
                }
            }
            joins = true;
            foreach (float reach in new[] { 150f, 500f, 1500f, 5000f })
            {
                List<StreetPlace> near = map.Near(position, reach, true);
                if (near.Count > 0)
                {
                    start = near.OrderBy(p => p.Off + Steep * p.Rise).First();
                    return true;
                }
            }
            start = default;
            return false;
        }

        static IEnumerable<StreetPlace> Beside(StreetMap map, GpsGoal goal)
        {
            const float Width = 12f, BothSides = 45f;
            if (goal.Freeway)
            {
                List<StreetPlace> sides = map.Near(goal.Place, BothSides).Where(p => !p.Arc.LaneChange).OrderBy(p => p.Off).ToList();
                return sides.Where(p => p.Arc.Highway || p.Arc.Kind <= sides[0].Arc.Kind);
            }
            foreach (float reach in new[] { 30f, 100f, 400f })
            {
                List<StreetPlace> near = map.Near(goal.Place, reach, goal.Flat);
                if (near.Count > 0)
                {
                    float nearest = near.Min(p => p.Off);
                    return near.Where(p => p.Off < nearest + Width);
                }
            }
            return Enumerable.Empty<StreetPlace>();
        }
    }
}
