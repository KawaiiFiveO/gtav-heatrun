using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    enum SourceKind { Trap, Moving, Police, Helicopter }

    /// <summary>A radar source and its antenna.</summary>
    sealed class Source
    {
        public SourceKind Kind;
        public Band Band;
        /// <summary>The same for the source's life.</summary>
        public int Id;
        /// <summary>Detection and clocking range on the beam's axis in the clear, m.</summary>
        public float Range, ClockRange;
        public Vector3 Position;
        /// <summary>Unit length, on the ground; none for a source seen from every side; null for a trap until set.</summary>
        public Vector3[] Beams = Array.Empty<Vector3>();
        public RadarMode Mode;
        /// <summary>Police vehicle: for police, helicopters, and moving radar, the source; for a trap, its parked car.</summary>
        public Vehicle Vehicle;
        public Sight Sight;
        public readonly MarginFilter Filter = new MarginFilter();
        /// <summary>Clocked the player or another vehicle; a unit clocks once.</summary>
        public bool Clocked;
        // From the last update; Angle is off the car's nose, deg.
        public float Distance, Angle, FrontDb = float.NegativeInfinity, RearDb = float.NegativeInfinity;
        public Arrow? Arrow;
        /// <summary>Laser trap: the gun's target, the beam on it, and a reading not yet checked for clocking.</summary>
        public Vehicle LaserTarget;
        public bool LaserOn, LaserRead;
        /// <summary>Laser trap: picked up until this game time, ms.</summary>
        public int LaserUntil;
    }

    /// <summary>Sources around the player, and their margins.</summary>
    sealed class Sources
    {
        /// <summary>Police are also any vehicle a cop or SWAT drives.</summary>
        static readonly HashSet<int> PoliceModels = new HashSet<int>(new[]
        {
            "police", "police2", "police3", "police4", "policeb", "policet", "policeold1", "policeold2", "sheriff",
            "sheriff2", "fbi", "fbi2", "pranger", "riot", "riot2", "polmav", "predator",
        }.Select(Hashes.Joaat));
        public const int HelicopterClass = 15, BoatClass = 14;
        public const int ScanMs = 500;
        /// <summary>Laser trap's margin, dB: full strength.</summary>
        const float LaserDb = 30f;
        /// <summary>A laser trap's alert lasts this long past the beam, ms.</summary>
        const int LaserHoldMs = 500;
        /// <summary>Above the car's position, m.</summary>
        public const float RadarHeight = 0.8f, DetectorHeight = 0.8f, RoofHeight = 1.2f;

        readonly Dictionary<int, Source> police = new Dictionary<int, Source>();
        readonly Random random = new Random();
        readonly Func<int> nextId;
        int nextScan;
        bool heat;

        public readonly List<Source> InRange = new List<Source>();
        public readonly List<Bogey> Bogeys = new List<Bogey>();

        public Sources(Func<int> nextId)
        {
            this.nextId = nextId;
        }

        /// <summary>
        /// Police and helicopters in All Bogeys; radar, the speed traps and moving radar transmitting, otherwise; and in Heat,
        /// both HeatRun's police cars, heatCops, and speed traps, all on Ka.
        /// </summary>
        public void Update(int now, float dt, Vehicle car, DisplayMode mode, IEnumerable<Source> radar, int[] heatCops, Config config)
        {
            if (now >= nextScan)
            {
                nextScan = now + ScanMs;
                ScanPolice(now, mode, heatCops, config);
            }

            Vector3 up = car.UpVector;
            Vector3 antenna = car.Position + up * DetectorHeight;
            Vector3 roof = car.Position + up * RoofHeight;
            Vector3 hood = car.Position + car.ForwardVector * 1.5f + up * 0.6f;
            Vector3 forward = Signal.Flat(car.ForwardVector);
            GameApi.Weather(out int weatherFrom, out int weatherTo, out float blend);

            InRange.Clear();
            Bogeys.Clear();
            heat = mode == DisplayMode.Heat;
            foreach (Source s in heat ? police.Values.Concat(radar) : mode == DisplayMode.AllBogeys ? police.Values : radar)
            {
                if (s.Kind != SourceKind.Trap && s.Vehicle != null)
                {
                    if (!s.Vehicle.Exists())
                    {
                        continue;
                    }
                    s.Position = s.Vehicle.Position + s.Vehicle.UpVector * RadarHeight;
                }
                Vector3 toCar = antenna - s.Position;
                s.Distance = toCar.Length();
                s.FrontDb = s.RearDb = float.NegativeInfinity;
                float reach = s.Kind == SourceKind.Helicopter ? config.HelicopterRange : s.Range;
                if (s.Distance > reach || s.Beams == null)
                {
                    s.Filter.Reset();
                    continue;
                }
                float angle = Signal.Angle(forward, Signal.Flat(-toCar));
                s.Angle = angle;
                if (s.Kind == SourceKind.Trap && s.Band == Band.Laser)
                {
                    LaserTrap(now, s, car, antenna, forward, config.BackscatterRange);
                    continue;
                }
                s.Sight.Update(now, dt, s.Position, roof, hood);
                s.Arrow = s.Band == Band.Laser ? Signal.LaserArrowFor(angle, s.Arrow) : Signal.ArrowFor(angle, s.Arrow);
                float frontLoss = Signal.AntennaLoss(angle), rearLoss = Signal.AntennaLoss(180f - angle);
                if (s.Kind == SourceKind.Helicopter)
                {
                    if (!s.Sight.Blocked)
                    {
                        float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, Band.Laser);
                        s.FrontDb = Signal.DetectorMargin(config.HelicopterRange, s.Distance, 0f, frontLoss, 0f, weather);
                        s.RearDb = Signal.DetectorMargin(config.HelicopterRange, s.Distance, 0f, rearLoss, 0f, weather);
                    }
                }
                else
                {
                    float beam = s.Beams.Length == 0 ? 0f : s.Beams.Min(b => Signal.BeamLoss(b, toCar, s.Band));
                    float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, s.Band);
                    s.FrontDb = Signal.DetectorMargin(s.Range, s.Distance, beam, frontLoss, s.Sight.Block, weather) + config.SensitivityDb;
                    s.RearDb = Signal.DetectorMargin(s.Range, s.Distance, beam, rearLoss, s.Sight.Block, weather) + config.SensitivityDb;
                }
                s.Filter.Update(dt, s.FrontDb, s.RearDb, out s.FrontDb, out s.RearDb);
                InRange.Add(s);
                Bogeys.Add(new Bogey(ShownBand(s), s.FrontDb, s.RearDb, s.Arrow.Value, s.Id));
            }
        }

        Band ShownBand(Source s) => heat && s.Kind == SourceKind.Trap ? Band.Ka : s.Band;

        /// <summary>
        /// A laser trap is picked up at full strength while its beam is on the player's car, or on a car in
        /// backscatterRange in the front or rear arrow's sector, with no map collision in the way, and LaserHoldMs after.
        /// </summary>
        void LaserTrap(int now, Source s, Vehicle car, Vector3 antenna, Vector3 forward, float backscatterRange)
        {
            s.Filter.Reset();
            if (LaserArrow(s, car, antenna, forward, s.Angle, backscatterRange) is Arrow arrow)
            {
                s.Arrow = arrow;
                s.LaserUntil = now + LaserHoldMs;
            }
            if (now >= s.LaserUntil || s.Arrow == null)
            {
                return;
            }
            s.FrontDb = s.Arrow == Arrow.Front ? LaserDb : float.NegativeInfinity;
            s.RearDb = s.Arrow == Arrow.Rear ? LaserDb : float.NegativeInfinity;
            InRange.Add(s);
            Bogeys.Add(new Bogey(ShownBand(s), s.FrontDb, s.RearDb, s.Arrow.Value, s.Id));
        }

        /// <summary>
        /// Where a laser trap's beam is picked up from now, on the car itself or by backscatter; null when it isn't. angle
        /// is the trap's off the car's nose, deg.
        /// </summary>
        public static Arrow? LaserArrow(Source s, Vehicle car, Vector3 antenna, Vector3 forward, float angle, float backscatterRange)
        {
            Vehicle target = s.LaserTarget;
            if (!s.LaserOn || target == null || !target.Exists())
            {
                return null;
            }
            if (target == car)
            {
                return Signal.LaserArrowFor(angle, s.Arrow);
            }
            Vector3 at = target.Position + target.UpVector * DetectorHeight;
            return Signal.Backscatter(at - antenna, forward, backscatterRange, out Arrow arrow) && GameApi.MapClear(antenna, at) ? arrow : (Arrow?)null;
        }

        void ScanPolice(int now, DisplayMode mode, int[] heatCops, Config config)
        {
            if (mode == DisplayMode.Radar)
            {
                police.Clear();
                return;
            }
            IEnumerable<Vehicle> cars = mode == DisplayMode.Heat ? heatCops.Select(h => Entity.FromHandle(h) as Vehicle).Where(v => v != null && v.Exists()) : World.GetAllVehicles().Where(IsPolice);
            var seen = new HashSet<int>();
            foreach (Vehicle v in cars)
            {
                int cls = GameApi.VehicleClass(v);
                if (cls == BoatClass)
                {
                    continue;
                }
                seen.Add(v.Handle);
                if (!police.TryGetValue(v.Handle, out Source source))
                {
                    bool heli = cls == HelicopterClass;
                    police[v.Handle] = source = new Source
                    {
                        Id = nextId(),
                        Kind = heli ? SourceKind.Helicopter : SourceKind.Police,
                        Band = heli ? Band.Laser : Band.K,
                        Vehicle = v,
                        Sight = new Sight(now + random.Next(ScanMs)),
                    };
                }
                source.Range = config.PoliceRange;
            }
            foreach (int handle in police.Keys.Where(h => !seen.Contains(h)).ToList())
            {
                police.Remove(handle);
            }
        }

        public static bool IsPolice(Vehicle v)
        {
            if (!v.Exists() || v.IsDead)
            {
                return false;
            }
            if (PoliceModels.Contains(v.Model.Hash))
            {
                return true;
            }
            Ped driver = v.Driver;
            return driver != null && driver.Exists() && GameApi.IsCop(driver);
        }
    }
}
