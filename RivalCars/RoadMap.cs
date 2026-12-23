using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA.Math;

namespace RivalCars
{
    /// <summary>A stretch of road in one direction, between places where roads part or meet.</summary>
    sealed class MapRoad
    {
        public int Index;
        public bool Highway, LaneChange;
        /// <summary>City streets of a shortcut.</summary>
        public bool Street;
        /// <summary>
        /// From where it starts, the last node of the roads before it, to where it ends; in the middle of its own side, where the
        /// game's are in the middle of a two-way road. With Course where a recorded road runs along it.
        /// </summary>
        public RoadNode[] Nodes;
        /// <summary>Where the game has them.</summary>
        public Vector3[] GameNodes;
        /// <summary>Distance of each node from the start, m.</summary>
        public float[] Along;
        /// <summary>The roads that start at its end, and those that end at its start.</summary>
        public int[] Next;
        public readonly List<int> Before = new List<int>();

        public float Length => Along[Along.Length - 1];
    }

    /// <summary>Freeways and the ramps between them, from build_road_map.py. Every road leads to another.</summary>
    sealed class RoadMap
    {
        const float Cell = 60f, MaxRise = 6f;
        /// <summary>A recorded road runs along the nearest road in its direction, this close, m; a node takes its place from this far along, m.</summary>
        const float Beside = 14f, Match = 10f;

        readonly Dictionary<(int, int), List<(int Road, int Node)>> cells = new Dictionary<(int, int), List<(int, int)>>();

        public IReadOnlyList<MapRoad> Roads { get; private set; } = Array.Empty<MapRoad>();

