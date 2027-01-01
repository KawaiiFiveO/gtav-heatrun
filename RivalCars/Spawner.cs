using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>Spawns rivals at random while the player drives on highways, out of sight.</summary>
    sealed class Spawner
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const float ToKmh = Rival.ToKmh;
        const int LoadMs = 10000, LoadGapMs = 250, RoadMs = 500, WatchMs = 1500;
        /// <summary>Spawned to the right of the node, m.</summary>
        const float LaneOffset = 3f;
        /// <summary>Distance between rivals of a group, and free of other vehicles around each, m.</summary>
        const float Gap = 25f, Clear = 12f;
        /// <summary>A car appearing this far away isn't noticed, m.</summary>
        const float Unnoticed = 400f;
        /// <summary>Spawned at least this far inside the range where rivals are removed, m.</summary>
        const float RangeLeft = 30f;
        /// <summary>Road nodes are requested this far around the player, each way, m.</summary>
        const float NodeArea = 600f;

        readonly Fleet fleet;
        readonly Action<string> log;
        readonly SpawnPlan plan;
        /// <summary>Rivals whose cars are loading.</summary>
        readonly List<(PoolCar Car, RivalName Name, Style Style)> cars = new List<(PoolCar, RivalName, Style)>();
        SpawnKind kind;
        /// <summary>Places for the cars once they've loaded, taken one a frame; null before.</summary>
        List<RoadNode> spots;
        bool forced, called, calledAhead, onHighway;
        int loaded, nextLoad;
        int loadStart, nextRoad, spawned, tried, watchUntil;
        /// <summary>Longest frames while loading, and from the first car on, ms; and the game's time to create cars.</summary>
        float slowestLoading, slowestAfter;
        readonly Stopwatch creating = new Stopwatch();
        /// <summary>For logs: places that couldn't be used, by what was in the way.</summary>
        readonly Dictionary<string, int> blocked = new Dictionary<string, int>();

        public Spawner(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            this.log = log;
            plan = new SpawnPlan(fleet.Random);
        }

        /// <summary>Rivals of the last call.</summary>
        public List<Rival> Called { get; } = new List<Rival>();

        /// <summary>For logs: how the last call ended.</summary>
        public string CallResult { get; private set; } = "";

        /// <summary>Rivals don't come the other way.</summary>
        public bool SameWayOnly { get; set; }

        /// <summary>Rivals can challenge the player.</summary>
        public bool Challenges { get; set; } = true;

        /// <summary>Cars are loading.</summary>
        public bool Busy => cars.Count > 0;

        /// <summary>Also releases the models of cars that weren't created, the one still loading included.</summary>
        public void Cancel()
        {
            for (int i = spawned; i < cars.Count && i <= loaded; i++)
            {
                new Model(cars[i].Car.Hash).MarkAsNoLongerNeeded();
            }
            cars.Clear();
            spots = null;
        }

        /// <summary>readSettings is called before each spawn.</summary>
        public void Update(int now, float dt, Ped player, Action readSettings)
        {
            WatchFrames(now);
            if (Busy)
            {
                Load(now, player);
                return;
            }
            if (now >= nextRoad)
            {
                nextRoad = now + RoadMs;
                onHighway = Driving(player) && (GameApi.NodeFlags(player.Position) is int flags) && flags >= 0 && (flags & RoadNode.HighwayFlag) != 0;
            }
            bool room = fleet.Rivals.Count < fleet.Config.MaxRivals;
            if (plan.Due(dt, onHighway && room, fleet.Config.Interval))
            {
                readSettings();
                Choose(now, player, plan.Count(fleet.Config.GroupChance, fleet.Config.MaxRivals - fleet.Rivals.Count));
            }
        }

        /// <summary>Spawns a rival now, in sight or not.</summary>
        public void Force(int now, Ped player)
        {
            forced = true;
            Choose(now, player, 1);
        }

        /// <summary>Spawns rivals behind the player now, or ahead, out of sight, that don't challenge. first is one's name; null for any.</summary>
        public void Call(int now, Ped player, int count, bool ahead = false, RivalName first = null)
        {
            Called.Clear();
            called = true;
            calledAhead = ahead;
            Choose(now, player, count, first);
        }

        /// <summary>At the wheel of a car or motorcycle, with no mission or cutscene.</summary>
        public static bool Driving(Ped player)
        {
            Vehicle car = player.CurrentVehicle;
            return car != null && car.Driver == player && (car.Model.IsCar || car.Model.IsBike) && !Function.Call<bool>(Hash.GET_MISSION_FLAG)
                && !Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING) && !Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS);
        }

        void Choose(int now, Ped player, int count, RivalName first = null)
        {
            blocked.Clear();
            for (int i = 0; i < count; i++)
            {
                RivalName name = (i == 0 ? first : null) ?? fleet.PickName(cars.Select(c => c.Name));
                Style style = fleet.PickProfile(name);
                PoolCar car = fleet.PickCar(name, style.Pace);
                if (car != null)
                {
                    cars.Add((car, name, style));
                }
            }
            if (cars.Count == 0)
            {
                End("no cars to use", false);
                return;
            }
            float speed = ((Entity)player.CurrentVehicle ?? player).Speed * ToKmh;
            kind = called ? calledAhead ? SpawnKind.Ahead : SpawnKind.Overtaking : plan.Kind(forced || SameWayOnly ? 0f : fleet.Config.OncomingChance, speed, cars.Min(Cruise));
            loadStart = nextLoad = now;
            loaded = spawned = tried = 0;
            slowestLoading = slowestAfter = 0f;
            watchUntil = 0;
            creating.Reset();
        }

        /// <summary>Logs the longest frames around a spawn, the game's own work included.</summary>
        void WatchFrames(int now)
        {
            float frame = Game.LastFrameTime * 1000f;
            if (Busy && spots == null)
            {
                slowestLoading = Math.Max(slowestLoading, frame);
            }
            else if (watchUntil > 0)
            {
                slowestAfter = Math.Max(slowestAfter, frame);
                if (!Busy && now > watchUntil)
                {
                    watchUntil = 0;
                    log(I($"spawn frames: slowest {slowestLoading:0} ms while loading, {slowestAfter:0} ms after; creating cars took {creating.Elapsed.TotalMilliseconds:0.0} ms"));
                }
            }
        }

        /// <summary>km/h.</summary>
        float Cruise((PoolCar Car, RivalName Name, Style Style) c) => c.Car.Top * c.Style.Pace * fleet.Config.Speed;

        void Load(int now, Ped player)
        {
            GameApi.RequestNodes(player.Position, NodeArea);
            // One model at a time: three add-on cars at once stopped the game for 0.6 s.
            while (loaded < cars.Count && now >= nextLoad)
            {
                if (!GameApi.Load(new Model(cars[loaded].Car.Hash)))
                {
                    break;
                }
                loaded++;
                nextLoad = now + LoadGapMs;
            }
            if (loaded < cars.Count)
            {
                if (now - loadStart > LoadMs)
                {
                    End("not loaded: " + string.Join(", ", cars.Skip(loaded).Select(c => c.Car.Name)), false);
                }
                return;
            }
            Entity at = (Entity)player.CurrentVehicle ?? player;
            if (spots == null)
            {
                spots = Spots(at);
                watchUntil = now + WatchMs;
            }
            if (tried < spots.Count)
            {
                spawned += Spawn(cars[spawned], spots[tried++], at) ? 1 : 0;
                return;
            }
            End(spawned == 0 ? I($"no place to spawn, {kind}") : I($"spawned {spawned} of {cars.Count}, {kind}"), spawned > 0);
        }

        void End(string result, bool done)
        {
            string described = result + (done || blocked.Count == 0 ? "" : "; " + string.Join(", ", blocked.OrderByDescending(b => b.Value).Select(b => I($"{b.Key} {b.Value}"))));
            log("spawn: " + described);
            if (called)
            {
                CallResult = described;
            }
            if (forced && !done)
            {
                GameApi.Notify("~b~Rival Cars~w~: " + result + ".");
            }
            if (done)
            {
                plan.Done();
            }
            else
            {
                plan.Failed();
            }
            Cancel();
            forced = called = false;
        }

        /// <summary>A place for each car, as far as there are any: along the road from the player, Gap m apart, out of sight.</summary>
        List<RoadNode> Spots(Entity at)
        {
            var found = new List<RoadNode>();
            bool back = kind == SpawnKind.Overtaking;
            (float least, float most) = SpawnPlan.Distance(kind);
            if (!Roads.Nearest(at.Position, at.ForwardVector, out RoadNode node))
            {
                Block("no road at the player");
                return found;
            }
            float walked = 0f, last = -Gap, speed = cars.Max(c => StartSpeed(c, at, out _));
            while (found.Count < cars.Count && walked < most + found.Count * Gap && Roads.Next(node, back, out RoadNode next))
            {
                walked += next.Position.DistanceTo(node.Position);
                node = next;
                if (walked < least || walked - last < Gap)
                {
                    continue;
                }
                RoadNode spot = node;
                string by = kind == SpawnKind.Oncoming && !Opposite(node, out spot) ? "no other side" : BlockedBy(spot, at) ?? (ClearAhead(spot, speed) ? null : "traffic ahead");
                if (by == null)
                {
                    found.Add(spot);
                    last = walked;
                }
                else
                {
                    Block(by);
                }
            }
            if (found.Count < cars.Count && walked < most)
            {
                Block(I($"road ends after {walked:0} m"));
            }
            return found;
        }

        void Block(string by) => blocked[by] = (blocked.TryGetValue(by, out int count) ? count : 0) + 1;

        /// <summary>The other direction's side of the road at a node.</summary>
        static bool Opposite(RoadNode node, out RoadNode other)
        {
            if (Roads.Nearest(node.Position, -node.Direction, out other))
            {
                return true;
            }
            // Nodes of a two-way road can have one direction's heading only.
            other = new RoadNode(node.Position, -node.Direction, node.Flags);
            return GameApi.ClosestRoad(node.Position, out int forward, out int against, out _) && forward > 0 && against > 0;
        }

        /// <summary>What's wrong with a place, aside from traffic ahead of it; null for nothing.</summary>
        string BlockedBy(RoadNode spot, Entity at)
        {
            Vector3 position = spot.Beside(LaneOffset);
            float away = position.DistanceTo(at.Position);
            return away >= fleet.Config.Range - RangeLeft ? "too far"
                : World.GetNearbyVehicles(position, Clear).Any(v => v.Exists()) ? "vehicle there"
                : !forced && away <= Unnoticed && PlayerView.Sees(position) ? "in sight" : null;
        }

        /// <summary>No vehicle too close ahead for a spawn at speed, m/s.</summary>
        static bool ClearAhead(RoadNode spot, float speed)
        {
            float reach = SpawnPlan.Reach(speed);
            var points = new List<Vector3> { spot.Beside(LaneOffset) };
            RoadNode node = spot;
            while (points[0].DistanceTo(points[points.Count - 1]) < reach && points.Count < 12 && Roads.Next(node, false, out node))
            {
                points.Add(node.Beside(LaneOffset));
            }
            if (points.Count < 2)
            {
                return true;
            }
            var road = new Line(points);
            return World.GetNearbyVehicles(points[0], reach).All(v =>
            {
                Spot place = road.Locate(v.Position);
                return !v.Exists() || Math.Abs(v.Position.Z - road.At(place.Along).Z) > 4f
                    || SpawnPlan.Clears(place.Along, place.Side, Vector3.Dot(v.Velocity, road.TangentAt(place.Along)), speed);
            });
        }

        /// <summary>m/s; one ahead of the player starts slower.</summary>
        float StartSpeed((PoolCar Car, RivalName Name, Style Style) choice, Entity at, out HeadStart headStart)
        {
            headStart = kind == SpawnKind.Ahead ? new HeadStart(fleet.Config.AheadSpeed, at.Speed) : null;
            return Math.Min(Cruise(choice) / ToKmh, headStart?.Cap ?? float.MaxValue);
        }

        bool Spawn((PoolCar Car, RivalName Name, Style Style) choice, RoadNode spot, Entity at)
        {
            creating.Start();
            Vehicle car = Fleet.CreateAt(new Model(choice.Car.Hash), spot, LaneOffset);
            Ped driver = car == null ? null : Fleet.CreateDriver(car);
            creating.Stop();
            if (driver == null)
            {
                car?.Delete();
                Block("car not created");
                return false;
            }
            Rival rival = fleet.Add(car, driver, choice.Style, choice.Name);
            if (choice.Name != null)
            {
                fleet.SetLook(car, choice.Name);
                fleet.UseName(choice.Name);
            }
            bool detector = choice.Style.Detector > 0f || fleet.Random.NextDouble() < fleet.Config.DetectorChance;
            rival.Brake = detector ? new RadarBrake(fleet.Random, choice.Style.Radar) : null;
            fleet.Radar.Add(car.Handle, detector);
            rival.Start(StartSpeed(choice, at, out rival.HeadStart));
            if (called)
            {
                Called.Add(rival);
            }
            // One challenger in a group.
            else if (Challenges && kind == SpawnKind.Overtaking && choice.Car == cars[0].Car && choice.Name == cars[0].Name && fleet.Random.NextDouble() < fleet.Config.ChallengeChance)
            {
                rival.Challenger = new Challenger(rival, fleet.Random, fleet.Config.ChallengeMaxSpeed / ToKmh, fleet.Say, log);
            }
            log(I($"{rival.Label}: {choice.Car.Name}, {rival.CarName}, top speed {choice.Car.Top:0} km/h, {choice.Style}, {kind}, {car.Position.DistanceTo(at.Position):0} m away, ")
                + I($"player {at.Speed * ToKmh:0} km/h, on screen {car.IsOnScreen}, collision loaded {Fleet.CollisionLoaded(car)}{(rival.Challenger != null ? ", challenger" : "")}{(detector ? ", detector" : "")}"));
            return true;
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
