using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Best first; as in build_streets.py.</summary>
    enum StreetKind { Freeway, Ramp, Main, Street, Alley, Dirt }

    /// <summary>A road between two junctions, in one direction.</summary>
    sealed class StreetArc
    {
        /// <summary>Its direction at a junction is over this much of it, m.</summary>
        const float Chord = 25f;

        public readonly int Index, From, To;
        public readonly StreetKind Kind;
        public readonly bool LaneChange;
        /// <summary>To drive it, s.</summary>
        public readonly float Time;
        /// <summary>Hash of its name; 0 for none.</summary>
        public readonly uint Street;
        /// <summary>The same road in the other direction; -1 for one-way.</summary>
        public readonly int Back;
        public readonly Vector3[] Points;
        /// <summary>Distance of each point from the start, m.</summary>
        public readonly float[] Along;
        /// <summary>Directions at its start and its end.</summary>
        public readonly Vector3 WayIn, WayOut;

        public StreetArc(int index, int from, int to, StreetKind kind, bool laneChange, float time, uint street, int back, Vector3[] points)
        {
            (Index, From, To, Kind, LaneChange, Time, Street, Back, Points) = (index, from, to, kind, laneChange, time, street, back, points);
            Along = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
            {
                Along[i] = Along[i - 1] + points[i].DistanceTo(points[i - 1]);
            }
            WayIn = Flatland.Flat(PointAt(Chord) - points[0]);
            WayOut = Flatland.Flat(points[points.Length - 1] - PointAt(Length - Chord));
        }

        public float Length => Along[Along.Length - 1];

        public bool Highway => Kind <= StreetKind.Ramp;

        /// <summary>m from its start, kept to its ends.</summary>
        public Vector3 PointAt(float along)
        {
            int i = Array.BinarySearch(Along, along);
            i = Math.Max(1, Math.Min(Along.Length - 1, i < 0 ? ~i : i));
            float part = Math.Max(0f, Math.Min(1f, (along - Along[i - 1]) / Math.Max(0.01f, Along[i] - Along[i - 1])));
            return Points[i - 1] + (Points[i] - Points[i - 1]) * part;
        }
    }

    /// <summary>The nearest place on a road.</summary>
    struct StreetPlace
    {
        public StreetArc Arc;
        /// <summary>From the road's start, and from the place that was asked for, m.</summary>
        public float Along, Off;
        /// <summary>Height between them, m.</summary>
        public float Rise;
        /// <summary>The road's, there.</summary>
        public Vector3 Way;
    }

    /// <summary>Streets and freeways with driving times, from build_streets.py. No game calls; it can be used on any thread.</summary>
    sealed class StreetMap
    {
        const float Cell = 50f, MaxRise = 6f;

        readonly List<StreetArc> arcs = new List<StreetArc>();
        readonly List<List<int>> leaving = new List<List<int>>();
        /// <summary>Roads, in the direction of the file, and the number of the point at the end of their part in each square.</summary>
        readonly Dictionary<(int, int), List<(int Arc, int Point)>> cells = new Dictionary<(int, int), List<(int, int)>>();

        public IReadOnlyList<StreetArc> Arcs => arcs;

        /// <summary>Roads that start at a junction.</summary>
        public IEnumerable<StreetArc> Leaving(int junction) => leaving[junction].Select(a => arcs[a]);

        /// <summary>Empty when there's no file.</summary>
        public static StreetMap Load(string path)
        {
            var map = new StreetMap();
            if (!File.Exists(path))
            {
                return map;
            }
            using (var reader = new StreamReader(path))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    string[] head = line.Split(',');
                    if (head[0] != "road")
                    {
                        throw new InvalidDataException("not a road: " + line);
                    }
                    float[] v = Array.ConvertAll(reader.ReadLine().Split(','), Number);
                    var points = new Vector3[v.Length / 3];
                    for (int i = 0; i < points.Length; i++)
                    {
                        points[i] = new Vector3(v[3 * i], v[3 * i + 1], v[3 * i + 2]);
                    }
                    map.Add(Whole(head[2]), Whole(head[3]), (StreetKind)Whole(head[4]), points, Number(head[6]), Number(head[7]), head[5] == "1", uint.Parse(head[8], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                }
            }
            return map;
        }

        static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        static int Whole(string s) => int.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>back is the time in the other direction, s; 0 for a one-way road.</summary>
        public void Add(int from, int to, StreetKind kind, Vector3[] points, float time, float back, bool laneChange = false, uint street = 0)
        {
            if (points.Length < 2)
            {
                throw new InvalidDataException("a road of one point");
            }
            int index = arcs.Count;
            Join(new StreetArc(index, from, to, kind, laneChange, time, street, back > 0f ? index + 1 : -1, points));
            if (back > 0f)
            {
                Join(new StreetArc(index + 1, to, from, kind, laneChange, back, street, index, points.Reverse().ToArray()));
            }
            for (int i = 1; i < points.Length; i++)
            {
                int parts = (int)(points[i].DistanceTo(points[i - 1]) / (Cell / 2f)) + 1;
                for (int p = 0; p <= parts; p++)
                {
                    (int, int) key = CellOf(points[i - 1] + (points[i] - points[i - 1]) * (p / (float)parts));
                    if (!cells.TryGetValue(key, out List<(int, int)> list))
                    {
                        cells[key] = list = new List<(int, int)>();
                    }
                    if (!list.Contains((index, i)))
                    {
                        list.Add((index, i));
                    }
                }
            }
        }

        void Join(StreetArc arc)
        {
            arcs.Add(arc);
            while (leaving.Count <= Math.Max(arc.From, arc.To))
            {
                leaving.Add(new List<int>());
            }
            leaving[arc.From].Add(arc.Index);
        }

        static (int, int) CellOf(Vector3 p) => ((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell));

        /// <summary>The nearest place on each road within reach, m, in both directions of travel; flat is for a place of unknown height.</summary>
        public List<StreetPlace> Near(Vector3 at, float reach, bool flat = false)
        {
            var best = new Dictionary<int, StreetPlace>();
            (int west, int south) = CellOf(at - new Vector3(reach, reach, 0f));
            (int east, int north) = CellOf(at + new Vector3(reach, reach, 0f));
            for (int x = west; x <= east; x++)
            {
                for (int y = south; y <= north; y++)
                {
                    if (!cells.TryGetValue((x, y), out List<(int Arc, int Point)> list))
                    {
                        continue;
                    }
                    foreach ((int a, int i) in list)
                    {
                        StreetArc arc = arcs[a];
                        Vector3 from = arc.Points[i - 1], link = arc.Points[i] - from;
                        float off = Away(at, from, link, out float part, out float rise);
                        if (off <= reach && (flat || rise < MaxRise) && !(best.TryGetValue(a, out StreetPlace known) && known.Off <= off))
                        {
                            best[a] = new StreetPlace { Arc = arc, Along = arc.Along[i - 1] + part * (arc.Along[i] - arc.Along[i - 1]), Off = off, Rise = rise, Way = Flatland.Flat(link) };
                        }
                    }
                }
            }
            var found = best.Values.ToList();
            found.AddRange(best.Values.Where(p => p.Arc.Back >= 0).Select(p => new StreetPlace { Arc = arcs[p.Arc.Back], Along = p.Arc.Length - p.Along, Off = p.Off, Rise = p.Rise, Way = -p.Way }).ToList());
            return found;
        }

        /// <summary>From a place to a straight line, on the ground plane, m; part is where along it, 0 to 1, and rise the height between them.</summary>
        public static float Away(Vector3 at, Vector3 from, Vector3 link, out float part, out float rise)
        {
            Vector3 gap = at - from;
            part = Math.Max(0f, Math.Min(1f, (gap.X * link.X + gap.Y * link.Y) / Math.Max(0.01f, link.X * link.X + link.Y * link.Y)));
            Vector3 rest = gap - link * part;
            rise = Math.Abs(rest.Z);
            return Flatland.Flatten(rest).Length();
        }
    }
}
