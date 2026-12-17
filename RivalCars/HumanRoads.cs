using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    /// <summary>The recorded lines along a road in one direction, with the computed racing line as one more.</summary>
    sealed class Course
    {
        public bool Closed;
        /// <summary>A shortcut over city streets, with some of the highway before and after.</summary>
        public bool Street;
        /// <summary>Distance between places, m.</summary>
        public float Step;
        public string[] Names;
        /// <summary>Each line's car's cornering limit, m/s²; 0 for the computed line.</summary>
        public float[] Grips;
        public Vector3[] Points, Ways;
        /// <summary>Paved edges of the driver's side, and each line's place, as offsets to the right, m.</summary>
        public float[] Left, Right;
        public bool[] TwoWay;
        /// <summary>By line and place: offset, m; speed, m/s, 0 for no limit; and slide angle, deg, positive with the nose to the left.</summary>
        public float[][] Side, Speed, Slide;

        public int Count => Points.Length;
        public int Lines => Names.Length;

        public int Wrap(int i) => Closed ? (i % Count + Count) % Count : Math.Max(0, Math.Min(Count - 1, i));
    }

    /// <summary>What a rival's line is at one place.</summary>
    struct LinePlace
    {
        public bool Found, TwoWay;
        public Course Course;
        /// <summary>Distance along the course, m.</summary>
        public float Along;
        /// <summary>Where the line is, and the road's edges, in the world.</summary>
        public Vector3 Point, Left, Right;
        /// <summary>The outermost recorded laps on each side.</summary>
        public Vector3 UsedLeft, UsedRight;
        /// <summary>m/s, 0 for no limit, at the recording car's limit Grip, m/s².</summary>
        public float Speed, Grip;
        /// <summary>The slide of the lap that slid most here, deg.</summary>
        public float Slide;
    }

    /// <summary>Recorded roads, from export_roads.py, and lookup by place.</summary>
    sealed class HumanRoads
    {
        const float Cell = 60f, Reach = 22f, MaxRise = 6f;

        readonly List<Course> courses = new List<Course>();
        readonly Dictionary<(int, int), List<(int Course, int Place)>> cells = new Dictionary<(int, int), List<(int, int)>>();

        public IReadOnlyList<Course> Courses => courses;
        /// <summary>Shortcuts, which only a route on the road map leads to; Find leaves them out.</summary>
        public IReadOnlyList<Course> Streets { get; private set; } = Array.Empty<Course>();

        /// <summary>Roads from export_roads.py, and shortcuts from build_road_map.py; none when there's no file.</summary>
        public static HumanRoads Load(string path, string shortcuts = null)
        {
            var roads = new HumanRoads();
            foreach (Course course in ReadAll(path))
            {
                roads.Add(course);
            }
            List<Course> streets = ReadAll(shortcuts);
            streets.ForEach(c => c.Street = true);
            roads.Streets = streets;
            return roads;
        }

        static List<Course> ReadAll(string path)
        {
            var read = new List<Course>();
            if (!File.Exists(path))
            {
                return read;
            }
            using (var reader = new StreamReader(path))
            {
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    string[] head = line.Split(',');
                    if (head[0] != "course")
                    {
                        throw new InvalidDataException("not a course: " + line);
                    }
                    read.Add(Read(reader, head));
                }
            }
            return read;
        }

        static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        static Course Read(StreamReader reader, string[] head)
        {
            int count = int.Parse(head[3], CultureInfo.InvariantCulture), lines = int.Parse(head[4], CultureInfo.InvariantCulture);
            string[] names = reader.ReadLine().Split(','), grips = reader.ReadLine().Split(',');
            var c = new Course
            {
                Closed = head[1] == "1",
                Step = Number(head[2]),
                Names = new string[lines],
                Grips = new float[lines],
                Points = new Vector3[count],
                Ways = new Vector3[count],
                Left = new float[count],
                Right = new float[count],
                TwoWay = new bool[count],
                Side = new float[lines][],
                Speed = new float[lines][],
                Slide = new float[lines][],
            };
            for (int l = 0; l < lines; l++)
            {
                c.Names[l] = names[l + 1];
                c.Grips[l] = Number(grips[l + 1]);
                c.Side[l] = new float[count];
                c.Speed[l] = new float[count];
                c.Slide[l] = new float[count];
            }
            for (int i = 0; i < count; i++)
            {
                string[] v = reader.ReadLine().Split(',');
                c.Points[i] = new Vector3(Number(v[0]), Number(v[1]), Number(v[2]));
                c.Ways[i] = new Vector3(Number(v[3]), Number(v[4]), 0f);
                c.Left[i] = Number(v[5]);
                c.Right[i] = Number(v[6]);
                c.TwoWay[i] = v[7] == "1";
                for (int l = 0; l < lines; l++)
                {
                    c.Side[l][i] = Number(v[8 + l * 3]);
                    c.Speed[l][i] = Number(v[9 + l * 3]);
                    c.Slide[l][i] = Number(v[10 + l * 3]);
                }
            }
            return c;
        }

        public void Add(Course course)
        {
            int index = courses.Count;
            courses.Add(course);
            for (int i = 0; i < course.Count; i++)
            {
                (int, int) key = CellOf(course.Points[i]);
                if (!cells.TryGetValue(key, out List<(int, int)> list))
                {
                    cells[key] = list = new List<(int, int)>();
                }
                list.Add((index, i));
            }
        }

        static (int, int) CellOf(Vector3 p) => ((int)Math.Floor(p.X / Cell), (int)Math.Floor(p.Y / Cell));

        /// <summary>The course and place at a point, for travel along way; null when no recorded road is there.</summary>
        public Course Find(Vector3 at, Vector3 way, out int place)
        {
            (int x, int y) = CellOf(at);
            Course best = null;
            place = -1;
            float least = Reach * Reach;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (!cells.TryGetValue((x + dx, y + dy), out List<(int Course, int Place)> list))
                    {
                        continue;
                    }
                    foreach ((int c, int i) in list)
                    {
                        Course course = courses[c];
                        Vector3 gap = at - course.Points[i];
                        float far = gap.X * gap.X + gap.Y * gap.Y;
                        if (far < least && Math.Abs(gap.Z) < MaxRise && Vector3.Dot(course.Ways[i], way) > 0.7f)
                        {
                            least = far;
                            best = course;
                            place = i;
                        }
                    }
                }
            }
            return best;
        }
    }

    /// <summary>
    /// A rival's own mix of a course's lines. It changes along the road: each stretch is one line, the computed one included,
    /// or two lines between them, eased into the next. The same rival has the same mix at the same place.
    /// </summary>
    sealed class LineMix
    {
        /// <summary>Length of a stretch, and of the change into the next one, m.</summary>
        const float Stretch = 1600f, Change = 500f;
        const double SingleLine = 0.4;

        /// <summary>Seed for the average of the recorded lines.</summary>
        public const int Average = -1;

        readonly int seed;
        readonly float computed;

        /// <summary>computed is the share of stretches on the computed line alone, aside from those the mix gives it.</summary>
        public LineMix(int seed, float computed = 0f)
        {
            this.seed = seed;
            this.computed = computed;
        }

        /// <summary>Each line's share at a place; they add up to 1.</summary>
        public float[] Shares(Course course, int place)
        {
            if (seed == Average)
            {
                int recorded = Math.Max(1, course.Grips.Count(g => g > 0f));
                return course.Grips.Select(g => g > 0f || course.Lines == 1 ? 1f / recorded : 0f).ToArray();
            }
            float along = place * course.Step, length = course.Count * course.Step;
            int stretches = Math.Max(1, (int)(length / Stretch));
            float each = length / stretches;
            int stretch = Math.Min(stretches - 1, (int)(along / each));
            float left = (stretch + 1) * each - along;
            float[] now = Pick(course, stretch);
            if (left >= Change)
            {
                return now;
            }
            int after = stretch + 1 < stretches ? stretch + 1 : course.Closed ? 0 : stretch;
            float[] next = Pick(course, after);
            float part = 1f - left / Change;
            part = part * part * (3f - 2f * part);
            for (int l = 0; l < now.Length; l++)
            {
                now[l] += (next[l] - now[l]) * part;
            }
            return now;
        }

        float[] Pick(Course course, int stretch)
        {
            int lines = course.Lines;
            var random = new Random(unchecked(seed * 7919 + stretch * 104729));
            // The first numbers of close seeds are alike.
            random.NextDouble();
            random.NextDouble();
            var shares = new float[lines];
            int one = random.Next(lines), two = random.Next(lines);
            float split = random.NextDouble() < SingleLine ? 1f : 0.2f + 0.6f * (float)random.NextDouble();
            shares[one] += split;
            shares[two] += 1f - split;
            // A line with no grip is computed, not recorded.
            int line = Array.FindIndex(course.Grips, g => g <= 0f);
            if (line >= 0 && random.NextDouble() < computed)
            {
                Array.Clear(shares, 0, lines);
                shares[line] = 1f;
            }
            return shares;
        }

        public LinePlace At(Course course, int place)
        {
            place = course.Wrap(place);
            float[] shares = Shares(course, place);
            float side = 0f, speed = 0f, grip = 0f, limited = 0f, slide = 0f, leftmost = float.MaxValue, rightmost = float.MinValue;
            for (int l = 0; l < shares.Length; l++)
            {
                side += shares[l] * course.Side[l][place];
                if (course.Grips[l] > 0f)
                {
                    leftmost = Math.Min(leftmost, course.Side[l][place]);
                    rightmost = Math.Max(rightmost, course.Side[l][place]);
                }
                if (course.Speed[l][place] > 0f)
                {
                    speed += shares[l] * course.Speed[l][place];
                    grip += shares[l] * course.Grips[l];
                    limited += shares[l];
                }
                // Averaging with laps that gripped here would flatten it.
                slide = Math.Abs(course.Slide[l][place]) > Math.Abs(slide) ? course.Slide[l][place] : slide;
            }
            Vector3 right = Flatland.Right(course.Ways[place]);
            return new LinePlace
            {
                Found = true,
                Course = course,
                Along = place * course.Step,
                TwoWay = course.TwoWay[place],
                Point = course.Points[place] + right * side,
                Left = course.Points[place] + right * course.Left[place],
                Right = course.Points[place] + right * course.Right[place],
                UsedLeft = course.Points[place] + right * leftmost,
                UsedRight = course.Points[place] + right * rightmost,
                Speed = limited > 0.5f ? speed / limited : 0f,
                Grip = limited > 0.5f ? grip / limited : 0f,
                Slide = slide,
            };
        }
    }
}
