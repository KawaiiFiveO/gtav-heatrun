using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>One car of a test, with its route.</summary>
        sealed class Racer
        {
            const float Dt = 1f / 60f;
            public readonly RoutePlan Plan;
            public readonly RoadDriver Driver;
            public Vector3 Position, Forward, Velocity;
            public float Speed => Velocity.Length();

            public Racer(RoadMap map, MapRoad road, float along, Style style, int seed, float cap, float shortcuts)
            {
                Plan = new RoutePlan(map, seed) { Shortcuts = shortcuts };
                Driver = new RoadDriver(1f, 2.4f, new CarLimits(), style, human, seed) { Cap = cap };
                int node = Math.Max(1, Math.Min(road.Nodes.Length - 1, Array.FindIndex(road.Along, a => a >= along)));
                Position = road.Nodes[node].Position;
                Forward = road.Nodes[node].Direction;
                Velocity = Forward * Math.Min(cap, 50f);
            }

            public bool Route() => Plan.Update(Position, Forward);

            public void Move(int frame, List<Obstacle> seen)
            {
                float now = frame * Dt;
                if (frame % 6 == 0)
                {
                    Driver.Plan(now, Plan.Nodes, Position, Velocity, seen, (p, d, l, s) => new Room(l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), true);
                }
                Motion m = Driver.Step(now, Dt, Position, Velocity, Forward, false);
                Velocity = m.Velocity;
                Position += Velocity * Dt;
                Position.Z = Driver.Road.At(Driver.Road.Locate(Position).Along).Z;
                float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                Forward = new Vector3(Forward.X * cos - Forward.Y * sin, Forward.X * sin + Forward.Y * cos, 0f);
            }
        }

        /// <summary>A rival behind a leader that takes roads at random, as the player would, by the gap between them. Both keep about the same speed.</summary>
        static void Follow(RoadMap map, float[] gaps)
        {
            var none = new List<Obstacle>();
            foreach (float gap in gaps.Length > 0 ? gaps : new[] { 30f, 60f, 100f, 150f, 250f, 350f })
            {
                int kept = 0, lost = 0, dropped = 0, takes = 0, stops = 0;
                var swerves = new List<float>();
                for (int seed = 1; seed <= 40; seed++)
                {
                    MapRoad road = map.Roads.Where(r => r.Length > gap + 60f).OrderBy(r => new Random(seed * 1000 + r.Index).Next()).First();
                    var leader = new Racer(map, road, gap + 40f, Style.Presets[0], seed * 7, 62f, 0.3f);
                    var rival = new Racer(map, road, 30f, Style.Presets[1], seed * 13, 62f, 0f);
                    int parted = 0;
                    bool apart = false;
                    for (int frame = 0; frame < 60 * 240; frame++)
                    {
                        if (frame % 12 == 0)
                        {
                            if (!leader.Route() || !rival.Route())
                            {
                                stops++;
                                break;
                            }
                            rival.Driver.Cap = Math.Max(30f, leader.Speed + (leader.Position.DistanceTo(rival.Position) - gap) * 0.1f);
                            Detour way = rival.Plan.WayTo(leader.Position, leader.Velocity, rival.Position);
                            parted = way == null ? 0 : parted + 1;
                            if (parted >= 2)
                            {
                                rival.Plan.Take(way);
                                takes++;
                                Say($"take: gap {gap:0}, seed {seed}, {frame / 60f:0.0} s, from {way.From - rival.Plan.Gone:0} m, {way.Roads.Count} roads, at {rival.Position.X:0}, {rival.Position.Y:0}");
                                parted = 0;
                            }
                        }
                        leader.Move(frame, none);
                        Vector3 before = rival.Velocity;
                        rival.Move(frame, none);
                        float sideways = frame > 120 ? Math.Abs(Vector3.Dot(rival.Velocity - before, Flatland.Right(rival.Forward))) * 60f : 0f;
                        swerves.Add(sideways);
                        if (sideways > 120f)
                        {
                            Say($"swerve: gap {gap:0}, seed {seed}, {frame / 60f:0.0} s, {sideways:0} m/s² at {rival.Position.X:0}, {rival.Position.Y:0}, {rival.Speed * 3.6f:0} km/h");
                        }
                        bool far = leader.Position.DistanceTo(rival.Position) > 500f;
                        if (far && !apart)
                        {
                            lost++;
                            bool behind = map.Find(leader.Position, leader.Forward, 30f, out MapRoad its, out _) && rival.Plan.Roads.Contains(its.Index);
                            dropped += behind ? 1 : 0;
                            Say($"{(behind ? "dropped back" : "lost")}: gap {gap:0}, seed {seed}, {frame / 60f:0} s, leader {leader.Position.X:0}, {leader.Position.Y:0}, rival {rival.Position.X:0}, {rival.Position.Y:0}");
                            break;
                        }
                        apart = far;
                    }
                    kept += leader.Position.DistanceTo(rival.Position) < 500f ? 1 : 0;
                }
                Console.WriteLine($"gap {gap,3:0} m: still with the leader after 4 min {kept} of 40, dropped back on the same roads {dropped}, took other roads {lost - dropped}, routes changed {takes}, sideways 99.9% {swerves.OrderBy(v => v).ElementAt(swerves.Count * 999 / 1000):0}, most {swerves.Max():0} m/s², no road {stops}");
            }
        }

        sealed class Walker
        {
            public Vector3 At, Velocity;
            public float HalfWidth, HalfLength;
            public bool Touched;
        }

        /// <summary>Each shortcut with each driving style: cars over its junctions, and people near and on the road.</summary>
        static void Shortcuts(RoadMap map)
        {
            foreach (MapRoad street in map.Roads.Where(r => r.Street && r.Before.Any(b => !map.Roads[b].Street)))
            {
                foreach (float cross in new[] { 0f, 1f, 2f })
                {
                    int hits = 0, people = 0, met = 0, stops = 0, missed = 0;
                    float time = 0f, furthest = 0f, swerve = 0f, slowest = 999f, metres = 0f;
                    for (int seed = 1; seed <= 28; seed++)
                    {
                        var random = new Random(seed);
                        MapRoad before = map.Roads[street.Before.First(b => !map.Roads[b].Street)];
                        while (before.Length < 50f)
                        {
                            before = map.Roads[before.Before.First(b => !map.Roads[b].LaneChange)];
                        }
                        var car = new Racer(map, before, 0f, Style.Presets[seed % Style.Presets.Length], seed, float.MaxValue, 1f);
                        var moving = new List<Walker>();
                        Course line = human.Streets.First(c => c.Points.Any(p => p.DistanceTo(street.Nodes[1].Position) < 25f));
                        bool entered = false, over = false;
                        for (int frame = 0; frame < 60 * 240 && !over; frame++)
                        {
                            if (frame % 12 == 0 && !car.Route())
                            {
                                missed++;
                                break;
                            }
                            if (frame == 0 && !car.Plan.StreetAhead(3000f))
                            {
                                missed++;
                                break;
                            }
                            if (cross > 0f && random.NextDouble() < cross / 60f)
                            {
                                // Reaches the line about when the car does, or not.
                                int at = random.Next(line.Count);
                                bool vehicle = random.NextDouble() < 0.5;
                                float speed = vehicle ? 8f + (float)random.NextDouble() * 8f : (float)random.NextDouble() * 2f, off = vehicle ? 70f : (float)random.NextDouble() * 8f;
                                int way = random.Next(2) == 0 ? 1 : -1;
                                Vector3 right = Flatland.Right(line.Ways[at]);
                                if (line.Points[at].DistanceTo(car.Position) > 60f)
                                {
                                    moving.Add(new Walker { At = line.Points[at] - right * (off * way), Velocity = right * (speed * way), HalfWidth = vehicle ? 1f : 0.5f, HalfLength = vehicle ? 2.4f : 0.5f });
                                }
                            }
                            foreach (Walker w in moving)
                            {
                                w.At += w.Velocity / 60f;
                            }
                            moving.RemoveAll(w => line.Points.Min(p => p.DistanceTo(w.At)) > 75f);
                            Vector3 last = car.Velocity;
                            car.Move(frame, moving.Select((w, i) => new Obstacle(i, w.At, w.Velocity, w.HalfWidth, w.HalfLength, false)).ToList());
                            bool on = car.Driver.OnCourse && car.Driver.Following.Length > 0 && line.Points.Min(p => p.DistanceTo(car.Position)) < 20f;
                            if (on)
                            {
                                entered = true;
                                time += 1f / 60f;
                                metres += car.Speed / 60f;
                                furthest = Math.Max(furthest, cross == 0f ? line.Points.Min(p => p.DistanceTo(car.Position)) : 0f);
                                swerve = Math.Max(swerve, Math.Abs(Vector3.Dot(car.Velocity - last, Flatland.Right(car.Forward))) * 60f);
                                slowest = Math.Min(slowest, car.Speed);
                                stops += car.Speed < 2f && last.Length() >= 2f ? 1 : 0;
                            }
                            over = entered && line.Points[line.Count - 1].DistanceTo(car.Position) > 150f && line.Points.Min(p => p.DistanceTo(car.Position)) > 100f;
                            foreach (Walker w in moving.Where(w => !w.Touched))
                            {
                                Vector3 gap = w.At - car.Position, side = Flatland.Right(car.Forward);
                                bool across = w.HalfLength > 1f;
                                if (Math.Abs(Vector3.Dot(gap, car.Forward)) < 2.4f + (across ? 1f : 0.3f) && Math.Abs(Vector3.Dot(gap, side)) < 1f + (across ? 2.4f : 0.3f))
                                {
                                    w.Touched = true;
                                    hits += across ? 1 : 0;
                                    people += across ? 0 : 1;
                                    Say($"hit: seed {seed}, {(across ? "car" : "person")} at {w.Velocity.Length():0.0} m/s, {car.Position.X:0}, {car.Position.Y:0}, own {car.Speed * 3.6f:0} km/h, {car.Driver.LimitedBy}");
                                }
                            }
                            met += frame % 60 == 0 ? moving.Count(w => w.At.DistanceTo(car.Position) < 80f) : 0;
                        }
                        missed += entered ? 0 : 1;
                    }
                    Console.WriteLine($"shortcut at {street.Nodes[0].Position.X:0}, {street.Nodes[0].Position.Y:0}, {cross:0} a second crossing: {metres / 28f:0} m in {time / 28f:0.0} s, {metres / time * 3.6f:0} km/h, slowest {slowest * 3.6f:0}, up to {furthest:0.0} m from the recorded line, "
                        + $"swerve {swerve:0} m/s², cars hit {hits}, people {people}, {met} near, stops {stops}, not taken {missed}");
                }
            }
        }
    }
}
