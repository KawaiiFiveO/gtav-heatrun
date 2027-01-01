using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Speed traps at the spots: which are active, by placement; their parked cars, spawned within SpawnDistance and
    /// removed beyond RemoveDistance; their beams, set once the area's road nodes load; instant-on bursts; and laser
    /// guns' shots. A spot switches on or off only beyond RemoveDistance. Once its officer leaves, a trap is off until
    /// the spot activates again.
    /// </summary>
    sealed class Traps
    {
        const float SpawnDistance = 400f, RemoveDistance = 500f;
        /// <summary>A trap's car this far from its spot has left, m.</summary>
        const float LeaveDistance = 10f;
        const int PlacementMs = 1000, BurstCheckMs = 1000, BurstMs = 1500;
        /// <summary>Instant-on and laser: a vehicle within this angle of a beam, deg, makes the officer transmit.</summary>
        const float BurstAngle = 30f;
        const int MaxAims = 4;
        /// <summary>Farther road nodes are a wrong match, m; nodes requested around a spot, m each way, and the wait for them, ms.</summary>
        const float MaxNodeDistance = 50f, NodeArea = 100f;
        const int NodeWaitMs = 3000;
        /// <summary>Road nodes checked to tell if a spot is on a median.</summary>
        const int MedianNodes = 20;
        /// <summary>A beam within this of the road, deg, is aimed along it.</summary>
        const float MaxAim = 45f;
        /// <summary>Spots north of this, m, are in Blaine County, with sheriff's cars.</summary>
        const float CountyLine = 1500f;
        static readonly string[] CityCars = { "police", "police2", "police3" }, CountyCars = { "sheriff", "sheriff2" };
        const string CityCop = "s_m_y_cop_01", CountyCop = "s_m_y_sheriff_01";
        /// <summary>Debug drawing: traps this close, m, and each beam's arrow and arrowhead length, m.</summary>
        const float DrawDistance = 600f, ArrowLength = 30f, ArrowHead = 4f;
        /// <summary>Spots closer than this are the same, m; the spot file rounds to 0.01 m.</summary>
        public const float SameSpot = 0.1f;

        sealed class Trap
        {
            public Spot Spot;
            public int Index;
            public Source Source;
            public bool Active, Desired, Adversarial, InstantOn, Receding, TwoAntennas, NoRoom;
            /// <summary>Its models are requested, with no car yet.</summary>
            public bool Loading;
            /// <summary>Removed from the spot file since load; its blip is hidden.</summary>
            public bool Unmarked;
            /// <summary>Officer left: clocked a car, drove off, or the car is gone.</summary>
            public bool Left;
            public Ped Cop;
            public Blip Blip;
            public int BurstUntil, NextBurst, NextBurstCheck, ResolveStart = -1;
            public LaserGun Gun = new LaserGun();
            /// <summary>Handles of vehicles a burst or laser shot was aimed at since activation.</summary>
            public readonly HashSet<int> Aimed = new HashSet<int>();
        }

        readonly List<Trap> traps = new List<Trap>();
        readonly Adversary adversary = new Adversary();
        readonly Random random = new Random();
        int nextPlacement;

        /// <summary>Debug, with Log: a CSV line for each spot, with how its beams were chosen; filled as they're set. The script clears it.</summary>
        public readonly List<string> SpotReport = new List<string>();
        /// <summary>Debug, with Log: a CSV line for each activation, spawn, and removal, with the reason and distance. The script clears it.</summary>
        public readonly List<string> Events = new List<string>();
        int now;
        bool logging;

        public Traps(List<Spot> spots, Func<int> nextId)
        {
            for (int i = 0; i < spots.Count; i++)
            {
                traps.Add(new Trap
                {
                    Spot = spots[i],
                    Index = i,
                    Source = new Source
                    {
                        Id = nextId(),
                        Kind = SourceKind.Trap,
                        Band = Band.Ka,
                        Position = spots[i].Position + Vector3.WorldUp * Sources.RadarHeight,
                        Beams = null,
                        Sight = new Sight(random.Next(Sources.ScanMs)),
                    },
                });
            }
        }

        /// <summary>Adversarial placement's chance now, 0 to 1; 0 with other placement.</summary>
        public float AdversaryChance(Config config) =>
            config.Placement == Placement.Adversarial ? Adversary.Chance(adversary.SinceEncounter, config.AdversarialTime) : 0f;

        /// <summary>
        /// Active traps with their officer, transmitting now: all of them, aside from instant-on traps between bursts.
        /// Laser traps are picked up only by their beam.
        /// </summary>
        public IEnumerable<Source> Transmitting(int now, Config config) =>
            traps.Where(t => t.Active && !t.Left && (!t.InstantOn || config.DebugSpotsTransmit || now < t.BurstUntil)).Select(t => t.Source);

        /// <summary>Active traps with their car parked, which can clock.</summary>
        public IEnumerable<Source> Units() =>
            traps.Where(t => t.Active && !t.Left && t.Source.Vehicle != null && t.Source.Vehicle.Exists()).Select(t => t.Source);

        /// <summary>The officer leaves a trap to chase another vehicle, and the car isn't the trap's anymore. Returns the officer; null for no trap.</summary>
        public Ped HandOver(Source source)
        {
            Trap t = traps.FirstOrDefault(trap => trap.Source == source);
            if (t == null)
            {
                return null;
            }
            Ped cop = t.Cop;
            Leave(t, -1f);
            source.Vehicle = null;
            t.Cop = null;
            return cop;
        }

        /// <summary>The officer at a trap.</summary>
        public Ped CopOf(Source source) => traps.FirstOrDefault(t => t.Source == source)?.Cop;

        /// <summary>encounter: a trap or moving radar reached 3 segments; travel is the player's direction of travel.</summary>
        public void Update(int now, float dt, Vector3 player, Vector3 travel, bool onHighway, bool encounter, Config config)
        {
            this.now = now;
            logging = config.DebugLog;
            if (encounter)
            {
                adversary.Encounter();
            }
            if (config.Placement == Placement.Adversarial && adversary.Update(dt, onHighway, config.AdversarialTime, random.NextDouble()))
            {
                var active = new HashSet<int>(traps.Where(t => t.Desired).Select(t => t.Index));
                int pick = Adversary.PickAhead(traps.Select(t => t.Spot).ToList(), active, player, travel, random.NextDouble());
                if (pick >= 0)
                {
                    traps[pick].Desired = traps[pick].Adversarial = true;
                }
            }
            if (now >= nextPlacement)
            {
                nextPlacement = now + PlacementMs;
                Place(player, travel, config);
            }

            foreach (Trap t in traps)
            {
                float distance = t.Spot.Position.DistanceTo(player);
                if (t.Source.Vehicle != null && !t.Source.Vehicle.Exists())
                {
                    Note(t, "car gone", distance);
                    t.Source.Vehicle = null;
                    t.Cop = null;
                    Leave(t, distance);
                }
                else if (t.Source.Vehicle != null && (t.Source.Clocked || t.Source.Vehicle.Position.DistanceTo(t.Spot.Position) > LeaveDistance))
                {
                    Leave(t, distance);
                }
                if (t.Active != t.Desired && (distance > RemoveDistance || config.DebugSpotsTransmit))
                {
                    if (t.Desired)
                    {
                        Activate(t, config);
                        Note(t, "activate", distance);
                    }
                    else
                    {
                        Note(t, "deactivate", distance);
                        Deactivate(t, distance);
                    }
                }
                ShowBlip(t, config);
                if (!t.Active || t.Left)
                {
                    if (t.Left && t.Source.Vehicle != null && distance > RemoveDistance)
                    {
                        Despawn(t, "out of range", distance);
                    }
                    continue;
                }
                if (t.Source.Beams == null && distance <= config.TrapRange)
                {
                    ResolveBeams(t, now);
                }
                if (!config.DebugSpotsTransmit)
                {
                    if (t.Source.Vehicle == null && distance <= SpawnDistance)
                    {
                        Spawn(t, distance);
                    }
                    else if (distance > RemoveDistance)
                    {
                        Despawn(t, "out of range", distance);
                    }
                }
                if (t.Source.Band == Band.Laser && t.Source.Beams != null)
                {
                    Shoot(t, dt, player, distance, config);
                }
                if (t.InstantOn && t.Source.Beams != null && now >= t.NextBurst && now >= t.NextBurstCheck && distance <= config.TrapRange)
                {
                    Burst(t, player, distance, config);
                }
            }
        }

        /// <summary>
        /// Debug: each active trap within DrawDistance as a marker, red for approaching, orange for receding, purple for
        /// two antennas, blue for laser, grey once its officer left, and yellow until its beams are set, with an arrow along
        /// each beam, and a line to a laser's target while on it.
        /// </summary>
        public void DrawDebug(Vector3 player)
        {
            foreach (Trap t in traps)
            {
                if (!t.Active || t.Spot.Position.DistanceTo(player) > DrawDistance)
                {
                    continue;
                }
                Vector3[] beams = t.Source.Beams;
                Color color = t.Left ? Color.FromArgb(160, 140, 140, 140)
                    : beams == null ? Color.FromArgb(160, 255, 220, 0)
                    : t.Source.Band == Band.Laser ? Color.FromArgb(160, 40, 120, 255)
                    : beams.Length > 1 ? Color.FromArgb(160, 180, 60, 255)
                    : t.Source.Mode == RadarMode.Receding ? Color.FromArgb(160, 255, 140, 0)
                    : Color.FromArgb(160, 255, 40, 40);
                GameApi.DrawCylinder(t.Spot.Position - Vector3.WorldUp, 0.6f, 4f, color);
                if (beams == null)
                {
                    continue;
                }
                Vector3 from = t.Spot.Position + Vector3.WorldUp;
                Color line = Color.FromArgb(255, color.R, color.G, color.B);
                Vehicle target = t.Source.LaserTarget;
                if (t.Source.LaserOn && target != null && target.Exists())
                {
                    GameApi.DrawLine(t.Source.Position, target.Position, line);
                }
                foreach (Vector3 beam in beams)
                {
                    Vector3 tip = from + beam * ArrowLength;
                    var side = new Vector3(-beam.Y, beam.X, 0f);
                    GameApi.DrawLine(from, tip, line);
                    GameApi.DrawLine(tip, tip - beam * ArrowHead + side * ArrowHead * 0.5f, line);
                    GameApi.DrawLine(tip, tip - beam * ArrowHead - side * ArrowHead * 0.5f, line);
                }
            }
        }

        /// <summary>While the player is wanted, lets every trap's officer react, such as to join a chase.</summary>
        public void LetGoCops()
        {
            foreach (Trap t in traps)
            {
                GameApi.LetGo(t.Cop);
            }
        }

        /// <summary>
        /// Deactivates every trap, removing its car and blip, when the script stops or the mod powers off. A trap activates
        /// again once the player is RemoveDistance away, out of sight.
        /// </summary>
        public void Clear(string why)
        {
            nextPlacement = 0;
            foreach (Trap t in traps)
            {
                t.Active = t.Adversarial = false;
                Despawn(t, why, -1f);
                t.Blip?.Delete();
                t.Blip = null;
            }
        }

        void Place(Vector3 player, Vector3 travel, Config config)
        {
            if (config.DebugSpotsTransmit)
            {
                traps.ForEach(t => t.Desired = true);
                return;
            }
            if (config.Placement == Placement.None)
            {
                traps.ForEach(t => t.Desired = t.Adversarial = false);
                return;
            }
            if (config.Placement == Placement.Shifts)
            {
                GameApi.Clock(out int year, out int month, out int day, out int minute);
                HashSet<int> onDuty = ShiftSchedule.OnDuty(ShiftSchedule.DayNumber(year, month, day), minute, traps.Count, config.ShiftTraps);
                foreach (Trap t in traps)
                {
                    t.Desired = onDuty.Contains(t.Index);
                }
                return;
            }
            foreach (Trap t in traps)
            {
                if (t.Adversarial && Adversary.IsBehind(t.Spot, player, travel))
                {
                    t.Desired = t.Adversarial = false;
                }
                t.Desired &= t.Adversarial;
            }
        }

        /// <summary>
        /// Rolls once for laser, instant-on, receding, and two antennas, with no instant-on or two antennas for laser; the
        /// beams are set again when the player comes near.
        /// </summary>
        void Activate(Trap t, Config config)
        {
            t.Active = true;
            t.Source.Range = config.TrapRange;
            t.Source.ClockRange = config.TrapClockRange;
            bool laser = random.NextDouble() < config.LaserChance;
            t.Source.Band = laser ? Band.Laser : Band.Ka;
            t.InstantOn = !laser && !config.DebugSpotsTransmit && random.NextDouble() < config.InstantOnChance;
            t.Receding = random.NextDouble() < config.RecedingChance;
            t.TwoAntennas = !laser && random.NextDouble() < config.TwoAntennaChance;
            t.Gun = new LaserGun();
            t.Source.LaserTarget = null;
            t.Source.LaserOn = t.Source.LaserRead = false;
            t.Source.LaserUntil = 0;
            t.Left = false;
            t.Aimed.Clear();
            t.BurstUntil = t.NextBurst = 0;
            t.ResolveStart = -1;
            t.Source.Beams = null;
            t.Source.Clocked = false;
            t.Source.Filter.Reset();
        }

        /// <summary>The officer left the spot; the gun stops.</summary>
        void Leave(Trap t, float distance)
        {
            if (t.Left || !t.Active)
            {
                return;
            }
            t.Left = true;
            t.Gun.Stop();
            t.Source.LaserOn = t.Source.LaserRead = false;
            Note(t, "officer left", distance);
        }

        void Deactivate(Trap t, float distance)
        {
            t.Active = false;
            t.Adversarial = false;
            Despawn(t, "deactivated", distance);
        }

        /// <summary>Debug: an event for the trap: time, spot, event, distance, and its state after.</summary>
        void Note(Trap t, string what, float distance)
        {
            if (!logging)
            {
                return;
            }
            Events.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1},{2},{3:0},{4},{5},{6},{7},{8}",
                now / 1000.0, t.Index, what, distance, t.Active, t.Desired, t.Adversarial, t.Source.Clocked,
                t.Source.Vehicle != null && t.Source.Vehicle.Exists()));
        }

        /// <summary>
        /// Sets a trap's beams once its road nodes are loaded, or after NodeWaitMs: on the antenna facing oncoming traffic,
        /// from the nearest road node within MaxNodeDistance, else the front antenna; a receding unit's faces the other way.
        /// On a two-way road or a median, a two-antenna unit uses both, clocking approaching traffic both ways. With a
        /// node, each beam is aimed along the road within MaxAim.
        /// </summary>
        void ResolveBeams(Trap t, int now)
        {
            if (t.ResolveStart < 0)
            {
                t.ResolveStart = now;
            }
            Spot spot = t.Spot;
            if (!GameApi.RequestNodes(spot.Position, NodeArea) && now - t.ResolveStart < NodeWaitMs)
            {
                return;
            }
            Vector3 facing = Signal.HeadingVector(spot.Heading);
            Vector3 antenna = facing;
            bool found = GameApi.TrafficHeading(spot.Position, out float traffic, out Vector3 node)
                && node.DistanceTo(spot.Position) <= MaxNodeDistance;
            if (found)
            {
                Vector3 oncoming = -Signal.HeadingVector(traffic);
                antenna = Vector3.Dot(facing, oncoming) >= 0f ? facing : -facing;
            }
            GameApi.ClosestRoad(spot.Position, out int lanesForward, out int lanesBack, out float median, out Vector3 link);
            int flags = GameApi.NodeFlags(spot.Position);
            bool twoWay = found && Roads.TwoWay(lanesForward, lanesBack, link, Signal.HeadingVector(traffic));
            bool onMedian = !twoWay && Roads.OnMedian(spot.Position, GameApi.NearestNodes(spot.Position, MedianNodes));
            bool both = (twoWay || onMedian) && t.TwoAntennas;
            bool receding = !both && t.Receding;
            Vector3[] beams = both ? new[] { facing, -facing } : new[] { receding ? -antenna : antenna };
            float turn = 0f;
            if (found)
            {
                Vector3 road = Signal.HeadingVector(traffic);
                for (int i = 0; i < beams.Length; i++)
                {
                    Vector3 aimed = Signal.AimAlongRoad(beams[i], road, MaxAim);
                    turn = Math.Max(turn, Signal.Angle(beams[i], aimed));
                    beams[i] = aimed;
                }
            }
            t.Source.Beams = beams;
            t.Source.Mode = receding ? RadarMode.Receding : RadarMode.Approaching;
            if (!logging)
            {
                return;
            }
            SpotReport.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.0},{2:0.0},{3:0.0},{4},{5:0.0},{6:0.0},{7},{8},{9:0.0},{10},{11},{12},{13},{14},{15:0.0},{16},{17},{18},{19}",
                t.Index, spot.Position.X, spot.Position.Y, spot.Heading, found, traffic, node == Vector3.Zero ? -1f : node.DistanceTo(spot.Position),
                lanesForward, lanesBack, median, flags, twoWay, onMedian, both, both ? "both" : Vector3.Dot(antenna, facing) > 0f ? "front" : "rear",
                turn, t.Source.Mode, t.InstantOn, now - t.ResolveStart, t.Source.Band));
        }

        /// <summary>Vehicles in a beam, within clocking range, moving the way the unit clocks, and not aimed at before.</summary>
        static IEnumerable<Vehicle> Candidates(Trap t) =>
            World.GetNearbyVehicles(t.Source.Position, t.Source.ClockRange).Where(v => Clockable(t.Source, v) && !t.Aimed.Contains(v.Handle));

        static bool Clockable(Source s, Vehicle v)
        {
            if (v == s.Vehicle || !v.Exists())
            {
                return false;
            }
            Vector3 to = v.Position - s.Position;
            if (!s.Beams.Any(b => Signal.Angle(Signal.Flat(b), Signal.Flat(to)) < BurstAngle))
            {
                return false;
            }
            float closing = -Vector3.Dot(v.Velocity, to) / Math.Max(1f, to.Length());
            return Clocking.Counts(s.Mode, closing, 1f);
        }

        /// <summary>
        /// Instant-on: the officer transmits for BurstMs at a random candidate, at most each InstantOnInterval; checked
        /// each BurstCheckMs.
        /// </summary>
        void Burst(Trap t, Vector3 player, float distance, Config config)
        {
            t.NextBurstCheck = now + BurstCheckMs;
            List<Vehicle> candidates = Candidates(t).ToList();
            if (candidates.Count == 0)
            {
                return;
            }
            Vehicle target = candidates[random.Next(candidates.Count)];
            t.Aimed.Add(target.Handle);
            t.BurstUntil = now + BurstMs;
            t.NextBurst = now + (int)(config.InstantOnInterval * 1000f);
            Note(t, string.Format(CultureInfo.InvariantCulture, "burst: target {0:0} m from player", target.Position.DistanceTo(player)), distance);
        }

        /// <summary>
        /// Laser: while the player is in reach of a shot or its backscatter, the officer shoots a random candidate with no
        /// map collision in the way, when the gun is ready; checked each BurstCheckMs.
        /// </summary>
        void Shoot(Trap t, float dt, Vector3 player, float distance, Config config)
        {
            Source s = t.Source;
            LaserGun gun = t.Gun;
            if (gun.Ready(config.LaserInterval) && now >= t.NextBurstCheck && distance <= s.ClockRange + config.BackscatterRange)
            {
                t.NextBurstCheck = now + BurstCheckMs;
                Vehicle picked = PickTarget(t);
                if (picked != null)
                {
                    t.Aimed.Add(picked.Handle);
                    s.LaserTarget = picked;
                    s.LaserRead = false;
                    gun.Start();
                    Note(t, string.Format(CultureInfo.InvariantCulture, "laser shot: target {0:0} m from player", picked.Position.DistanceTo(player)), distance);
                }
            }
            Vehicle target = s.LaserTarget;
            bool live = target != null && target.Exists();
            if (gun.Shooting && !live)
            {
                gun.Stop();
                Note(t, "laser target gone", distance);
            }
            bool shooting = gun.Shooting, on = gun.On;
            gun.Update(dt, live ? target.Position - s.Position : Vector3.Zero, live ? target.Velocity : Vector3.Zero);
            s.LaserOn = gun.On;
            if (gun.Reading)
            {
                s.LaserRead = true;
                Note(t, "laser reading", distance);
            }
            else if (shooting && !gun.Shooting)
            {
                Note(t, "laser no reading", distance);
            }
            else if (on && !gun.On)
            {
                Note(t, "laser off target", distance);
            }
        }

        /// <summary>Candidates in the gun's range in the weather; tries at most MaxAims vehicles' line of sight.</summary>
        Vehicle PickTarget(Trap t)
        {
            Source s = t.Source;
            GameApi.Weather(out int weatherFrom, out int weatherTo, out float blend);
            float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, Band.Laser);
            List<Vehicle> candidates = Candidates(t)
                .Where(v => Signal.LaserMargin(s.ClockRange, v.Position.DistanceTo(s.Position), weather) >= 0f)
                .ToList();
            for (int tries = 0; tries < MaxAims && candidates.Count > 0; tries++)
            {
                int i = random.Next(candidates.Count);
                Vehicle v = candidates[i];
                if (GameApi.MapClear(s.Position, v.Position + v.UpVector * Sources.DetectorHeight))
                {
                    return v;
                }
                candidates.RemoveAt(i);
            }
            return null;
        }

        /// <summary>Requests the car's and officer's models, and spawns them on a later frame once both are loaded.</summary>
        void Spawn(Trap t, float distance)
        {
            (Model carModel, Model copModel) = ModelsOf(t);
            t.Loading = true;
            bool carLoaded = GameApi.Load(carModel), copLoaded = GameApi.Load(copModel);
            if (!carLoaded || !copLoaded)
            {
                return;
            }
            Vehicle car = GameApi.CreateVehicle(carModel, t.Spot.Position, t.Spot.Heading);
            if (car == null)
            {
                if (!t.NoRoom)
                {
                    t.NoRoom = true;
                    Note(t, "no room for car", distance);
                }
                return;
            }
            t.NoRoom = t.Loading = false;
            t.Source.Vehicle = car;
            t.Cop = GameApi.CreateCop(car, copModel);
            Note(t, "spawn", distance);
        }

        static (Model Car, Model Cop) ModelsOf(Trap t)
        {
            bool county = t.Spot.Position.Y > CountyLine;
            string[] cars = county ? CountyCars : CityCars;
            return (new Model(cars[t.Index % cars.Length]), new Model(county ? CountyCop : CityCop));
        }

        /// <summary>
        /// A trap whose officer left is left to the game, which may be chasing; others are deleted. With no car yet, releases
        /// its models.
        /// </summary>
        void Despawn(Trap t, string why, float distance)
        {
            if (t.Loading)
            {
                t.Loading = false;
                (Model carModel, Model copModel) = ModelsOf(t);
                carModel.MarkAsNoLongerNeeded();
                copModel.MarkAsNoLongerNeeded();
            }
            Vehicle car = t.Source.Vehicle;
            if (car != null && car.Exists())
            {
                bool release = t.Source.Clocked || t.Left;
                Note(t, (release ? "release: " : "remove: ") + why, distance);
                if (release)
                {
                    GameApi.Release(t.Cop);
                    GameApi.Release(car);
                }
                else
                {
                    t.Cop?.Delete();
                    car.Delete();
                }
            }
            t.Source.Vehicle = null;
            t.Cop = null;
        }

        /// <summary>Debug: hides the blip of the spot at position, removed from the spot file.</summary>
        public void Unmark(Vector3 position)
        {
            foreach (Trap t in traps.Where(t => t.Spot.Position.DistanceTo(position) < SameSpot))
            {
                t.Unmarked = true;
            }
        }

        /// <summary>Debug: active spots on the map with TrapBlips, every spot with MarkSpots.</summary>
        static void ShowBlip(Trap t, Config config)
        {
            bool show = !t.Unmarked && ((config.DebugTrapBlips && t.Active) || config.DebugMarkSpots);
            if (show && t.Blip == null)
            {
                t.Blip = GameApi.CreateBlip(t.Spot.Position);
            }
            else if (!show && t.Blip != null)
            {
                t.Blip.Delete();
                t.Blip = null;
            }
        }
    }
}
