using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// Police cars parked across the freeway ahead of the player, one roadblock at a time, with a gap to drive through that's
    /// kept free of traffic. The cars can be pushed aside.
    /// </summary>
    sealed class Roadblock
    {
        /// <summary>Ahead of the player: at least this far, m, and by their speed, s; and up to this much farther, m.</summary>
        const float Nearest = 550f, AheadTime = 9f, Span = 500f;
        /// <summary>m/s; slower players get none.</summary>
        const float LeastSpeed = 20f;
        /// <summary>Time between roadblocks varies by this share.</summary>
        const float Vary = 0.25f;
        const int TryMs = 500, CarMs = 150, TrafficMs = 500, LongestMs = 60000, FlashMs = 400;
        /// <summary>Cars are let go to stand on their wheels once the player is this close, m, and map collision is there.</summary>
        const float SettleRange = 350f;
        /// <summary>Traffic is removed up to this far before and past the cars, at first and once it's stopping there, m; and only this far from the player, or out of view, m.</summary>
        const float ClearBefore = 380f, ClearPast = 40f, QueueBefore = 90f, Unnoticed = 300f;
        const float Slow = 8f;
        /// <summary>Removed this far past it, out of view, or anywhere past Gone, m; and when it's this far off, m.</summary>
        const float Past = 80f, Gone = 300f, TooFar = 1400f;
        /// <summary>Beside the lanes it still counts as passed, and not on the opposite ones, m.</summary>
        const float Shoulder = 8f;
        const int Red = 1, Blue = 3;

        readonly Random random;
        readonly Action<string> log;
        readonly RoadblockTimer timer = new RoadblockTimer();
        readonly List<(Vehicle Car, Ped Officer)> cars = new List<(Vehicle, Ped)>();
        readonly HashSet<int> settled = new HashSet<int>();
        readonly Queue<BlockCar> coming = new Queue<BlockCar>();
        BlockLayout layout;
        RoadNode node;
        Blip blip;
        string model;
        int nextTry, nextTraffic, madeAt;
        float closest;

        public Roadblock(Random random, Action<string> log)
        {
            this.random = random;
            this.log = log;
        }

        /// <summary>One is set up, or being so.</summary>
        public bool Exists => layout != null;

        /// <summary>The player got past it.</summary>
        public bool Passed { get; private set; }

        /// <summary>They hit one of its cars on the way.</summary>
        public bool Hit { get; private set; }

        /// <summary>For Radar Detector.</summary>
        public IEnumerable<int> Handles => cars.Where(c => c.Car.Exists()).Select(c => c.Car.Handle);

        /// <summary>The way through, with the distance to it, m; null with none ahead.</summary>
        public Fork? Gap { get; private set; }

        /// <summary>
        /// One frame. chase is one at a Heat level with roadblocks, and lost whether they just lost the player, for whom one that's
        /// there stays; seen is whether police see the player; ahead gives the nodes
        /// of the player's road, null off the freeway. True in the frame the player gets past one.
        /// </summary>
        public bool Update(int now, float dt, Entity player, bool chase, bool lost, bool seen, Func<Func<float, RoadNode?>> ahead, HeatConfig config, int heat)
        {
            bool due = timer.IsDue(dt, chase && !Exists);
            if (!Exists)
            {
                if (due && seen && player.Speed > LeastSpeed && now >= nextTry)
                {
                    nextTry = now + TryMs;
                    SetUp(now, player, ahead(), config, heat);
                }
                return false;
            }
            Create(now);
            Settle(player);
            ClearTraffic(now, player);
            ShowBlip(config.CopBlips && !Passed, now);
            Vector3 gap = player.Position - node.Position;
            float along = Vector3.Dot(gap, node.Direction), distance = gap.Length();
            closest = Math.Min(closest, distance);
            bool past = false;
            float off = Math.Abs(Vector3.Dot(gap, Flatland.Right(node.Direction))) - node.Lanes.Count * Lanes.Width / 2f;
            if (!Passed && along > 0f && distance < Past && off < Shoulder)
            {
                Passed = past = true;
                Hit = cars.Any(c => c.Car.Exists() && Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, c.Car.Handle, player.Handle, true));
                log(I($"roadblock passed at {player.Speed * 3.6f:0} km/h, {Vector3.Dot(gap, Flatland.Right(node.Direction)):0.0} m to the right, gap {layout.GapLeft:0.0} to {layout.GapRight:0.0}, cars hit {Hit}, {settled.Count} of {cars.Count} on their wheels"));
            }
            Gap = !Passed && along < 0f && coming.Count == 0 ? new Fork { Distance = distance, Side = layout.GapSide } : (Fork?)null;
            bool hidden = cars.All(c => !c.Car.Exists() || !PlayerView.Sees(c.Car.Position));
            chase |= lost;
            bool over = Passed || !chase || now - madeAt > LongestMs || distance > closest + Gone;
            if ((over && (distance > Gone || (hidden && distance > Past))) || distance > TooFar)
            {
                Remove(Passed ? "passed" : !chase ? "chase over" : I($"not reached, {closest:0} m at the closest"));
                timer.Done(config.RoadblockEvery * BackupWaves.Between(random, 1f - Vary, 1f + Vary));
            }
            return past;
        }

        void SetUp(int now, Entity player, Func<float, RoadNode?> ahead, HeatConfig config, int heat)
        {
            if (ahead == null || !(Load(config.RoadblockCars) || Load(config.Cars[heat])))
            {
                return;
            }
            float from = Math.Max(Nearest, player.Speed * AheadTime);
            if (!(RoadblockPlan.Find(ahead, from, from + Span) is float at) || !(ahead(at) is RoadNode place) || place.Position.DistanceTo(player.Position) < Nearest * 0.8f)
            {
                return;
            }
            node = place;
            (Vector3 low, Vector3 high) = new Model(model).Dimensions;
            layout = RoadblockPlan.Make(node.Lanes, config.RoadblockGap, random, high.Y - low.Y, high.X - low.X);
            layout.Cars.ForEach(coming.Enqueue);
            madeAt = nextTry = nextTraffic = now;
            closest = float.MaxValue;
            Passed = false;
            RemoveTraffic(player, ClearBefore, false);
            log(I($"roadblock {at:0} m ahead at {node.Position.X:0}, {node.Position.Y:0}, {node.Position.Z:0}: {layout.Cars.Count} {model} of {Rival.MassOf(new Model(model)):0} kg, {node.Lanes.Count} lanes, gap {layout.GapLeft:0.0} to {layout.GapRight:0.0}, player {player.Speed * 3.6f:0} km/h"));
        }

        /// <summary>Picks a car, and is true once it and its officer are loaded.</summary>
        bool Load(string[] names)
        {
            if (model == null)
            {
                List<string> usable = names.Where(c => new Model(c).IsInCdImage && new Model(c).IsVehicle).ToList();
                if (usable.Count == 0)
                {
                    return false;
                }
                model = usable[random.Next(usable.Count)];
            }
            bool car = GameApi.Load(new Model(model)), officer = GameApi.Load(new Model(CopFleet.OfficerFor(model)));
            return car && officer;
        }

        /// <summary>One car at a time, in place until there's map collision under it.</summary>
        void Create(int now)
        {
            if (coming.Count == 0 || now < nextTry || !Load(Array.Empty<string>()))
            {
                return;
            }
            nextTry = now + CarMs;
            BlockCar place = coming.Dequeue();
            Vector3 at = node.Position + Flatland.Right(node.Direction) * place.Side + node.Direction * place.Past + Vector3.WorldUp * 0.5f;
            Vehicle car = GameApi.CreateVehicle(new Model(model), at, Roads.HeadingOf(node.Direction) + place.Turn);
            Ped officer = car == null ? null : GameApi.CreateCop(car, new Model(CopFleet.OfficerFor(model)));
            if (officer == null)
            {
                car?.Delete();
                log("roadblock car not created");
                return;
            }
            GameApi.Claim(car);
            GameApi.Claim(officer);
            car.IsPositionFrozen = true;
            Function.Call(Hash.SET_ENTITY_LOAD_COLLISION_FLAG, car.Handle, true, 1);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car.Handle, true, true, false);
            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, car.Handle, true);
            GameApi.SetSiren(car, true);
            Function.Call(Hash.SET_VEHICLE_HAS_MUTED_SIRENS, car.Handle, true);
            cars.Add((car, officer));
            if (coming.Count == 0)
            {
                model = null;
            }
        }

        void Settle(Entity player)
        {
            foreach ((Vehicle car, _) in cars)
            {
                if (!settled.Contains(car.Handle) && car.Exists() && car.Position.DistanceTo(player.Position) < SettleRange
                    && Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, car.Handle))
                {
                    settled.Add(car.Handle);
                    car.IsPositionFrozen = false;
                    Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, car.Handle, 5f);
                }
            }
        }

        /// <summary>Traffic that stops at the cars would close the gap.</summary>
        void ClearTraffic(int now, Entity player)
        {
            if (!Passed && now >= nextTraffic)
            {
                nextTraffic = now + TrafficMs;
                RemoveTraffic(player, QueueBefore, true);
            }
        }

        void RemoveTraffic(Entity player, float before, bool slowOnly)
        {
            const float Beside = 4f, MostRise = 8f;
            Vector3 right = Flatland.Right(node.Direction);
            float left = node.Lanes.First - Lanes.Width / 2f - Beside, end = node.Lanes.Last + Lanes.Width / 2f + Beside;
            int removed = 0;
            foreach (Vehicle v in World.GetNearbyVehicles(node.Position - node.Direction * ((before - ClearPast) / 2f), (before + ClearPast) / 2f + 10f))
            {
                if (!v.Exists() || v == player || GameApi.IsMissionEntity(v) || (slowOnly && v.Speed > Slow))
                {
                    continue;
                }
                Vector3 gap = v.Position - node.Position;
                float side = Vector3.Dot(gap, right), along = Vector3.Dot(gap, node.Direction);
                if (side > left && side < end && along > -before && along < ClearPast && Math.Abs(gap.Z) < MostRise
                    && (v.Position.DistanceTo(player.Position) > Unnoticed || !PlayerView.Sees(v.Position)))
                {
                    v.Delete();
                    removed++;
                }
            }
            if (removed > 0)
            {
                log(I($"roadblock: {removed} of traffic removed"));
            }
        }

        /// <summary>Red and blue in turn.</summary>
        void ShowBlip(bool shown, int now)
        {
            if (!shown)
            {
                blip?.Delete();
                blip = null;
                return;
            }
            if (blip == null)
            {
                blip = GameApi.CreateBlip(node.Position);
            }
            if (blip != null)
            {
                Function.Call(Hash.SET_BLIP_COLOUR, blip.Handle, now / FlashMs % 2 == 0 ? Red : Blue);
            }
        }

        /// <summary>Deletes it.</summary>
        public void Remove(string why)
        {
            if (!Exists)
            {
                return;
            }
            foreach ((Vehicle car, Ped officer) in cars)
            {
                if (officer.Exists())
                {
                    officer.Delete();
                }
                if (car.Exists())
                {
                    car.Delete();
                }
            }
            cars.Clear();
            settled.Clear();
            coming.Clear();
            ShowBlip(false, 0);
            layout = null;
            Gap = null;
            model = null;
            log("roadblock removed: " + why);
        }

        /// <summary>For a new run, or after a reset.</summary>
        public void Reset()
        {
            Remove("cleared");
            timer.Reset();
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
