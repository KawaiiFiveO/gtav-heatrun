using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>A vehicle on the road map, straight on at forks.</summary>
        sealed class MapCar
        {
            public int Id, Road, Node;
            public float Past, Speed, Lane, HalfWidth = 1f, HalfLength = 2.4f, Pushed;
            public Vector3 Position, Way;
        }

        /// <summary>false: recorded roads are taken by what's nearest, as with no route, to compare.</summary>
        static bool planned = true;

        /// <summary>Drives over the whole road map, with routes picked at random, from a number of places.</summary>
        static void Map(string folder, float density, int runs, float minutes)
        {
            human = HumanRoads.Load(Path.Combine(folder, "roads.csv"), Path.Combine(folder, "shortcuts.csv"));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            RoadMap map = RoadMap.Load(Path.Combine(folder, "roadmap.csv"), human);
            Console.WriteLine($"read in {watch.ElapsedMilliseconds} ms");
            Console.WriteLine($"{map.Roads.Count} roads, {map.Roads.Sum(r => r.Length) / 1000f:0.0} km, {map.Roads.Sum(r => r.Nodes.Count(n => n.Course != null)) * 100 / map.Roads.Sum(r => r.Nodes.Length)}% of nodes on recorded roads");
            var driven = new HashSet<int>();
            for (int seed = 1; seed <= runs; seed++)
            {
                Tour(map, Style.Presets[seed % Style.Presets.Length], density, seed, minutes * 60f, driven);
            }
            float all = map.Roads.Sum(r => r.Length);
            Console.WriteLine($"driven: {driven.Sum(r => map.Roads[r].Length) / all * 100f:0}% of the map; longest roads never driven: "
                + string.Join("; ", map.Roads.Where(r => !driven.Contains(r.Index)).OrderByDescending(r => r.Length).Take(8).Select(r => $"{r.Index}, {r.Length:0} m at {r.Nodes[0].Position.X:0}, {r.Nodes[0].Position.Y:0}")));
        }

        static void Move(RoadMap map, MapCar car, float dt)
        {
            car.Past += car.Speed * dt;
            while (true)
            {
                MapRoad road = map.Roads[car.Road];
                float length = road.Along[car.Node + 1] - road.Along[car.Node];
                if (car.Past < length)
                {
                    Vector3 a = road.Nodes[car.Node].Position, b = road.Nodes[car.Node + 1].Position;
                    Lanes lanes = road.Nodes[car.Node + 1].Lanes;
                    car.Way = Flatland.Flat(b - a);
                    float side = lanes.Offset(Math.Min(lanes.Count - 1, (int)(car.Lane * lanes.Count)));
                    car.Position = a + (b - a) * (car.Past / length) + Flatland.Right(car.Way) * (side + car.Pushed);
                    return;
                }
                car.Past -= length;
                if (++car.Node >= road.Nodes.Length - 1)
                {
                    car.Node = 0;
                    car.Road = map.Straightest(road.Next, road.Nodes[road.Nodes.Length - 1].Direction, false).Index;
                }
            }
        }

        static List<MapCar> MakeTraffic(RoadMap map, float density, Random random)
        {
            var traffic = new List<MapCar>();
            foreach (MapRoad r in map.Roads)
            {
                for (float s = (float)random.NextDouble() * 1000f / Math.Max(0.01f, density); s < r.Length; s += (float)(-Math.Log(1.0 - random.NextDouble()) * 1000.0 / density))
                {
                    bool truck = random.NextDouble() < 0.1;
                    int node = Math.Max(0, Array.FindIndex(r.Along, a => a > s) - 1);
                    traffic.Add(new MapCar { Id = traffic.Count, Road = r.Index, Node = node, Past = s - r.Along[node], Speed = 20f + (float)random.NextDouble() * 10f, Lane = (float)random.NextDouble() * 0.999f, HalfWidth = truck ? 1.3f : 1f, HalfLength = truck ? 5f : 2.4f });
                }
            }
            return traffic;
        }

        static void Tour(RoadMap map, Style style, float density, int seed, float seconds, HashSet<int> driven)
        {
            const float Dt = 1f / 60f;
            var random = new Random(seed * 101);
            List<MapCar> traffic = MakeTraffic(map, density, random);
            MapRoad first = map.Roads.Where(r => r.Length > 200f).OrderBy(r => random.Next()).First();
            var plan = new RoutePlan(map, seed) { Shortcuts = 0.25f };
            var driver = new RoadDriver(1f, 2.4f, new CarLimits(), style, human, seed);
            Vector3 position = first.Nodes[1].Position, forward = first.Nodes[1].Direction, velocity = forward * 30f;
            float recorded = 0f, recordedTime = 0f, other = 0f, otherTime = 0f, shortest = float.MaxValue, outside = 0f, most = 0f;
            var sideways = new[] { new List<float> { 0f }, new List<float> { 0f } };
            double slowest = 0.0;
            int hits = 0, hitsRecorded = 0, stops = 0, joins = 0;
            float asked = 0f;
            bool hitting = false, on = false, slow = false, off = false;
            var touched = new HashSet<int>();
            for (int frame = 0; frame * Dt < seconds; frame++)
            {
                float now = frame * Dt;
                Vector3 at = position;
                foreach (MapCar car in traffic)
                {
                    Move(map, car, Dt);
                }
                if (frame % 12 == 0)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    bool found = plan.Update(position, forward);
                    slowest = Math.Max(slowest, now > 2f ? watch.Elapsed.TotalMilliseconds : 0.0);
                    if (!found)
                    {
                        Console.WriteLine($"     no road at {position}, {now:0} s");
                        break;
                    }
                    if (plan.Nodes.Count < 10)
                    {
                        Console.WriteLine($"     {plan.Nodes.Count} nodes at {position}, {now:0.0} s, route {plan.Length:0} m: {string.Join(" ", plan.Roads)}");
                    }
                    driven.UnionWith(plan.Roads.Take(Math.Max(1, plan.Roads.Count - 12)));
                    shortest = Math.Min(shortest, driver.Road == null ? float.MaxValue : driver.Road.Length - driver.Road.Locate(position).Along);
                }
                if (frame % 3 == 0 && watcher != null)
                {
                    watcher(now, position, velocity, forward, asked, traffic.Where(c => Flat2D(c.Position - at) < 250f * 250f).Select(c => new Obstacle(c.Id, c.Position, c.Way * c.Speed, c.HalfWidth, c.HalfLength, true)).ToList());
                }
                if (frame % 6 == 0)
                {
                    var seen = traffic.Where(c => Flat2D(c.Position - at) < 380f * 380f).Select(c => new Obstacle(c.Id, c.Position, c.Way * c.Speed, c.HalfWidth, c.HalfLength, true)).ToList();
                    driver.Plan(now, plan.Nodes, position, velocity, seen, (p, d, l, s) => new Room(l.TwoWay ? l.Middle - l.Count * Lanes.Width - 1f : l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), planned);
                    foreach (MapCar car in traffic)
                    {
                        float want = driver.Nudges.Where(n => n.Id == car.Id).Sum(n => n.Side);
                        car.Pushed = want != 0f ? Math.Max(-1.8f, Math.Min(1.8f, car.Pushed + want * 0.16f)) : car.Pushed * 0.97f;
                    }
                    joins += driver.OnCourse != on ? 1 : 0;
                    on = driver.OnCourse;
                }
                Motion m = driver.Step(now, Dt, position, velocity, forward, hitting);
                float side = Vector3.Dot(m.Velocity - velocity, Flatland.Right(forward)) / Dt;
                if (Math.Abs(side) > 60f && now > 2f && verbose)
                {
                    Console.WriteLine($"     sideways {side:0} m/s² at {position.X:0}, {position.Y:0}, {now:0.0} s, {velocity.Length() * 3.6f:0} km/h, recorded {on}, side {driver.Side:0.0}, {driver.LimitedBy}");
                }
                sideways[on ? 0 : 1].Add(now > 2f ? Math.Abs(side) : 0f);
                velocity = m.Velocity;
                asked = m.Accel <= 0f ? 0f : Math.Min(1f, m.Accel / Math.Max(0.1f, new CarLimits().AccelAt(velocity.Length())));
                position += velocity * Dt;
                Spot spot = driver.Road.Locate(position);
                position.Z = driver.Road.At(spot.Along).Z;
                float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw), v = velocity.Length();
                forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                most = Math.Max(most, Math.Abs(driver.Error));
                recorded += on ? v * Dt : 0f;
                recordedTime += on ? Dt : 0f;
                other += on ? 0f : v * Dt;
                otherTime += on ? 0f : Dt;
                Lanes lanes = driver.LanesAt(position);
                bool outsideNow = spot.Side > lanes.Last + Lanes.Width / 2f + 1f || spot.Side < (lanes.TwoWay ? lanes.Middle - lanes.Count * Lanes.Width : lanes.First - Lanes.Width / 2f) - 1f;
                outside += outsideNow ? Dt : 0f;
                if (outsideNow && !off)
                {
                    Say($"  off the road at {position.X:0}, {position.Y:0}, {now:0.0} s, {v * 3.6f:0} km/h, side {spot.Side:0.0}, lanes {lanes.First - Lanes.Width / 2f:0.0} to {lanes.Last + Lanes.Width / 2f:0.0}, recorded {on}");
                }
                off = outsideNow;
                if (v < 5f && !slow)
                {
                    stops++;
                    Console.WriteLine($"     stopped at {position.X:0}, {position.Y:0}, {now:0.0} s: {driver.LimitedBy}");
                }
                slow = v < 5f || (slow && v < 10f);
                hitting = false;
                foreach (MapCar car in traffic)
                {
                    Vector3 gap = car.Position - position;
                    if (Math.Abs(gap.X) > 9f || Math.Abs(gap.Y) > 9f || Math.Abs(gap.Z) > 3f)
                    {
                        continue;
                    }
                    Vector3 right = Flatland.Right(car.Way);
                    if (Math.Abs(Vector3.Dot(gap, car.Way)) < 2.4f + car.HalfLength && Math.Abs(gap.X * right.X + gap.Y * right.Y) < 1f + car.HalfWidth)
                    {
                        hitting = true;
                        bool newHit = touched.Add(car.Id);
                        hits += newHit && !on ? 1 : 0;
                        hitsRecorded += newHit && on ? 1 : 0;
                    }
                }
            }
            sideways[0].Sort();
            sideways[1].Sort();
            string Most(List<float> list) => $"{list[list.Count * 99 / 100]:0}, most {list[list.Count - 1]:0}";
            Console.WriteLine($"  seed {seed,2} {style.Name,-9} recorded roads {recorded / 1000f,5:0.0} km at {recorded / Math.Max(1f, recordedTime) * 3.6f,3:0} km/h, others {other / 1000f,5:0.0} km at {other / Math.Max(1f, otherTime) * 3.6f,3:0}, joins {joins,2}, hits {hitsRecorded} on recorded roads, {hits} on others, stops {stops}, lost {plan.Starts - 1}, "
                + $"shortest view {shortest:0} m, slowest route update {slowest:0.0} ms, off the road {outside / seconds * 100f:0.0}%, error {most:0.0} m, sideways 99% on recorded roads {Most(sideways[0])}, others {Most(sideways[1])} m/s²");
        }
    }
}
