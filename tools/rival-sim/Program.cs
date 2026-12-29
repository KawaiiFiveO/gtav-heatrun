using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;

namespace RivalCars
{
    /// <summary>Drives RoadDriver on made-up roads with walls and traffic, and prints speed, hits, and stops. Arguments: v for each hit, quick for fewer runs, blind for a driver that sees no traffic; loop <roads file> for laps of the recorded loop; cars <roads file> <name:top km/h:accel:brake:grip>... for lap times; map <folder of roads.csv and roadmap.csv> <vehicles per km> <runs> <minutes> for drives over the road map, and unplanned to take the nearest recorded road, not the route's; follow <folder> [<gap, m>...] for rivals after a leader; forks <folder> [<km/h> <time, s>...] for a rival told to take the other road that long before a fork, and for those that change to the other side of a split; chase <folder with HeatRun.ini> [<runs> <minutes> <leader's top km/h>] for police after a leader; block <folder with HeatRun.ini> [<length, m> <width, m>] for rivals and police at roadblocks, of cars that size; pressure <folder with HeatRun.ini> [<runs> <minutes> <rival's top km/h> <vehicles per km>] for how often each profile, once rattled, comes to a hard curve or dodges a vehicle, spins out, and falls back; shortcuts <folder> for drives over each shortcut, with cross traffic and people; learn <folder> <km> <vehicles per km> [<value>...] for what's learned of profiles from watching them; learnlaps <folder> <folder of recordings> <cars.csv> for what's learned from recorded laps; learndrive <folder> <player.csv> <cars.csv> [<learning.txt> <output folder>] for what's learned from the game's recording of the player, and with the game's learning.txt, that file with curves from the recording, and its profiles/player.ini, locked.</summary>
    static partial class Program
    {
        sealed class Car
        {
            public int Id, Way = 1;
            public float Along, Offset, Speed, Want, Phase, Stop = float.MaxValue, HalfWidth = 1f, HalfLength = 2.4f, Pushed;
        }

        sealed class Road
        {
            public readonly List<RoadNode> Nodes = new List<RoadNode>();
            public readonly List<Vector3> Center = new List<Vector3>(), Direction = new List<Vector3>();

            public Vector3 At(float along, float offset)
            {
                int i = Math.Max(0, Math.Min(Center.Count - 1, (int)along));
                return Center[i] + Direction[i] * (along - i) + Flatland.Right(Direction[i]) * offset;
            }
        }

        sealed class Case
        {
            public string Name;
            /// <summary>The road as it is, and as its lane data says.</summary>
            public Lanes Real, Data;
            /// <summary>Walls, m right of the center.</summary>
            public float Left, Right;
            public int Oncoming;
            public float Tightest = 350f, Density = 10f, Trucks;
        }

        /// <summary>blind: the driver sees no traffic, to check that hits are counted.</summary>
        static bool verbose, blind;
        static HumanRoads human = new HumanRoads();

        static Road Make(Random random, float length, Case c)
        {
            var road = new Road();
            float heading = 0f, bend = 0f, left = 0f, nextNode = 0f;
            Vector3 at = Vector3.Zero;
            for (int m = 0; m < length; m++)
            {
                if (left <= 0f)
                {
                    left = 80f + (float)random.NextDouble() * 250f;
                    bend = random.NextDouble() < 0.4 ? 0f : (random.NextDouble() < 0.5 ? -1f : 1f) / (c.Tightest * (1f + (float)random.NextDouble() * 4f));
                    // Keeps the road from crossing itself.
                    if (Math.Abs(heading + bend * left) > 1.3f)
                    {
                        bend = -Math.Sign(heading) * Math.Abs(bend);
                    }
                }
                left--;
                heading += bend;
                var direction = new Vector3((float)-Math.Sin(heading), (float)Math.Cos(heading), 0f);
                at += direction;
                road.Center.Add(at);
                road.Direction.Add(direction);
                if (m >= nextNode)
                {
                    nextNode += 20f + (float)random.NextDouble() * 35f;
                    Vector3 off = Flatland.Right(direction) * (((float)random.NextDouble() - 0.5f) * 0.8f);
                    road.Nodes.Add(new RoadNode(at + off, direction, 64).With(c.Data));
                }
            }
            return road;
        }

