using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars
{
    /// <summary>Roads that take the place of a route's from a point on, distance along it, m.</summary>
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

    /// <summary>
    /// A rival's way over the road map: roads chosen past where it can see, so the road ahead never ends. Where a recorded
    /// road runs along it, the nodes are that road's; at the joins, they ease from one to the other. No game calls.
    /// </summary>
    sealed class RoutePlan
    {
        /// <summary>The route is made longer when less than this is ahead, by Search, m; nodes behind are kept for Behind.</summary>
        const float Least = 1400f, Search = 1200f, Behind = 600f;
        /// <summary>The nodes given, behind and ahead of the car, m.</summary>
        const float Back = 80f, Ahead = 680f;
        /// <summary>The car joins a road this close, and has left its route past OffRoute, m.</summary>
        const float Join = 30f, OffRoute = 45f;

        /// <summary>Costs of a way, m: per deg away from straight on at a fork, for a lane change, per m off the highway, and for a road just driven.</summary>
        const float TurnCost = 3f, LaneChangeCost = 40f, OffHighwayCost = 0.3f, AgainCost = 400f;
        /// <summary>A way that costs this much more, m, is picked 2.7 times less often.</summary>
        const float Spread = 100f;
        /// <summary>Roads passed this long ago, m, are no longer just driven; and the road over which a fork's turns are measured, m.</summary>
        const float Remembered = 3000f, ForkChord = 60f;

        /// <summary>
        /// Following a vehicle: it has left the route when another road is closer by Clearly, m. The route can change at any fork
        /// from Notice ahead, m, and just past one, to a road up to Late to the side, m. A way to its road is up to Around times
        /// the distance to it, and AroundMore, m.
        /// </summary>
        const float Clearly = 3f, Notice = 5f, Late = 7f, Around = 1.6f, AroundMore = 250f;
        /// <summary>A change of route this close ahead, m, bends onto the new road from the car's place and direction, over BendOver, m.</summary>
        const float BendNear = 80f, BendOver = 120f;
        /// <summary>Highway before and after a shortcut's streets on which its line can be used, m.</summary>
        const float StreetLead = 110f;
        /// <summary>A shortcut this far past a fork, m, is reached from it; the chance of taking one comes again after OfferAgain, m.</summary>
        const float ToStreets = 250f, OfferAgain = 3000f;

        /// <summary>The route keeps to a recorded road where its own nodes have no place on it, for up to Gap, m, if they're this close to it, m.</summary>
        const float Gap = 400f, Wide = 16f;
        /// <summary>Shorter stretches of a recorded road aren't used, m.</summary>
        const float ShortestRun = 100f;
        /// <summary>Over which the nodes ease to and from a recorded road, m.</summary>
        const float Blend = 150f;
        /// <summary>Places on a recorded road per node.</summary>
        const int Every = 4;
        const float LeastStep = 4f, JoinStep = 25f;
        /// <summary>A node this far off the line between those beside it, m, isn't used where the road before and after is in line with it, by the cosine.</summary>
        const float Spike = 2.5f, StraightOn = 0.85f;

        struct Stop
        {
            public RoadNode Node;
            public Vector3 Game;
            public bool Street;
            /// <summary>Distance along the route since it started, m.</summary>
            public float Along;
        }

        /// <summary>A road on the route, and where it ends along it, m.</summary>
        struct Leg
        {
            public MapRoad Road;
            public float End;
        }

        /// <summary>A stretch of stops on a recorded road.</summary>
        struct Run
        {
            public int First, Last;
        }

        sealed class Way
        {
            public MapRoad Road;
            public Way Before;
            /// <summary>From the route's end to the road's, m.</summary>
            public float Gone, Cost;
        }

        readonly RoadMap map;
        readonly Random random;
        /// <summary>The map's nodes along the route, and those given to the driver.</summary>
        readonly List<Stop> stops = new List<Stop>(), path = new List<Stop>();
        readonly List<Leg> legs = new List<Leg>();
        /// <summary>Shortcuts the route has come by, and where along it, m.</summary>
        readonly Dictionary<int, float> offered = new Dictionary<int, float>();
        float gone;
        /// <summary>The road already driven when the route changed close by, and where; the rest bends on from it.</summary>
        readonly List<Stop> driven = new List<Stop>();
        float bentAt;

        public RoutePlan(RoadMap map, int seed)
        {
            this.map = map;
            random = new Random(seed);
        }

        /// <summary>At forks, goes the way most in line with the road, not one at random.</summary>
        public bool Straight { get; set; }
        bool wasStraight;
        /// <summary>The road around the car; empty with no route.</summary>
        public IReadOnlyList<RoadNode> Nodes { get; private set; } = Array.Empty<RoadNode>();
        public bool Ready => Nodes.Count > 0;
        /// <summary>Distance along the route since it started, m.</summary>
        public float Gone => gone;
        /// <summary>Route decided ahead of the car, m.</summary>
        public float Length => stops.Count == 0 ? 0f : stops[stops.Count - 1].Along - gone;
        /// <summary>Numbers of the last roads on the route, up to its end.</summary>
        public IReadOnlyList<int> Roads => legs.ConvertAll(l => l.Road.Index);
        /// <summary>Chance of taking a shortcut over city streets where the route passes one, 0 to 1; none with Straight.</summary>
        public float Shortcuts { get; set; }
        /// <summary>City streets are on the route, up to ahead m from here.</summary>
        public bool StreetAhead(float ahead) => legs.Exists(l => l.Road.Street && l.End > gone && l.End - l.Road.Length < gone + ahead);

        /// <summary>Times a route was started.</summary>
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

        /// <summary>Follows the car; false with no road of the map there.</summary>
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

        /// <summary>The chance of the shortcuts that the planned route passes, for a route planned with Straight.</summary>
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

        /// <summary>
        /// The roads that lead from the route to a vehicle's road; null when it's on the route, or there's no way there ahead.
        /// own is the rival's position.
        /// </summary>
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

        /// <summary>Changes the route to a way from WayTo.</summary>
        public void Take(Detour way)
        {
            foreach (int street in new List<int>(offered.Keys))
            {
                // Shortcuts past the change of route can come again.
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

        /// <summary>The roads after one road up to another, over the shortest way of at most most m between them; null for none.</summary>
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

        /// <summary>One of the game's nodes on the route, this far ahead, m; null with no route.</summary>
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

        /// <summary>Moves gone to the car's place; false when it's off the route.</summary>
        bool Follow(Vector3 position)
        {
            float nearest = OffRoute;
            int best = -1;
            for (int i = 0; i < path.Count; i++)
            {
                // Only near the last place, as a route can cross itself.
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
            // Some road behind the car, for the driver's view of the curve it's in.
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
            return true;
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

        /// <summary>Finds the ways on from the route's end, up to Search m, and adds one of them.</summary>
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

        /// <summary>
        /// Where the chosen roads, after last, which ends at end, pass a shortcut, takes it by chance in place of the rest.
        /// Gives how many of the chosen roads are before it; -1 for no shortcut.
        /// </summary>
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

        /// <summary>The way from a road's end to a shortcut's first road, itself included, over at most ToStreets m of other roads; null for none.</summary>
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

        /// <summary>The shortcut's road after a road; null for none.</summary>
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

        /// <summary>Makes the driver's nodes from the stops: those of a recorded road where there's one, and the map's eased to it elsewhere.</summary>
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

        /// <summary>Gives each node the direction of the path there.</summary>
        void Face()
        {
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 way = path[Math.Min(path.Count - 1, i + 1)].Node.Position - path[Math.Max(0, i - 1)].Node.Position;
                path[i] = new Stop { Node = path[i].Node.Facing(Flatland.Flat(way)), Along = path[i].Along };
            }
        }

        /// <summary>After a change of route close to the car, joins the road driven to the new one, with no jump in place or direction.</summary>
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

        /// <summary>Puts the highway just before and after a shortcut's streets on the shortcut's line, as it has the turns there.</summary>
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

        /// <summary>The stretches of the route that run along a recorded road, long enough to use. Places outside them are dropped.</summary>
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
            // One cut off by the end of the stops can be longer than it looks.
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

        /// <summary>The recorded road at stop a runs along the route up to stop b.</summary>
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

        /// <summary>Places on the recorded road from stop a to stop b; less than 0 when b is behind.</summary>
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

        /// <summary>A point's offset to the right of the map's road at stop i, m.</summary>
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

        /// <summary>Adds the recorded road's nodes along a run.</summary>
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

        /// <summary>Adds the map's nodes from one stop up to another, moved to the side near the recorded roads before and after them.</summary>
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

        /// <summary>A node off to the side of a straight road: one that both directions share, or where lanes start or end.</summary>
        bool SticksOut(int i)
        {
            float off = OffLine(i);
            // Nodes beside it look off the line, too.
            return off > Spike && off >= OffLine(i - 1) && off > OffLine(i + 1);
        }

        /// <summary>Distance of a node from the line between those beside it, m; 0 where the road isn't straight.</summary>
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

        /// <summary>From 1 at 0 to 0 at 1 and past it.</summary>
        static float Fade(float x)
        {
            x = Math.Max(0f, Math.Min(1f, x));
            return 1f - x * x * (3f - 2f * x);
        }
    }
}
