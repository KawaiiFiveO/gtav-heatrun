using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars
{
    /// <summary>Roads in place of the route's from a distance along it, m.</summary>
    sealed class Detour
    {
        public readonly float From;
        public readonly List<MapRoad> Roads;

        public Detour(float from, List<MapRoad> roads)
        {
            From = from;
            Roads = roads;
        }
    }

    /// <summary>A rival's route over the road map, extended ahead of it. Nodes are a recorded road's where there's one. No game calls.</summary>
    sealed class RoutePlan
    {
        /// <summary>Least route ahead, length added, and length kept behind, m.</summary>
        const float Least = 1400f, Search = 1200f, Behind = 600f;
        /// <summary>Nodes given to the driver, m.</summary>
        const float Back = 80f, Ahead = 680f;
        /// <summary>Distance to join a road, and to have left the route, m.</summary>
        const float Join = 30f, OffRoute = 45f;

        /// <summary>Costs, m: per deg of turn at a fork, per lane change, per m off the highway, and for a road just driven.</summary>
        const float TurnCost = 3f, LaneChangeCost = 40f, OffHighwayCost = 0.3f, AgainCost = 400f;
        /// <summary>Extra cost that makes a way 2.7 times less likely, m.</summary>
        const float Spread = 100f;
        /// <summary>Distance for which a road counts as just driven, and over which turns are measured, m.</summary>
        const float Remembered = 3000f, ForkChord = 60f;

        /// <summary>Following: the vehicle's road is closer than the route by Clearly; forks from Notice ahead, or Late to the side, can be taken; longest way is Around times the distance, plus AroundMore, m.</summary>
        const float Clearly = 3f, Notice = 5f, Late = 7f, Around = 1.6f, AroundMore = 250f;
        /// <summary>A change of route this close bends onto the new road over BendOver, m.</summary>
        const float BendNear = 80f, BendOver = 120f;
        /// <summary>Highway at a shortcut's ends on which its line can be used, m.</summary>
        const float StreetLead = 110f;
        /// <summary>Farthest a shortcut's start is past a fork, and distance before it's offered again, m.</summary>
        const float ToStreets = 250f, OfferAgain = 3000f;

        /// <summary>Longest stretch of nodes off a recorded road that still counts as on it, and how far off, m.</summary>
        const float Gap = 400f, Wide = 16f;
        /// <summary>m.</summary>
        const float ShortestRun = 100f;
        /// <summary>m.</summary>
        const float Blend = 150f;
        const int Every = 4;
        const float LeastStep = 4f, JoinStep = 25f;
        /// <summary>Nodes this far off a straight road are dropped, m; straight is by cosine.</summary>
        const float Spike = 2.5f, StraightOn = 0.85f;

        struct Stop
        {
            public RoadNode Node;
            public Vector3 Game;
            public bool Street;
            /// <summary>Distance along the route since it started, m.</summary>
            public float Along;
        }

        /// <summary>End is along the route, m.</summary>
        struct Leg
        {
            public MapRoad Road;
            public float End;
        }

        struct Run
        {
            public int First, Last;
        }

        sealed class Way
        {
            public MapRoad Road;
            public Way Before;
            /// <summary>m.</summary>
            public float Gone, Cost;
        }

        readonly RoadMap map;
        readonly Random random;
        /// <summary>Map's nodes, and the driver's.</summary>
        readonly List<Stop> stops = new List<Stop>(), path = new List<Stop>();
        readonly List<Leg> legs = new List<Leg>();
        /// <summary>Shortcuts passed, and where, m.</summary>
        readonly Dictionary<int, float> offered = new Dictionary<int, float>();
        float gone;
        /// <summary>Road already driven at a close change of route, and where that was.</summary>
        readonly List<Stop> driven = new List<Stop>();
        float bentAt;

        public RoutePlan(RoadMap map, int seed)
        {
            this.map = map;
            random = new Random(seed);
        }

        /// <summary>Goes straight on at forks, not at random.</summary>
        public bool Straight { get; set; }
        bool wasStraight;
        public IReadOnlyList<RoadNode> Nodes { get; private set; } = Array.Empty<RoadNode>();
        public bool Ready => Nodes.Count > 0;
        /// <summary>Distance along the route since it started, m.</summary>
        public float Gone => gone;
        /// <summary>Route ahead, m.</summary>
        public float Length => stops.Count == 0 ? 0f : stops[stops.Count - 1].Along - gone;
        public IReadOnlyList<int> Roads => legs.ConvertAll(l => l.Road.Index);
        /// <summary>Chance of taking a shortcut, 0 to 1; none with Straight.</summary>
        public float Shortcuts { get; set; }
        /// <summary>Within ahead, m.</summary>
        public bool StreetAhead(float ahead) => legs.Exists(l => l.Road.Street && l.End > gone && l.End - l.Road.Length < gone + ahead);

        public int Starts { get; private set; }

        public void Clear()
        {
            stops.Clear();
            path.Clear();
            legs.Clear();
            offered.Clear();
            driven.Clear();
            Nodes = Array.Empty<RoadNode>();
        }

        /// <summary>False with no road of the map there.</summary>
        public bool Update(Vector3 position, Vector3 way)
        {
            if (stops.Count > 0 && !Follow(position))
            {
                Clear();
            }
            if (stops.Count == 0 && !Start(position, way))
            {
                return false;
            }
            if (Length < Least || path.Count == 0)
            {
                Lengthen();
            }
            if (wasStraight && !Straight)
            {
                OfferShortcuts();
            }
            wasStraight = Straight;
            Show();
            return true;
        }

        /// <summary>For a route planned with Straight.</summary>
        void OfferShortcuts()
        {
            int from = legs.FindIndex(l => l.End >= gone + Notice);
            if (from < 0)
            {
                return;
            }
            List<MapRoad> roads = legs.GetRange(from + 1, legs.Count - from - 1).ConvertAll(l => l.Road);
            int kept = AddShortcut(legs[from].Road, legs[from].End, roads);
            if (kept >= 0)
            {
                Take(new Detour(legs[from + kept].End, roads.GetRange(kept, roads.Count - kept)));
            }
        }

        void Lengthen()
        {
            while (Length < Least)
            {
                Extend();
            }
            stops.RemoveAll(s => s.Along < gone - Behind);
            legs.RemoveAll(l => l.End < gone - Remembered);
            Compose();
        }

        void Show()
        {
            var nodes = new List<RoadNode>();
            foreach (Stop stop in path)
            {
                if (stop.Along > gone - Back && stop.Along < gone + Ahead)
                {
                    nodes.Add(stop.Node);
                }
            }
            Nodes = nodes;
        }

        /// <summary>Way from the route to a vehicle's road; null when it's on the route, or with no way. own is the rival's position.</summary>
        public Detour WayTo(Vector3 position, Vector3 direction, Vector3 own)
        {
            if (legs.Count == 0 || !map.Find(position, Flatland.Flat(direction), Join, out MapRoad road, out float along, out float off, null)
                || legs.Exists(l => l.Road == road))
            {
                return null;
            }
            if (map.Find(position, Flatland.Flat(direction), Join, out _, out _, out float offRoute, r => legs.Exists(l => l.Road == r)) && offRoute < off + Clearly)
            {
                return null;
            }
            float most = own.DistanceTo(position) * Around + AroundMore;
            int from = legs.FindIndex(l => l.End >= gone + Notice);
            List<MapRoad> roads = from < 0 ? null : Reach(legs[from].Road, road, most - (legs[from].End - gone) - along);
            if (roads != null)
            {
                return new Detour(legs[from].End, roads);
            }
            // Just past the fork.
            int here = legs.FindIndex(l => l.End >= gone);
            for (int i = here; i > 0 && gone - legs[i - 1].End < 150f; i--)
            {
                foreach (int next in legs[i - 1].Road.Next)
                {
                    MapRoad start = map.Roads[next];
                    if (start == legs[i].Road || !map.Find(own, path.Count > 0 ? Nodes[Math.Min(Nodes.Count - 1, 3)].Direction : Flatland.Flat(direction), Late, out _, out _, out _, r => r == start))
                    {
                        continue;
                    }
                    roads = start == road ? new List<MapRoad>() : Reach(start, road, most);
                    if (roads != null)
                    {
                        roads.Insert(0, start);
                        return new Detour(legs[i - 1].End, roads);
                    }
                }
            }
            return null;
        }

        /// <summary>Follows roads that lead to each other, such as a race's, from the first of them on the route; false with none on it.</summary>
        public bool KeepTo(IReadOnlyList<MapRoad> roads)
        {
            int first = legs.FindIndex(l => l.End >= gone + Notice);
            for (int i = first; i >= 0 && i < legs.Count; i++)
            {
                int at = IndexOf(roads, legs[i].Road);
                if (at < 0)
                {
                    continue;
                }
                for (int k = 1; at + k < roads.Count; k++)
                {
                    if (i + k >= legs.Count || legs[i + k].Road != roads[at + k])
                    {
                        var rest = new List<MapRoad>();
                        for (int r = at + k; r < roads.Count; r++)
                        {
                            rest.Add(roads[r]);
                        }
                        Take(new Detour(legs[i + k - 1].End, rest));
                        break;
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>
        /// Starts over on one of the roads, such as a race's, for a car that's right beside it with its route on another, as where
        /// a freeway splits into two sides. True when it did.
        /// </summary>
        public bool ChangeTo(IReadOnlyList<MapRoad> roads, Vector3 position, Vector3 way)
        {
            const float Beside = 4f;
            int now = legs.FindIndex(l => l.End >= gone);
            if ((now >= 0 && IndexOf(roads, legs[now].Road) >= 0) || !map.Find(position, Flatland.Flat(way), Beside, out MapRoad road, out float along, out _, r => IndexOf(roads, r) >= 0))
            {
                return false;
            }
            Clear();
            Start(road, along);
            var rest = new List<MapRoad>();
            for (int i = IndexOf(roads, road) + 1; i < roads.Count; i++)
            {
                rest.Add(roads[i]);
            }
            Take(new Detour(legs[legs.Count - 1].End, rest));
            return true;
        }

        static int IndexOf(IReadOnlyList<MapRoad> roads, MapRoad road)
        {
            for (int i = 0; i < roads.Count; i++)
            {
                if (roads[i] == road)
                {
                    return i;
                }
            }
            return -1;
        }

        public void Take(Detour way)
        {
            foreach (int street in new List<int>(offered.Keys))
            {
                // Shortcuts past the change can be offered again.
                if (offered[street] > way.From + 0.5f)
                {
                    offered.Remove(street);
                }
            }
            driven.Clear();
            if (way.From < gone + BendNear)
            {
                bentAt = gone;
                driven.AddRange(path.FindAll(s => s.Along > gone - 2f * Back && s.Along <= gone));
                int next = path.FindIndex(s => s.Along > gone);
                if (next > 0)
                {
                    Stop a = path[next - 1], b = path[next];
                    float part = (gone - a.Along) / (b.Along - a.Along);
                    driven.Add(new Stop { Node = a.Node.At(a.Node.Position + (b.Node.Position - a.Node.Position) * part, Flatland.Flat(a.Node.Direction * (1f - part) + b.Node.Direction * part)), Along = gone });
                }
            }
            legs.RemoveAll(l => l.End > way.From + 0.5f);
            stops.RemoveAll(s => s.Along > way.From + 0.5f);
            foreach (MapRoad road in way.Roads)
            {
                Append(road);
            }
            Lengthen();
            Show();
        }

        /// <summary>Shortest way to a road, itself included; null when over most, m.</summary>
        List<MapRoad> Reach(MapRoad from, MapRoad to, float most)
        {
            var open = new List<Way> { new Way { Road = from } };
            var done = new HashSet<int>();
            while (open.Count > 0)
            {
                Way way = open[0];
                foreach (Way other in open)
                {
                    way = other.Gone < way.Gone ? other : way;
                }
                open.Remove(way);
                if (!done.Add(way.Road.Index))
                {
                    continue;
                }
                foreach (int next in way.Road.Next)
                {
                    var step = new Way { Road = map.Roads[next], Before = way, Gone = way.Gone + map.Roads[next].Length };
                    if (step.Road == to)
                    {
                        var roads = new List<MapRoad>();
                        for (Way w = step; w.Before != null; w = w.Before)
                        {
                            roads.Insert(0, w.Road);
                        }
                        return roads;
                    }
                    if (step.Gone < most)
                    {
                        open.Add(step);
                    }
                }
            }
            return null;
        }

        /// <summary>A game node on the route, ahead, m.</summary>
        public Vector3? MapPoint(float ahead)
        {
            foreach (Stop stop in stops)
            {
                if (stop.Along > gone + ahead)
                {
                    return stop.Game;
                }
            }
            return null;
        }

        /// <summary>False when the car is off the route.</summary>
        bool Follow(Vector3 position)
        {
            float nearest = OffRoute;
            int best = -1;
            for (int i = 0; i < path.Count; i++)
            {
                // A route can cross itself.
                if (path[i].Along < gone - 60f || path[i].Along > gone + 300f)
                {
                    continue;
                }
                Vector3 gap = position - path[i].Node.Position;
                float far = Flatland.Flatten(gap).Length();
                if (far < nearest && Math.Abs(gap.Z) < 12f)
                {
                    nearest = far;
                    best = i;
                }
            }
            if (best < 0)
            {
                return false;
            }
            gone = path[best].Along + Vector3.Dot(position - path[best].Node.Position, path[best].Node.Direction);
            return true;
        }

        bool Start(Vector3 position, Vector3 way)
        {
            if (!map.Find(position, Flatland.Flat(way), Join, out MapRoad road, out float along))
            {
                return false;
            }
            Start(road, along);
            return true;
        }

        void Start(MapRoad road, float along)
        {
            // The driver needs some road behind it.
            MapRoad first = road;
            float before = along;
            var behind = new List<MapRoad>();
            while (before < 2f * Back)
            {
                first = map.Straightest(first.Before, first.Nodes[0].Direction, true);
                if (first == null || behind.Contains(first))
                {
                    break;
                }
                behind.Insert(0, first);
                before += first.Length;
            }
            Starts++;
            behind.ForEach(Append);
            Append(road);
            gone = stops[stops.Count - 1].Along - road.Length + along;
        }

        void Append(MapRoad road)
        {
            float start = stops.Count == 0 ? 0f : stops[stops.Count - 1].Along;
            // A road's first node is the last one of the road before.
            for (int i = stops.Count == 0 ? 0 : 1; i < road.Nodes.Length; i++)
            {
                stops.Add(new Stop { Node = road.Nodes[i], Game = road.GameNodes[i], Street = road.Street, Along = start + road.Along[i] });
            }
            legs.Add(new Leg { Road = road, End = start + road.Length });
        }

        void Extend()
        {
            var open = new List<Way>();
            var done = new HashSet<int>();
            var ends = new List<Way>();
            MapRoad last = legs[legs.Count - 1].Road;
            AddNext(open, null, last.Index);
            while (open.Count > 0)
            {
                Way way = open[0];
                foreach (Way other in open)
                {
                    way = other.Cost < way.Cost ? other : way;
                }
                open.Remove(way);
                if (!done.Add(way.Road.Index))
                {
                    continue;
                }
                if (way.Gone >= Search)
                {
                    ends.Add(way);
                }
                else
                {
                    AddNext(open, way, way.Road.Index);
                }
            }
            var chosen = new List<MapRoad>();
            for (Way way = Pick(ends); way != null; way = way.Before)
            {
                chosen.Insert(0, way.Road);
            }
            if (chosen.Count == 0)
            {
                // All ways lead back here sooner.
                chosen.Add(map.Straightest(last.Next, last.Nodes[last.Nodes.Length - 1].Direction, false));
            }
            AddShortcut(last, stops[stops.Count - 1].Along, chosen);
            chosen.ForEach(Append);
        }

        /// <summary>Takes a shortcut by chance in place of the rest of chosen, which follows last, ending at end. Gives the number of chosen roads kept; -1 for no shortcut.</summary>
        int AddShortcut(MapRoad last, float end, List<MapRoad> chosen)
        {
            for (int i = -1; !Straight && i < chosen.Count; i++)
            {
                MapRoad road = i < 0 ? last : chosen[i];
                end += i < 0 ? 0f : road.Length;
                List<MapRoad> streets = road.Street ? null : WayToStreets(road);
                if (streets == null || offered.TryGetValue(streets[streets.Count - 1].Index, out float before) && end - before < OfferAgain)
                {
                    continue;
                }
                offered[streets[streets.Count - 1].Index] = end;
                if (random.NextDouble() >= Shortcuts)
                {
                    continue;
                }
                chosen.RemoveRange(i + 1, chosen.Count - i - 1);
                chosen.AddRange(streets);
                for (MapRoad street = StreetAfter(chosen[chosen.Count - 1]); street != null; street = StreetAfter(street))
                {
                    chosen.Add(street);
                }
                return i + 1;
            }
            return -1;
        }

        /// <summary>Way to a shortcut's first road, itself included, within ToStreets; null for none.</summary>
        List<MapRoad> WayToStreets(MapRoad road)
        {
            var open = new List<Way> { new Way { Road = road } };
            for (int i = 0; i < open.Count; i++)
            {
                MapRoad street = StreetAfter(open[i].Road);
                if (street != null)
                {
                    var roads = new List<MapRoad> { street };
                    for (Way way = open[i]; way.Before != null; way = way.Before)
                    {
                        roads.Insert(0, way.Road);
                    }
                    return roads;
                }
                foreach (int next in open[i].Road.Next)
                {
                    float gone = open[i].Gone + map.Roads[next].Length;
                    if (gone < ToStreets)
                    {
                        open.Add(new Way { Road = map.Roads[next], Before = open[i], Gone = gone });
                    }
                }
            }
            return null;
        }

        /// <summary>Null for none.</summary>
        MapRoad StreetAfter(MapRoad road)
        {
            int i = Array.FindIndex(road.Next, n => map.Roads[n].Street);
            return i < 0 ? null : map.Roads[road.Next[i]];
        }

        void AddNext(List<Way> open, Way before, int from)
        {
            // Shortcuts are only taken by chance, in AddShortcut.
            int[] next = Array.FindAll(map.Roads[from].Next, n => !map.Roads[n].Street);
            Vector3 ahead = map.WayOf(from, ForkChord, true);
            var turns = new float[next.Length];
            float least = float.MaxValue;
            for (int i = 0; i < next.Length; i++)
            {
                turns[i] = next.Length == 1 ? 0f : Math.Abs(Flatland.Turn(ahead, map.WayOf(next[i], ForkChord, false))) * 57.3f;
                least = Math.Min(least, turns[i]);
            }
            for (int i = 0; i < next.Length; i++)
            {
                MapRoad road = map.Roads[next[i]];
                open.Add(new Way
                {
                    Road = road,
                    Before = before,
                    Gone = (before?.Gone ?? 0f) + road.Length,
                    Cost = (before?.Cost ?? 0f) + (turns[i] - least) * TurnCost + (road.LaneChange ? LaneChangeCost : 0f)
                        + (road.Highway ? 0f : road.Length * OffHighwayCost) + (legs.Exists(l => l.Road == road) ? AgainCost : 0f),
                });
            }
        }

        Way Pick(List<Way> ways)
        {
            Way best = null;
            foreach (Way way in ways)
            {
                best = best == null || way.Cost < best.Cost ? way : best;
            }
            if (Straight || best == null)
            {
                return best;
            }
            double sum = 0.0;
            foreach (Way way in ways)
            {
                sum += Math.Exp((best.Cost - way.Cost) / Spread);
            }
            double at = random.NextDouble() * sum;
            foreach (Way way in ways)
            {
                at -= Math.Exp((best.Cost - way.Cost) / Spread);
                if (at <= 0.0)
                {
                    return way;
                }
            }
            return best;
        }

        /// <summary>Makes the driver's nodes from the stops.</summary>
        void Compose()
        {
            MarkStreets();
            // Twice, as a place that fits no stretch can split one.
            Recorded();
            List<Run> runs = Recorded();
            path.Clear();
            int at = 0;
            for (int r = 0; r <= runs.Count; r++)
            {
                int end = r < runs.Count ? runs[r].First : stops.Count;
                Ease(at, end, r > 0, r < runs.Count);
                if (r < runs.Count)
                {
                    Follow(runs[r]);
                    at = runs[r].Last + 1;
                }
            }
            Face();
            Bend();
        }

        void Face()
        {
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 way = path[Math.Min(path.Count - 1, i + 1)].Node.Position - path[Math.Max(0, i - 1)].Node.Position;
                path[i] = new Stop { Node = path[i].Node.Facing(Flatland.Flat(way)), Along = path[i].Along };
            }
        }

        /// <summary>Joins the road driven to a new route with no jump.</summary>
        void Bend()
        {
            if (driven.Count == 0 || gone > bentAt + BendOver + Back)
            {
                driven.Clear();
                return;
            }
            RoadNode from = driven[driven.Count - 1].Node;
            int first = path.FindIndex(s => s.Along > bentAt && Vector3.Dot(s.Node.Position - from.Position, from.Direction) > LeastStep);
            if (first < 0)
            {
                driven.Clear();
                return;
            }
            Stop start = path[first];
            Vector3 right = Flatland.Right(start.Node.Direction), gap = from.Position - start.Node.Position;
            float behind = Vector3.Dot(gap, start.Node.Direction), side = gap.X * right.X + gap.Y * right.Y;
            float slope = Vector3.Dot(from.Direction, right) / Math.Max(0.3f, Vector3.Dot(from.Direction, start.Node.Direction));
            for (int i = first; i < path.Count && path[i].Along < start.Along + behind + BendOver; i++)
            {
                float t = (path[i].Along - start.Along - behind) / BendOver, t2 = t * t, t3 = t2 * t;
                float off = side * (2f * t3 - 3f * t2 + 1f) + slope * BendOver * (t3 - 2f * t2 + t);
                path[i] = new Stop { Node = path[i].Node.Moved(off, path[i].Node.Direction), Along = path[i].Along };
            }
            path.RemoveRange(0, first);
            path.InsertRange(0, driven);
            Face();
        }

        /// <summary>Uses a shortcut's line on the highway at its ends, as it has the turns.</summary>
        void MarkStreets()
        {
            for (int i = 1; i < stops.Count; i++)
            {
                if (stops[i].Street == stops[i - 1].Street)
                {
                    continue;
                }
                int step = stops[i].Street ? -1 : 1, edge = stops[i].Street ? i - 1 : i, inside = edge - step;
                while (inside > 0 && inside < stops.Count - 1 && stops[inside].Street && stops[inside].Node.Course == null)
                {
                    inside -= step;
                }
                Course course = stops[inside].Node.Course;
                if (course == null || !course.Street)
                {
                    continue;
                }
                int place = stops[inside].Node.Place;
                for (int j = edge; j >= 0 && j < stops.Count && !stops[j].Street && Math.Abs(stops[j].Along - stops[edge].Along) < StreetLead; j += step)
                {
                    // The nearest place from the last one on.
                    int best = place;
                    for (int p = place; p >= 0 && p < course.Count; p += step)
                    {
                        best = Far(course.Points[p], j) < Far(course.Points[best], j) ? p : best;
                    }
                    if (best == 0 || best == course.Count - 1)
                    {
                        break;
                    }
                    place = best;
                    stops[j] = new Stop { Node = stops[j].Node.On(course, place), Game = stops[j].Game, Along = stops[j].Along };
                }
            }
        }

        float Far(Vector3 point, int stop) => Flatland.Flatten(point - stops[stop].Node.Position).Length();

        /// <summary>Stretches of the route along a recorded road.</summary>
        List<Run> Recorded()
        {
            var runs = new List<Run>();
            for (int i = 0; i < stops.Count; i++)
            {
                if (stops[i].Node.Course == null)
                {
                    continue;
                }
                int last = runs.Count - 1;
                if (last >= 0 && Along(runs[last].Last, i))
                {
                    runs[last] = new Run { First = runs[last].First, Last = i };
                }
                else
                {
                    runs.Add(new Run { First = i, Last = i });
                }
            }
            // The last one can go on past the stops.
            for (int r = runs.Count - 1; r >= 0; r--)
            {
                Run run = runs[r];
                bool cut = run.First == 0 || run.Last == stops.Count - 1;
                if (run.First != run.Last && (cut || stops[run.Last].Along - stops[run.First].Along >= ShortestRun))
                {
                    continue;
                }
                runs.RemoveAt(r);
                for (int i = run.First; !cut && i <= run.Last; i++)
                {
                    stops[i] = new Stop { Node = stops[i].Node.On(null, 0), Game = stops[i].Game, Street = stops[i].Street, Along = stops[i].Along };
                }
            }
            return runs;
        }

        bool Along(int a, int b)
        {
            Course course = stops[a].Node.Course;
            float length = stops[b].Along - stops[a].Along;
            int places = Places(a, b);
            if (stops[b].Node.Course != course || length > Gap || places < 0 || Math.Abs(places * course.Step - length) > 20f + 0.1f * length)
            {
                return false;
            }
            for (int i = a + 1; i < b; i++)
            {
                int place = course.Wrap(stops[a].Node.Place + (int)(places * (stops[i].Along - stops[a].Along) / length));
                if (Math.Abs(Beside(i, course.Points[place])) > Wide)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Less than 0 when b is behind a.</summary>
        int Places(int a, int b)
        {
            Course course = stops[a].Node.Course;
            int places = stops[b].Node.Place - stops[a].Node.Place;
            if (course.Closed)
            {
                places = course.Wrap(places);
                places = places > course.Count / 2 ? places - course.Count : places;
            }
            return places;
        }

        Vector3 WayAt(int i) =>
            Flatland.Flat(stops[Math.Min(stops.Count - 1, i + 2)].Node.Position - stops[Math.Max(0, i - 2)].Node.Position);

        /// <summary>Offset to the right of the map's road at stop i, m.</summary>
        float Beside(int i, Vector3 point)
        {
            Vector3 right = Flatland.Right(WayAt(i)), gap = point - stops[i].Node.Position;
            return gap.X * right.X + gap.Y * right.Y;
        }

        void Add(RoadNode node, float along)
        {
            if (path.Count > 0)
            {
                RoadNode last = path[path.Count - 1].Node;
                Vector3 step = Flatland.Flatten(node.Position - last.Position);
                // At a join, the next road's first nodes can be behind the last road's end.
                if (step.Length() < LeastStep || (step.Length() < JoinStep && Vector3.Dot(step, last.Direction) < LeastStep))
                {
                    return;
                }
            }
            path.Add(new Stop { Node = node, Along = along });
        }

        void Follow(Run run)
        {
            Course course = stops[run.First].Node.Course;
            for (int a = run.First, b; a < run.Last; a = b)
            {
                // From one stop with a place to the next.
                b = stops.FindIndex(a + 1, s => s.Node.Course != null);
                int from = stops[a].Node.Place, places = Places(a, b);
                for (int p = 0; p < places; p++)
                {
                    int place = course.Wrap(from + p);
                    if (place % Every == 0)
                    {
                        Add(Recorded(course, place), stops[a].Along + (stops[b].Along - stops[a].Along) * p / places);
                    }
                }
            }
        }

        static RoadNode Recorded(Course course, int place) =>
            new RoadNode(course.Points[place], course.Ways[place], RoadNode.HighwayFlag).With(Lanes.Between(course.Left[place], course.Right[place], course.TwoWay[place])).On(course, place);

        /// <summary>Adds the map's nodes, eased to the recorded roads before and after them.</summary>
        void Ease(int first, int end, bool after, bool before)
        {
            if (first >= end)
            {
                return;
            }
            float start = after ? stops[first - 1].Along : 0f, stop = before ? stops[end].Along : 0f;
            float from = after ? Beside(first - 1, PlaceAt(first - 1)) : 0f, to = before ? Beside(end, PlaceAt(end)) : 0f;
            float over = after && before ? Math.Min(Blend, stop - start) : Blend;
            for (int i = first; i < end; i++)
            {
                if (SticksOut(i))
                {
                    continue;
                }
                float side = (after ? from * Fade((stops[i].Along - start) / over) : 0f) + (before ? to * Fade((stop - stops[i].Along) / over) : 0f);
                // Off the recorded road, even where it's near.
                Add(stops[i].Node.On(null, 0).Moved(side, WayAt(i)), stops[i].Along);
            }
        }

        /// <summary>A node to the side of a straight road, as where lanes start or end.</summary>
        bool SticksOut(int i)
        {
            float off = OffLine(i);
            // Nodes beside it look off the line, too.
            return off > Spike && off >= OffLine(i - 1) && off > OffLine(i + 1);
        }

        /// <summary>Distance off the line between the nodes beside it, m; 0 in curves.</summary>
        float OffLine(int i)
        {
            if (i < 2 || i > stops.Count - 3)
            {
                return 0f;
            }
            Vector3 before = stops[i - 1].Node.Position, after = stops[i + 1].Node.Position, way = Flatland.Flat(after - before), gap = stops[i].Node.Position - before;
            bool straight = Vector3.Dot(Flatland.Flat(before - stops[i - 2].Node.Position), way) > StraightOn && Vector3.Dot(Flatland.Flat(stops[i + 2].Node.Position - after), way) > StraightOn;
            return straight ? Math.Abs(gap.X * way.Y - gap.Y * way.X) : 0f;
        }

        Vector3 PlaceAt(int i) => stops[i].Node.Course.Points[stops[i].Node.Place];

        /// <summary>1 at 0, 0 from 1 on.</summary>
        static float Fade(float x)
        {
            x = Math.Max(0f, Math.Min(1f, x));
            return 1f - x * x * (3f - 2f * x);
        }
    }
}