        static float SideOf(Car o, float t, bool rough) => o.Offset + o.Pushed + (rough ? 0.4f * (float)Math.Sin(t * 0.8f + o.Phase) : 0f);

        static List<Car> MakeTraffic(Random random, Case c, int length, bool rough)
        {
            var traffic = new List<Car>();
            foreach (int way in c.Oncoming > 0 ? new[] { 1, -1 } : new[] { 1 })
            {
                for (float s = 150f; s < length - 50; s += (float)(-Math.Log(1.0 - random.NextDouble()) * 1000.0 / c.Density))
                {
                    float offset = way > 0 ? c.Real.Offset(random.Next(c.Real.Count)) : -c.Real.Offset(random.Next(c.Oncoming));
                    var car = new Car { Id = traffic.Count, Along = s, Offset = offset, Way = way, Want = 20f + (float)random.NextDouble() * 10f, Phase = (float)random.NextDouble() * 6.28f };
                    if (random.NextDouble() < c.Trucks)
                    {
                        car.HalfWidth = 1.3f;
                        car.HalfLength = 5f;
                        car.Want = 20f;
                    }
                    if (rough)
                    {
                        car.Want = random.NextDouble() < 0.04 ? 0f : car.Want;
                        car.Stop = random.NextDouble() < 0.3 ? (float)random.NextDouble() * 180f : float.MaxValue;
                    }
                    car.Speed = car.Want;
                    traffic.Add(car);
                }
            }
            return traffic;
        }

        /// <summary>Each car follows the one ahead in its lane.</summary>
        static void Follow(List<Car> traffic, float now, float dt)
        {
            foreach (var lane in traffic.GroupBy(o => o.Offset))
            {
                List<Car> row = lane.OrderBy(o => o.Along * o.Way).ToList();
                for (int i = 0; i < row.Count; i++)
                {
                    float gap = i + 1 < row.Count ? Math.Abs(row[i + 1].Along - row[i].Along) - row[i].HalfLength - row[i + 1].HalfLength : 999f;
                    float want = now > row[i].Stop && now < row[i].Stop + 6f ? 0f : row[i].Want;
                    float next = Math.Max(0f, Math.Min(want, (gap - 4f) / 1.2f));
                    row[i].Speed = Math.Max(row[i].Speed - 8f * dt, Math.Min(row[i].Speed + 4f * dt, next));
                }
            }
        }