        /// <summary>Empty when there's no file.</summary>
        public static RoadMap Load(string path, HumanRoads human)
        {
            var map = new RoadMap();
            if (!File.Exists(path))
            {
                return map;
            }
            var roads = new List<MapRoad>();
            using (var reader = new StreamReader(path))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    string[] head = line.Split(',');
                    if (head[0] != "road")
                    {
                        throw new InvalidDataException("not a road: " + line);
                    }
                    roads.Add(Read(reader, head, roads.Count));
                }
            }
            map.Use(roads, human);
            return map;
        }

        static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        static int Whole(string s) => int.Parse(s, CultureInfo.InvariantCulture);

        static MapRoad Read(StreamReader reader, string[] head, int index)
        {
            string[] next = reader.ReadLine().Split(',');
            var positions = new Vector3[Whole(head[2])];
            var lanes = new Lanes[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                string[] v = reader.ReadLine().Split(',');
                positions[i] = new Vector3(Number(v[0]), Number(v[1]), Number(v[2]));
                int mine = Math.Min(6, Whole(v[3]));
                lanes[i] = Whole(v[4]) > 0 ? Lanes.Two(mine, Number(v[5])) : Lanes.OneWay(mine);
            }
            MapRoad road = Make(index, positions, lanes, Array.ConvertAll(next, n => n == "next" ? -1 : Whole(n)), head[3] == "1", head[4] == "1");
            road.Street = head[5] == "1";
            return road;
        }

        /// <summary>next starts with a number that isn't used.</summary>
        static MapRoad Make(int index, Vector3[] positions, Lanes[] lanes, int[] next, bool highway, bool laneChange)
        {
            var road = new MapRoad { Index = index, Highway = highway, LaneChange = laneChange, GameNodes = positions, Nodes = new RoadNode[positions.Length], Along = new float[positions.Length], Next = new int[next.Length - 1] };
            Array.Copy(next, 1, road.Next, 0, road.Next.Length);
            int last = positions.Length - 1;
            for (int i = 0; i <= last; i++)
            {
                Vector3 wide = Flatland.Flat(positions[Math.Min(last, i + 2)] - positions[Math.Max(0, i - 2)]);
                road.Nodes[i] = new RoadNode(positions[i], wide, highway ? RoadNode.HighwayFlag : 0).With(lanes[i]).Moved((lanes[i].First + lanes[i].Last) / 2f, wide);
            }
            for (int i = 0; i <= last; i++)
            {
                road.Nodes[i] = road.Nodes[i].Facing(Flatland.Flat(road.Nodes[Math.Min(last, i + 1)].Position - road.Nodes[Math.Max(0, i - 1)].Position));
                road.Along[i] = i == 0 ? 0f : road.Along[i - 1] + road.Nodes[i].Position.DistanceTo(road.Nodes[i - 1].Position);
            }
            return road;
        }

        /// <summary>A map of roads given as points, with the roads that follow each; for tests.</summary>
        public static RoadMap Of(HumanRoads human, params (Vector3[] Points, int[] Next)[] roads) => Of(human, -1, roads);

        /// <summary>With one road a street.</summary>
        public static RoadMap Of(HumanRoads human, int street, params (Vector3[] Points, int[] Next)[] roads)
        {
            var made = new List<MapRoad>();
            foreach ((Vector3[] points, int[] next) in roads)
            {
                var after = new int[next.Length + 1];
                Array.Copy(next, 0, after, 1, next.Length);
                made.Add(Make(made.Count, points, Array.ConvertAll(points, p => Lanes.OneWay(2)), after, made.Count != street, false));
                made[made.Count - 1].Street = made.Count - 1 == street;
            }
            var map = new RoadMap();
            map.Use(made, human);
            return map;
        }

        void Use(List<MapRoad> roads, HumanRoads human)
        {
            foreach (MapRoad road in roads)
            {
                if (road.Next.Length == 0)
                {
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "road {0} leads nowhere", road.Index));
                }
                foreach (int next in road.Next)
                {
                    roads[next].Before.Add(road.Index);
                }
                for (int i = 0; i < road.Nodes.Length; i++)
                {
                    (int, int) key = CellOf(road.Nodes[i].Position);
                    if (!cells.TryGetValue(key, out List<(int, int)> list))
                    {
                        cells[key] = list = new List<(int, int)>();
                    }
                    list.Add((road.Index, i));
                }
            }
            Roads = roads;
            foreach (Course course in human.Courses)
            {
                Mark(course);
            }
            foreach (Course course in human.Streets)
            {
                Mark(course);
            }
        }

        static (int, int) CellOf(Vector3 p) => ((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell));

        /// <summary>Gives nodes their place on a recorded road, where it runs along their road and not along one beside it.</summary>
        void Mark(Course course)
        {
            var gaps = new Dictionary<(int, int), float>();
            for (int place = 0; place < course.Count; place++)
            {
                if (!Find(course.Points[place], course.Ways[place], Beside, out MapRoad road, out float along, out _, r => r.Street == course.Street))
                {
                    continue;
                }
                int after = Array.FindIndex(road.Along, a => a >= along);
                foreach (int i in new[] { after - 1, after })
                {
                    if (i < 0)
                    {
                        continue;
                    }
                    float gap = Math.Abs(road.Along[i] - along);
                    if (gap < Match && (!gaps.TryGetValue((road.Index, i), out float least) || gap < least))
                    {
                        gaps[(road.Index, i)] = gap;
                        road.Nodes[i] = road.Nodes[i].On(course, place);
                    }
                }
            }
        }

        /// <summary>The nearest road that runs along way, up to reach m to the side, up to 30, and the distance along it.</summary>
        public bool Find(Vector3 at, Vector3 way, float reach, out MapRoad road, out float along) => Find(at, way, reach, out road, out along, out _, null);

        /// <summary>Of the roads that fit, or all with null; off is the distance to it, m.</summary>
        public bool Find(Vector3 at, Vector3 way, float reach, out MapRoad road, out float along, out float off, Predicate<MapRoad> fits)
        {
            (int x, int y) = CellOf(at);
            road = null;
            along = 0f;
            float nearest = reach;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (!cells.TryGetValue((x + dx, y + dy), out List<(int Road, int Node)> list))
                    {
                        continue;
                    }
                    foreach ((int r, int i) in list)
                    {
                        // The link before the node, and the one after.
                        MapRoad candidate = Roads[r];
                        if (fits != null && !fits(candidate))
                        {
                            continue;
                        }
                        for (int a = Math.Max(0, i - 1); a <= i && a + 1 < candidate.Nodes.Length; a++)
                        {
                            Vector3 p = candidate.Nodes[a].Position, link = candidate.Nodes[a + 1].Position - p, gap = at - p;
                            float length = Flatland.Flatten(link).Length();
                            if (length < 0.1f || link.X * way.X + link.Y * way.Y < 0.7f * length)
                            {
                                continue;
                            }
                            float part = Math.Max(0f, Math.Min(1f, (gap.X * link.X + gap.Y * link.Y) / (length * length)));
                            Vector3 rest = gap - link * part;
                            float far = Flatland.Flatten(rest).Length();
                            if (far < nearest && Math.Abs(rest.Z) < MaxRise)
                            {
                                nearest = far;
                                road = candidate;
                                along = candidate.Along[a] + part * (candidate.Along[a + 1] - candidate.Along[a]);
                            }
                        }
                    }
                }
            }
            off = nearest;
            return road != null;
        }

        /// <summary>Direction over a distance from a road's start, m, or up to its end when back is set, going straight on where it's longer than the road.</summary>
        public Vector3 WayOf(int index, float distance, bool back)
        {
            MapRoad road = Roads[index];
            Vector3 from = road.Nodes[back ? road.Nodes.Length - 1 : 0].Position, at = from;
            float gone = 0f;
            while (true)
            {
                int n = road.Nodes.Length;
                for (int i = 1; i < n; i++)
                {
                    Vector3 to = road.Nodes[back ? n - 1 - i : i].Position;
                    gone += to.DistanceTo(at);
                    at = to;
                    if (gone >= distance)
                    {
                        return Flatland.Flat(back ? from - at : at - from);
                    }
                }
                Vector3 end = road.Nodes[back ? 0 : n - 1].Direction;
                road = Straightest(back ? (IReadOnlyList<int>)road.Before : road.Next, end, back);
                if (road == null)
                {
                    return Flatland.Flat(back ? from - at : at - from);
                }
            }
        }

        /// <summary>The node this far past a place on a road, m, or the first after it, going straight on at forks.</summary>
        public RoadNode NodeAhead(MapRoad road, float along, float distance)
        {
            along = GoOn(ref road, along + distance);
            int node = Array.FindIndex(road.Along, a => a >= along);
            return road.Nodes[node < 0 ? road.Nodes.Length - 1 : node];
        }

        /// <summary>The node this far before a place on a road, m, going straight back where roads meet; the first one where none leads there.</summary>
        public RoadNode NodeBehind(MapRoad road, float along, float distance)
        {
            const int MostRoads = 60;
            along -= distance;
            for (int i = 0; i < MostRoads && along < 0f; i++)
            {
                MapRoad before = Straightest(road.Before, road.Nodes[0].Direction, true);
                if (before == null)
                {
                    break;
                }
                road = before;
                along += road.Length;
            }
            return road.Nodes[Math.Max(0, Array.FindLastIndex(road.Along, a => a <= along))];
        }

        /// <summary>A highway runs this close, m, in any direction.</summary>
        public bool HasHighway(Vector3 at, float reach)
        {
            foreach (Vector3 way in new[] { new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, -1f, 0f), new Vector3(-1f, 0f, 0f) })
            {
                if (Find(at, way, reach, out _, out _, out _, r => r.Highway))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The place this far from a road's start, m, going straight on at forks.</summary>
        public Vector3 PointAhead(MapRoad road, float distance)
        {
            float along = GoOn(ref road, distance);
            int node = Math.Max(1, Array.FindIndex(road.Along, a => a >= along));
            Vector3 from = road.Nodes[node - 1].Position, to = road.Nodes[node].Position;
            return from + (to - from) * Math.Max(0f, Math.Min(1f, (along - road.Along[node - 1]) / Math.Max(0.1f, road.Along[node] - road.Along[node - 1])));
        }

        /// <summary>The road a distance from a road's start is on, and the distance along that one, m.</summary>
        float GoOn(ref MapRoad road, float distance)
        {
            const int MostRoads = 60;
            for (int i = 0; i < MostRoads && distance > road.Length; i++)
            {
                distance -= road.Length;
                road = Straightest(road.Next, road.Nodes[road.Nodes.Length - 1].Direction, false);
            }
            return Math.Min(distance, road.Length);
        }

        /// <summary>
        /// The shortest way over the map, without streets, from a place on a road to one on another, m along each; the roads in
        /// order, both included. Null where none leads there.
        /// </summary>
        public List<MapRoad> Shortest(MapRoad from, float along, MapRoad to, float at)
        {
            if (from == to)
            {
                return along <= at ? new List<MapRoad> { from } : null;
            }
            Dictionary<int, float> lengths = Reach(from, out Dictionary<int, int> before);
            return lengths.ContainsKey(to.Index) ? WayTo(from, to, before) : null;
        }

        /// <summary>
        /// The way over the map, without streets, from a place on a road, m along it, to the one from where a destination is
        /// reached best: each m left to it, straight, counts as much as offCost m of the way. at is m along the last road.
        /// </summary>
        public List<MapRoad> Toward(MapRoad from, float along, Vector3 to, float offCost, out float at)
        {
            Dictionary<int, float> lengths = Reach(from, out Dictionary<int, int> before);
            MapRoad best = from;
            at = along;
            float least = float.MaxValue;
            foreach (int r in lengths.Keys)
            {
                MapRoad road = Roads[r];
                for (int i = 0; i < road.Nodes.Length; i++)
                {
                    float way = lengths[r] + road.Along[i] - along, cost = way + offCost * Flatland.Flatten(road.Nodes[i].Position - to).Length();
                    if (way >= 0f && cost < least)
                    {
                        least = cost;
                        best = road;
                        at = road.Along[i];
                    }
                }
            }
            return WayTo(from, best, before);
        }

        List<MapRoad> WayTo(MapRoad from, MapRoad to, Dictionary<int, int> before)
        {
            var way = new List<MapRoad> { to };
            while (way[0] != from)
            {
                way.Insert(0, Roads[before[way[0].Index]]);
            }
            return way;
        }

        /// <summary>Shortest lengths from the start of a road to those of all it leads to, m, aside from streets; and the road before each.</summary>
        Dictionary<int, float> Reach(MapRoad from, out Dictionary<int, int> before)
        {
            before = new Dictionary<int, int>();
            var lengths = new Dictionary<int, float> { [from.Index] = 0f };
            var open = new SortedSet<(float Length, int Road)> { (0f, from.Index) };
            while (open.Count > 0)
            {
                (float length, int road) = open.Min;
                open.Remove(open.Min);
                float end = length + Roads[road].Length;
                foreach (int next in Roads[road].Next)
                {
                    bool known = lengths.TryGetValue(next, out float least);
                    if (Roads[next].Street || (known && least <= end))
                    {
                        continue;
                    }
                    if (known)
                    {
                        open.Remove((least, next));
                    }
                    lengths[next] = end;
                    before[next] = road;
                    open.Add((end, next));
                }
            }
            return lengths;
        }

        /// <summary>The road most in line with way at the place they share; null for none.</summary>
        public MapRoad Straightest(IReadOnlyList<int> roads, Vector3 way, bool back)
        {
            MapRoad best = null;
            float most = float.MinValue;
            foreach (int r in roads)
            {
                MapRoad road = Roads[r];
                float along = Vector3.Dot(road.Nodes[back ? road.Nodes.Length - 1 : 0].Direction, way) - (road.LaneChange ? 1f : 0f) - (road.Street ? 2f : 0f);
                if (along > most)
                {
                    most = along;
                    best = road;
                }
            }
            return best;
        }
    }
}
