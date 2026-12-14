using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    enum SourceKind { Trap, Police, Helicopter }

    /// <summary>A radar source and its antenna.</summary>
    sealed class Source
    {
        public SourceKind Kind;
        public Band Band;
        /// <summary>The same for the source's life.</summary>
        public int Id;
        /// <summary>On the beam's axis in the clear, m.</summary>
        public float Range;
        public Vector3 Position;
        /// <summary>Unit length, on the ground; none for a source seen from every side.</summary>
        public Vector3[] Beams = Array.Empty<Vector3>();
        /// <summary>For police and helicopters.</summary>
        public Vehicle Vehicle;
        public Sight Sight;
        public readonly MarginFilter Filter = new MarginFilter();
        /// <summary>For speed traps: the spot, its index, and when its road nodes were first requested; Beams is null until set.</summary>
        public Spot Spot;
        public int SpotIndex, ResolveStart = -1;
        // From the last update; Angle is off the car's nose, deg.
        public float Distance, Angle, FrontDb = float.NegativeInfinity, RearDb = float.NegativeInfinity;
        public Arrow? Arrow;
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
        const int HelicopterClass = 15, BoatClass = 14, HighwayFlag = 64;
        /// <summary>Farther road nodes are a wrong match, m.</summary>
        const float MaxNodeDistance = 50f;
        /// <summary>Road nodes requested around a spot, m each way, and how long to wait for them before using the front antenna, ms.</summary>
        const float NodeArea = 100f;
        const int NodeWaitMs = 3000;
        const int ScanMs = 500;
        /// <summary>Laser margin with line of sight, before antenna loss, dB.</summary>
        const float LaserDb = 30f;
        /// <summary>Above the car's position, m.</summary>
        const float RadarHeight = 0.8f, DetectorHeight = 0.8f;

        readonly List<Source> spots = new List<Source>();
        readonly Dictionary<int, Source> police = new Dictionary<int, Source>();
        readonly Random random = new Random();
        readonly List<Spot> spotList;
        bool spotsBuilt;
        int nextScan, nextId;

        public readonly List<Source> InRange = new List<Source>();
        /// <summary>Debug: a CSV line for each spot, with how its beams were chosen; filled when spots are built.</summary>
        public readonly List<string> SpotReport = new List<string>();
        public readonly List<Bogey> Bogeys = new List<Bogey>();

        public Sources(List<Spot> spotList)
        {
            this.spotList = spotList;
        }

        /// <summary>Police and helicopters in All Bogeys; with the debug option, every spot as a trap with no car.</summary>
        public void Update(int now, float dt, Vehicle car, bool allBogeys, Config config)
        {
            if (config.DebugSpotsTransmit && !spotsBuilt)
            {
                BuildSpots(now, config);
            }
            if (now >= nextScan)
            {
                nextScan = now + ScanMs;
                ScanPolice(now, allBogeys, config);
            }

            Vector3 up = car.UpVector;
            Vector3 antenna = car.Position + up * DetectorHeight;
            Vector3 roof = car.Position + up * 1.2f;
            Vector3 hood = car.Position + car.ForwardVector * 1.5f + up * 0.6f;
            Vector3 forward = Signal.Flat(car.ForwardVector);
            GameApi.Weather(out int weatherFrom, out int weatherTo, out float blend);

            InRange.Clear();
            Bogeys.Clear();
            IEnumerable<Source> all = allBogeys ? police.Values : config.DebugSpotsTransmit ? spots : Enumerable.Empty<Source>();
            foreach (Source s in all)
            {
                if (s.Vehicle != null)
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
                if (s.Distance > reach)
                {
                    s.Filter.Reset();
                    continue;
                }
                if (s.Beams == null && !ResolveBeams(s, now, config))
                {
                    continue;
                }
                s.Sight.Update(now, dt, s.Position, roof, hood);
                float angle = Signal.Angle(forward, Signal.Flat(-toCar));
                s.Angle = angle;
                s.Arrow = Signal.ArrowFor(angle, s.Arrow);
                float frontLoss = Signal.AntennaLoss(angle), rearLoss = Signal.AntennaLoss(180f - angle);
                if (s.Kind == SourceKind.Helicopter)
                {
                    if (!s.Sight.Blocked)
                    {
                        s.FrontDb = LaserDb - frontLoss;
                        s.RearDb = LaserDb - rearLoss;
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
                Bogeys.Add(new Bogey(s.Band, s.FrontDb, s.RearDb, s.Arrow.Value, s.Id));
            }
        }

        void ScanPolice(int now, bool allBogeys, Config config)
        {
            if (!allBogeys)
            {
                police.Clear();
                return;
            }
            var seen = new HashSet<int>();
            foreach (Vehicle v in World.GetAllVehicles())
            {
                if (!IsPolice(v))
                {
                    continue;
                }
                int cls = GameApi.VehicleClass(v);
                if (cls == BoatClass)
                {
                    continue;
                }
                seen.Add(v.Handle);
                if (!police.ContainsKey(v.Handle))
                {
                    bool heli = cls == HelicopterClass;
                    police[v.Handle] = new Source
                    {
                        Id = ++nextId,
                        Kind = heli ? SourceKind.Helicopter : SourceKind.Police,
                        Band = heli ? Band.Laser : Band.K,
                        Range = config.PoliceRange,
                        Vehicle = v,
                        Sight = new Sight(now + random.Next(ScanMs)),
                    };
                }
            }
            foreach (int handle in police.Keys.Where(h => !seen.Contains(h)).ToList())
            {
                police.Remove(handle);
            }
        }

        static bool IsPolice(Vehicle v)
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

        /// <summary>Each spot as a Ka trap with no car; its beams are set when the player comes near.</summary>
        void BuildSpots(int now, Config config)
        {
            spotsBuilt = true;
            for (int i = 0; i < spotList.Count; i++)
            {
                spots.Add(new Source
                {
                    Id = ++nextId,
                    Kind = SourceKind.Trap,
                    Band = Band.Ka,
                    Range = config.TrapRange,
                    Position = spotList[i].Position + Vector3.WorldUp * RadarHeight,
                    Beams = null,
                    Spot = spotList[i],
                    SpotIndex = i,
                    Sight = new Sight(now + random.Next(ScanMs)),
                });
            }
        }

        /// <summary>
        /// Sets a trap's beams once its road nodes are loaded, or after NodeWaitMs: on the antenna facing oncoming
        /// traffic, from the nearest road node within MaxNodeDistance, else the front antenna; on undivided roads,
        /// TwoAntennaChance use both. False while waiting.
        /// </summary>
        bool ResolveBeams(Source s, int now, Config config)
        {
            if (s.ResolveStart < 0)
            {
                s.ResolveStart = now;
            }
            Spot spot = s.Spot;
            if (!GameApi.RequestNodes(spot.Position, NodeArea) && now - s.ResolveStart < NodeWaitMs)
            {
                return false;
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
            GameApi.ClosestRoad(spot.Position, out int lanesForward, out int lanesBack, out float median);
            int flags = GameApi.NodeFlags(spot.Position);
            bool undivided = lanesForward > 0 && lanesBack > 0 && flags >= 0 && (flags & HighwayFlag) == 0;
            bool both = undivided && DetectorChoice.Roll(s.SpotIndex, "antenna") < config.TwoAntennaChance;
            s.Beams = both ? new[] { facing, -facing } : new[] { antenna };
            SpotReport.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.0},{2:0.0},{3:0.0},{4},{5:0.0},{6:0.0},{7},{8},{9},{10},{11:0.0},{12},{13},{14}",
                s.SpotIndex, spot.Position.X, spot.Position.Y, spot.Heading, found, traffic, node == Vector3.Zero ? -1f : node.DistanceTo(spot.Position),
                lanesForward, lanesBack, median, flags, undivided, both, both ? "both" : Vector3.Dot(antenna, facing) > 0f ? "front" : "rear",
                now - s.ResolveStart));
            return true;
        }
    }
}