        static void Run(Case c, Style style, CarLimits limits, bool rough, int seeds)
        {
            float time = 0f, distance = 0f, slow = 0f, oncoming = 0f, nudging = 0f, worst = 0f;
            int hits = 0, heads = 0, walls = 0, stops = 0, plans = 0;
            var accels = new List<float>();
            var watch = new System.Diagnostics.Stopwatch();
            for (int seed = 1; seed <= seeds; seed++)
            {
                var random = new Random(seed);
                Road road = Make(random, 14000f, c);
                List<Car> traffic = MakeTraffic(random, c, road.Center.Count, rough);
                var driver = new RoadDriver(1f, 2.4f, limits, style, human, seed);
                Vector3 position = road.At(20f, c.Real.Offset(0)), forward = road.Direction[20], velocity = forward * 25f;
                float dt = rough ? 1f / 30f : 1f / 60f;
                int every = rough ? 3 : 6, ahead = 0, place = 20;
                bool hitting = false, stopped = false, scraping = false;
                for (int frame = 0; frame < 180 / dt; frame++)
                {
                    float now = frame * dt;
                    while (ahead < road.Nodes.Count && Vector3.Dot(road.Nodes[ahead].Position - position, road.Nodes[ahead].Direction) < 0f)
                    {
                        ahead++;
                    }
                    if (ahead > road.Nodes.Count - 18)
                    {
                        break;
                    }
                    foreach (Car o in traffic)
                    {
                        o.Along += o.Speed * o.Way * dt;
                    }
                    if (frame % every == 0)
                    {
                        Follow(traffic, now, every * dt);
                        var seen = new List<Obstacle>();
                        foreach (Car o in traffic)
                        {
                            if (!blind && Math.Abs(o.Along - place) < 250f)
                            {
                                int i = Math.Max(0, Math.Min(road.Direction.Count - 1, (int)o.Along));
                                seen.Add(new Obstacle(o.Id, road.At(o.Along, SideOf(o, now, rough)), road.Direction[i] * (o.Speed * o.Way), o.HalfWidth, o.HalfLength, o.Way > 0));
                            }
                        }
                        int from = Math.Max(0, ahead - 3);
                        watch.Start();
                        driver.Plan(now, road.Nodes.GetRange(from, 18), position, velocity, seen, (p, d, l, s) => new Room(c.Left, c.Right));
                        watch.Stop();
                        plans++;
                        foreach (Car o in traffic)
                        {
                            float want = 0f;
                            foreach (Nudge n in driver.Nudges)
                            {
                                want = n.Id == o.Id ? n.Side : want;
                            }
                            float low = c.Left + o.HalfWidth - o.Offset, high = c.Right - o.HalfWidth - o.Offset;
                            o.Pushed = want != 0f ? Math.Max(low, Math.Min(high, o.Pushed + want * 1.6f * every * dt)) : o.Pushed * (1f - 0.3f * every * dt);
                        }
                    }
                    Motion m = driver.Step(now, dt, position, velocity, forward, hitting);
                    Vector3 last = velocity;
                    velocity = m.Velocity;
                    position += velocity * dt;
                    float yaw = m.YawRate * dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                    forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                    float v = velocity.Length();
                    time += dt;
                    distance += v * dt;
                    slow += v < 100f / 3.6f ? dt : 0f;
                    nudging += driver.Nudges.Count > 0 ? dt : 0f;
                    worst = Math.Max(worst, Math.Abs(driver.Error));
                    accels.Add((velocity - last).Length() / dt);
                    if (v < 3f && !stopped)
                    {
                        stops++;
                        Say($"stop: seed {seed} t {now:0.0} {driver.LimitedBy} blocked {driver.Blocked}");
                    }
                    stopped = v < 8f && (stopped || v < 3f);

                    int first = place;
                    for (int i = Math.Max(0, first - 5); i < Math.Min(road.Center.Count, first + 10); i++)
                    {
                        if (road.Center[i].DistanceTo(position) < road.Center[place].DistanceTo(position))
                        {
                            place = i;
                        }
                    }
                    Vector3 off = position - road.Center[place], right = Flatland.Right(road.Direction[place]);
                    float across = off.X * right.X + off.Y * right.Y;
                    oncoming += c.Real.TwoWay && across < 0f ? dt : 0f;
                    bool scrape = across < c.Left + 1f || across > c.Right - 1f;
                    if (scrape && !scraping)
                    {
                        walls++;
                        Say($"wall: seed {seed} t {now:0.0} at {v * 3.6f:0} km/h across {across:0.0}");
                    }
                    scraping = scrape;
                    bool hit = false;
                    foreach (Car o in traffic)
                    {
                        float along = o.Along - place, side = SideOf(o, now, rough) - across;
                        if (Math.Abs(along) >= 2.4f + o.HalfLength || Math.Abs(side) >= 1f + o.HalfWidth)
                        {
                            continue;
                        }
                        hit = true;
                        if (!hitting)
                        {
                            hits++;
                            heads += o.Way < 0 ? 1 : 0;
                            Say($"hit: seed {seed} t {now:0.0} at {v * 3.6f:0} km/h, {(o.Way > 0 ? "same way" : "ONCOMING")} {o.Speed * 3.6f:0} km/h, along {along:0.0} side {side:0.0}, {driver.LimitedBy}, blocked {driver.Blocked}, nudging {driver.Nudges.Count}");
                        }
                    }
                    hitting = hit;
                }
            }
            accels.Sort();
            Console.WriteLine($"{c.Name + (rough ? " rough" : ""),-38}{distance / time * 3.6f,4:0} km/h {time / 60f,3:0} min, hits {hits,2} ({heads} head-on), walls {walls,2}, stops {stops}, "
                + $"under 100 {slow / time * 100f,3:0}%, nudging {nudging / time * 100f,3:0}%, oncoming side {oncoming / time * 100f,3:0}%, "
                + $"accel 95% {accels[accels.Count * 95 / 100]:0} 99.9% {accels[(int)(accels.Count * 0.999)]:0}, error {worst:0.0}, plan {watch.Elapsed.TotalMilliseconds / plans:0.0} ms");
        }

