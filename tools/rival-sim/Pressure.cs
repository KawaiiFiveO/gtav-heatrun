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
        /// <summary>
        /// Each profile over the road map with the player close behind and no traffic: how often a hard curve comes in a rival's
        /// rattled time, from every second of the drive; and how often it spins out, or that or falls back, with the player in the slipstream all the way.
        /// </summary>
        static void Pressure(RoadMap map, HeatConfig config, int runs, float minutes, float topKmh)
        {
            Console.WriteLine($"rattled for {config.RattledTime:0} s; hard curves use {config.RattledGrip * 100f:0}% of the grip or more; {topKmh:0} km/h");
            Console.WriteLine($"{"profile",-17} {"curves/min",10} {"one in time",11} {"spins out",9} {"in all",10} {"gauge full",10}   grip used 50, 90, 99%");
            foreach (Style style in Style.Presets)
            {
                var grips = new List<float>[runs];
                Parallel.For(0, runs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed => grips[seed] = GripsOf(map, style, seed + 1, minutes * 60f, topKmh / 3.6f));
                int starts = 0, met = 0, spins = 0, outs = 0, entered = 0;
                foreach (List<float> grip in grips)
                {
                    var random = new Random(1);
                    entered += Curves(grip, 0, grip.Count, config.RattledGrip);
                    for (int from = 0; from + config.RattledTime * 60f < grip.Count; from += 60)
                    {
                        starts++;
                        met += Curves(grip, from, from + (int)(config.RattledTime * 60f), config.RattledGrip) > 0 ? 1 : 0;
                        var gauge = new PressureGauge(config, random, 0.001f);
                        gauge.Update(1f, new PressureView { Behind = true });
                        PressureChange change = PressureChange.None;
                        for (int i = from; change == PressureChange.None && i < grip.Count; i++)
                        {
                            change = gauge.Update(1f / 60f, new PressureView { Behind = true, Grip = grip[i] });
                        }
                        spins += change == PressureChange.SpinsOut ? 1 : 0;
                        outs += change == PressureChange.SpinsOut || change == PressureChange.FallsBack ? 1 : 0;
                    }
                }
                List<float> all = grips.SelectMany(g => g).OrderBy(g => g).ToList();
                float full = config.PressureTime * style.Composure;
                Console.WriteLine($"{style.Name,-17} {entered / (all.Count / 3600f),10:0.0} {met * 100f / starts,10:0}% {spins * 100f / starts,8:0}% {outs * 100f / starts,9:0}% {full / config.SlipFactor,4:0} to {full:0} s   "
                    + string.Join(", ", new[] { 0.5f, 0.9f, 0.99f }.Select(s => $"{all[(int)(all.Count * s)]:0.00}")));
            }
        }

        static int Curves(List<float> grips, int from, int to, float hard)
        {
            int curves = 0;
            bool inside = false;
            for (int i = from; i < to; i++)
            {
                curves += !inside && grips[i] >= hard ? 1 : 0;
                inside = grips[i] >= hard || (inside && grips[i] >= hard * 0.6f);
            }
            return curves;
        }

        /// <summary>Share of its grip that a rival uses, in each frame of 1/60 s.</summary>
        static List<float> GripsOf(RoadMap map, Style style, int seed, float seconds, float top)
        {
            const float Dt = 1f / 60f;
            const int Settled = 300;
            var limits = new CarLimits { Top = top };
            var plan = new RoutePlan(map, seed);
            var driver = new RoadDriver(1f, 2.4f, limits, style.For("Rival " + seed), human, seed) { Pressed = 1f };
            MapRoad road = map.Roads.Where(r => r.Highway && !r.Street && r.Length > 200f).OrderBy(r => new Random(seed * 1000 + r.Index).Next()).First();
            Vector3 position = road.Nodes[1].Position, forward = road.Nodes[1].Direction, velocity = forward * 50f;
            var grips = new List<float>();
            var none = new List<Obstacle>();
            for (int frame = 0; frame * Dt < seconds; frame++)
            {
                if (frame % 12 == 0 && !plan.Update(position, forward))
                {
                    break;
                }
                if (frame % 6 == 0)
                {
                    driver.Plan(frame * Dt, plan.Nodes, position, velocity, none, (p, d, l, s) => new Room(l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), true);
                }
                Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                position.Z = driver.Road.At(driver.Road.Locate(position).Along).Z;
                float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                if (frame >= Settled)
                {
                    grips.Add(Math.Abs(m.YawRate) * velocity.Length() / limits.Grip);
                }
            }
            return grips;
        }
    }
}
