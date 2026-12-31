using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class IntroTests
    {
        const float Fastest = 50f, Time = 6.5f, Length = 545f;

        static readonly RoadMap Map = RoadMap.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roadmap.csv"), new HumanRoads());

        /// <summary>From places all over the freeways, in each lane there, with the car off its middle.</summary>
        static IEnumerable<(IntroPath Path, Vector3 Place, RoadNode Node, float Lane)> Paths()
        {
            var random = new Random(5);
            foreach (MapRoad road in Map.Roads.Where(r => r.Highway && !r.Street && !r.LaneChange && r.Length > 250f))
            {
                int i = road.Nodes.Length / 2;
                RoadNode node = road.Nodes[i];
                float along = road.Along[i];
                RaceRoute route = RaceRoute.Make(Map, node.Position, node.Direction, 3000f, random);
                Func<float, RoadNode?> ahead = route?.Ahead(node.Position, node.Direction);
                for (int lane = 0; ahead != null && lane < node.Lanes.Count; lane++)
                {
                    float side = node.Lanes.Offset(lane);
                    Vector3 place = node.Beside(side + 1.5f);
                    yield return (IntroPath.Make(d => d < 0f ? Map.NodeBehind(road, along, -d) : ahead(d), place, Length), place, node, side);
                }
            }
        }

        [Fact]
        public void ThePathIsSmoothAndInTheLaneFromEveryFreeway()
        {
            int count = 0;
            var off = new List<float>();
            var speeds = new List<float>();
            foreach ((IntroPath path, Vector3 place, RoadNode node, float lane) in Paths())
            {
                count++;
                Assert.NotNull(path);
                Assert.True(path.Length - path.Start > Length - 30f, $"{node.Position}: {path.Length - path.Start:0} m");
                off.Add(Vector3.Distance2D(path.At(path.Start), node.Beside(lane)));
                float speed = path.SpeedFor(Fastest, Time, 20f);
                speeds.Add(speed);
                for (float d = path.Start; d < path.Start + 20f + speed * Time; d += 2f)
                {
                    float bend = Math.Abs(Flatland.Turn(path.WayAt(d), path.WayAt(d + 2f))) / 2f;
                    // No kinks: never far over the 0.9 g it's held to.
                    Assert.True(speed * speed * bend < 14f, $"{node.Position} after {d - path.Start:0} m: {speed * speed * bend:0.0} m/s²");
                }
            }
            Assert.True(count > 100, count + " paths");
            speeds.Sort();
            Assert.True(speeds[0] > 18f && speeds[speeds.Count / 2] > 35f, $"{speeds[0]:0.0} m/s at least, {speeds[speeds.Count / 2]:0.0} in half of them");
            // More only where lanes begin or end, or a ramp joins.
            off.Sort();
            Assert.True(off[off.Count * 9 / 10] < 1f && off[off.Count * 97 / 100] < 3f, $"{off[off.Count * 9 / 10]:0.00} m for 90%, {off[off.Count * 97 / 100]:0.00} m for 97%, {off.Last():0.00} m at most");
        }

        [Fact]
        public void BothCarsKeepToThePathAndTheirDistance()
        {
            var random = new Random(8);
            foreach ((IntroPath path, Vector3 place, RoadNode node, _) in Paths().Where((p, i) => i % 5 == 0))
            {
                float speed = path.SpeedFor(Fastest, Time, 20f);
                Vector3[] at = { place, path.At(path.Start + 20f) }, way = { Flatland.Flat(node.Direction), path.WayAt(path.Start + 20f) };
                float[] along = { path.Start, path.Start + 20f };
                float time = 0f, worst = 0f;
                while (time < Time)
                {
                    float dt = 1f / random.Next(30, 120);
                    for (int c = 0; c < 2; c++)
                    {
                        Motion m = path.Step(along[c], speed, dt, at[c], way[c], time > 2.5f);
                        if (time > 2.5f)
                        {
                            worst = Math.Max(worst, Vector3.Distance2D(at[c], path.At(along[c])));
                            Assert.True(Vector3.Dot(way[c], path.WayAt(along[c])) > 0.995f, $"{node.Position} after {time:0.0} s");
                        }
                        at[c] += new Vector3(m.Velocity.X, m.Velocity.Y, 0f) * dt;
                        float turn = m.YawRate * dt, cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
                        way[c] = new Vector3(way[c].X * cos - way[c].Y * sin, way[c].X * sin + way[c].Y * cos, 0f);
                        along[c] += speed * dt;
                    }
                    time += dt;
                }
                Assert.True(worst < 0.1f, $"{node.Position}: {worst:0.00} m");
                Assert.InRange(at[0].DistanceTo(at[1]), 17f, 21f);
            }
        }

        [Fact]
        public void ASpeedometerStaysAtOneNumberWithUnevenFrames()
        {
            const float Kmh = 3.6f;
            var random = new Random(3);
            // A straight road, and frames of 13 to 20 ms, each known only once it's over.
            IntroPath path = IntroPath.Make(d => d < -60f || d > 700f ? (RoadNode?)null : new RoadNode(new Vector3(0f, d, 0f), new Vector3(0f, 1f, 0f), 0), Vector3.Zero, 600f);
            foreach (float wanted in new[] { 100f, 144.6f, 180f })
            {
                float speed = path.SpeedFor(wanted / Kmh, Time, 20f), along = path.Start, last = 0.016f, off = 0f;
                Assert.Equal(Math.Floor(wanted + 0.01), speed * Kmh, 2);
                Vector3 at = path.At(along);
                var shown = new HashSet<double>();
                for (float time = 0f; time < Time; time += last)
                {
                    float next = 0.013f + 0.007f * (float)random.NextDouble();
                    Motion m = path.Step(along, speed, last, at, new Vector3(0f, 1f, 0f), true);
                    at += new Vector3(m.Velocity.X, m.Velocity.Y, 0f) * next;
                    shown.Add(Math.Round(m.Velocity.Length() * Kmh));
                    along += speed * last;
                    off = Math.Max(off, Vector3.Distance2D(at, path.At(along)));
                    last = next;
                }
                Assert.Equal(new[] { Math.Round(speed * Kmh) }, shown);
                Assert.True(off < 0.6f, $"{off:0.00} m");
            }
        }

        [Fact]
        public void CurvesSlowBothCars()
        {
            var nodes = Enumerable.Range(0, 80).Select(i => i * 10f / 100f).Select(a => new RoadNode(new Vector3((float)Math.Sin(a), 1f - (float)Math.Cos(a), 0f) * 100f, new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f), 0)).ToArray();
            IntroPath path = IntroPath.Make(d => d < -40f || d > 700f ? (RoadNode?)null : nodes[(int)(d / 10f) + 5], nodes[5].Position, 400f);
            Assert.InRange(path.SpeedFor(50f, Time, 20f), 28f, 32f);
        }

        [Fact]
        public void NoPathWhereTheRoadEnds() => Assert.Null(IntroPath.Make(d => d > 100f ? (RoadNode?)null : new RoadNode(new Vector3(0f, d, 0f), new Vector3(0f, 1f, 0f), 0), Vector3.Zero, 300f));

        [Fact]
        public void SaysWhereAndWhen()
        {
            Assert.Equal(new[] { "Northbound", "Southbound", "Eastbound", "Westbound" }, new[] { new Vector3(300f, 900f, 0f), new Vector3(-300f, -900f, 5f), new Vector3(900f, 300f, 0f), new Vector3(-900f, 300f, 0f) }.Select(IntroText.DirectionOf));
            Assert.Equal(new[] { "Night", "Dawn", "Day", "Day", "Dusk", "Night" }, new[] { 4.9, 5.0, 7.0, 18.9, 19.0, 21.0 }.Select(h => IntroText.TimeOf((int)(h * 60))));
            Assert.Equal(new[] { "Dry", "Rain" }, new[] { 0f, 0.4f }.Select(IntroText.WeatherOf));
        }

        static readonly Vector3 Car = new Vector3(1.76f, 4.28f, 1.23f), LongCar = new Vector3(1.78f, 4.675f, 1.36f);

        static readonly IntroShot Only = IntroCamera.Short.Shots[0];

        [Theory]
        [InlineData(1, 1.76f, 4.28f, 1.23f)]
        [InlineData(-1, 2.05f, 4.9f, 1.1f)]
        [InlineData(1, 1.7f, 3.9f, 1.4f)]
        public void TheCameraStaysOutOfTheCarAndMovesEvenly(int side, float wide, float length, float high)
        {
            var size = new Vector3(wide, length, high);
            foreach (IntroShot shot in IntroCamera.Long.Shots.Concat(new[] { Only }))
            {
                Vector3 before = shot.PlaceAt(shot.From, side, size), step = Vector3.Zero;
                for (float t = shot.From + 0.02f; t <= shot.Until; t += 0.02f)
                {
                    Vector3 at = shot.PlaceAt(t, side, size), now = at - before;
                    Assert.True(Math.Abs(at.X) > wide / 2f + 0.35f || Math.Abs(at.Y) > length / 2f + 0.5f, $"{t}: {at}");
                    // Up to 6 m/s, with no jerks.
                    Assert.True(now.Length() < 0.12f && (step == Vector3.Zero || (now - step).Length() < 0.01f), $"{t}: {now.Length()} {(now - step).Length()}");
                    (before, step) = (at, now);
                }
            }
        }

        [Fact]
        public void TheCameraCrossesInFrontAndGoesBackAlongEitherSide()
        {
            foreach (int side in new[] { 1, -1 })
            {
                Vector3 first = Only.PlaceAt(0f, side, Car), last = Only.PlaceAt(3.5f, side, Car);
                Assert.True(first.X * side < -0.5f && first.Y > 6f);
                Assert.True(last.X * side > 1.5f && last.Y < 0.5f);
                Vector3 other = Only.PlaceAt(2f, -side, Car), same = Only.PlaceAt(2f, side, Car);
                Assert.Equal(new[] { -other.X, other.Y, other.Z }, new[] { same.X, same.Y, same.Z });
            }
        }

        [Fact]
        public void TheOtherCarClosesInAndDropsBackEvenly()
        {
            foreach (IntroCamera film in new[] { IntroCamera.Short, IntroCamera.Long })
            {
                Assert.Equal(new[] { 26f, 11f, 20f }, new[] { 0f, film.Length, film.Length + 3f }.Select(t => film.GapAt(t, 3f)));
                for (float t = 0f; t < film.Length + 3f; t += 0.02f)
                {
                    Assert.InRange(film.GapAt(t + 0.02f, 3f) - film.GapAt(t, 3f), -0.21f, 0.1f);
                }
            }
        }

        [Fact]
        public void ShotsFollowEachOther()
        {
            foreach (IntroCamera film in new[] { IntroCamera.Short, IntroCamera.Long })
            {
                Assert.Equal(0f, film.Shots[0].From);
                Assert.Equal(film.Shots.Skip(1).Select(s => s.From), film.Shots.Take(film.Shots.Count - 1).Select(s => s.Until));
                Assert.All(film.Shots, s => Assert.Same(s, film.ShotAt((s.From + s.Until) / 2f)));
                Assert.Same(film.Shots[film.Shots.Count - 1], film.ShotAt(film.Length + 1f));
            }
            Assert.Equal(new[] { 3.5f, 15.4f }, new[] { IntroCamera.Short.Length, IntroCamera.Long.Length });
        }

        [Fact]
        public void CutsNextToFadesDoNotShow()
        {
            IntroCamera film = IntroCamera.Long;
            Assert.Equal(new[] { 0, 255, 0 }, new[] { 2f, 8f, 10f }.Select(t => (int)film.ShadeAt(t).A));
            Assert.Equal(new[] { 0, 0, 255, 255, 0 }, film.Shots.Select(s => (int)film.ShadeAt(s.Until).A).Take(4).Concat(new[] { (int)film.ShadeAt(13.7f).A }));
            Assert.Equal(255, film.ShadeAt(film.Length).A);
            Assert.True(film.ShadeAt(film.Shots[2].Until).R == 255 && film.ShadeAt(film.Shots[3].Until).R == 0);
            for (float t = 0f; t < 3.5f; t += 0.1f)
            {
                Assert.Equal(0, IntroCamera.Short.ShadeAt(t).A);
            }
        }

        /// <summary>Across and down the picture, 0 to 1, of a place next to a shot's car: to its right, ahead of its middle, and over the road, m.</summary>
        static (float Across, float Down) Seen(IntroShot shot, int side, Vector3 size, float time, Vector3 place)
        {
            Vector3 at = shot.PlaceAt(time, side, size), way = Vector3.Normalize(shot.AimAt(time, side, size) - at), to = place - at;
            Vector3 right = Flatland.Right(Flatland.Flat(way)), up = Vector3.Cross(right, way);
            float deep = Vector3.Dot(to, way), tall = 2f * deep * (float)Math.Tan(shot.Fov / 2.0 * Math.PI / 180.0);
            return (0.5f + Vector3.Dot(to, right) / tall * 9f / 16f, 0.5f - Vector3.Dot(to, up) / tall);
        }

        /// <summary>The first car's front and rear wheels, 1.2 m from its middle, as measured in the video's frames. The video's camera is on its left.</summary>
        [Theory]
        [InlineData(1.8f, 1.2f, 0.3f)]
        [InlineData(1.8f, -1.2f, 0.475f)]
        [InlineData(2.3f, 1.2f, 0.083f)]
        [InlineData(2.3f, -1.2f, 0.44f)]
        [InlineData(2.97f, -1.2f, 0.383f)]
        [InlineData(3.47f, -1.2f, 0.34f)]
        public void TheFirstCarIsWhereItIsInTheVideo(float time, float wheel, float across) =>
            Assert.InRange(Seen(Only, -1, Car, time, new Vector3(-0.8f, wheel, 0f)).Across, across - 0.06f, across + 0.06f);

        /// <summary>Parts of the car in the long animation's shots, as measured in the video's frames: lights, plates, wheels, and mirrors.</summary>
        [Theory]
        [InlineData(0, 1.6f, 0.6f, -2.27f, 0.82f, 0.76f, 0.978f)]
        [InlineData(0, 2.85f, -0.6f, -2.27f, 0.82f, 0.239f, 0.615f)]
        [InlineData(0, 2.85f, 0f, -2.32f, 0.47f, 0.501f, 0.9f)]
        [InlineData(1, 3.1f, 0f, 2.34f, 0.43f, 0.878f, 0.728f)]
        [InlineData(1, 3.5f, 0f, 2.34f, 0.43f, 0.484f, 0.9f)]
        [InlineData(1, 4.1f, -0.92f, 0.6f, 0.98f, 0.875f, 0.255f)]
        [InlineData(1, 4.7f, -0.8f, -2.2f, 0.8f, 0.817f, 0.57f)]
        [InlineData(2, 5.6f, 0f, 2.34f, 0.43f, 0.608f, 0.664f)]
        [InlineData(2, 6.1f, 0.8f, 1.4f, 0.33f, 0.394f, 0.893f)]
        [InlineData(2, 6.6f, 0.92f, 0.6f, 0.98f, 0.451f, 0.648f)]
        [InlineData(2, 7f, 0.8f, -1.32f, 0.33f, 0.264f, 0.738f)]
        [InlineData(3, 11.1f, 0f, 2.34f, 0.43f, 0.624f, 0.831f)]
        [InlineData(3, 11.1f, 0.64f, 2.13f, 0.66f, 0.475f, 0.722f)]
        [InlineData(4, 13.3f, 0f, 2.34f, 0.43f, 0.597f, 0.768f)]
        [InlineData(4, 14.1f, 0f, 2.34f, 0.43f, 0.722f, 0.862f)]
        [InlineData(4, 14.7f, 0.8f, 1.4f, 0.33f, 0.301f, 0.955f)]
        public void TheRivalsCarIsWhereItIsInTheLongVideo(int shot, float time, float right, float ahead, float up, float across, float down)
        {
            IntroShot s = IntroCamera.Long.Shots[shot];
            (float x, float y) = Seen(s, s.Side, LongCar, time, new Vector3(right, ahead, up));
            Assert.True(Math.Abs(x - across) < 0.06f && Math.Abs(y - down) < 0.08f, $"{x:0.000}, {y:0.000}");
        }

        [Fact]
        public void TheLongAnimationShowsTheSamePartOfCarsOfAnySize()
        {
            var size = new Vector3(2.1f, 4.3f, 1.2f);
            foreach (IntroShot shot in IntroCamera.Long.Shots)
            {
                float time = (shot.From + shot.Until) / 2f;
                Vector3 at = shot.PlaceAt(time, 1, LongCar), aim = shot.AimAt(time, 1, LongCar), at2 = shot.PlaceAt(time, 1, size), aim2 = shot.AimAt(time, 1, size);
                foreach (Func<Vector3, float> axis in new Func<Vector3, float>[] { v => v.X, v => v.Y, v => v.Z })
                {
                    Assert.Equal(axis(at) / axis(LongCar), axis(at2) / axis(size), 3);
                    Assert.Equal(axis(aim) / axis(LongCar), axis(aim2) / axis(size), 3);
                }
            }
        }

        /// <summary>For references/hud/intro.py, which draws them next to the videos.</summary>
        [Fact]
        public void WritesTheCamerasWay()
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hud");
            Directory.CreateDirectory(folder);
            foreach ((string name, IntroCamera film, int flip, Vector3 size) in new[] { ("intro-camera", IntroCamera.Short, -1, Car), ("intro-long", IntroCamera.Long, 1, LongCar) })
            {
                File.WriteAllLines(Path.Combine(folder, name + ".csv"), Enumerable.Range(0, (int)(film.Length / 0.02f) + 1).Select(i => i * 0.02f).Select(t =>
                {
                    IntroShot shot = film.ShotAt(t);
                    Vector3 at = shot.PlaceAt(t, flip * shot.Side, size), aim = shot.AimAt(t, flip * shot.Side, size);
                    return FormattableString.Invariant($"{t:0.00},{at.X},{at.Y},{at.Z},{aim.X},{aim.Y},{aim.Z},{film.GapAt(t, 3f)},{shot.Fov}");
                }));
            }
        }
    }

    public class GearSenseTests
    {
        static readonly float[] Tops = { 20f, 32f, 45f, 58f, 72f };

        /// <summary>Has driven in some gears, up to full revs.</summary>
        static GearSense Driven(params int[] gears)
        {
            var sense = new GearSense();
            foreach (int gear in gears)
            {
                for (float revs = 0.3f; revs < 1f; revs += 0.005f)
                {
                    sense.Learn(0.02f, gear, Tops[gear - 1] * revs, revs);
                }
            }
            return sense;
        }

        static string Advice(GearSense sense, int gear, float speed) => sense.Advice(gear, Tops.Length, speed, Math.Min(1f, speed / Tops[gear - 1]));

        [Theory]
        [InlineData(2, 40f, "Shift to 3")]
        [InlineData(5, 40f, "Shift to 3")]
        [InlineData(3, 40f, null)]
        [InlineData(1, 60f, "Shift to 5")]
        [InlineData(4, 10f, "Shift to 1")]
        [InlineData(5, 71f, null)]
        public void TellsTheGearThatPullsBest(int gear, float speed, string advice) => Assert.Equal(advice, Advice(Driven(1, 2, 3, 4, 5), gear, speed));

        [Fact]
        public void WithGearsNotDrivenYetTellsOnlyTheWay()
        {
            Assert.Equal("Shift up", Advice(Driven(2), 2, 40f));
            Assert.Equal("Shift up", Advice(Driven(2, 4), 2, 40f));
            Assert.Equal("Shift up", Advice(new GearSense(), 1, 40f));
            Assert.Equal("Shift down", Advice(new GearSense(), 5, 20f));
            Assert.Null(Advice(new GearSense(), 3, 30f));
            Assert.Null(Advice(new GearSense(), 5, 72f));
        }

        [Fact]
        public void ReadingsDuringAShiftDoNotCount()
        {
            var sense = new GearSense();
            for (int i = 0; i < 200; i++)
            {
                sense.Learn(0.02f, 1 + i / 10 % 2, 30f, 0.8f);
            }
            Assert.Null(sense.Advice(1, 5, 30f, 0.8f));
        }
    }
}
