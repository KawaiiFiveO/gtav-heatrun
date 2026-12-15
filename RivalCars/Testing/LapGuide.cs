using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    enum GuideMode { First, All, Off }

    /// <summary>
    /// Shows recorded laps on the road ahead while another is recorded: the first one in the player's direction as a
    /// ribbon, as DriftPhysicsV draws replay layers, and with All, the others as lines.
    /// </summary>
    sealed class LapGuide
    {
        /// <summary>Distance between the points kept, m.</summary>
        const float Spacing = 3f;
        /// <summary>Shown this far ahead and behind, m; every point up to Close, and every third after it.</summary>
        const float Ahead = 400f, Behind = 12f, Close = 100f;
        const float HalfWidth = 0.3f, Lift = 0.07f;
        /// <summary>A lap this far from the player, m, isn't at the same place.</summary>
        const float Reach = 45f;
        const int Alpha = 150, FindMs = 1000, GroundsPerFrame = 12;
        /// <summary>Slide angle shown as a drift, deg.</summary>
        const float DriftAngle = 15f;
        static readonly Color Accelerating = Color.FromArgb(40, 130, 255), Braking = Color.FromArgb(255, 45, 45),
            Drifting = Color.FromArgb(255, 190, 30), Coasting = Color.White;
        static readonly Color[] Others = { Color.LimeGreen, Color.MediumPurple, Color.Orange, Color.Cyan, Color.HotPink };

        struct Point
        {
            public Vector3 Position;
            public Color Color;
        }

        sealed class Lap
        {
            public string Car;
            public Point[] Points;
            /// <summary>Road's height at each point; NaN until it's known.</summary>
            public float[] Ground;
            /// <summary>The player's place; -1 when elsewhere.</summary>
            public int At = -1;
            public int NextFind;
        }

        readonly List<Lap> laps = new List<Lap>();
        readonly Action<string> log;
        int grounds;

        public LapGuide(Action<string> log)
        {
            this.log = log;
        }

        public GuideMode Mode { get; private set; }

        public string NextMode()
        {
            Mode = (GuideMode)(((int)Mode + 1) % 3);
            return Mode == GuideMode.First ? "first lap shown." : Mode == GuideMode.All ? "all laps shown." : "laps hidden.";
        }

        /// <summary>The car of the lap shown as a ribbon; empty with none here.</summary>
        public string Car => laps.FirstOrDefault(l => l.At >= 0)?.Car ?? "";

        /// <summary>Loads the laps recorded with no traffic, oldest first.</summary>
        public void Load(string dir)
        {
            laps.Clear();
            if (!Directory.Exists(dir))
            {
                return;
            }
            foreach (string path in Directory.GetFiles(dir, "*.csv").OrderBy(p => p, StringComparer.Ordinal))
            {
                try
                {
                    Lap lap = Read(path);
                    if (lap != null)
                    {
                        laps.Add(lap);
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
                {
                    log("guide: " + Path.GetFileName(path) + " not read, " + e.Message);
                }
            }
            log(string.Format(CultureInfo.InvariantCulture, "guide: {0} laps loaded", laps.Count));
        }

        /// <summary>Null for a lap with traffic, or a short one. Rewound parts are dropped.</summary>
        static Lap Read(string path)
        {
            var samples = new List<(double Time, Point Point)>();
            string car;
            // The file being recorded is open for writing.
            using (var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
            {
                string info = reader.ReadLine() ?? "";
                if (info.Contains("traffic=True"))
                {
                    return null;
                }
                car = info.Split(' ').Where(p => p.StartsWith("name=", StringComparison.Ordinal)).Select(p => p.Substring(5)).FirstOrDefault() ?? "";
                List<string> names = (reader.ReadLine() ?? "").Split(',').ToList();
                int x = names.IndexOf("x"), slide = names.IndexOf("slide"), throttle = names.IndexOf("throttle"), brake = names.IndexOf("brake"), handbrake = names.IndexOf("handbrake");
                if (x < 0 || slide < 0 || throttle < 0 || brake < 0 || handbrake < 0)
                {
                    return null;
                }
                float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture);
                for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                {
                    string[] v = line.Split(',');
                    if (v[0] == "REWIND" && v.Length > 1)
                    {
                        double to = double.Parse(v[1], CultureInfo.InvariantCulture) + 1e-6;
                        while (samples.Count > 0 && samples[samples.Count - 1].Time > to)
                        {
                            samples.RemoveAt(samples.Count - 1);
                        }
                        continue;
                    }
                    if (v.Length != names.Count)
                    {
                        continue;
                    }
                    var at = new Vector3(Number(v[x]), Number(v[x + 1]), Number(v[x + 2]));
                    if (samples.Count > 0 && samples[samples.Count - 1].Point.Position.DistanceTo(at) < Spacing)
                    {
                        continue;
                    }
                    Color color = Math.Abs(Number(v[slide])) >= DriftAngle ? Drifting
                        : Number(v[brake]) > 0.1f || v[handbrake] == "1" ? Braking
                        : Number(v[throttle]) > 0.1f ? Accelerating : Coasting;
                    samples.Add((double.Parse(v[0], CultureInfo.InvariantCulture), new Point { Position = at, Color = color }));
                }
            }
            return samples.Count < 100 ? null : new Lap
            {
                Car = car,
                Points = samples.Select(s => s.Point).ToArray(),
                Ground = Enumerable.Repeat(float.NaN, samples.Count).ToArray(),
            };
        }

        /// <summary>Call every frame while recording.</summary>
        public void Draw(int now, Vehicle car)
        {
            if (Mode == GuideMode.Off)
            {
                return;
            }
            grounds = GroundsPerFrame;
            Vector3 position = car.Position, way = Flatland.Flat(car.Speed > 3f ? car.Velocity : car.ForwardVector);
            Vector3 camera = GameplayCamera.Position;
            bool first = true;
            for (int i = 0; i < laps.Count; i++)
            {
                Lap lap = laps[i];
                Follow(lap, now, position, way);
                if (lap.At < 0)
                {
                    continue;
                }
                if (first)
                {
                    Ribbon(lap, camera);
                    first = false;
                    if (Mode == GuideMode.First)
                    {
                        return;
                    }
                }
                else
                {
                    Thread(lap, Others[(i - 1) % Others.Length]);
                }
            }
        }

        /// <summary>Keeps the player's place on the lap, looking over all of it once a second when it's lost.</summary>
        static void Follow(Lap lap, int now, Vector3 position, Vector3 way)
        {
            if (lap.At >= 0)
            {
                int best = Nearest(lap, position, way, Math.Max(0, lap.At - 20), Math.Min(lap.Points.Length - 2, lap.At + 60));
                if (best >= 0)
                {
                    lap.At = best;
                    // Near the end, the lap's start may carry on from here.
                    if (lap.Points.Length - best > 80)
                    {
                        return;
                    }
                }
            }
            if (now < lap.NextFind)
            {
                return;
            }
            lap.NextFind = now + FindMs;
            lap.At = Nearest(lap, position, way, 0, lap.Points.Length - 2);
        }

        static int Nearest(Lap lap, Vector3 position, Vector3 way, int from, int to)
        {
            int best = -1;
            float least = Reach;
            for (int i = from; i <= to; i++)
            {
                Vector3 at = lap.Points[i].Position;
                float distance = at.DistanceTo(position) + (lap.Points.Length - i < 80 ? 10f : 0f);
                if (distance < least && Vector3.Dot(Flatland.Flat(lap.Points[i + 1].Position - at), way) > 0.3f)
                {
                    least = distance;
                    best = i;
                }
            }
            return best;
        }

        Vector3 OnRoad(Lap lap, int i)
        {
            Vector3 at = lap.Points[i].Position;
            if (float.IsNaN(lap.Ground[i]) && grounds > 0)
            {
                grounds--;
                var z = new OutputArgument();
                if (Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, at.X, at.Y, at.Z + 0.5f, z, false, false))
                {
                    float ground = z.GetResult<float>();
                    if (Math.Abs(ground - at.Z) < 2.5f)
                    {
                        lap.Ground[i] = ground;
                    }
                }
            }
            at.Z = (float.IsNaN(lap.Ground[i]) ? at.Z - 0.5f : lap.Ground[i]) + Lift;
            return at;
        }

        void Ribbon(Lap lap, Vector3 camera)
        {
            float gone = -Behind;
            int i = Math.Max(0, lap.At - (int)(Behind / Spacing));
            Vector3 from = OnRoad(lap, i), side = Side(lap, i);
            while (gone < Ahead)
            {
                int next = Math.Min(lap.Points.Length - 1, i + (gone < Close ? 1 : 3));
                if (next == i)
                {
                    return;
                }
                Vector3 to = OnRoad(lap, next), nextSide = Side(lap, next);
                float length = from.DistanceTo(to), fade = Math.Min(1f, (Ahead - gone) / 120f);
                // A gap, as after a rewind, isn't drawn across.
                if (length < 40f && fade > 0f)
                {
                    Color c = Color.FromArgb((int)(Alpha * fade), lap.Points[i].Color);
                    Triangle(from - side, from + side, to + nextSide, c, camera);
                    Triangle(from - side, to + nextSide, to - nextSide, c, camera);
                }
                gone += length;
                from = to;
                side = nextSide;
                i = next;
            }
        }

        static Vector3 Side(Lap lap, int i)
        {
            int a = Math.Max(0, i - 1), b = Math.Min(lap.Points.Length - 1, i + 1);
            return Flatland.Right(Flatland.Flat(lap.Points[b].Position - lap.Points[a].Position)) * HalfWidth;
        }

        void Thread(Lap lap, Color color)
        {
            float gone = 0f;
            for (int i = lap.At; i + 3 < lap.Points.Length && gone < Ahead; i += 3)
            {
                Vector3 a = OnRoad(lap, i), b = OnRoad(lap, i + 3);
                float length = a.DistanceTo(b);
                if (length < 40f)
                {
                    GameApi.DrawLine(a, b, color);
                }
                gone += length;
            }
        }

        /// <summary>Triangles show from one side only, so it's turned to face the camera.</summary>
        static void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3 camera)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), camera - a) < 0f)
            {
                Vector3 swap = b;
                b = c;
                c = swap;
            }
            Function.Call(Hash.DRAW_POLY, a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z, (int)color.R, (int)color.G, (int)color.B, (int)color.A);
        }
    }
}
