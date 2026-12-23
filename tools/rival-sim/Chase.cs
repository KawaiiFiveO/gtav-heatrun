using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GTA.Math;
using RivalCars.Heat;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>A driver on the road map, with its own route.</summary>
        sealed class Chaser
        {
            public RoutePlan Plan;
            public RoadDriver Driver;
            public CopTactics Tactics;
            public CarLimits Limits;
            public Style Style;
            public Vector3 Position, Forward, Velocity;
            public bool Touching, Out;
            public int Traffic, Ticks;
            public readonly HashSet<int> Hit = new HashSet<int>();
        }

        /// <summary>
        /// Police after a leader over the road map, by CopTactics, from runs and minutes: how close they stay, what they do, how
        /// often they touch the leader, and what they hit. leaderKmh is the leader's top speed. The leader drives as players
        /// do, braking hard at random; police start behind and come closer as in the game.
        /// </summary>
        static void Chase(RoadMap map, HeatConfig config, int runs, float minutes, float leaderKmh)
        {
            int[] levels = { 1, 3, 5 };
            var all = new float[levels.Length * runs][];
            Parallel.For(0, all.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
                i => all[i] = ChaseRun(map, config, levels[i / runs], i % runs + 1, minutes * 60f, leaderKmh));
            for (int level = 0; level < levels.Length; level++)
            {
                int heat = levels[level];
                float[][] results = all.Skip(level * runs).Take(runs).ToArray();
                float Mean(int column) => results.Average(r => r[column]);
                Console.WriteLine($"heat {heat}, {config.Cops[heat]} police: leader {Mean(0):0} km/h; nearest within 60 m {Mean(1):0}% of the time, all within 200 m {Mean(2):0}%, average gap {Mean(3):0} m; "
                    + $"touches a minute {Mean(4):0.0}, rams started {Mean(5):0.0}, swipes {Mean(6):0.0}, blocks {Mean(7):0.0}; traffic hit in 10 min: per police car {Mean(8):0.0}, leader {Mean(11):0.0}; off the road {Mean(9):0.0}%, lost {results.Sum(r => r[10]):0}");
                Console.WriteLine("    " + string.Join(", ", Enum.GetNames(typeof(CopMove)).Select((name, i) => $"{name} {Mean(12 + i):0}%")) + $"; moved closer {Mean(18):0.0} a minute, none within sight {Mean(19):0}% of the time");
            }
        }

        static float[] ChaseRun(RoadMap map, HeatConfig config, int heat, int seed, float seconds, float leaderKmh)
        {
            const float Dt = 1f / 30f, Half = 2.4f;
            // The leader brakes to this speed, m/s, this often, s.
            const float Slowest = 19f, LeastDrive = 10f, MostDrive = 24f;
            var random = new Random(seed * 77);
            MapRoad first = map.Roads.Where(r => r.Highway && !r.Street && r.Length > 800f).OrderBy(r => random.Next()).First();
            Style[] presets = Style.Presets;
            Chaser Make(int node, CarLimits limits, Style style, int own) => new Chaser
            {
                Plan = new RoutePlan(map, own),
                Driver = new RoadDriver(1f, Half, limits, style, human, own),
                Limits = limits,
                Style = style,
                Position = first.Nodes[node].Position,
                Forward = first.Nodes[node].Direction,
                Velocity = first.Nodes[node].Direction * 30f,
            };
            int start = Math.Min(first.Nodes.Length - 2, Math.Max(1, Array.FindIndex(first.Along, a => a > 450f)));
            Chaser leader = Make(start, new CarLimits { Top = leaderKmh / 3.6f, Accel = 10.1f }, presets.First(s => s.Name == "fast"), seed);
            var police = new List<Chaser>();
            for (int i = 0; i < config.Cops[heat]; i++)
            {
                string profile = config.CopProfiles[random.Next(config.CopProfiles.Length)];
                int node = Math.Max(1, Array.FindIndex(first.Along, a => a > first.Along[start] - config.ComeFrom - 35f * i));
                Chaser cop = Make(node, CopStyle.Limits(new CarLimits { Top = 62f, Accel = 7f, Brake = 17f, Grip = 20f }, config.CopPower[heat]), CopStyle.From(presets.First(s => s.Name == profile), heat), seed * 100 + i);
                cop.Position -= Flatland.Right(cop.Forward) * (i % 2 * 3f);
                cop.Tactics = new CopTactics(config, heat, random);
                police.Add(cop);
            }
            var traffic = new List<MapCar>();
            foreach (MapRoad r in map.Roads)
            {
                for (float s = (float)random.NextDouble() * 160f; s < r.Length; s += (float)(-Math.Log(1.0 - random.NextDouble()) * 160.0))
                {
                    int node = Math.Max(0, Array.FindIndex(r.Along, a => a > s) - 1);
                    traffic.Add(new MapCar { Id = traffic.Count + 1, Road = r.Index, Node = node, Past = s - r.Along[node], Speed = 20f + (float)random.NextDouble() * 10f, Lane = (float)random.NextDouble() * 0.999f });
                }
            }
            float near = 0f, all = 0f, gaps = 0f, speed = 0f, off = 0f;
            int touches = 0, rams = 0, swipes = 0, blocks = 0, lost = 0, frames = (int)(seconds / Dt), moved = 0, unseen = 0;
            var moves = new int[Enum.GetNames(typeof(CopMove)).Length];
            var trail = new PlayerTrail();
            float brakeAt = LeastDrive;
            for (int frame = 0; frame < frames; frame++)
            {
                float now = frame * Dt;
                foreach (MapCar car in traffic)
                {
                    Move(map, car, Dt);
                }
                List<Chaser> line = police.Where(c => !c.Out).OrderBy(c => Flat2D(c.Position - leader.Position)).ToList();
                float pace = leader.Velocity.Length();
                if (now >= brakeAt)
                {
                    leader.Driver.Cap = Slowest;
                    if (pace < Slowest + 2f)
                    {
                        leader.Driver.Cap = float.MaxValue;
                        brakeAt = now + LeastDrive + (float)random.NextDouble() * (MostDrive - LeastDrive);
                    }
                }
                Drive(map, leader, null, police, traffic, frame, now, Dt);
                trail.Add(leader.Position, Roads.HeadingOf(leader.Forward));
                foreach (Chaser cop in line.Where(c => c.Position.DistanceTo(leader.Position) > config.LeaveBehind && line.Any(o => o.Position.DistanceTo(leader.Position) < config.Sight[heat])))
                {
                    foreach ((Vector3 place, float heading) in trail.Behind(leader.Position, leader.Forward, config.ComeFrom, config.LeaveBehind).Take(1))
                    {
                        float turn = heading * (float)Math.PI / 180f;
                        cop.Position = place;
                        cop.Forward = new Vector3(-(float)Math.Sin(turn), (float)Math.Cos(turn), 0f);
                        cop.Velocity = cop.Forward * CopTactics.StartSpeed(pace);
                        cop.Plan = new RoutePlan(map, frame);
                        cop.Driver = new RoadDriver(1f, Half, cop.Limits, cop.Style, human, frame);
                        cop.Ticks = 0;
                        moved++;
                    }
                }
                foreach (Chaser cop in line)
                {
                    if (cop.Driver.Road != null)
                    {
                        Line road = cop.Driver.Road;
                        float distance = cop.Position.DistanceTo(leader.Position);
                        Spot own = road.Locate(cop.Position), other = road.Locate(leader.Position);
                        bool known = distance < 150f;
                        CopMove before = cop.Tactics.Move;
                        cop.Tactics.Update(Dt, new CopView
                        {
                            Ahead = known ? own.Along - other.Along : -distance, Side = own.Side - other.Side, PlayerSpeed = leader.Velocity.Length(),
                            Attacker = cop.Tactics.Attacking || line.Count(c => c.Tactics.Attacking) < config.Attackers[heat], Slot = line.IndexOf(cop), Touching = cop.Touching,
                            LeftRoom = other.Side - cop.Driver.RoomAt(leader.Position).Left, RightRoom = cop.Driver.RoomAt(leader.Position).Right - other.Side,
                        });
                        if (cop.Tactics.Move != before)
                        {
                            rams += cop.Tactics.Move == CopMove.Ram ? 1 : 0;
                            swipes += cop.Tactics.Move == CopMove.Swipe ? 1 : 0;
                            blocks += cop.Tactics.Move == CopMove.Block ? 1 : 0;
                        }
                        cop.Driver.Cap = cop.Tactics.Speed;
                        cop.Driver.Boost = cop.Tactics.Boost;
                        cop.Driver.InLineWith = cop.Tactics.Aim is float aim ? leader.Position + Flatland.Right(Flatland.Flat(leader.Velocity)) * aim : (Vector3?)null;
                    }
                    moves[(int)cop.Tactics.Move]++;
                    bool on = Drive(map, cop, leader, police, traffic, frame, now, Dt);
                    if (!on)
                    {
                        cop.Out = true;
                        lost++;
                        continue;
                    }
                    bool touching = Overlap(cop, leader);
                    touches += touching && !cop.Touching ? 1 : 0;
                    cop.Touching = touching;
                    Lanes lanes = cop.Driver.LanesAt(cop.Position);
                    float side = cop.Driver.Road.Locate(cop.Position).Side;
                    off += side > lanes.Last + Lanes.Width / 2f + 1.5f || side < (lanes.TwoWay ? lanes.Middle - lanes.Count * Lanes.Width : lanes.First - Lanes.Width / 2f) - 1.5f ? 1f : 0f;
                }
                List<float> distances = police.Where(c => !c.Out).Select(c => c.Position.DistanceTo(leader.Position)).ToList();
                near += distances.Count > 0 && distances.Min() < 60f ? 1f : 0f;
                unseen += distances.Count == 0 || distances.Min() > config.Sight[heat] ? 1 : 0;
                all += distances.Count(d => d < 200f) / (float)police.Count;
                gaps += distances.Count > 0 ? distances.Average() : 0f;
                speed += leader.Velocity.Length() * 3.6f;
            }
            float span = seconds / 60f;
            float ticks = Math.Max(1, moves.Sum());
            return new[]
            {
                speed / frames, near / frames * 100f, all / frames * 100f, gaps / frames, touches / span, rams / span, swipes / span, blocks / span,
                police.Sum(c => c.Traffic) / (float)police.Count / span * 10f, off / frames / police.Count * 100f, lost, leader.Traffic / span * 10f,
            }.Concat(moves.Select(m => m / ticks * 100f)).Concat(new[] { moved / span, unseen / (float)frames * 100f }).ToArray();
        }

        /// <summary>One frame; false with no road of the map there. target is the one being chased.</summary>
        static bool Drive(RoadMap map, Chaser car, Chaser target, List<Chaser> police, List<MapCar> traffic, int frame, float now, float dt)
        {
            Vector3 at = car.Position;
            if (car.Ticks++ % 6 == 0)
            {
                if (!car.Plan.Update(at, car.Forward))
                {
                    return false;
                }
                Detour way = target == null ? null : car.Plan.WayTo(target.Position, target.Velocity, at);
                if (way != null)
                {
                    car.Plan.Take(way);
                }
            }
            if (car.Ticks % 3 == 1)
            {
                var seen = traffic.Where(c => Flat2D(c.Position - at) < 380f * 380f).Select(c => new Obstacle(c.Id, c.Position, c.Way * c.Speed, c.HalfWidth, c.HalfLength, true)).ToList();
                if (target != null)
                {
                    // The leader doesn't dodge police, and police don't dodge the leader when hitting.
                    seen.AddRange(police.Where(c => c != car && !c.Out).Select(c => new Obstacle(100000 + police.IndexOf(c), c.Position, c.Velocity, 1f, 2.4f, false)));
                    if (!car.Tactics.Hitting)
                    {
                        seen.Add(new Obstacle(99999, target.Position, target.Velocity, 1f, 2.4f, false));
                    }
                }
                car.Driver.Plan(now, car.Plan.Nodes, at, car.Velocity, seen, (p, d, l, s) => new Room(l.TwoWay ? l.Middle - l.Count * Lanes.Width - 1f : l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), true);
            }
            Motion m = car.Driver.Step(now, dt, at, car.Velocity, car.Forward, car.Touching);
            car.Velocity = m.Velocity;
            car.Position += m.Velocity * dt;
            Spot spot = car.Driver.Road.Locate(car.Position);
            car.Position.Z = car.Driver.Road.At(spot.Along).Z;
            float yaw = m.YawRate * dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
            car.Forward = new Vector3(car.Forward.X * cos - car.Forward.Y * sin, car.Forward.X * sin + car.Forward.Y * cos, 0f);
            foreach (MapCar other in traffic)
            {
                Vector3 gap = other.Position - car.Position;
                if (Math.Abs(gap.X) < 7f && Math.Abs(gap.Y) < 7f && Math.Abs(gap.Z) < 3f && Math.Abs(Vector3.Dot(gap, other.Way)) < 2.4f + other.HalfLength
                    && Math.Abs(Vector3.Dot(gap, Flatland.Right(other.Way))) < 1f + other.HalfWidth && car.Hit.Add(other.Id))
                {
                    car.Traffic++;
                }
            }
            return true;
        }

        static bool Overlap(Chaser a, Chaser b)
        {
            Vector3 gap = a.Position - b.Position, way = Flatland.Flat(b.Velocity);
            return Math.Abs(gap.Z) < 3f && Math.Abs(Vector3.Dot(gap, way)) < 4.9f && Math.Abs(Vector3.Dot(gap, Flatland.Right(way))) < 2.05f;
        }
    }
}
