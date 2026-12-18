using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>Called during a Tour with time, position, velocity, forward, throttle, and traffic.</summary>
        static Action<float, Vector3, Vector3, Vector3, float, List<Obstacle>> watcher;

        static float traffic = 6f;

        sealed class Value
        {
            public string Name;
            public Func<Style, float> Get;
            public Action<Style, float> Set;
            public float[] Try;
        }

        static readonly Value[] Values =
        {
            new Value { Name = "Pace", Get = s => s.Pace, Set = (s, v) => s.Pace = v, Try = new[] { 0.8f, 0.9f, 1f, 1.05f } },
            new Value { Name = "Cornering", Get = s => s.Cornering, Set = (s, v) => s.Cornering = v, Try = new[] { 0.6f, 0.8f, 1f, 1.2f } },
            new Value { Name = "Braking", Get = s => s.Braking, Set = (s, v) => s.Braking = v, Try = new[] { 0.5f, 0.7f, 1f } },
            new Value { Name = "Clearance", Get = s => s.Clearance, Set = (s, v) => s.Clearance = v, Try = new[] { 0.2f, 0.7f, 1.3f, 2f } },
            new Value { Name = "Oncoming", Get = s => s.Oncoming, Set = (s, v) => s.Oncoming = v, Try = new[] { 0f, 0.5f, 1f } },
            new Value { Name = "Drift", Get = s => s.Drift, Set = (s, v) => s.Drift = v, Try = new[] { 0f, 0.5f, 1f } },
            new Value { Name = "Wander", Get = s => s.Wander, Set = (s, v) => s.Wander = v, Try = new[] { 0f, 1f, 2f } },
            new Value { Name = "Lane", Get = s => s.Lane, Set = (s, v) => s.Lane = v, Try = new[] { -0.8f, 0f, 0.8f } },
            new Value { Name = "FastCurves", Get = s => s.FastCurves, Set = (s, v) => s.FastCurves = v, Try = new[] { 0.75f, 1f, 1.25f } },
            new Value { Name = "Balance", Get = s => s.LeftCurves - s.RightCurves, Set = (s, v) => { s.LeftCurves = 1f + v / 2f; s.RightCurves = 1f - v / 2f; }, Try = new[] { -0.3f, 0f, 0.3f } },
            new Value { Name = "Throttle", Get = s => s.Throttle, Set = (s, v) => s.Throttle = v, Try = new[] { 0.4f, 0.7f, 1f } },
            new Value { Name = "TurnIn", Get = s => s.TurnIn, Set = (s, v) => s.TurnIn = v, Try = new[] { -0.8f, 0f, 0.8f } },
            new Value { Name = "Consistency", Get = s => s.Consistency, Set = (s, v) => s.Consistency = v, Try = new[] { 0f, 0.5f, 1f } },
            new Value { Name = "RacingLine", Get = s => s.RacingLine, Set = (s, v) => s.RacingLine = v, Try = new[] { 0f, 0.5f, 1f } },
        };

        static void Learn(string folder, float km, float density, IEnumerable<string> only)
        {
            traffic = density;
            human = HumanRoads.Load(Path.Combine(folder, "roads.csv"), Path.Combine(folder, "shortcuts.csv"));
            RoadMap map = RoadMap.Load(Path.Combine(folder, "roadmap.csv"), human);
            var names = only.ToList();
            foreach (Value value in Values.Where(v => names.Count == 0 || names.Contains(v.Name)))
            {
                foreach (float set in value.Try)
                {
                    var style = new Style { Name = "learned", CarHits = 0f, WallHits = 0f };
                    value.Set(style, set);
                    Learner learner = Watch(map, style, km, out string way);
                    Style found = learner.Style();
                    Console.WriteLine(FormattableString.Invariant($"{value.Name,-11} {set,5:0.00} -> {value.Get(found),5:0.00}  ({way})  others: ")
                        + string.Join(" ", Values.Where(v => v != value).Select(v => FormattableString.Invariant($"{v.Name.Substring(0, 4)} {v.Get(found):0.00}"))));
                    if (verbose)
                    {
                        Console.WriteLine("      " + learner.Evidence());
                    }
                }
            }
        }

        static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        static Dictionary<string, CarLimits> Limits(string cars) => File.ReadAllLines(cars).Skip(1).Select(l => l.Split(',')).Where(p => p.Length > 11 && p[8].Length > 0).GroupBy(p => p[2])
            .ToDictionary(g => g.Key, g => g.Select(p => new CarLimits { Top = F(p[8]) / 3.6f, Accel = F(p[9]), Brake = F(p[10]), Grip = F(p[11]) }).First());

        static Room PavedRoom(Vector3 p, Vector3 d, Lanes l, float s) =>
            new Room(l.TwoWay ? l.Middle - l.Count * Lanes.Width - 1f : l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f);

        /// <summary>Learns from the game's player.csv.</summary>
        static void LearnDrive(string folder, string recording, string cars, string game, string output)
        {
            human = HumanRoads.Load(Path.Combine(folder, "roads.csv"), Path.Combine(folder, "shortcuts.csv"));
            RoadMap map = RoadMap.Load(Path.Combine(folder, "roadmap.csv"), human);
            Dictionary<string, CarLimits> limits = Limits(cars);
            var learner = new Learner();
            DriveStudy study = null;
            string car = "";
            float shown = 0f;
            string[][] rows = File.ReadAllLines(recording).Select(l => l.Split(',')).ToArray();
            var seen = new List<Obstacle>();
            for (int i = 0; i < rows.Length; i++)
            {
                string[] p = rows[i];
                if (p[0] != "p" || p.Length < 13 || !limits.ContainsKey(p[2]))
                {
                    continue;
                }
                if (p[2] != car)
                {
                    car = p[2];
                    study = new DriveStudy(learner, map, human, limits[car], 1f, 2.4f);
                }
                List<Obstacle> near = rows.Skip(i + 1).TakeWhile(v => v[0] == "v" && v.Length > 9).Select(v => new Obstacle(int.Parse(v[1]), new Vector3(F(v[2]), F(v[3]), F(v[4])), new Vector3(F(v[5]), F(v[6]), F(v[7])), F(v[8]), F(v[9]), false)).ToList();
                seen = near.Count > 0 ? near : seen;
                study.Update(double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), new Vector3(F(p[3]), F(p[4]), F(p[5])), new Vector3(F(p[6]), F(p[7]), F(p[8])), new Vector3(F(p[9]), F(p[10]), 0f), F(p[11]), p[12] == "1", () => seen, PavedRoom);
                if (learner.Distance > shown + 5000f)
                {
                    shown = learner.Distance;
                    Show(FormattableString.Invariant($"{shown / 1000f:0} km"), learner);
                }
            }
            Show("all", learner);
            if (output != null)
            {
                Lock(learner, game, output);
            }
        }

        /// <summary>Writes the game's learning.txt with curves from the recording, and its profile, locked.</summary>
        static void Lock(Learner learner, string game, string output)
        {
            bool Curve(string line) => line.StartsWith("curve ", StringComparison.Ordinal) || line.StartsWith("even ", StringComparison.Ordinal);
            string path = Path.Combine(output, "learning.txt");
            Directory.CreateDirectory(Path.Combine(output, "profiles"));
            learner.Save(path);
            var curves = File.ReadAllLines(path).Where(Curve);
            var kept = File.ReadAllLines(game).Where(l => !Curve(l));
            File.WriteAllText(path, string.Join("\n", kept.Concat(curves).OrderBy(l => l.Split('=')[0].Trim(), StringComparer.Ordinal)) + "\n", new System.Text.UTF8Encoding(false));
            Learner locked = Learner.Load(path);
            ProfileCode.Rounded(locked.Style()).Save(Path.Combine(output, "profiles", "player.ini"));
            Show("locked", locked);
        }

        /// <summary>Learns from each recording, then from all together.</summary>
        static void LearnLaps(string folder, string recordings, string cars)
        {
            human = HumanRoads.Load(Path.Combine(folder, "roads.csv"), Path.Combine(folder, "shortcuts.csv"));
            RoadMap map = RoadMap.Load(Path.Combine(folder, "roadmap.csv"), human);
            Dictionary<string, CarLimits> limits = Limits(cars);
            var all = new Learner();
            foreach (string file in Directory.GetFiles(recordings, "*.csv"))
            {
                string[] lines = File.ReadAllLines(file);
                string car = System.Text.RegularExpressions.Regex.Match(lines[0], "name=(.*) traffic").Groups[1].Value;
                var one = new Learner();
                foreach (Learner learner in new[] { one, all })
                {
                    var study = new DriveStudy(learner, map, human, limits[car], 1f, 2.4f);
                    foreach (string[] p in lines.Skip(2).Select(l => l.Split(',')).Where(p => p.Length > 12 && p[1].Length > 0))
                    {
                        double h = F(p[4]) * Math.PI / 180.0;
                        study.Update(double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), new Vector3(F(p[1]), F(p[2]), F(p[3])), new Vector3(F(p[5]), F(p[6]), F(p[7])), new Vector3((float)-Math.Sin(h), (float)Math.Cos(h), 0f), F(p[11]), false,
                            () => new List<Obstacle>(), PavedRoom);
                    }
                }
                Show(car, one);
            }
            Show("all", all);
        }

        static void Show(string name, Learner learner)
        {
            Style found = learner.Style();
            Console.WriteLine($"{name,-10} " + string.Join(" ", Values.Select(v => FormattableString.Invariant($"{v.Name.Substring(0, 4)} {v.Get(found):0.00}"))) + "  " + ProfileCode.Of(found));
            Console.WriteLine("      " + learner.Evidence());
        }

        /// <summary>way has the estimates at some distances.</summary>
        static Learner Watch(RoadMap map, Style style, float km, out string way)
        {
            var learner = new Learner();
            var steps = new List<string>();
            Func<Style, float> get = Values.First(v => Math.Abs(v.Get(style) - v.Get(new Style())) > 0.01f || v == Values.Last()).Get;
            float next = 5f;
            for (int seed = 1; learner.Distance < km * 1000f && seed < 99; seed++)
            {
                var study = new DriveStudy(learner, map, human, new CarLimits(), 1f, 2.4f);
                watcher = (now, position, velocity, forward, throttle, cars) =>
                {
                    study.Update(now, position, velocity, forward, throttle, false, () => cars, PavedRoom);
                    if (learner.Distance > next * 1000f)
                    {
                        steps.Add(FormattableString.Invariant($"{next:0}: {get(learner.Style()):0.00}"));
                        next *= 2f;
                    }
                };
                TextWriter console = Console.Out;
                Console.SetOut(TextWriter.Null);
                Tour(map, style, traffic, seed, 200f, new HashSet<int>());
                Console.SetOut(console);
            }
            watcher = null;
            way = "km " + string.Join(", ", steps);
            return learner;
        }
    }
}
