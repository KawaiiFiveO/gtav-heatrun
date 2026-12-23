using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GTA.Math;
using RivalCars.Heat;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>Rivals and police at 216 km/h toward roadblocks all over the freeways: how many touch the cars or stop, and their speed there. front is the size of the first row's cars; the second row's are usual ones.</summary>
        static void Blocks(RoadMap map, HeatConfig config, CarSize front)
        {
            var places = new List<(MapRoad Road, float Along, float At)>();
            int starts = 0;
            foreach (MapRoad road in map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange))
            {
                for (float along = 0f; along < road.Length; along += 200f)
                {
                    starts++;
                    if (RoadblockPlan.Find(d => map.NodeAhead(road, along, d), 550f, 1050f) is float at)
                    {
                        places.Add((road, along, at));
                    }
                }
            }
            Console.WriteLine($"{places.Count * 100f / starts:0}% of {starts} places have one 550 to 1050 m ahead");
            List<BlockLayout> layouts = places.Select((p, i) => LayoutAt(map.NodeAhead(p.Road, p.Along, p.At), config, new Random((i + 1) * 31), front)).ToList();
            float Share(Func<BlockLayout, bool> has) => layouts.Count(has) * 100f / layouts.Count;
            Console.WriteLine($"road {layouts.Min(l => l.Right - l.Left):0.0} to {layouts.Max(l => l.Right - l.Left):0.0} m wide; first row of {layouts.Average(l => l.Front.Count):0.0} cars, {layouts.Min(l => l.Front.Count)} to {layouts.Max(l => l.Front.Count)}; gap {layouts.Average(l => l.Gap):0.0} m, up to {layouts.Max(l => l.Gap):0.0}; {Share(l => l.Open <= 0f):0}% closed aside from the gap, open {layouts.Max(l => l.Open):0.0} m at most; gap in the middle at {Share(l => l.GapSide == 0):0}%");
            foreach (bool police in new[] { false, true })
            {
                var runs = new (float Hit, bool Stopped, bool Reached, float Speed, float Slowest)[places.Count];
                Parallel.For(0, runs.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => runs[i] = BlockRun(map, config, places[i].Road, places[i].Along, places[i].At, police, i + 1, front));
                var reached = runs.Where(r => r.Reached).ToList();
                Console.WriteLine($"{(police ? "police" : "rivals")}: {reached.Count} reached one, {reached.Count(r => r.Hit > 0f) * 100f / reached.Count:0.0}% touched it, {reached.Count(r => r.Hit > 0.3f) * 100f / reached.Count:0.0}% by over 0.3 m, {reached.Count(r => r.Stopped)} stopped; {reached.Average(r => r.Speed) * 3.6f:0} km/h there, {reached.Average(r => r.Slowest) * 3.6f:0} at the slowest before it");
            }
        }

        /// <summary>As the game does, with a usual car where the front one doesn't fit the road well.</summary>
        static BlockLayout LayoutAt(RoadNode node, HeatConfig config, Random random, CarSize front)
        {
            BlockLayout Make(CarSize size) => RoadblockPlan.Make(RoadblockPlan.EdgesAt(node).Value, RoadblockPlan.DrivenAt(node), config.RoadblockGap, random, size, RoadblockPlan.Usual);
            BlockLayout first = Make(front);
            return first?.Open <= 0f ? first : new[] { first, Make(RoadblockPlan.Usual) }.Where(l => l != null).OrderBy(l => l.Open).First();
        }

        /// <summary>How far into a car it got, m; whether it stopped, and got there, as others take another road before it; and speeds, m/s.</summary>
        static (float, bool, bool, float, float) BlockRun(RoadMap map, HeatConfig config, MapRoad road, float along, float at, bool police, int seed, CarSize front)
        {
            const float Dt = 1f / 30f, HalfWidth = 1f, HalfLength = 2.4f, Start = 60f, Longest = 40f;
            var random = new Random(seed * 31);
            List<Style> styles = Style.AtRandom(Style.Presets);
            string own = config.CopProfiles[random.Next(config.CopProfiles.Length)];
            Style style = police ? CopStyle.From(styles.First(s => s.Name == own), 5, config) : styles[random.Next(styles.Count)];
            var driver = new RoadDriver(HalfWidth, HalfLength, new CarLimits { Top = 85f, Accel = 10f }, style, human, seed);
            var plan = new RoutePlan(map, seed);
            RoadNode from = map.NodeAhead(road, along, 0f), block = map.NodeAhead(road, along, at);
            Vector3 position = from.Position, forward = from.Direction, velocity = forward * Start, right = Flatland.Right(block.Direction);
            BlockLayout layout = LayoutAt(block, config, new Random(seed * 31), front);
            var cars = layout.Front.Select(c => (Car: c, Size: layout.FrontCar)).Concat(layout.Back.Select(c => (Car: c, Size: RoadblockPlan.Usual))).Select((p, n) =>
            {
                BlockPart c = p.Car;
                double turn = c.Turn * Math.PI / 180.0;
                Vector3 facing = block.Direction * (float)Math.Cos(turn) - right * (float)Math.Sin(turn);
                (float halfWidth, float halfLength) = Obstacle.Turned(p.Size.Width / 2f, p.Size.Length / 2f, facing, block.Direction);
                return (c.Side, c.Past, Obstacle: new Obstacle(1 + n, block.Position + right * c.Side + block.Direction * c.Past, Vector3.Zero, halfWidth, halfLength, false));
            }).ToList();
            float speed = 0f, slowest = float.MaxValue, hit = 0f, standing = 0f;
            for (int frame = 0; frame < Longest / Dt; frame++)
            {
                if (frame % 6 == 0 && !plan.Update(position, forward))
                {
                    return (0f, false, false, 0f, 0f);
                }
                if (frame % 3 == 1)
                {
                    List<Obstacle> seen = cars.Select(c => c.Obstacle).Where(o => o.Position.DistanceTo(position) < 380f).ToList();
                    driver.Plan(frame * Dt, plan.Nodes, position, velocity, seen, (p, d, l, s) => new Room(l.TwoWay ? l.Middle - l.Count * Lanes.Width - 1f : l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), true);
                }
                if (driver.Road == null)
                {
                    continue;
                }
                Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                position.Z = driver.Road.At(driver.Road.Locate(position).Along).Z;
                float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                Vector3 gap = position - block.Position;
                float past = Vector3.Dot(gap, block.Direction), side = Vector3.Dot(gap, right);
                if (gap.Length() > 400f)
                {
                    continue;
                }
                slowest = past < 0f ? Math.Min(slowest, velocity.Length()) : slowest;
                speed = past < 0f ? velocity.Length() : speed;
                foreach (var c in cars.Where(c => Math.Abs(past - c.Past) < c.Obstacle.HalfLength + HalfLength))
                {
                    hit = Math.Max(hit, c.Obstacle.HalfWidth + HalfWidth - Math.Abs(side - c.Side));
                }
                standing = velocity.Length() < 1f && past < 0f && gap.Length() < 100f ? standing + Dt : 0f;
                if (past > 20f || standing > 2f)
                {
                    return (hit, standing > 2f, side > layout.Left - 5f && side < layout.Right + 5f, speed, slowest);
                }
            }
            return (0f, false, false, 0f, 0f);
        }
    }
}
