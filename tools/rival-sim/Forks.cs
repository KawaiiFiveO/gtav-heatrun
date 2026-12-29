using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>
        /// A rival at each fork of the freeways that's told to take the other road this long before it, s, as when the player picks
        /// it in a duel with both side by side; and one that knows from the start, to compare. cap is its speed, km/h.
        /// </summary>
        static void Forks(RoadMap map, float cap, float[] times)
        {
            const float Apart = 8f, Farthest = 240f, Later = 300f;
            var forks = new List<(MapRoad From, MapRoad To, MapRoad Other)>();
            foreach (MapRoad road in map.Roads)
            {
                List<MapRoad> next = road.Next.Select(n => map.Roads[n]).Where(r => !r.LaneChange && !r.Street).ToList();
                forks.AddRange(from a in next from b in next where a != b && Gap(map, a, b, Farthest) >= Apart && Gap(map, a, b, Later) >= Apart select (road, a, b));
            }
            Console.WriteLine($"{forks.Count} ways to change roads at {forks.Select(f => f.From).Distinct().Count()} forks");
            foreach (float time in new[] { float.MaxValue }.Concat(times.Length > 0 ? times : new[] { 4f, 3f, 2f }))
            {
                var runs = forks.AsParallel().AsOrdered().Select(f => TakeOther(map, f.From, f.To, f.Other, cap / 3.6f, time)).ToList();
                Console.WriteLine($"{cap:0} km/h, told {(time == float.MaxValue ? "at the start" : $"{time:0.0} s before")}: {runs.Count(r => r.Took)} of {runs.Count} took it, {runs.Count(r => r.Outside > 1f)} over 1 m off the road, most {runs.Max(r => r.Outside):0.0} m; slowest {runs.Average(r => r.Slowest) * 3.6f:0} km/h on average, 400 m after the fork {runs.Average(r => r.Seconds):0.0} s");
                foreach (var (r, f) in runs.Zip(forks, (r, f) => (r, f)).Where(x => !x.r.Took || x.r.Outside > 1f))
                {
                    Say($"{(r.Took ? "off the road" : "missed")}: road {f.From.Index} to {f.Other.Index}, {r.Outside:0.0} m, slowest {r.Slowest * 3.6f:0} km/h, at {f.Other.Nodes[0].Position.X:0}, {f.Other.Nodes[0].Position.Y:0}");
                }
            }
        }

        /// <summary>
        /// Rivals on one side of each split, whose race goes over the other, that change over while it's still beside them. cap is
        /// their speed, km/h.
        /// </summary>
        static void Beside(RoadMap map, float cap)
        {
            foreach ((float least, float most) in new[] { (0f, 2f), (2f, 4f) })
            {
                Beside(map, cap, least, most, false);
                Beside(map, cap, least, most, true);
            }
        }

        /// <summary>stays is for rivals that keep to their own side, to compare.</summary>
        static void Beside(RoadMap map, float cap, float least, float most, bool stays)
        {
            const float Drive = 500f;
            var runs = new List<(bool On, float Outside, float Sideways)>();
            foreach (MapRoad from in map.Roads)
            {
                List<MapRoad> next = from.Next.Select(n => map.Roads[n]).Where(r => !r.LaneChange && !r.Street).ToList();
                foreach ((MapRoad own, MapRoad race) in next.SelectMany(a => next.Where(b => b != a).Select(b => (a, b))))
                {
                    var roads = new List<MapRoad> { race };
                    while (roads.Sum(r => r.Length) < 3000f)
                    {
                        roads.Add(map.Straightest(roads[roads.Count - 1].Next, roads[roads.Count - 1].Nodes.Last().Direction, false));
                    }
                    for (float along = 5f; along < own.Length - 5f; along += 15f)
                    {
                        var rival = new Racer(map, own, along, Style.Presets[1], 7, cap / 3.6f, 0f);
                        float gap = OffRoad(race, rival.Position) + race.Nodes[1].Lanes.Count * Lanes.Width / 2f;
                        if (gap < least || gap >= most || !rival.Route() || (!stays && !rival.Plan.ChangeTo(roads, rival.Position, rival.Forward)))
                        {
                            continue;
                        }
                        float outside = 0f, sideways = 0f, driven = 0f;
                        for (int frame = 0; driven < Drive && frame < 60 * 30; frame++)
                        {
                            if (frame % 12 == 0 && rival.Route() && !stays)
                            {
                                rival.Plan.KeepTo(roads);
                            }
                            Vector3 before = rival.Velocity;
                            rival.Move(frame, new List<Obstacle>());
                            driven += rival.Speed / 60f;
                            sideways = Math.Max(sideways, frame < 6 ? 0f : Math.Abs(Vector3.Dot(rival.Velocity - before, Flatland.Right(rival.Forward))) * 60f);
                            outside = Math.Max(outside, map.Roads.Min(r => OffRoad(r, rival.Position)));
                        }
                        runs.Add((roads.Min(r => OffRoad(r, rival.Position)) < 2f, outside, sideways));
                        break;
                    }
                }
            }
            Console.WriteLine($"beside, {cap:0} km/h, {least:0.0} to {most:0.0} m, {(stays ? "stay" : "change")}: {runs.Count}, {runs.Count(r => r.On)} on the race's roads after {Drive:0} m, {runs.Count(r => r.Outside > 1f)} over 1 m off all roads, most {runs.Select(r => r.Outside).DefaultIfEmpty().Max():0.0} m; sideways {runs.Select(r => r.Sideways).OrderBy(v => v).ElementAtOrDefault(runs.Count / 2):0} m/s² in the middle, {runs.Select(r => r.Sideways).DefaultIfEmpty().Max():0} at most");
        }

        static float Gap(RoadMap map, MapRoad a, MapRoad b, float distance)
        {
            Vector3 place = map.PointAhead(b, distance);
            return Enumerable.Range(-20, 41).Min(i => Flatland.Flatten(place - map.PointAhead(a, Math.Max(0f, distance + i * 4f))).Length());
        }

        static (bool Took, float Outside, float Slowest, float Seconds) TakeOther(RoadMap map, MapRoad from, MapRoad to, MapRoad other, float cap, float time)
        {
            const float Before = 700f, After = 400f, Least = 150f;
            List<MapRoad> On(MapRoad first)
            {
                var roads = new List<MapRoad> { from, first };
                while (roads.Skip(1).Sum(r => r.Length) < 3000f)
                {
                    roads.Add(map.Straightest(roads[roads.Count - 1].Next, roads[roads.Count - 1].Nodes.Last().Direction, false));
                }
                return roads;
            }
            var before = new List<MapRoad>();
            for (float far = from.Length; far < Before + 200f;)
            {
                MapRoad back = map.Straightest((before.FirstOrDefault() ?? from).Before, (before.FirstOrDefault() ?? from).Nodes[0].Direction, true);
                if (back == null || back == from || before.Contains(back))
                {
                    break;
                }
                before.Insert(0, back);
                far += back.Length;
            }
            List<MapRoad> wrong = before.Concat(On(to)).ToList(), right = before.Concat(On(other)).ToList();
            float fork = before.Sum(r => r.Length) + from.Length, start = Math.Max(5f, fork - Before);
            MapRoad road = right[0];
            foreach (MapRoad r in right.Skip(1).Where(_ => start > road.Length).ToList())
            {
                if (start <= road.Length)
                {
                    break;
                }
                start -= road.Length;
                road = r;
            }
            var rival = new Racer(map, road, start, Style.Presets[1], 7, cap, 0f);
            rival.Velocity = rival.Forward * cap;
            float outside = 0f, slowest = float.MaxValue, forkAt = -1f;
            Vector3 place = other.Nodes[0].Position;
            bool told = time == float.MaxValue;
            for (int frame = 0; frame < 60 * 60; frame++)
            {
                float left = Vector3.Dot(place - rival.Position, from.Nodes.Last().Direction) > 0f ? Flatland.Flatten(place - rival.Position).Length() : 0f;
                told |= left < Math.Max(Least, rival.Speed * time);
                if (frame % 12 == 0)
                {
                    if (!rival.Route())
                    {
                        return (false, 99f, slowest, 0f);
                    }
                    rival.Plan.KeepTo(told ? right : wrong);
                }
                rival.Move(frame, new List<Obstacle>());
                forkAt = forkAt < 0f && left <= 0f && frame > 60 ? frame : forkAt;
                if (left < 250f || forkAt >= 0f)
                {
                    slowest = Math.Min(slowest, rival.Speed);
                    List<MapRoad> near = right.Concat(wrong).ToList();
                    outside = Math.Max(outside, near.Distinct().Min(r => OffRoad(r, rival.Position)));
                }
                if (forkAt >= 0f && right.Skip(before.Count + 1).Any(r => OffRoad(r, rival.Position) < 6f) && Flatland.Flatten(rival.Position - place).Length() > After)
                {
                    bool took = !wrong.Skip(before.Count + 1).Any(r => !right.Contains(r) && OffRoad(r, rival.Position) < 0f) || right.Skip(before.Count + 1).Any(r => OffRoad(r, rival.Position) <= 0f);
                    return (took, outside, slowest, (frame - forkAt) / 60f);
                }
                if (forkAt >= 0f && frame - forkAt > 60 * 25)
                {
                    break;
                }
            }
            return (false, outside, slowest, 25f);
        }

        /// <summary>Past the edge of a road's lanes, m; below 0 on it.</summary>
        static float OffRoad(MapRoad road, Vector3 at)
        {
            float best = float.MaxValue;
            for (int i = 1; i < road.Nodes.Length; i++)
            {
                Vector3 a = road.Nodes[i - 1].Position, link = Flatland.Flatten(road.Nodes[i].Position - a), gap = Flatland.Flatten(at - a);
                float part = Math.Max(0f, Math.Min(1f, Vector3.Dot(gap, link) / Math.Max(0.1f, link.LengthSquared())));
                if (Math.Abs(at.Z - a.Z) < 8f)
                {
                    best = Math.Min(best, (gap - link * part).Length() - road.Nodes[i].Lanes.Count * Lanes.Width / 2f);
                }
            }
            return best;
        }
    }
}
