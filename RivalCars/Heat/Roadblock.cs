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
    /// Police cars parked across the whole freeway ahead of the player, one roadblock at a time, with a gap to drive through that's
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
        /// <summary>Cones and barriers aren't fixed in place anymore this close to the player, m; hitting one would stop their car.</summary>
        const float FreeRange = 120f;
        /// <summary>Traffic is removed up to this far before and past the cars, at first and once it's stopping there, m; and only this far from the player, or out of view, m.</summary>
        const float ClearBefore = 380f, ClearPast = 40f, QueueBefore = 90f, Unnoticed = 300f;
        const float Slow = 8f;
        /// <summary>Removed this far past it, out of view, or anywhere past Gone, m; and when it's this far off, m.</summary>
        const float Past = 80f, Gone = 300f, TooFar = 1400f;
        /// <summary>Beside the road it still counts as passed, m.</summary>
        const float Shoulder = 5f;
        /// <summary>Props not loaded after this are left out, ms.</summary>
        const int PropsMs = 10000;
        const string Cone = "prop_roadcone02a", Barrier = "prop_barrier_work05";
        const int Red = 1, Blue = 3;

        readonly Random random;
        readonly Action<string> log;
        readonly RoadblockTimer timer = new RoadblockTimer();
        readonly List<(Vehicle Car, Ped Officer)> cars = new List<(Vehicle, Ped)>();
        readonly HashSet<int> settled = new HashSet<int>();
        readonly Queue<(BlockPart Place, string Model)> coming = new Queue<(BlockPart, string)>();
        readonly List<Prop> props = new List<Prop>();
        BlockLayout layout;
        RoadNode node;
        Blip blip;
        bool propsMade;
        int nextTry, nextTraffic, madeAt;
        float closest;

        public Roadblock(Random random, Action<string> log)
        {
            this.random = random;
            this.log = log;
        }

        /// <summary>One is set up, or being so.</summary>
        public bool Exists => layout != null;

        /// <summary>Null with none, or once the player got past it.</summary>
        public Vector3? Place => Exists && !Passed ? node.Position : (Vector3?)null;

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
            float side = Vector3.Dot(gap, Flatland.Right(node.Direction)), off = Math.Max(layout.Left - side, side - layout.Right);
            if (!Passed && along > 0f && distance < Past && off < Shoulder)
            {
                Passed = past = true;
                Hit = cars.Any(c => c.Car.Exists() && Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, c.Car.Handle, player.Handle, true));
                log(I($"roadblock passed at {player.Speed * 3.6f:0} km/h, {side:0.0} m to the right, gap {layout.GapLeft:0.0} to {layout.GapRight:0.0}, cars hit {Hit}, {cars.Count(c => settled.Contains(c.Car.Handle))} of {cars.Count} on their wheels"));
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

        /// <summary>Finds a place, and the car whose length fits the road there best, once every model is loaded.</summary>
        void SetUp(int now, Entity player, Func<float, RoadNode?> ahead, HeatConfig config, int heat)
        {
            List<string> large = Usable(config.RoadblockCars), usual = Usable(config.Cars[heat]);
            if (ahead == null || large.Count + usual.Count == 0 || !large.Concat(usual).Select(IsLoaded).ToList().All(l => l))
            {
                return;
            }
            float from = Math.Max(Nearest, player.Speed * AheadTime);
            if (!(RoadblockPlan.Find(ahead, from, from + Span) is float at) || !(ahead(at) is RoadNode place) || place.Position.DistanceTo(player.Position) < Nearest * 0.8f
                || !(RoadblockPlan.EdgesAt(place) is (float, float) road))
            {
                return;
            }
            List<string> Mixed(List<string> names) => names.OrderBy(n => random.Next()).ToList();
            string back = Mixed(usual).Concat(large).First();
            (float, float) driven = RoadblockPlan.DrivenAt(place);
            var tries = Mixed(large).Concat(Mixed(usual)).Select(m => (Model: m, Layout: RoadblockPlan.Make(road, driven, config.RoadblockGap, random, SizeOf(m), SizeOf(back)))).Where(t => t.Layout != null).ToList();
            if (tries.Count == 0)
            {
                return;
            }
            // Large ones first.
            (string frontModel, BlockLayout made) = tries.OrderBy(t => t.Layout.Open).First();
            node = place;
            layout = made;
            foreach (string unused in large.Concat(usual).Where(m => m != frontModel && m != back))
            {
                new Model(unused).MarkAsNoLongerNeeded();
            }
            layout.Front.ForEach(c => coming.Enqueue((c, frontModel)));
            layout.Back.ForEach(c => coming.Enqueue((c, back)));
            madeAt = nextTry = nextTraffic = now;
            closest = float.MaxValue;
            Passed = false;
            RemoveTraffic(player, ClearBefore, false);
            log(I($"roadblock {at:0} m ahead at {node.Position.X:0}, {node.Position.Y:0}, {node.Position.Z:0}: {layout.Front.Count} {frontModel} and {layout.Back.Count} {back}, road {layout.Left:0.0} to {layout.Right:0.0}, {(place.Course != null ? "recorded" : "by lanes")}, open {layout.Open:0.0}, gap {layout.GapLeft:0.0} to {layout.GapRight:0.0}, player {player.Speed * 3.6f:0} km/h"));
        }

        static List<string> Usable(string[] names) => names.Where(c => new Model(c).IsInCdImage && new Model(c).IsVehicle).ToList();

        /// <summary>The car, and its officer.</summary>
        static bool IsLoaded(string car)
        {
            bool own = GameApi.Load(new Model(car)), officer = GameApi.Load(new Model(CopFleet.OfficerFor(car)));
            return own && officer;
        }

        static CarSize SizeOf(string car)
        {
            (Vector3 low, Vector3 high) = new Model(car).Dimensions;
            return new CarSize(high.Y - low.Y, high.X - low.X);
        }

        Vector3 PlaceOf(BlockPart part) => node.Position + Flatland.Right(node.Direction) * part.Side + node.Direction * part.Past;

        /// <summary>One car at a time, in place until there's map collision under it; then the cones and barriers.</summary>
        void Create(int now)
        {
            if (coming.Count == 0)
            {
                CreateProps(now);
                return;
            }
            if (now < nextTry || !IsLoaded(coming.Peek().Model))
            {
                return;
            }
            nextTry = now + CarMs;
            (BlockPart place, string model) = coming.Dequeue();
            Vehicle car = GameApi.CreateVehicle(new Model(model), PlaceOf(place) + Vector3.WorldUp * 0.5f, Roads.HeadingOf(node.Direction) + place.Turn);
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
        }

        /// <summary>All at once, when both models are loaded.</summary>
        void CreateProps(int now)
        {
            Model cone = new Model(Cone), barrier = new Model(Barrier);
            if (propsMade || now - madeAt > PropsMs || !cone.IsInCdImage || !barrier.IsInCdImage)
            {
                return;
            }
            bool loaded = GameApi.Load(cone);
            if (!GameApi.Load(barrier) || !loaded)
            {
                return;
            }
            propsMade = true;
            foreach ((BlockPart part, Model model) in layout.Cones.Select(c => (c, cone)).Concat(layout.Barriers.Select(b => (b, barrier))))
            {
                Prop prop = GameApi.CreateProp(model, PlaceOf(part), Roads.HeadingOf(node.Direction));
                if (prop != null)
                {
                    prop.IsPositionFrozen = true;
                    props.Add(prop);
                }
            }
            cone.MarkAsNoLongerNeeded();
            barrier.MarkAsNoLongerNeeded();
            log(I($"roadblock: {props.Count} cones and barriers"));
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
            foreach (Prop prop in props)
            {
                float distance = !prop.Exists() || settled.Contains(prop.Handle) ? float.MaxValue : prop.Position.DistanceTo(player.Position);
                if (distance < FreeRange || (distance < SettleRange && Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, prop.Handle)))
                {
                    settled.Add(prop.Handle);
                    prop.IsPositionFrozen = false;
                    Function.Call<bool>(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, prop.Handle);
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
            const float Beside = 2f, MostRise = 8f;
            Vector3 right = Flatland.Right(node.Direction);
            float left = layout.Left - Beside, end = layout.Right + Beside;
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
        /// <summary>The next one comes after the usual time.</summary>
        public void Remove(HeatConfig config, string why)
        {
            if (Exists)
            {
                Remove(why);
                timer.Done(config.RoadblockEvery);
            }
        }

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
            props.ForEach(p => { if (p.Exists()) { p.Delete(); } });
            props.Clear();
            propsMade = false;
            cars.Clear();
            settled.Clear();
            coming.Clear();
            ShowBlip(false, 0);
            layout = null;
            Gap = null;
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
