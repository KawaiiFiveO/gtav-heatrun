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
    /// <summary>How a police car was taken down: by the player's car, with weapons, or crashed on its own in the chase.</summary>
    enum TakedownKind { Rammed, Shot, Clean }

    /// <summary>
    /// A run's police: creates and removes cars, looks for the player, and gives orders. Each car acts by what it knows: those
    /// that see the player chase, and the others go by radio.
    /// </summary>
    sealed class CopFleet
    {
        const float ToKmh = 3.6f;
        const int LookMs = 200, TryMs = 250, LoadMs = 10000, KeepWreckMs = 20000;
        /// <summary>Time between new patrols, ms.</summary>
        const int LeastPatrolGapMs = 5000, MostPatrolGapMs = 15000;
        /// <summary>Patrols are removed this far away, m.</summary>
        const float PatrolEnd = 1100f;
        /// <summary>New cars come up to this much farther than the closest they can, m; and farther for a fast player, by this time of driving, s, up to FarStart, m.</summary>
        const float StartSpan = 250f, StartTime = 6f, FarStart = 600f;
        /// <summary>A car that appears this far away in plain view isn't noticed, m.</summary>
        const float Unnoticed = 500f;
        /// <summary>Free of vehicles around a new car; to the right of a road node; a wreck is kept this close, m.</summary>
        const float Clear = 9f, LaneOffset = 3f, WreckRange = 150f;
        /// <summary>Officers get out this close to a player on foot; a place searched counts as reached, m.</summary>
        const float FightRange = 40f, Reached = 30f;
        /// <summary>A place is searched for this long at most, ms.</summary>
        const int SearchMs = 20000;
        /// <summary>A car that lost the player is removed after standing still for this long out of view, s, and this far from them, m.</summary>
        const float StuckTime = 5f, StuckRange = 100f;
        /// <summary>A crash counts as one in the chase this long after the car was in it, s.</summary>
        const float CrashTime = 8f;
        /// <summary>Police go this far ahead of the player, by their speed, s, and at least and at most, m.</summary>
        const float AheadTime = 8f, AheadLeast = 300f, AheadMost = 700f;
        /// <summary>Speed of a new car, on the road ahead and elsewhere, m/s.</summary>
        const float AheadStart = 20f, Start = 10f;
        /// <summary>Between reports while the helicopter sees the player, s; they're exact.</summary>
        const float HeliEvery = 1f;
        /// <summary>Police in front of the player join the chase from this close, m.</summary>
        const float JoinRange = 140f;
        /// <summary>Player's road of the map is this close, m.</summary>
        const float OnRoad = 14f;
        /// <summary>An officer handed over keeps the player in sight this long, ms.</summary>
        const int HandedMs = 2500;
        /// <summary>Until the first car in a run, a speed for the player's, m/s.</summary>
        const float UsualTop = 80f;
        /// <summary>A stopped car this close to the player isn't broken down, m.</summary>
        const float Beside = 15f;
        /// <summary>Crashes this close to the player do the Heat level's damage, m.</summary>
        const float NearRange = 25f;
        /// <summary>The player's own car can do damage from this close; from farther, it's a weapon, m.</summary>
        const float RamReach = 7f;
        /// <summary>A rival farther than this from the player isn't chased, m.</summary>
        const float RivalRange = 500f;
        /// <summary>Above this speed, m/s, patrols start ahead of the player, within AheadAngle to each side, rad.</summary>
        const float FastPlayer = 20f, AheadAngle = 0.9f;

        readonly List<Cop> cops = new List<Cop>();
        readonly Fleet fleet;
        readonly Random random;
        readonly PoliceRadio radio;
        readonly SearchArea area;
        readonly Helicopter helicopter;
        readonly Action<string> log;
        int nextId = 1, nextTry, nextSpawn, loadStart;
        string carName;
        Vector3 lastSeen, lastWay;
        int nextMap, rideModel;
        bool playerOnMap;
        float rideTop = UsualTop;
        Pursuit before;

        /// <summary>fleet has the roads and profiles.</summary>
        public CopFleet(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            random = fleet.Random;
            radio = new PoliceRadio(random);
            area = new SearchArea(random);
            this.log = log;
            helicopter = new Helicopter(log);
        }

        public HeliShift Heli { get; } = new HeliShift();

        public IEnumerable<Cop> All => cops;

        public IEnumerable<Cop> Active => cops.Where(c => !c.Condition.Disabled);

        /// <summary>Any of them sees the player, or the helicopter does.</summary>
        public bool PlayerSeen => helicopter.Sees || Active.Any(c => c.Sees);

        /// <summary>For Radar Detector: the cars, those after the player first, and their number.</summary>
        public List<int> Handles(int now, out int chasing)
        {
            const float Lately = 0.5f;
            chasing = Active.Count(c => c.Chased(now, Lately));
            return Active.OrderBy(c => c.Chased(now, Lately) ? 0 : 1).Select(c => c.Car.Handle).ToList();
        }

        /// <summary>Distance to the nearest that can arrest the player, m; not those after rivals.</summary>
        public float Nearest(Vector3 player) => Active.Where(c => c.Prey == null).Select(c => c.Body.Position.DistanceTo(player)).DefaultIfEmpty(float.MaxValue).Min();

        /// <summary>racing are the rivals of a race. Returns the takedowns since the last frame.</summary>
        public List<TakedownKind> Update(int now, float dt, Ped player, Pursuit state, IReadOnlyList<Rival> racing, HeatConfig config, int heat)
        {
            Vehicle ride = player.CurrentVehicle;
            Entity target = (Entity)ride ?? player;
            if (ride != null && ride.Model.Hash != rideModel)
            {
                rideModel = ride.Model.Hash;
                rideTop = Rival.LimitsOf(ride.Model).Top;
            }
            foreach (Cop gone in cops.Where(c => !c.Exists).ToList())
            {
                Remove(gone, "gone", true);
            }
            foreach (Cop cop in cops.Where(c => c.Condition.Disabled))
            {
                cop.UpdateFuse(now);
            }
            if (now >= nextMap)
            {
                nextMap = now + LookMs;
                playerOnMap = ride != null && CopDriver.OnMap(fleet, ride);
                ShareRivals(now, state, racing, target.Position, config);
                foreach (Cop cop in Active)
                {
                    cop.OnMap = CopDriver.OnMap(fleet, cop.Car);
                    cop.PreyOnMap = cop.Prey != null && CopDriver.OnMap(fleet, cop.Prey.Car);
                }
            }
            UpdateHelicopter(now, dt, target, state, config, heat);
            Inform(now, dt, target, state, config, heat);
            float weather = fleet.Config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
            var takedowns = new List<TakedownKind>();
            int slot = 0;
            foreach (Cop cop in Active.OrderBy(c => c.Car.Position.DistanceToSquared(target.Position)).ToList())
            {
                if (CheckCondition(cop, now, dt, player, target, config) is TakedownKind kind)
                {
                    takedowns.Add(kind);
                }
                if (!cop.Condition.Disabled)
                {
                    cop.Update(dt);
                    cop.SetDamage(now, target, NearRange);
                    Look(cop, now, target, state, config, heat);
                    Rival prey = cop.Prey;
                    Vehicle chased = prey?.Car ?? ride;
                    // A move goes on to its end, such as a block with the player in its blind spot.
                    bool knows = state == Pursuit.Chase && (cop.Knows(now, config.LostAfter) || cop.Attacking);
                    if (state == Pursuit.Chase && prey == null && !cop.Attacking && IsInFront(cop, ride) && (!knows || cop.Car.Position.DistanceTo(ride.Position) > JoinRange))
                    {
                        // Drives on until the player comes.
                        cop.Ahead = true;
                        knows = false;
                    }
                    bool chases = chased != null && state == Pursuit.Chase && (prey != null || knows);
                    if (knows && prey == null)
                    {
                        cop.Chases(now);
                        cop.Forget();
                    }
                    // One car after a rival can always attack.
                    bool attacker = prey != null || cop.Attacking || cops.Count(c => c.Prey == null && c.Attacking) < config.Attackers[heat];
                    CopTask was = cop.Task;
                    if (chases && cop.TakesRoad(now, dt, chased, prey != null ? cop.PreyOnMap : playerOnMap))
                    {
                        cop.DriveRoad(now, dt, chased, rideTop, fleet, config, heat, attacker, prey != null ? 0 : slot++, weather, log);
                        if (was != CopTask.Road)
                        {
                            cop.SetSiren(true, true);
                        }
                    }
                    else
                    {
                        cop.LeaveRoad();
                        if (chases)
                        {
                            cop.ChaseSlow(now, dt, prey?.Driver ?? player, chased, config, heat, attacker, random);
                            if (was != CopTask.Chase && was != CopTask.Ram && was != CopTask.Block)
                            {
                                cop.SetSiren(true, true);
                            }
                        }
                        else
                        {
                            cop.StopAttack();
                            Direct(cop, now, player, state, knows);
                        }
                    }
                    cop.ShowBlip(config.CopBlips, state == Pursuit.Chase || state == Pursuit.Escaping, now);
                }
            }
            if (PlayerSeen || state == Pursuit.Patrol)
            {
                lastSeen = target.Position;
                lastWay = target.Velocity;
            }
            if (now >= nextTry)
            {
                nextTry = now + TryMs;
                Clean(now, target, state, config);
                Fill(now, target, state, config, heat);
            }
            return takedowns;
        }

        /// <summary>On the freeway, ahead of the player and going their way.</summary>
        bool IsInFront(Cop cop, Vehicle ride) => ride != null && playerOnMap && cop.OnMap && cop.Driving && cop.IsAheadOf(ride);

        /// <summary>From its Heat level, a helicopter comes for a time; while it sees the player, every police car knows where they are.</summary>
        void UpdateHelicopter(int now, float dt, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            Heli.Update(dt, state == Pursuit.Chase && heat >= config.HeliFrom, state != Pursuit.Patrol, config.HeliTime, config.HeliEvery);
            if (Heli.On)
            {
                helicopter.Call(target);
            }
            else
            {
                helicopter.Leave(now, target);
            }
            helicopter.Update(now, dt, target, state, area.Middle, config);
            if (helicopter.Sees)
            {
                foreach (Cop cop in Active)
                {
                    cop.Tell(now);
                }
            }
        }

        /// <summary>What police without sight of the player go by: the radio in a chase, and the area to search after it.</summary>
        void Inform(int now, float dt, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            bool searching = state == Pursuit.Escaping || state == Pursuit.Searching, searched = before == Pursuit.Escaping || before == Pursuit.Searching;
            if (state != before)
            {
                if (searching != searched)
                {
                    cops.ForEach(c => c.Forget());
                }
                if (state != Pursuit.Chase)
                {
                    radio.Clear();
                }
                if (searching && !searched)
                {
                    area.Begin(now, lastSeen, lastWay);
                }
                before = state;
            }
            if (searching)
            {
                area.Update(now, dt, target.Position);
            }
            else if (state == Pursuit.Chase && radio.Update(now, PlayerSeen, target.Position, target.Velocity, helicopter.Sees ? HeliEvery : config.RadioEvery, helicopter.Sees ? 0f : config.RadioError))
            {
                SendAhead(now, config, heat);
            }
        }

        /// <summary>After a report, sends cars that are ahead of the player already farther ahead, up to the Heat level's number.</summary>
        void SendAhead(int now, HeatConfig config, int heat)
        {
            Vector3 way = Flatland.Flat(radio.Velocity);
            if (radio.Velocity.Length() < 3f || !PlaceAhead(radio.Seen, way, Math.Max(AheadLeast, Math.Min(AheadMost, radio.Velocity.Length() * AheadTime)), out Vector3 place))
            {
                return;
            }
            float left = radio.Seen.DistanceTo(place);
            foreach (Cop cop in Active.Where(c => c.Ahead && Vector3.Dot(c.Car.Position - radio.Seen, way) < 0f))
            {
                cop.Forget();
            }
            IEnumerable<Cop> able = Active.Where(c => c.Prey == null && c.Driving && !c.Ahead && !c.Knows(now, config.LostAfter) && c.Car.Position.DistanceTo(place) < left * 0.8f);
            foreach (Cop cop in able.OrderBy(c => c.Car.Position.DistanceTo(place)).Take(Math.Max(0, config.Ahead[heat] - Active.Count(c => c.Ahead))).ToList())
            {
                cop.Ahead = true;
                log(I($"cop {cop.Id} sent ahead: {cop.Car.Position.DistanceTo(place):0} m to go, {left:0} m ahead of the player"));
            }
            foreach (Cop cop in Active.Where(c => c.Ahead))
            {
                cop.Goal = place;
            }
        }

        /// <summary>A place on the player's road ahead of them, where they go if they go straight on.</summary>
        bool PlaceAhead(Vector3 from, Vector3 way, float distance, out Vector3 place)
        {
            if (fleet.Map.Find(from, way, OnRoad, out MapRoad road, out float along))
            {
                place = fleet.Map.NodeAhead(road, along, distance).Position;
                return true;
            }
            return GameApi.TrafficHeading(from + way * distance, out _, out place);
        }

        /// <summary>In a race with a chase on, one police car goes after each rival, and at least one that sees the player, or is the closest, stays with them.</summary>
        void ShareRivals(int now, Pursuit state, IReadOnlyList<Rival> racing, Vector3 player, HeatConfig config)
        {
            List<Rival> rivals = state == Pursuit.Chase ? racing.Where(r => r.Car.Position.DistanceTo(player) < RivalRange).ToList() : new List<Rival>();
            foreach (Cop cop in cops.Where(c => c.Prey != null))
            {
                if (!rivals.Contains(cop.Prey) || !cop.Driving || cop.Stuck > StuckTime || cop.Car.Position.DistanceTo(cop.Prey.Car.Position) > RivalChase.Lost)
                {
                    log(I($"cop {cop.Id} leaves rival {cop.Prey.Id}"));
                    cop.Prey = null;
                }
            }
            List<Cop> own = Active.Where(c => c.Prey == null).ToList();
            if (own.Count == 0)
            {
                Cop back = Active.OrderBy(c => c.Car.Position.DistanceTo(player)).FirstOrDefault();
                if (back != null)
                {
                    back.Prey = null;
                }
                return;
            }
            Cop stays = own.OrderBy(c => c.Knows(now, config.LostAfter) ? 0 : 1).ThenBy(c => c.Car.Position.DistanceTo(player)).First();
            List<Cop> free = own.Where(c => c != stays && c.Driving && !c.Attacking).ToList();
            List<Rival> alone = rivals.Where(r => !cops.Any(c => c.Prey == r)).ToList();
            foreach ((int cop, int rival) in RivalChase.Share(free.Select(c => c.Car.Position).ToList(), alone.Select(r => r.Car.Position).ToList(), own.Count - 1))
            {
                free[cop].Prey = alone[rival];
                log(I($"cop {free[cop].Id} goes after rival {alone[rival].Id}"));
            }
        }

        /// <summary>Deletes every car.</summary>
        public void DeleteAll()
        {
            foreach (Cop cop in cops.ToList())
            {
                Remove(cop, "cleared", true);
            }
            Reset();
        }

        /// <summary>Deletes the cars out of view, and gives the others back to the game.</summary>
        public void ReleaseAll()
        {
            foreach (Cop cop in cops.ToList())
            {
                Remove(cop, "run ended", !cop.Exists || !PlayerView.Sees(cop.Car.Position));
            }
            Reset();
        }

        void Reset()
        {
            helicopter.Remove("cleared");
            Heli.Reset();
            carName = null;
            radio.Clear();
            before = Pursuit.Patrol;
        }

        /// <summary>Takes over a speed trap's car and officer, who have seen the player.</summary>
        public void Adopt(int now, int handle, HeatConfig config, int heat)
        {
            if (handle <= 0 || !(Entity.FromHandle(handle) is Vehicle car) || !car.Exists() || car.IsDead
                || !(car.Driver is Ped officer) || !officer.Exists() || officer.IsDead)
            {
                log("speed trap's officer not taken over");
                return;
            }
            GameApi.Claim(car);
            GameApi.Claim(officer);
            car.IsPositionFrozen = false;
            Cop cop = Make(car, officer, config, heat);
            cop.Look(now, true);
            cop.NextLook = now + HandedMs;
            cops.Add(cop);
            log(I($"cop {cop.Id} taken over from a speed trap: {car.DisplayName}"));
        }

        Cop Make(Vehicle car, Ped officer, HeatConfig config, int heat)
        {
            var cop = new Cop(nextId++, car, officer, config, heat, rideTop);
            CarLimits own = Rival.LimitsOf(car.Model), limits = cop.LimitsNow(config, heat, rideTop);
            log(I($"cop {cop.Id}, {car.DisplayName}: {Rival.MassOf(car.Model):0} kg, {own.Top * ToKmh:0} km/h, grip {own.Grip:0.0}; up to {limits.Top * ToKmh:0} km/h, {limits.Accel:0.0} m/s2, grip {limits.Grip:0.0} after the player's {rideTop * ToKmh:0} km/h"));
            return cop;
        }

        /// <summary>No new cars for a time, ms.</summary>
        public void Hold(int now, int ms) => nextSpawn = now + ms;

        /// <summary>The kind of takedown in the frame the car is disabled in, where it is one.</summary>
        TakedownKind? CheckCondition(Cop cop, int now, float dt, Ped player, Entity target, HeatConfig config)
        {
            if (HitBy(cop.Car, target, true) || HitBy(cop.Car, player, true) || HitBy(cop.Officer, player, true))
            {
                bool weapon = IsWeapon(cop, player, target);
                cop.Condition.Contact(weapon);
                if (!weapon)
                {
                    cop.Hit();
                }
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, cop.Car.Handle);
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, cop.Officer.Handle);
            }
            bool after = cop.Task == CopTask.Road || cop.Task == CopTask.Chase || cop.Task == CopTask.Ram || cop.Task == CopTask.Block;
            bool holding = !cop.Driving || !after || cop.Car.Position.DistanceTo(target.Position) < Beside;
            if (!cop.Condition.Update(dt, cop.Car.IsDead ? 0f : cop.Car.BodyHealth, cop.Car.Speed, cop.Car.IsUpsideDown, holding, cop.Officer.IsDead || cop.Car.IsDead, config))
            {
                return null;
            }
            TakedownKind? kind = cop.Condition.IsTakedown(config) ? cop.Condition.ByWeapon ? TakedownKind.Shot : TakedownKind.Rammed
                : cop.Prey == null && cop.Chased(now, CrashTime) ? TakedownKind.Clean : (TakedownKind?)null;
            log(I($"cop {cop.Id} disabled{(kind.HasValue ? ", takedown: " + kind : "")}: {cop.Doing}, body {cop.Car.BodyHealth:0}, engine {cop.Car.EngineHealth:0}, {cop.Car.Speed * ToKmh:0} km/h, {cop.Car.Position.DistanceTo(target.Position):0} m away, on its roof {cop.Car.IsUpsideDown}, officer dead {cop.Officer.IsDead}"));
            cop.Disable(now);
            if (kind.HasValue && kind != TakedownKind.Clean && config.Explode)
            {
                cop.LightFuse(now);
            }
            return kind;
        }

        /// <summary>orCar counts damage by the attacker's car, too.</summary>
        static bool HitBy(Entity victim, Entity attacker, bool orCar) =>
            Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, victim.Handle, attacker.Handle, orCar);

        /// <summary>Whether the player's hit was a weapon's, and not their car's.</summary>
        static bool IsWeapon(Cop cop, Ped player, Entity target)
        {
            if (!(target is Vehicle) || cop.Car.Position.DistanceTo(target.Position) > RamReach)
            {
                return true;
            }
            return !Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, cop.Car.Handle, target.Handle) && (HitBy(cop.Car, player, false) || HitBy(cop.Officer, player, false));
        }

        static void Look(Cop cop, int now, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            if (now < cop.NextLook)
            {
                return;
            }
            const int MapAndObjects = 17;
            cop.NextLook = now + LookMs;
            bool chasing = state == Pursuit.Chase && cop.Knows(now, config.LostAfter);
            bool reaches = CopSight.Reaches(cop.Body.Position, cop.Body.ForwardVector, target.Position, config.View[heat], chasing);
            cop.InTheOpen = (reaches || cop.Body.Position.DistanceTo(target.Position) < config.CopHealth)
                && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, cop.Body.Handle, target.Handle, MapAndObjects);
            cop.Look(now, reaches && cop.InTheOpen);
        }

        /// <summary>Orders for those not after a car: on patrol, by radio, in a search, and for a player on foot. knows is whether it sees the player in a chase.</summary>
        void Direct(Cop cop, int now, Ped player, Pursuit state, bool knows)
        {
            CopTask was = cop.Task;
            if (state == Pursuit.Chase)
            {
                if (knows)
                {
                    bool close = cop.Body.Position.DistanceTo(player.Position) < FightRange;
                    cop.Order(close ? CopTask.Fight : CopTask.Respond, player, player.Position, now);
                }
                else if (cop.Ahead && (cop.OnMap || !cop.Goal.HasValue))
                {
                    cop.Order(CopTask.Ahead, player, Vector3.Zero, now);
                }
                else if (radio.Heard)
                {
                    cop.Order(CopTask.Respond, player, cop.Ahead ? cop.Goal.Value : radio.PlaceFor(cop.Id), now);
                }
                else
                {
                    cop.Order(CopTask.Patrol, player, Vector3.Zero, now);
                }
            }
            else if (state == Pursuit.Patrol)
            {
                cop.Order(CopTask.Patrol, player, Vector3.Zero, now);
            }
            else
            {
                Search(cop, now, player);
            }
            if (cop.Task != was)
            {
                bool called = cop.Task != CopTask.Patrol;
                cop.SetSiren(called, called && state == Pursuit.Chase);
            }
        }

        /// <summary>Each car goes from place to place in the area, away from the others.</summary>
        void Search(Cop cop, int now, Ped player)
        {
            if (cop.Goal is Vector3 goal && (now > cop.GoalUntil || cop.Car.Position.DistanceTo2D(goal) < Reached))
            {
                area.Done(goal);
                cop.Goal = null;
            }
            if (!cop.Goal.HasValue)
            {
                Vector3 place = area.Pick(Active.Where(c => c != cop && c.Goal.HasValue).Select(c => c.Goal.Value).ToList());
                cop.Goal = GameApi.TrafficHeading(place, out _, out Vector3 node) ? node : place;
                cop.GoalUntil = now + SearchMs;
            }
            cop.Order(CopTask.Search, player, cop.Goal.Value, now);
        }

        /// <summary>Removes old wrecks, far patrols, and cars that lost the player and are far behind or stuck.</summary>
        void Clean(int now, Entity target, Pursuit state, HeatConfig config)
        {
            foreach (Cop cop in cops.ToList())
            {
                float distance = cop.Car.Position.DistanceTo(target.Position);
                if (cop.Condition.Disabled)
                {
                    if (now - cop.DisabledAt > KeepWreckMs || distance > WreckRange)
                    {
                        Remove(cop, "wreck", !PlayerView.Sees(cop.Car.Position));
                    }
                    continue;
                }
                if (cop.Prey != null || cop.Saw(now, config.LostAfter))
                {
                    continue;
                }
                bool chase = state == Pursuit.Chase, stuck = chase && !cop.Ahead && cop.Driving && cop.Stuck > StuckTime && distance > StuckRange;
                if ((stuck || distance > (chase ? config.GiveUp : PatrolEnd)) && !PlayerView.Sees(cop.Car.Position))
                {
                    Remove(cop, I($"{(stuck ? "stuck" : "far away")}, {distance:0} m"), true);
                }
            }
        }

        /// <summary>
        /// Creates a car when there are too few: on patrol, around the player; in a chase, once it's on the radio, on the road
        /// ahead of a fast player, or around a slow one.
        /// </summary>
        void Fill(int now, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            bool chase = state == Pursuit.Chase;
            int wanted = state == Pursuit.Patrol ? config.Patrols[heat] : chase && PlayerSeen && radio.Heard ? config.Cops[heat] : 0;
            if (now < nextSpawn || Active.Count() >= wanted || !Load(now, config.Cars[heat]))
            {
                return;
            }
            bool ahead = chase && playerOnMap && target.Speed > FastPlayer;
            Vector3 position;
            float heading;
            if (!(ahead ? OnRoadAhead(target, config, out position, out heading) : Around(target, config, out position, out heading)))
            {
                return;
            }
            Vehicle car = GameApi.CreateVehicle(new Model(carName), position, heading);
            Ped officer = car == null ? null : GameApi.CreateCop(car, new Model(OfficerFor(carName)));
            if (officer == null)
            {
                car?.Delete();
                return;
            }
            GameApi.Claim(car);
            GameApi.Claim(officer);
            Cop cop = Make(car, officer, config, heat);
            cop.Ahead = ahead;
            car.Velocity = car.ForwardVector * (ahead ? AheadStart : Start);
            cops.Add(cop);
            log(I($"cop {cop.Id} created: {carName}, {state}{(ahead ? ", ahead" : "")}, {position.DistanceTo(target.Position):0} m away"));
            carName = null;
            nextSpawn = now + (chase ? (int)(config.BackupEvery * 1000f) : random.Next(LeastPatrolGapMs, MostPatrolGapMs));
        }

        /// <summary>Picks a car, and is true once it and its officer are loaded.</summary>
        bool Load(int now, string[] cars)
        {
            if (carName == null)
            {
                List<string> usable = cars.Where(c => new Model(c).IsInCdImage && new Model(c).IsVehicle).ToList();
                if (usable.Count == 0)
                {
                    return false;
                }
                carName = usable[random.Next(usable.Count)];
                loadStart = now;
            }
            bool car = GameApi.Load(new Model(carName)), officer = GameApi.Load(new Model(OfficerFor(carName)));
            if (car && officer)
            {
                return true;
            }
            if (now - loadStart > LoadMs)
            {
                log("not loaded: " + carName);
                carName = null;
            }
            return false;
        }

        public static string OfficerFor(string car)
        {
            string name = car.ToLowerInvariant();
            return name.Contains("sheriff") ? "s_m_y_sheriff_01" : name.StartsWith("fbi", StringComparison.Ordinal) ? "s_m_m_fibsec_01" : "s_m_y_cop_01";
        }

        /// <summary>The closest a car can appear, m: farther from a fast player, who is there sooner.</summary>
        static float NearestStart(Entity target, HeatConfig config) => Math.Max(config.AppearFrom, Math.Min(FarStart, target.Speed * StartTime));

        /// <summary>A free place out of view on the player's road ahead, going their way.</summary>
        bool OnRoadAhead(Entity target, HeatConfig config, out Vector3 position, out float heading)
        {
            const float Step = 50f;
            position = Vector3.Zero;
            heading = 0f;
            if (!fleet.Map.Find(target.Position, Flatland.Flat(target.Velocity), OnRoad, out MapRoad road, out float along))
            {
                return false;
            }
            float least = NearestStart(target, config);
            for (float distance = least; distance <= least + StartSpan; distance += Step)
            {
                RoadNode node = fleet.Map.NodeAhead(road, along, distance);
                position = node.Beside(node.Lanes.Last);
                if (position.DistanceTo(target.Position) >= config.AppearFrom && IsFree(position, target.Position))
                {
                    heading = Roads.HeadingOf(node.Direction);
                    return true;
                }
            }
            return false;
        }

        /// <summary>A free place out of view on a road around the player, ahead when they're fast; one try at random.</summary>
        bool Around(Entity target, HeatConfig config, out Vector3 position, out float heading)
        {
            position = Vector3.Zero;
            heading = 0f;
            float least = NearestStart(target, config);
            GameApi.RequestNodes(target.Position, least + StartSpan);
            Vector3 way = target.Velocity;
            double angle = target.Speed > FastPlayer ? Math.Atan2(way.Y, way.X) + (random.NextDouble() * 2.0 - 1.0) * AheadAngle : random.NextDouble() * Math.PI * 2.0;
            double away = least + random.NextDouble() * StartSpan;
            Vector3 near = target.Position + new Vector3((float)(Math.Cos(angle) * away), (float)(Math.Sin(angle) * away), 0f);
            if (!GameApi.TrafficHeading(near, out heading, out Vector3 node))
            {
                return false;
            }
            double turn = heading * Math.PI / 180.0;
            position = node + new Vector3((float)Math.Cos(turn), (float)Math.Sin(turn), 0f) * LaneOffset;
            float distance = position.DistanceTo(target.Position);
            return distance >= config.AppearFrom && distance <= PatrolEnd - 100f && IsFree(position, target.Position);
        }

        static bool IsFree(Vector3 place, Vector3 player) =>
            World.GetNearbyVehicles(place, Clear).Length == 0 && (place.DistanceTo(player) > Unnoticed || !PlayerView.Sees(place));

        void Remove(Cop cop, string why, bool delete)
        {
            cops.Remove(cop);
            log(I($"cop {cop.Id} removed: {why}"));
            if (delete)
            {
                cop.Delete();
            }
            else
            {
                cop.Release();
            }
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
