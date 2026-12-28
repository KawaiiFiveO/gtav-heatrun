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
        /// Each profile over the road map with the player close behind: how often a hard curve, and a dodge of a vehicle, come in a
        /// rival's rattled time, from every second of the drive; and how often it spins out, or that or falls back, with the player in the slipstream all the way.
        /// </summary>
        static void Pressure(RoadMap map, HeatConfig config, int runs, float minutes, float topKmh, float density)
        {
            Console.WriteLine($"rattled for {config.RattledTime:0} s; hard curves use {config.RattledGrip * 100f:0}% of the grip or more; {topKmh:0} km/h, {density:0} vehicles per km");
            Console.WriteLine($"{"profile",-17} {"curves/min",10} {"one in time",11} {"dodges/min",10} {"one in time",11} {"spins out",9} {"in all",10} {"gauge full",10}   grip used 50, 90, 99%");
            foreach (Style style in Style.Presets)
            {
                var drives = new List<(float Grip, bool Dodging)>[runs];
                Parallel.For(0, runs, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed => drives[seed] = DriveOf(map, style, seed + 1, minutes * 60f, topKmh / 3.6f, density));
                int starts = 0, met = 0, spins = 0, outs = 0, entered = 0, dodged = 0, dodges = 0, rattled = (int)(config.RattledTime * 60f);
                foreach (List<(float Grip, bool Dodging)> drive in drives)
                {
                    List<float> grip = drive.Select(d => d.Grip).ToList(), dodge = drive.Select(d => d.Dodging ? 1f : 0f).ToList();
                    var random = new Random(1);
                    entered += Curves(grip, 0, grip.Count, config.RattledGrip);
                    dodges += Curves(dodge, 0, dodge.Count, 1f);
                    for (int from = 0; from + rattled < grip.Count; from += 60)
                    {
                        starts++;
                        met += Curves(grip, from, from + rattled, config.RattledGrip) > 0 ? 1 : 0;
                        dodged += Curves(dodge, from, from + rattled, 1f) > 0 ? 1 : 0;
                        var gauge = new PressureGauge(config, random, 0.001f);
                        gauge.Update(1f, new PressureView { Behind = true });
                        PressureChange change = PressureChange.None;
                        for (int i = from; change == PressureChange.None && i < grip.Count; i++)
                        {
                            change = gauge.Update(1f / 60f, new PressureView { Behind = true, Grip = grip[i], Dodging = drive[i].Dodging });
                        }
                        spins += change == PressureChange.SpinsOut ? 1 : 0;
                        outs += change == PressureChange.SpinsOut || change == PressureChange.FallsBack ? 1 : 0;
                    }
                }
                List<float> all = drives.SelectMany(d => d).Select(d => d.Grip).OrderBy(g => g).ToList();
                float full = config.PressureTime * style.Composure;
                Console.WriteLine($"{style.Name,-17} {entered / (all.Count / 3600f),10:0.0} {met * 100f / starts,10:0}% {dodges / (all.Count / 3600f),10:0.0} {dodged * 100f / starts,10:0}% {spins * 100f / starts,8:0}% {outs * 100f / starts,9:0}% {full / config.SlipFactor,4:0} to {full:0} s   "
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

        /// <summary>Share of its grip that a rival uses, and whether it dodges a vehicle, in each frame of 1/60 s.</summary>
        static List<(float Grip, bool Dodging)> DriveOf(RoadMap map, Style style, int seed, float seconds, float top, float density)
        {
            const float Dt = 1f / 60f;
            const int Settled = 300;
            var limits = new CarLimits { Top = top };
            var plan = new RoutePlan(map, seed);
            var driver = new RoadDriver(1f, 2.4f, limits, style.For("Rival " + seed), human, seed) { Pressed = 1f };
            MapRoad road = map.Roads.Where(r => r.Highway && !r.Street && r.Length > 200f).OrderBy(r => new Random(seed * 1000 + r.Index).Next()).First();
            Vector3 position = road.Nodes[1].Position, forward = road.Nodes[1].Direction, velocity = forward * 50f;
            var drive = new List<(float, bool)>();
            List<MapCar> traffic = density > 0f ? MakeTraffic(map, density, new Random(seed * 101)) : new List<MapCar>();
            for (int frame = 0; frame * Dt < seconds; frame++)
            {
                traffic.ForEach(c => Move(map, c, Dt));
                if (frame % 12 == 0 && !plan.Update(position, forward))
                {
                    break;
                }
                if (frame % 6 == 0)
                {
                    driver.Plan(frame * Dt, plan.Nodes, position, velocity, traffic.Where(c => Flat2D(c.Position - position) < 380f * 380f).Select(c => new Obstacle(c.Id, c.Position, c.Way * c.Speed, c.HalfWidth, c.HalfLength, true)).ToList(),
                        (p, d, l, s) => new Room(l.First - Lanes.Width / 2f - 1f, l.Last + Lanes.Width / 2f + 1f), true);
                    foreach (MapCar car in traffic)
                    {
                        float want = driver.Nudges.Where(n => n.Id == car.Id).Sum(n => n.Side);
                        car.Pushed = want != 0f ? Math.Max(-1.8f, Math.Min(1.8f, car.Pushed + want * 0.16f)) : car.Pushed * 0.97f;
                    }
                }
                Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                position.Z = driver.Road.At(driver.Road.Locate(position).Along).Z;
                float yaw = m.YawRate * Dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                if (frame >= Settled)
                {
                    drive.Add((Math.Abs(m.YawRate) * velocity.Length() / limits.Grip, driver.Dodging));
                }
            }
            return drive;
        }
    }
}