        static void Say(string line)
        {
            if (verbose)
            {
                Console.WriteLine("   " + line);
            }
        }

        static void Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            verbose = args.Contains("v");
            blind = args.Contains("blind");
            bool quick = args.Contains("quick");
            var supercar = new CarLimits();
            if (args.Contains("cars"))
            {
                Cars(args[1], args.Skip(2));
                return;
            }
            if (args.Contains("learndrive"))
            {
                int at = Array.IndexOf(args, "learndrive");
                LearnDrive(args[at + 1], args[at + 2], args[at + 3], args.Length > at + 5 ? args[at + 4] : null, args.Length > at + 5 ? args[at + 5] : null);
                return;
            }
            if (args.Contains("learnlaps"))
            {
                int at = Array.IndexOf(args, "learnlaps");
                LearnLaps(args[at + 1], args[at + 2], args[at + 3]);
                return;
            }
            if (args.Contains("learn"))
            {
                int at = Array.IndexOf(args, "learn");
                Learn(args[at + 1], float.Parse(args[at + 2], CultureInfo.InvariantCulture), float.Parse(args[at + 3], CultureInfo.InvariantCulture), args.Skip(at + 4));
                return;
            }
            if (args.Contains("block"))
            {
                int at = Array.IndexOf(args, "block");
                string folder = args[at + 1];
                float Size(int place, float usual) => args.Length > at + place ? float.Parse(args[at + place], CultureInfo.InvariantCulture) : usual;
                human = HumanRoads.Load(System.IO.Path.Combine(folder, "roads.csv"), System.IO.Path.Combine(folder, "shortcuts.csv"));
                Blocks(RoadMap.Load(System.IO.Path.Combine(folder, "roadmap.csv"), human), HeatConfig.Load(System.IO.Path.Combine(folder, "HeatRun.ini")), new CarSize(Size(2, RoadblockPlan.Usual.Length), Size(3, RoadblockPlan.Usual.Width)));
                return;
            }
            string onMap = new[] { "chase", "follow", "forks", "pressure", "shortcuts" }.FirstOrDefault(args.Contains);
            if (onMap != null)
            {
                int at = Array.IndexOf(args, onMap);
                float Value(int i, float usual) => args.Length > at + i ? float.Parse(args[at + i], CultureInfo.InvariantCulture) : usual;
                human = HumanRoads.Load(System.IO.Path.Combine(args[at + 1], "roads.csv"), System.IO.Path.Combine(args[at + 1], "shortcuts.csv"));
                RoadMap map = RoadMap.Load(System.IO.Path.Combine(args[at + 1], "roadmap.csv"), human);
                if (args[at] == "chase")
                {
                    Chase(map, HeatConfig.Load(System.IO.Path.Combine(args[at + 1], "HeatRun.ini")), (int)Value(2, 8f), Value(3, 1.5f), Value(4, 270f));
                }
                else if (args[at] == "pressure")
                {
                    Pressure(map, HeatConfig.Load(System.IO.Path.Combine(args[at + 1], "HeatRun.ini")), (int)Value(2, 6f), Value(3, 5f), Value(4, 300f), Value(5, 8f));
                }
                else if (args[at] == "forks")
                {
                    Beside(map, Value(2, 262f));
                    Forks(map, Value(2, 262f), args.Skip(at + 3).Where(a => a != "v").Select(a => float.Parse(a, CultureInfo.InvariantCulture)).ToArray());
                }
                else if (args[at] == "follow")
                {
                    Follow(map, args.Skip(at + 2).Where(a => a != "v").Select(a => float.Parse(a, CultureInfo.InvariantCulture)).ToArray());
                }
                else
                {
                    Shortcuts(map);
                }
                return;
            }
            if (args.Contains("map"))
            {
                int at = Array.IndexOf(args, "map");
                planned = !args.Contains("unplanned");
                Map(args[at + 1], float.Parse(args[at + 2], CultureInfo.InvariantCulture), int.Parse(args[at + 3], CultureInfo.InvariantCulture), float.Parse(args[at + 4], CultureInfo.InvariantCulture));
                return;
            }
            if (args.Contains("loop"))
            {
                Loop(args[args.Length - 1]);
                return;
            }
            Case[] cases =
            {
                new Case { Name = "freeway 2 lanes, light", Real = Lanes.OneWay(2), Data = Lanes.OneWay(2), Left = -8f, Right = 8f, Density = 8f },
                new Case { Name = "freeway 3 lanes, medium", Real = Lanes.OneWay(3), Data = Lanes.OneWay(3), Left = -10f, Right = 10f, Density = 20f, Trucks = 0.1f },
                new Case { Name = "freeway 3 lanes, heavy", Real = Lanes.OneWay(3), Data = Lanes.OneWay(3), Left = -10f, Right = 10f, Density = 45f, Trucks = 0.1f },
                new Case { Name = "1 lane one way, walls close", Real = Lanes.OneWay(1), Data = Lanes.OneWay(1), Left = -4.5f, Right = 4.5f, Density = 10f, Trucks = 0.1f },
                new Case { Name = "coast 1+1, median 6", Real = Lanes.Two(1, 6f), Data = Lanes.Two(1, 6f), Left = -10f, Right = 10f, Oncoming = 1, Tightest = 180f, Density = 8f, Trucks = 0.1f },
                new Case { Name = "coast 1+1, no median", Real = Lanes.Two(1, 0f), Data = Lanes.Two(1, 0f), Left = -7f, Right = 7f, Oncoming = 1, Tightest = 180f, Density = 12f, Trucks = 0.1f },
                new Case { Name = "coast 1+1, data says 2+2", Real = Lanes.Two(1, 0f), Data = Lanes.Two(2, 0f), Left = -6.5f, Right = 6.5f, Oncoming = 1, Tightest = 180f, Density = 8f, Trucks = 0.1f },
                new Case { Name = "coast 2+2, medium", Real = Lanes.Two(2, 2f), Data = Lanes.Two(2, 2f), Left = -13f, Right = 13f, Oncoming = 2, Tightest = 180f, Density = 20f, Trucks = 0.1f },
            };
            Style[] presets = Style.Presets;
            foreach ((string name, Style style, bool rough) in new[] { ("smooth", presets[0], false), ("fast", presets[1], false), ("fast", presets[1], true), ("reckless", presets[2], false), ("drifter", presets[3], false) })
            {
                if (quick && name != "fast")
                {
                    continue;
                }
                Console.WriteLine(name);
                foreach (Case c in cases)
                {
                    Run(c, style, supercar, rough, quick ? 1 : 3);
                }
            }
        }
    }
}
