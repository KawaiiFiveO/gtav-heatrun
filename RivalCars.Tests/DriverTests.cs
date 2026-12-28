using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA.Math;
using Xunit;

namespace RivalCars.Tests
{
    public class RoadDriverTests
    {
        const float Dt = 1f / 60f;

        sealed class Vehicle
        {
            public int Id;
            public float Along, Side, Speed;
            public bool Stuck;
        }

        sealed class Drive
        {
            public float Time, Distance, Farthest, Slowest = float.MaxValue, Nearest = float.MaxValue;
            public bool Touched, Nudged;
        }

        /// <summary>Drives a straight one-way road of lanes along +Y, with walls, for a time.</summary>
        static Drive Run(Style style, CarLimits car, int lanes, float left, float right, List<Vehicle> traffic, float seconds, float pacing = 1f, float start = 50f)
        {
            var nodes = Enumerable.Range(0, 400).Select(i => new RoadNode(new Vector3(0f, i * 30f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(lanes))).ToList();
            var driver = new RoadDriver(1f, 2.4f, car, style, new HumanRoads(), 1) { Pacing = pacing };
            Vector3 position = new Vector3(0f, 100f, 0f), velocity = new Vector3(0f, start, 0f), forward = new Vector3(0f, 1f, 0f);
            var result = new Drive();
            for (int frame = 0; frame * Dt < seconds; frame++)
            {
                float now = frame * Dt;
                foreach (Vehicle v in traffic)
                {
                    v.Along += v.Speed * Dt;
                }
                if (frame % 6 == 0)
                {
                    int ahead = (int)(position.Y / 30f) + 1, from = Math.Max(0, ahead - 3);
                    driver.Plan(now, nodes.GetRange(from, 20), position, velocity,
                        traffic.Select(v => new Obstacle(v.Id, new Vector3(v.Side, v.Along, 0f), new Vector3(0f, v.Speed, 0f), 1f, 2.4f, !v.Stuck)).ToList(),
                        (p, d, l, s) => new Room(left, right));
                    foreach (Nudge n in driver.Nudges)
                    {
                        Vehicle v = traffic.First(t => t.Id == n.Id);
                        v.Side = Math.Max(left + 1f, Math.Min(right - 1f, v.Side + n.Side * 0.16f));
                        result.Nudged = true;
                    }
                }
                Motion m = driver.Step(now, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                forward = Flatland.Flat(velocity);
                result.Time = now;
                result.Distance = position.Y - 100f;
                result.Farthest = Math.Max(result.Farthest, Math.Abs(position.X));
                result.Slowest = Math.Min(result.Slowest, velocity.Length());
                foreach (Vehicle v in traffic)
                {
                    result.Touched |= Math.Abs(v.Along - position.Y) < 4.8f && Math.Abs(v.Side - position.X) < 2f;
                }
            }
            return result;
        }

        static Style Fast => new Style { CarHits = 0f, WallHits = 0f };

        /// <summary>A vehicle ahead on a straight road, m to the right of the car.</summary>
        [Theory]
        [InlineData(1, 0f, 25f, true)]
        [InlineData(1, 0.8f, 25f, true)]
        [InlineData(1, 5.5f, 25f, false)]
        [InlineData(1, 0f, 80f, false)]
        [InlineData(-1, 0f, 0f, false)]
        public void DodgesOnlyVehiclesInItsWay(int id, float beside, float speed, bool dodges)
        {
            List<RoadNode> nodes = Enumerable.Range(0, 60).Select(i => new RoadNode(new Vector3(0f, i * 25f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(3))).ToList();
            var driver = new RoadDriver(1f, 2.4f, new CarLimits(), new Style { CarHits = 0f, WallHits = 0f, Drift = 0f, Wander = 0f }, new HumanRoads(), 1);
            Vector3 position = new Vector3(0f, 100f, 0f), velocity = new Vector3(0f, 60f, 0f);
            bool dodged = false;
            Obstacle? ahead = null;
            // Settles on its line first.
            for (int frame = 0; frame < 420; frame++)
            {
                float time = frame * Dt - 3f;
                if (frame % 6 == 0)
                {
                    var traffic = new List<Obstacle>();
                    if (time >= 0f)
                    {
                        traffic.Add(ahead ?? new Obstacle(id, position + new Vector3(beside, 100f, 0f), new Vector3(0f, speed, 0f), 1f, 2.4f, false));
                        ahead = traffic[0];
                    }
                    driver.Plan(frame * Dt, nodes, position, velocity, traffic, (p, d, l, s) => new Room(-9f, 9f));
                }
                velocity = driver.Step(frame * Dt, Dt, position, velocity, Flatland.Flat(velocity), false).Velocity;
                position += velocity * Dt;
                if (ahead is Obstacle o)
                {
                    ahead = new Obstacle(o.Id, o.Position + o.Velocity * Dt, o.Velocity, o.HalfWidth, o.HalfLength, false);
                }
                Assert.False(driver.Dodging && time < 0f);
                dodged |= driver.Dodging;
            }
            Assert.Equal(dodges, dodged);
        }

        [Fact]
        public void ReachesItsCarsTopSpeedAndNoMore()
        {
            Drive d = Run(Fast, new CarLimits { Top = 70f }, 3, -10f, 10f, new List<Vehicle>(), 60f, start: 69f);
            Assert.InRange(d.Distance / d.Time, 66f, 70.5f);
        }

        [Fact]
        public void RainDoesntSlowItOnStraights()
        {
            var car = new CarLimits { Top = 70f };
            float dry = Run(Fast, car, 3, -10f, 10f, new List<Vehicle>(), 40f, start: 63f).Distance;
            float wet = Run(Fast, car, 3, -10f, 10f, new List<Vehicle>(), 40f, pacing: 0.9f, start: 63f).Distance;
            Assert.InRange(wet / dry, 0.999f, 1.001f);
        }

        /// <summary>A straight, then a curve with a radius of 250 m.</summary>
        [Fact]
        public void RainSlowsItInCurvesByItsShareAndItBrakesSooner()
        {
            const float Radius = 250f, Straight = 600f;
            RoadNode At(float s)
            {
                float a = Math.Max(0f, s - Straight) / Radius;
                var p = new Vector3(Radius * (1f - (float)Math.Cos(a)), Math.Min(s, Straight) + Radius * (float)Math.Sin(a), 0f);
                return new RoadNode(p, new Vector3((float)Math.Sin(a), (float)Math.Cos(a), 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(2));
            }
            (float Slowest, float BrakesAt) Drive(float pacing)
            {
                var nodes = Enumerable.Range(0, 60).Select(i => At(i * 20f)).ToList();
                var driver = new RoadDriver(1f, 2.4f, new CarLimits { Grip = 14f }, Fast, new HumanRoads(), 1) { Pacing = pacing, Cap = 80f };
                Vector3 position = new Vector3(0f, 100f, 0f), velocity = new Vector3(0f, 80f, 0f), forward = velocity.Normalized;
                float slowest = float.MaxValue, brakes = float.MaxValue;
                for (int frame = 0; frame * Dt < 12f; frame++)
                {
                    if (frame % 6 == 0)
                    {
                        driver.Plan(frame * Dt, nodes, position, velocity, new List<Obstacle>(), (p, d, l, s) => new Room(-6f, 6f));
                    }
                    Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                    velocity = m.Velocity;
                    position += velocity * Dt;
                    forward = Flatland.Flat(velocity);
                    slowest = Math.Min(slowest, velocity.Length());
                    brakes = velocity.Length() < 78f ? Math.Min(brakes, position.Y) : brakes;
                }
                return (slowest, brakes);
            }
            (float Slowest, float BrakesAt) dry = Drive(1f), wet = Drive(0.9f);
            Assert.True(dry.Slowest < 70f, $"{dry.Slowest} m/s");
            Assert.InRange(wet.Slowest / dry.Slowest, 0.87f, 0.93f);
            Assert.True(wet.BrakesAt < dry.BrakesAt - 5f, $"{wet.BrakesAt} m, dry {dry.BrakesAt} m");
        }

        [Fact]
        public void PassesSlowTrafficWithNoContactAndKeepsItsSpeed()
        {
            var traffic = Enumerable.Range(1, 12).Select(i => new Vehicle { Id = i, Along = 150f + i * 110f, Side = (i % 3 - 1) * Lanes.Width, Speed = 25f }).ToList();
            Drive d = Run(Fast, new CarLimits(), 3, -10f, 10f, traffic, 25f);
            Assert.False(d.Touched);
            Assert.True(d.Slowest > 45f, $"slowed to {d.Slowest}");
        }

        [Fact]
        public void NudgesCarsAsideWhereThereIsNoGap()
        {
            var traffic = new List<Vehicle> { new Vehicle { Id = 1, Along = 320f, Speed = 22f } };
            Drive d = Run(Fast, new CarLimits(), 1, -3.4f, 3.4f, traffic, 10f);
            Assert.True(d.Nudged);
            Assert.True(d.Distance > 350f, $"only {d.Distance} m");
        }

        [Fact]
        public void SlowsBehindAStuckVehicleWhereThereIsNoGap()
        {
            var traffic = new List<Vehicle> { new Vehicle { Id = 1, Along = 320f, Speed = 22f, Stuck = true } };
            Drive d = Run(Fast, new CarLimits(), 1, -3.4f, 3.4f, traffic, 20f);
            Assert.False(d.Nudged || d.Touched);
            Assert.InRange(d.Slowest, 20f, 24f);
        }

        [Fact]
        public void PassesAStuckVehicleWhereThereIsAGap()
        {
            var traffic = new List<Vehicle> { new Vehicle { Id = 1, Along = 320f, Speed = 22f, Stuck = true } };
            Drive d = Run(Fast, new CarLimits(), 3, -10f, 10f, traffic, 10f);
            Assert.False(d.Nudged || d.Touched);
            Assert.True(d.Slowest > 45f, $"slowed to {d.Slowest}");
        }

        [Fact]
        public void StaysBetweenTheWalls()
        {
            var traffic = Enumerable.Range(1, 8).Select(i => new Vehicle { Id = i, Along = 200f + i * 90f, Side = i % 2 == 0 ? -1.5f : 1.5f, Speed = 24f }).ToList();
            Drive d = Run(Fast, new CarLimits(), 2, -5f, 5f, traffic, 20f);
            Assert.True(d.Farthest <= 4.05f, $"{d.Farthest} m from the middle");
        }

        [Fact]
        public void NeverStopsForAWallAcrossTheRoad()
        {
            // Wrong road data: no room at all.
            Drive d = Run(Fast, new CarLimits(), 2, 3f, 3.5f, new List<Vehicle>(), 20f);
            Assert.True(d.Slowest >= 8f, $"slowed to {d.Slowest}");
        }
    }

    public class ChallengeTests
    {
        readonly Xunit.Abstractions.ITestOutputHelper output;

        public ChallengeTests(Xunit.Abstractions.ITestOutputHelper output)
        {
            this.output = output;
        }

        const float Dt = 1f / 60f, Kmh = 1f / 3.6f;
        static readonly int InFrontSeed = Enumerable.Range(0, 99).First(s => new Random(s).Next(2) == 0);

        sealed class Meet
        {
            public Challenge Challenge;
            public float Nearest = float.MaxValue, HoldStart = -1f, HoldTime, LeadLow = float.MaxValue, LeadHigh = float.MinValue, SideMost, Lead, RivalSpeed;
        }

        /// <summary>A rival from 140 m behind on a straight 3-lane road, with the driver itself; the player keeps to their lane. front is its way, null for either.</summary>
        static Meet Run(bool? front, Func<float, float> playerKmh, float playerSide = 5f, float seconds = 45f, Func<float, bool> open = null, int seed = 1, float fastestKmh = 280f)
        {
            var nodes = Enumerable.Range(0, 600).Select(i => new RoadNode(new Vector3(0f, i * 30f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(3))).ToList();
            var car = new CarLimits();
            var style = new Style { CarHits = 0f, WallHits = 0f };
            var driver = new RoadDriver(1f, 2.4f, car, style, new HumanRoads(), 1);
            var result = new Meet { Challenge = new Challenge(new Random(front == true ? InFrontSeed : seed), fastestKmh * Kmh) };
            float player = 240f, time = 0f;
            Vector3 position = new Vector3(0f, 100f, 0f), velocity = new Vector3(0f, car.Top * style.Pace * 0.9f, 0f), forward = new Vector3(0f, 1f, 0f);
            for (int frame = 0; time < seconds; frame++)
            {
                time = frame * Dt;
                float playerSpeed = playerKmh(time) * Kmh;
                player += playerSpeed * Dt;
                float lead = position.Y - player, side = position.X - playerSide;
                result.Challenge.Update(Dt, new Meeting
                {
                    Lead = lead,
                    Side = side,
                    PlayerSpeed = playerSpeed,
                    Cruise = car.Top * style.Pace,
                    Open = open?.Invoke(time) ?? true,
                    RoomInFront = front != false,
                });
                driver.Cap = result.Challenge.Cap;
                driver.InLineWith = result.Challenge.LineUp ? new Vector3(playerSide, player, 0f) : (Vector3?)null;
                if (frame % 6 == 0)
                {
                    int from = Math.Max(0, (int)(position.Y / 30f) - 2);
                    var traffic = new List<Obstacle> { new Obstacle(1, new Vector3(playerSide, player, 0f), new Vector3(0f, playerSpeed, 0f), 1f, 2.4f, false) };
                    driver.Plan(time, nodes.GetRange(from, 20), position, velocity, traffic, (p, d, l, s) => new Room(-10f, 10f));
                }
                Motion m = driver.Step(time, Dt, position, velocity, forward, false);
                velocity = m.Velocity;
                position += velocity * Dt;
                forward = Flatland.Flat(velocity);
                if (Math.Abs(side) < 2f)
                {
                    result.Nearest = Math.Min(result.Nearest, Math.Abs(lead));
                }
                if (result.Challenge.Stage == ChallengeStage.Holding)
                {
                    result.HoldStart = result.HoldStart < 0f ? time : result.HoldStart;
                    result.HoldTime += Dt;
                    result.LeadLow = Math.Min(result.LeadLow, lead);
                    result.LeadHigh = Math.Max(result.LeadHigh, lead);
                    result.SideMost = Math.Max(result.SideMost, Math.Abs(side));
                }
            }
            result.Lead = position.Y - player;
            result.RivalSpeed = velocity.Length() / Kmh;
            return result;
        }

        [Theory]
        [InlineData(true, 100f, 5f)]
        [InlineData(true, 100f, -5f)]
        [InlineData(true, 150f, 0f)]
        [InlineData(false, 100f, 5f)]
        [InlineData(false, 100f, -5f)]
        [InlineData(false, 150f, 0f)]
        public void MatchesThePlayerThenDrivesOff(bool front, float kmh, float side)
        {
            Meet m = Run(front, t => kmh, side);
            string state = $"{m.Challenge.Result}, hold from {m.HoldStart:0.0} s for {m.HoldTime:0.0} s, lead {m.LeadLow:0} to {m.LeadHigh:0} m, side {m.SideMost:0.0} m, nearest {m.Nearest:0.0} m, then {m.Lead:0} m at {m.RivalSpeed:0} km/h";
            output.WriteLine(state);
            Assert.True(m.Challenge.Result == "drives off", state);
            Assert.True(m.HoldStart < 14f && m.HoldTime > 2.9f && m.HoldTime < 5.1f, state);
            Assert.True(front ? m.LeadLow > 8f && m.LeadHigh < 32f : m.LeadLow > -27f && m.LeadHigh < -7f, state);
            Assert.True(m.Nearest > 7f, state);
            Assert.True(m.Lead > 150f && m.RivalSpeed > kmh + 40f, state);
        }

        /// <summary>Speeding up, braking, stopping, or weaving at any time changes nothing.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GoesOnWhateverThePlayerDoes(bool front)
        {
            float start = Run(front, t => 100f).HoldStart;
            Func<float, float>[] players =
            {
                t => Math.Min(170f, 100f + t * 10f),
                t => t < start + 0.5f ? 100f : Math.Min(250f, 100f + (t - start) * 25f),
                t => t < start + 0.5f ? 100f : Math.Max(0f, 100f - (t - start) * 40f),
                t => t < 5f ? 100f : 45f,
                t => 110f + 25f * (float)Math.Sin(t),
            };
            for (int i = 0; i < players.Length; i++)
            {
                Meet m = Run(front, players[i], fastestKmh: 140f);
                string state = $"player {i}: {m.Challenge.Result}, hold from {m.HoldStart:0.0} s for {m.HoldTime:0.0} s, then {m.Lead:0} m at {m.RivalSpeed:0} km/h";
                output.WriteLine(state);
                Assert.True(m.Challenge.Result == "drives off" && m.HoldTime > 2.9f && m.HoldTime < 5.1f && m.RivalSpeed > 190f, state);
            }
        }

        /// <summary>Traffic keeps it from its place: close to the player for a while will do.</summary>
        [Fact]
        public void StaysCloseWhereItCantGetToItsPlace()
        {
            var challenge = new Challenge(new Random(1), 60f);
            var met = new Meeting { Lead = -30f, Side = 8f, PlayerSpeed = 40f, Cruise = 80f, Open = true };
            float time = 0f;
            for (; challenge.Stage != ChallengeStage.Holding && time < 10f; time += Dt)
            {
                challenge.Update(Dt, met);
            }
            Assert.InRange(time, 3.5f, 4.5f);
        }

        [Fact]
        public void EndsWhenThePlayerLeavesTheHighwayOrTheRivalIsLeftBehind()
        {
            Assert.Equal("left the highway", Run(false, t => 100f, open: t => t < 3f).Challenge.Result);
            Assert.Equal("didn't reach the player", Run(false, t => t < 2f ? 100f : 340f, seconds: 25f).Challenge.Result);
        }

        [Fact]
        public void SaysWhyItDidntStart()
        {
            Meet passing = Run(true, t => 150f, fastestKmh: 140f);
            Assert.Equal("passed: player fast", passing.Challenge.Result);
            Assert.True(passing.HoldStart < 0f && passing.RivalSpeed > 190f, $"{passing.RivalSpeed:0} km/h");
            Assert.Equal("passed: player slow", Run(true, t => 50f).Challenge.Result);
            Assert.Equal("passed: not on a highway the same way", Run(true, t => 100f, open: t => false).Challenge.Result);
            Assert.Equal(ChallengeStage.Waiting, Run(true, t => 400f, seconds: 5f).Challenge.Stage);
        }

        [Fact]
        public void PicksEitherWayWithRoomInFront()
        {
            Assert.Equal(2, Enumerable.Range(0, 12).Select(seed => Run(null, t => 100f, seconds: 3f, seed: seed).Challenge.Way).Distinct().Count());
        }
    }

    public class SightingsTests
    {
        [Fact]
        public void TellsVehiclesPutCloseAheadFromThoseThatComeFromAfar()
        {
            var sightings = new Sightings();
            sightings.Begin(0);
            // The first look can't tell.
            Assert.False(sightings.Sudden(1, 40f, 0f, 50f));
            sightings.Begin(100);
            Assert.False(sightings.Sudden(1, 35f, 0f, 50f));
            Assert.False(sightings.Sudden(2, 370f, 0f, 120f));
            Assert.True(sightings.Sudden(3, 60f, 2f, 50f));
            Assert.False(sightings.Sudden(3, 55f, 2f, 50f));
            Assert.False(sightings.Sudden(4, 60f, 30f, 50f));
            Assert.False(sightings.Sudden(5, -20f, 0f, 50f));
            Assert.False(sightings.Sudden(6, 60f, 0f, -5f));
            Assert.Equal("first seen 0.5 s before, 60 m ahead", sightings.Of(3, 600));
            Assert.Equal("not seen before", sightings.Of(9, 600));
            // After a break, all are new.
            sightings.Begin(9000);
            Assert.False(sightings.Sudden(7, 60f, 0f, 50f));
            Assert.Equal("not seen before", sightings.Of(3, 9000));
        }
    }

    public class BumpTests
    {
        /// <summary>Where rivals crashed, and their way, deg: the car is up before its nose gets there, and stays up for the next few meters.</summary>
        [Theory]
        [InlineData(190f, 6548.6f, 31f, -114f)]
        [InlineData(188f, 6545f, 31f, -114f)]
        [InlineData(-61f, -2560f, 35f, -57f)]
        [InlineData(-63f, -2562f, 35f, -57f)]
        public void TheCarIsUpWhereRivalsCrashed(float x, float y, float z, float heading)
        {
            double h = heading * Math.PI / 180.0;
            Vector3 at = new Vector3(x, y, z), way = new Vector3((float)Math.Sin(h), (float)Math.Cos(h), 0f);
            float risen = 0f;
            for (float d = -40f; d < -2.4f; d += 0.1f)
            {
                risen += (Bumps.Lift(at + way * d, way) ?? 0f) * 0.1f;
            }
            Assert.InRange(risen, 0.28f, 0.32f);
            for (float d = -2.4f; d < 3f; d += 0.5f)
            {
                Assert.Equal(0f, Bumps.Lift(at + way * d, way));
            }
            Assert.Null(Bumps.Lift(at + way * 25f, way));
            Assert.Null(Bumps.Lift(at - way * 5f + Vector3.WorldUp * 8f, way));
        }

        /// <summary>Slowing for a wall with no way around isn't told as a vehicle, whose handle would be looked up: the game crashes for a number below zero.</summary>
        [Fact]
        public void TellsWallsFromVehicles()
        {
            var nodes = Enumerable.Range(0, 60).Select(i => new RoadNode(new Vector3(0f, i * 20f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(2))).ToList();
            var driver = new RoadDriver(1f, 2.4f, new CarLimits(), new Style { CarHits = 0f, WallHits = 0f }, new HumanRoads(), 1);
            var walls = Enumerable.Range(-8, 17).Select(i => new Obstacle(-20 + i, new Vector3(i, 200f, 0f), Vector3.Zero, 0.5f, 1f, false)).ToList();
            driver.Plan(0.0, nodes, new Vector3(0f, 130f, 0f), new Vector3(0f, 40f, 0f), walls, (p, d, l, s) => new Room(-6f, 6f));
            Assert.StartsWith("wall 70 m ahead", driver.LimitedBy, StringComparison.Ordinal);
        }

        /// <summary>At 290 km/h, a rival passes beside a fixed thing on its line, seen 90 m before, without slowing.</summary>
        [Fact]
        public void SteersAroundFixedThings()
        {
            const float Dt = 1f / 60f;
            var nodes = Enumerable.Range(0, 60).Select(i => new RoadNode(new Vector3(0f, i * 20f, 0f), new Vector3(0f, 1f, 0f), RoadNode.HighwayFlag).With(Lanes.OneWay(2))).ToList();
            foreach (float side in new[] { -2f, 0f, 1f })
            {
                // A style that misjudges every vehicle.
                var driver = new RoadDriver(1f, 2.4f, new CarLimits(), new Style { CarHits = 20f, WallHits = 0f }, new HumanRoads(), 1) { Cap = 80f };
                Vector3 position = new Vector3(side, 100f, 0f), velocity = new Vector3(0f, 80f, 0f), forward = new Vector3(0f, 1f, 0f);
                for (int frame = 0; position.Y < 600f; frame++)
                {
                    if (frame % 6 == 0)
                    {
                        var things = new List<Obstacle>();
                        if (position.Y > 310f)
                        {
                            things.Add(new Obstacle(-1, new Vector3(side, 400f, 0f), Vector3.Zero, 0.5f, 1f, false));
                        }
                        driver.Plan(frame * Dt, nodes, position, velocity, things, (p, d, l, s) => new Room(-9f, 6f));
                    }
                    Motion m = driver.Step(frame * Dt, Dt, position, velocity, forward, false);
                    velocity = m.Velocity;
                    position += velocity * Dt;
                    forward = Flatland.Flat(velocity);
                    Assert.False(Math.Abs(position.X - side) < 1.5f && Math.Abs(position.Y - 400f) < 3.4f, $"hit at {position}");
                    Assert.True(velocity.Y > 70f, $"{velocity.Y * 3.6f:0} km/h at {position}");
                }
            }
        }
    }

    public class RoomFinderTests
    {
        /// <summary>Two lanes, from -5.4 to 5.4 m, or on a two-way road, from 0 to 10.8 m.</summary>
        [Theory]
        [InlineData(false, -7.2f, 6.5f, false)]
        [InlineData(false, -5f, 5f, false)]
        [InlineData(false, -7.2f, -1.5f, true)]
        [InlineData(false, -4f, 7.2f, true)]
        [InlineData(true, -8f, 11f, false)]
        [InlineData(true, 2f, 11f, true)]
        public void FindsRoomsThatCutIntoTheLanes(bool twoWay, float left, float right, bool cuts)
        {
            Lanes lanes = twoWay ? Lanes.Two(2, 0f) : Lanes.OneWay(2);
            Assert.Equal(cuts, RoomFinder.Cuts(new Room(left, right), RoomFinder.Paved(lanes)));
        }

        /// <summary>Ends from the log, on two lanes, from the middle of the left one at -2.7 m.</summary>
        [Theory]
        [InlineData(RoomEnd.Open, 4.5f, RoomEnd.Wall, 9.1f, false)]
        [InlineData(RoomEnd.Wall, 3.8f, RoomEnd.Wall, 9.2f, false)]
        [InlineData(RoomEnd.Step, 1.3f, RoomEnd.Wall, 9.2f, false)]
        [InlineData(RoomEnd.Open, 4.5f, RoomEnd.Wall, 1.9f, false)]
        [InlineData(RoomEnd.NoGround, 3.5f, RoomEnd.Open, 9.9f, false)]
        [InlineData(RoomEnd.Open, 4.5f, RoomEnd.NoGround, 8.7f, false)]
        [InlineData(RoomEnd.Open, 4.5f, RoomEnd.NoGround, 1.3f, true)]
        [InlineData(RoomEnd.NoGround, 3.5f, RoomEnd.NoGround, 3.8f, true)]
        [InlineData(RoomEnd.NoGround, 1.3f, RoomEnd.NoGround, 8.7f, true)]
        public void FindsHolesInTheLanes(string left, float toLeft, string right, float toRight, bool hole)
        {
            Assert.Equal(hole, RoomFinder.HasHole(new RoomEnd { What = left, Distance = toLeft }, new RoomEnd { What = right, Distance = toRight }, Lanes.OneWay(2)));
        }

        /// <summary>A rival nearing a place first measured 236 m away, planning each 5 m.</summary>
        [Theory]
        [InlineData(true, 6, 30f)]
        [InlineData(false, 1, 60f)]
        public void MeasuresAgainWhenCloser(bool cuts, int times, float last)
        {
            float from = 236f;
            int count = 0;
            for (float distance = from; distance > -10f; distance -= 5f)
            {
                if (RoomFinder.IsDue(cuts, from, distance))
                {
                    from = distance;
                    count++;
                }
            }
            Assert.Equal(times, count);
            Assert.InRange(from, last * 0.6f, last);
        }
    }

    public class CarLimitsTests
    {
        /// <summary>Handling's top speed, km/h; the game's estimate, km/h; and real top speed, from laps and published tests, km/h.</summary>
        [Theory]
        [InlineData(253f, 291.3f, 325f)]
        [InlineData(240f, 250f, 319f)]
        [InlineData(240f, 239.8f, 291f)]
        [InlineData(255f, 264.1f, 329f)]
        [InlineData(240f, 246.8f, 305f)]
        [InlineData(148f, 134.3f, 163f)]
        [InlineData(176.5f, 186.9f, 214.8f)]
        [InlineData(158f, 190.1f, 202f)]
        [InlineData(155f, 175.4f, 218.9f)]
        public void TopSpeedIsCloseToTheRealOne(float flat, float estimate, float real)
        {
            float top = CarLimits.FromHandling(0.33f, flat / 3.6f, 0.8f, 2.05f, estimate / 3.6f).Top * 3.6f;
            Assert.InRange(top / real, 0.9f, 1.1f);
        }

        [Fact]
        public void BrakesHoldNoMoreThanTheTires()
        {
            CarLimits weak = CarLimits.FromHandling(0.3f, 60f, 0.15f, 2f, 65f), strong = CarLimits.FromHandling(0.3f, 60f, 1.2f, 2f, 65f);
            Assert.True(weak.Brake < strong.Brake);
            Assert.True(strong.Brake < strong.Grip);
        }

        [Fact]
        public void ScaledCarBrakesOverTheSameDistance()
        {
            var car = new CarLimits();
            CarLimits slow = car.Scaled(0.8f);
            Assert.Equal(car.Top * car.Top / car.Brake, slow.Top * slow.Top / slow.Brake, 1);
            Assert.Equal(car.Top * 0.8f, slow.Top, 2);
        }

        [Fact]
        public void AccelerationEndsAtTopSpeed()
        {
            var car = new CarLimits { Top = 80f, Accel = 9f };
            Assert.Equal(9f, car.AccelAt(0f));
            Assert.Equal(4.5f, car.AccelAt(40f), 3);
            Assert.Equal(0f, car.AccelAt(90f));
        }
    }

    public class RacingLineTests
    {
        [Fact]
        public void GoesWideThenInsideThenWide()
        {
            // Straight, a quarter turn to the left of 200 m radius, and straight.
            var nodes = new List<Vector3>();
            for (float s = 0f; s <= 300f; s += 20f)
            {
                nodes.Add(new Vector3(0f, s - 300f, 0f));
            }
            for (float a = 0.1f; a < Math.PI / 2; a += 0.1f)
            {
                nodes.Add(new Vector3(-200f + 200f * (float)Math.Cos(a), 200f * (float)Math.Sin(a), 0f));
            }
            for (float s = 10f; s <= 300f; s += 20f)
            {
                nodes.Add(new Vector3(-200f - s, 200f, 0f));
            }
            var road = new Line(nodes);
            float[] low = Enumerable.Repeat(-5f, road.Points.Length).ToArray(), high = Enumerable.Repeat(5f, road.Points.Length).ToArray();
            float[] side = RacingLine.Solve(road, low, high);
            int middle = road.Locate(new Vector3(-200f + 141f, 141f, 0f)).Index;
            Assert.True(side[middle] < -4f, $"middle {side[middle]}");
            Assert.True(side[middle - 38] > 1f, $"before {side[middle - 38]}");
            Assert.True(side[middle + 38] > 1f, $"after {side[middle + 38]}");
            // The tightest part of a long curve stays as tight; bending is spread out around it.
            Assert.True(RacingLine.Bends(road, side).Sum(b => b * b) < road.Curvature.Sum(b => b * b));
        }
    }

    public class HumanRoadsTests
    {
        static HumanRoads Shipped() => HumanRoads.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "roads.csv"));

        [Fact]
        public void ShippedRoadsLoadInAnyCulture()
        {
            Culture.Run("pt-BR", () =>
            {
                IReadOnlyList<Course> courses = Shipped().Courses;
                Assert.Equal(2, courses.Count);
                foreach (Course c in courses)
                {
                    Assert.True(c.Closed);
                    Assert.InRange(c.Count * c.Step, 20000f, 22000f);
                    Assert.Contains("computed", c.Names);
                    for (int i = 0; i < c.Count; i++)
                    {
                        Assert.True(c.Right[i] - c.Left[i] > 2f, $"place {i} is {c.Right[i] - c.Left[i]} m wide");
                    }
                }
            });
        }

        [Fact]
        public void ShippedLinesLeaveRoomForACar()
        {
            foreach (Course c in Shipped().Courses)
            {
                for (int l = 0; l < c.Lines; l++)
                {
                    for (int i = 0; i < c.Count; i++)
                    {
                        // On a two-way road, the left edge is the middle of the road.
                        Assert.True(c.Right[i] - c.Side[l][i] > 1.2f && (c.TwoWay[i] || c.Side[l][i] - c.Left[i] > 1.2f),
                            $"{c.Names[l]} at place {i}, {c.Points[i]}: {c.Side[l][i]} m between {c.Left[i]} and {c.Right[i]}");
                    }
                }
            }
        }

        [Fact]
        public void FindsPlacesOnlyInTheDirectionDriven()
        {
            HumanRoads roads = Shipped();
            Course c = roads.Courses[0];
            Assert.Same(c, roads.Find(c.Points[500], c.Ways[500], out int place));
            Assert.InRange(place, 499, 501);
            Assert.Null(roads.Find(c.Points[500], -c.Ways[500], out _));
            Assert.Null(roads.Find(c.Points[500] + new Vector3(0f, 0f, 30f), c.Ways[500], out _));
        }

        [Fact]
        public void EachRivalHasItsOwnMixAndKeepsIt()
        {
            Course c = Shipped().Courses[0];
            bool differs = false;
            var used = new HashSet<int>();
            for (int i = 0; i < c.Count; i += 20)
            {
                float[] first = new LineMix(1).Shares(c, i), again = new LineMix(1).Shares(c, i), other = new LineMix(2).Shares(c, i);
                Assert.Equal(1f, first.Sum(), 3);
                Assert.Equal(first, again);
                differs |= !first.SequenceEqual(other);
            }
            for (int seed = 0; seed < 40; seed++)
            {
                float[] shares = new LineMix(seed).Shares(c, 10);
                used.UnionWith(Enumerable.Range(0, shares.Length).Where(l => shares[l] > 0.99f));
            }
            Assert.True(differs);
            Assert.Equal(c.Lines, used.Count);
        }

        [Fact]
        public void MixChangesSmoothly()
        {
            Course c = Shipped().Courses[0];
            var mix = new LineMix(3);
            for (int i = 0; i < c.Count; i++)
            {
                float[] a = mix.Shares(c, i), b = mix.Shares(c, c.Wrap(i + 1));
                Assert.True(a.Zip(b, (x, y) => Math.Abs(x - y)).Max() < 0.03f, $"jumps at place {i}");
            }
        }
    }
}
