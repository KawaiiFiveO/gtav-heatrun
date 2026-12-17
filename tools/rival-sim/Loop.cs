using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    static partial class Program
    {
        /// <summary>One lap of the recorded loop per style, with traffic, against the recorded laps.</summary>
        static void Loop(string path)
        {
            human = HumanRoads.Load(path);
            Course course = human.Courses[0];
            var road = new List<RoadNode>();
            for (int i = 0; i < course.Count; i += 5)
            {
                // Road nodes as the game has them: in the middle of a one-way road, and between directions of a two-way one.
                Vector3 right = Flatland.Right(course.Ways[i]);
                float width = course.Right[i] - course.Left[i];
                int count = Math.Max(1, Math.Min(4, (int)(width / Lanes.Width)));
                float center = course.TwoWay[i] ? course.Left[i] : (course.Left[i] + course.Right[i]) / 2f;
                road.Add(new RoadNode(course.Points[i] + right * center, course.Ways[i], 64).With(course.TwoWay[i] ? Lanes.Two(count, 0f) : Lanes.OneWay(count)));
            }
            float length = course.Count * course.Step;
            Console.WriteLine($"loop of {length / 1000f:0.0} km, lines: {string.Join(", ", course.Names)}");
            foreach (float scale in new[] { 1f, 0.8f, 1.15f })
            {
                foreach (Style style in scale == 1f ? Style.Presets : new[] { Style.Presets[1] })
                {
                    foreach (float density in scale == 1f && style.Name == "fast" ? new[] { 0f, 10f, 25f } : new[] { 10f })
                    {
                        for (int seed = 1; seed <= (density == 10f && style.Name == "fast" && scale == 1f ? 4 : 1); seed++)
                        {
                            Lap(course, road, style, scale, density, seed);
                        }
                    }
                }
            }
            var slow = new CarLimits { Top = 62f, Accel = 8f, Brake = 15f, Grip = 17f };
            Console.WriteLine("heaviest rain, 10% slower:");
            Lap(course, road, Style.Presets[1], 0.9f, 10f, 1);
            Console.WriteLine("a slower car, top speed 223 km/h:");
            Lap(course, road, Style.Presets[1], 1f, 10f, 1, slow);
        }

        /// <summary>Laps with no traffic for cars given as name:top km/h:accel:brake:grip, with the mix of lines of three seeds.</summary>
        static void Cars(string path, IEnumerable<string> cars)
        {
            human = HumanRoads.Load(path);
            Course course = human.Courses[0];
            var road = new List<RoadNode>();
            for (int i = 0; i < course.Count; i += 5)
            {
                road.Add(new RoadNode(course.Points[i], course.Ways[i], 64).With(Lanes.Between(course.Left[i], course.Right[i], course.TwoWay[i])));
            }
            foreach (string text in cars)
            {
                string[] v = text.Split(':');
                float Of(int i) => float.Parse(v[i], System.Globalization.CultureInfo.InvariantCulture);
                Console.WriteLine(v[0]);
                for (int seed = 1; seed <= 3; seed++)
                {
                    Lap(course, road, Style.Presets[1], 1f, 0f, seed, new CarLimits { Top = Of(1) / 3.6f, Accel = Of(2), Brake = Of(3), Grip = Of(4) });
                }
            }
        }

        static void Lap(Course course, List<RoadNode> road, Style style, float scale, float density, int seed, CarLimits car = null)
        {
            var random = new Random(seed * 31);
            float length = course.Count * course.Step;
            Vector3 Place(float along, float offset)
            {
                float at = (along % length + length) % length / course.Step;
                int i = (int)at;
                Vector3 a = course.Points[i], b = course.Points[(i + 1) % course.Count];
                return a + (b - a) * (at - i) + Flatland.Right(course.Ways[i]) * offset;
            }
            int Near(Vector3 p, int from)
            {
                int best = from;
                for (int d = -3; d <= 6; d++)
                {
                    int i = (from + d + course.Count) % course.Count;
                    best = Flat2D(course.Points[i] - p) < Flat2D(course.Points[best] - p) ? i : best;
                }
                return best;
            }
            var traffic = new List<Car>();
            foreach (int way in new[] { 1, -1 })
            {
                for (float s = 300f; density > 0f && s < length; s += (float)(-Math.Log(1.0 - random.NextDouble()) * 1000.0 / density))
                {
                    int i = (int)(s / course.Step) % course.Count;
                    if (way < 0 && !course.TwoWay[i])
                    {
                        continue;
                    }
                    bool truck = random.NextDouble() < 0.1;
                    traffic.Add(new Car { Id = traffic.Count, Along = s, Way = way, Want = 20f + (float)random.NextDouble() * 10f, Phase = (float)random.NextDouble(), HalfWidth = truck ? 1.3f : 1f, HalfLength = truck ? 5f : 2.4f });
                }
            }
            // Cars keep to their lane, and move over by 1.5 m/s at most where the road changes.
            float OffsetOf(Car o) => o.Offset + o.Pushed;
            float Lane(Car o)
            {
                int i = ((int)(o.Along / course.Step) % course.Count + course.Count) % course.Count;
                int lanes = Math.Max(1, Math.Min(4, (int)((course.Right[i] - course.Left[i]) / Lanes.Width))), lane = Math.Min(lanes - 1, (int)(o.Phase * lanes));
                return (o.Way > 0 ? course.Left[i] + (lane + 0.5f) * Lanes.Width : course.TwoWay[i] ? course.Left[i] - Lanes.Width / 2f : course.Left[i] - 30f);
            }
            foreach (Car o in traffic)
            {
                o.Offset = Lane(o);
            }
            var driver = new RoadDriver(1f, 2.4f, (car ?? new CarLimits()).Scaled(scale), style, human, seed);
            const float dt = 1f / 60f;
            Vector3 position = Place(0f, course.Side[0][0]), forward = course.Ways[0], velocity = forward * 60f;
            int place = 0, ahead = 1, hits = 0, stops = 0;
            float time = 0f, gone = 0f, top = 0f, slid = 0f, most = 0f, offLine = 0f, outside = 0f, wrongWay = 0f, twoWay = 0f;
            int heads = 0;
            bool hitting = false;
            var touched = new HashSet<int>();
            List<float> gaps = new List<float>(), sideways = new List<float>();
            var lines = new Dictionary<string, float>();
            for (int frame = 0; gone < length && time < 1200f; frame++)
            {
                while (Vector3.Dot(road[ahead % road.Count].Position - position, road[ahead % road.Count].Direction) < 0f)
                {
                    ahead++;
                }
                foreach (Car o in traffic)
                {
                    o.Along = (o.Along + o.Want * o.Way * dt + length) % length;
                    float target = Lane(o);
                    o.Offset = Math.Abs(target - o.Offset) > 25f ? target : o.Offset + Math.Max(-1.5f * dt, Math.Min(1.5f * dt, target - o.Offset));
                }
                if (frame % 6 == 0)
                {
                    var seen = new List<Obstacle>();
                    float mine = place * course.Step;
                    foreach (Car o in traffic)
                    {
                        float gap = (o.Along - mine + length * 1.5f) % length - length / 2f;
                        if (Math.Abs(gap) < 380f)
                        {
                            int i = (int)(o.Along / course.Step) % course.Count;
                            seen.Add(new Obstacle(o.Id, Place(o.Along, OffsetOf(o)), course.Ways[i] * (o.Want * o.Way), o.HalfWidth, o.HalfLength, o.Way > 0));
                        }
                    }
                    var nodes = new List<RoadNode>();
                    for (int i = -3; i < 24; i++)
                    {
                        nodes.Add(road[(ahead + i + road.Count) % road.Count]);
                    }
                    driver.Plan(time, nodes, position, velocity, seen, (p, d, l, s) =>
                    {
                        // The road's real edges, seen from the node line, with room on the oncoming side.
                        Course c = human.Find(p, d, out int i);
                        if (c == null)
                        {
                            return new Room(-8f, 8f);
                        }
                        Vector3 gap = p - c.Points[i], r = Flatland.Right(c.Ways[i]);
                        float at = gap.X * r.X + gap.Y * r.Y;
                        return new Room(c.Left[i] - at - (c.TwoWay[i] ? 8f : 1f), c.Right[i] - at + 1f);
                    });
                    foreach (Car o in traffic)
                    {
                        float want = 0f;
                        foreach (Nudge n in driver.Nudges)
                        {
                            want = n.Id == o.Id ? n.Side : want;
                        }
                        o.Pushed = want != 0f ? Math.Max(-1.8f, Math.Min(1.8f, o.Pushed + want * 0.16f)) : o.Pushed * 0.97f;
                    }
                    string on = driver.Following.Split('%')[0];
                    on = on.Length > 0 ? on.Substring(0, on.LastIndexOf(' ')) : "none";
                    lines[on] = lines.TryGetValue(on, out float t) ? t + 0.1f : 0.1f;
                }
                Motion m = driver.Step(time, dt, position, velocity, forward, hitting);
                sideways.Add(time > 2f ? Math.Abs(Vector3.Dot(m.Velocity - velocity, Flatland.Right(forward))) / dt : 0f);
                velocity = m.Velocity;
                position += velocity * dt;
                int was = place;
                place = Near(position, place);
                position.Z = course.Points[place].Z;
                gone += ((place - was + course.Count + course.Count / 2) % course.Count - course.Count / 2) * course.Step;
                float yaw = m.YawRate * dt, cos = (float)Math.Cos(yaw), sin = (float)Math.Sin(yaw);
                forward = new Vector3(forward.X * cos - forward.Y * sin, forward.X * sin + forward.Y * cos, 0f);
                float v = velocity.Length(), angle = Math.Abs(Flatland.Turn(Flatland.Flat(velocity), forward)) * 57.3f;
                time += dt;
                top = Math.Max(top, v);
                slid += angle > 12f ? dt : 0f;
                most = Math.Max(most, angle);
                if (v < 3f)
                {
                    stops++;
                    Console.WriteLine($"     stopped at place {place} of {course.Count}, {time:0.0} s: {driver.LimitedBy}, limit {driver.Limit:0.0}, error {driver.Error:0.0}, side {driver.Side:0.0}, along {driver.Road.Locate(position).Along:0} of {driver.Road.Length:0}, next node {ahead % road.Count} of {road.Count}");
                    break;
                }
                Vector3 off = position - course.Points[place], right = Flatland.Right(course.Ways[place]);
                float across = off.X * right.X + off.Y * right.Y;
                outside += across > course.Right[place] + 1f || (!course.TwoWay[place] && across < course.Left[place] - 1f) ? dt : 0f;
                twoWay += course.TwoWay[place] ? dt : 0f;
                wrongWay += course.TwoWay[place] && across < course.Left[place] ? dt : 0f;
                offLine = Math.Max(offLine, Math.Abs(driver.Error));
                gaps.Add(Math.Abs(driver.OffLine(driver.Road.Locate(position).Along)));
                bool hit = false;
                foreach (Car o in traffic)
                {
                    float gap = (o.Along - place * course.Step + length * 1.5f) % length - length / 2f;
                    bool touch = Math.Abs(gap) < 2.4f + o.HalfLength && Math.Abs(OffsetOf(o) - across) < 1f + o.HalfWidth;
                    // Each vehicle once.
                    bool first = touch && touched.Add(o.Id);
                    hits += first ? 1 : 0;
                    heads += first && o.Way < 0 ? 1 : 0;
                    if (first && verbose)
                    {
                        Console.WriteLine($"     hit at place {place}, {time:0.0} s, {velocity.Length() * 3.6f:0} km/h: {(o.Way > 0 ? "same way" : "ONCOMING")}, truck {o.HalfLength > 3f}, side {OffsetOf(o) - across:0.0}, gap {gap:0.0}, blocked {driver.Blocked}, nudging {driver.Nudges.Count}, pushed {o.Pushed:0.0}, side of road {across:0.0} in {course.Left[place]:0.0} to {course.Right[place]:0.0}, its lane drift {Lane(o) - o.Offset:0.0}");
                    }
                    hit |= touch;
                }
                hitting = hit;
            }
            gaps.Sort();
            sideways.Sort();
            string used = string.Join(", ", lines.OrderByDescending(l => l.Value).Select(l => $"{l.Key} {l.Value / time * 100f:0}%"));
            Console.WriteLine($"  {style.Name,-9} speed {scale * 100f:0}% traffic {density,2:0}/km seed {seed}: {(int)time / 60}:{time % 60f:00.0}, average {length / time * 3.6f:0}, top {top * 3.6f:0} km/h, from its line median {gaps[gaps.Count / 2]:0.0} m, 90% {gaps[gaps.Count * 9 / 10]:0.0} m, hits {hits} ({heads} head-on), oncoming side {wrongWay / Math.Max(1f, twoWay) * 100f:0}% of two-way road, stops {stops}, "
                + $"off the paved road {outside / time * 100f:0.0}%, sliding {slid:0.0} s up to {most:0} deg, sideways 99% {sideways[sideways.Count * 99 / 100]:0}, most {sideways[sideways.Count - 1]:0} m/s²; {used}");
        }

        static float Flat2D(Vector3 v) => v.X * v.X + v.Y * v.Y;
    }
}
