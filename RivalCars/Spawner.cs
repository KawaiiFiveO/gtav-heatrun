using System;
using System.Collections.Generic;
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
        const int LoadMs = 10000, RoadMs = 500;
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
        readonly List<PoolCar> cars = new List<PoolCar>();
        SpawnKind kind;
        Style style;
        bool forced, onHighway;
        int loadStart, nextRoad;

        public Spawner(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            this.log = log;
            plan = new SpawnPlan(fleet.Random);
        }

        /// <summary>Cars are loading.</summary>
        public bool Busy => cars.Count > 0;

        public void Cancel() => cars.Clear();

        /// <summary>readSettings is called before each spawn.</summary>
        public void Update(int now, float dt, Ped player, Action readSettings)
        {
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

        static bool Driving(Ped player)
        {
            Vehicle car = player.CurrentVehicle;
            return car != null && car.Driver == player && (car.Model.IsCar || car.Model.IsBike) && GameApi.WantedLevel() == 0 && !Function.Call<bool>(Hash.GET_MISSION_FLAG)
                && !Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING) && !Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS);
        }

        void Choose(int now, Ped player, int count)
        {
            style = fleet.PickProfile();
            for (int i = 0; i < count; i++)
            {
                PoolCar car = fleet.PickCar();
                if (car != null)
                {
                    cars.Add(car);
                }
            }
            if (cars.Count == 0)
            {
                End("no cars to use", false);
                return;
            }
            float speed = ((Entity)player.CurrentVehicle ?? player).Speed * ToKmh;
            kind = plan.Kind(forced ? 0f : fleet.Config.OncomingChance, speed, cars.Min(Cruise));
            loadStart = now;
        }

        /// <summary>km/h.</summary>
        float Cruise(PoolCar car) => car.Top * style.Pace * fleet.Config.Speed;

        void Load(int now, Ped player)
        {
            GameApi.RequestNodes(player.Position, NodeArea);
            // Every model is requested in the same frame.
            if (cars.Count(c => GameApi.Load(new Model(c.Hash))) < cars.Count)
            {
                if (now - loadStart > LoadMs)
                {
                    End("not loaded: " + string.Join(", ", cars.Select(c => c.Name)), false);
                }
                return;
            }
            Entity at = (Entity)player.CurrentVehicle ?? player;
            List<RoadNode> spots = Spots(at);
            int spawned = 0;
            foreach (RoadNode spot in spots)
            {
                if (Spawn(cars[spawned], spot, at))
                {
                    spawned++;
                }
            }
            End(spawned == 0 ? I($"no place to spawn, {kind}") : I($"spawned {spawned} of {cars.Count}, {kind}"), spawned > 0);
        }

        void End(string result, bool done)
        {
            log("spawn: " + result);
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
            cars.Clear();
            forced = false;
        }

        /// <summary>A place for each car, as far as there are any: along the road from the player, Gap m apart, out of sight.</summary>
        List<RoadNode> Spots(Entity at)
        {
            var spots = new List<RoadNode>();
            bool back = kind == SpawnKind.Overtaking;
            (float least, float most) = SpawnPlan.Distance(kind);
            if (!Roads.Nearest(at.Position, at.ForwardVector, out RoadNode node))
            {
                return spots;
            }
            float walked = 0f, last = -Gap;
            while (spots.Count < cars.Count && walked < most + spots.Count * Gap && Roads.Next(node, back, out RoadNode next))
            {
                walked += next.Position.DistanceTo(node.Position);
                node = next;
                if (walked < least || walked - last < Gap)
                {
                    continue;
                }
                RoadNode spot = node;
                if ((kind != SpawnKind.Oncoming || Opposite(node, out spot)) && Free(spot, at))
                {
                    spots.Add(spot);
                    last = walked;
                }
            }
            return spots;
        }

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

        bool Free(RoadNode spot, Entity at)
        {
            Vector3 position = spot.Beside(LaneOffset);
            return position.DistanceTo(at.Position) < fleet.Config.Range - RangeLeft && !World.GetNearbyVehicles(position, Clear).Any(v => v.Exists())
                && (forced || position.DistanceTo(at.Position) > Unnoticed || !PlayerView.Sees(position));
        }

        bool Spawn(PoolCar choice, RoadNode spot, Entity at)
        {
            Vehicle car = Fleet.CreateAt(new Model(choice.Hash), spot, LaneOffset);
            Ped driver = car == null ? null : Fleet.CreateDriver(car);
            if (driver == null)
            {
                car?.Delete();
                return false;
            }
            Rival rival = fleet.Add(car, driver, style);
            bool detector = fleet.Random.NextDouble() < fleet.Config.DetectorChance;
            rival.Brake = detector ? new RadarBrake(fleet.Random) : null;
            fleet.Radar.Add(car.Handle, detector);
            float speed = Cruise(choice) / ToKmh;
            if (kind == SpawnKind.Ahead)
            {
                rival.HeadStart = new HeadStart(fleet.Config.AheadSpeed, at.Speed);
                speed = Math.Min(speed, rival.HeadStart.Cap);
            }
            rival.Start(speed);
            // One challenger in a group.
            if (kind == SpawnKind.Overtaking && choice == cars[0] && fleet.Random.NextDouble() < fleet.Config.ChallengeChance)
            {
                rival.Challenger = new Challenger(rival, fleet.Random, fleet.Config.ChallengeMaxSpeed / ToKmh, log);
            }
            log(I($"rival {rival.Id}: {choice.Name}, top speed {choice.Top:0} km/h, {style}, {kind}, {car.Position.DistanceTo(at.Position):0} m away, ")
                + I($"player {at.Speed * ToKmh:0} km/h, on screen {car.IsOnScreen}, collision loaded {Fleet.CollisionLoaded(car)}{(rival.Challenger != null ? ", challenger" : "")}{(detector ? ", detector" : "")}"));
            return true;
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
