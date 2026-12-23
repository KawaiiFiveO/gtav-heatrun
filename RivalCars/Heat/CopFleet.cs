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
    /// <summary>A run's police: creates and removes cars, looks for the player, and gives orders.</summary>
    sealed class CopFleet
    {
        const float ToKmh = 3.6f;
        const int LookMs = 200, TryMs = 250, LoadMs = 10000, SpawnGapMs = 2500, KeepWreckMs = 20000;
        /// <summary>Patrols start this far away, and are removed past PatrolEnd, m.</summary>
        const float PatrolNear = 300f, PatrolFar = 600f, PatrolEnd = 800f;
        /// <summary>Free of vehicles around a new car; to the right of a road node; a wreck is kept this close, m.</summary>
        const float Clear = 9f, LaneOffset = 3f, WreckRange = 150f;
        /// <summary>Officers get out this close to a player on foot; a place searched counts as reached, m.</summary>
        const float FightRange = 40f, Reached = 30f;
        /// <summary>A car is moved after standing still for this long out of view, s, and this far from the player, m.</summary>
        const float StuckTime = 5f, StuckRange = 40f;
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
        /// <summary>An officer handed over keeps the player in sight this long, ms.</summary>
        const int HandedMs = 2500;

        readonly List<Cop> cops = new List<Cop>();
        readonly PlayerTrail trail = new PlayerTrail();
        readonly Fleet fleet;
        readonly Random random;
        readonly Action<string> log;
        int nextId = 1, nextTry, nextSpawn, loadStart;
        string carName;
        Vector3 lastSeen;
        int nextMap;
        bool playerOnMap;

        /// <summary>fleet has the roads and profiles.</summary>
        public CopFleet(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            random = fleet.Random;
            this.log = log;
        }

        public IEnumerable<Cop> All => cops;

        public IEnumerable<Cop> Active => cops.Where(c => !c.Condition.Disabled);

        /// <summary>Any of them sees the player.</summary>
        public bool PlayerSeen => Active.Any(c => c.Sees);

        /// <summary>Distance to the nearest that can arrest the player, m; not those after rivals.</summary>
        public float Nearest(Vector3 player) => Active.Where(c => c.Prey == null).Select(c => c.Body.Position.DistanceTo(player)).DefaultIfEmpty(float.MaxValue).Min();

        /// <summary>racing are the rivals of a race. Returns the takedowns since the last frame: by the player's car, and with weapons.</summary>
        public (int Rammed, int Shot) Update(int now, float dt, Ped player, Pursuit state, IReadOnlyList<Rival> racing, HeatConfig config, int heat)
        {
            Vehicle ride = player.CurrentVehicle;
            Entity target = (Entity)ride ?? player;
            if (ride != null)
            {
                trail.Add(ride.Position, ride.Heading);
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
                ShareRivals(state, racing, target.Position);
                foreach (Cop cop in Active)
                {
                    cop.OnMap = CopDriver.OnMap(fleet, cop.Car);
                    cop.PreyOnMap = cop.Prey != null && CopDriver.OnMap(fleet, cop.Prey.Car);
                }
            }
            float weather = fleet.Config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
            int rammed = 0, shot = 0, slot = 0;
            foreach (Cop cop in Active.OrderBy(c => c.Car.Position.DistanceToSquared(target.Position)).ToList())
            {
                if (CheckCondition(cop, now, dt, player, target, config))
                {
                    rammed += cop.Condition.ByWeapon ? 0 : 1;
                    shot += cop.Condition.ByWeapon ? 1 : 0;
                }
                if (!cop.Condition.Disabled)
                {
                    cop.Update(dt);
                    cop.SetDamage(now, target, NearRange);
                    Look(cop, now, target, config.Sight[heat]);
                    Rival prey = cop.Prey;
                    Vehicle chased = prey?.Car ?? ride;
                    // One car after a rival can always attack.
                    bool attacker = prey != null || cop.Attacking || cops.Count(c => c.Prey == null && c.Attacking) < config.Attackers[heat];
                    if (state == Pursuit.Chase && chased != null && cop.TakesRoad(now, dt, chased, prey != null ? cop.PreyOnMap : playerOnMap))
                    {
                        bool started = cop.Task != CopTask.Road;
                        cop.DriveRoad(now, dt, chased, fleet, config, heat, attacker, prey != null ? 0 : slot++, weather, log);
                        if (started)
                        {
                            cop.SetSiren(true, true);
                        }
                    }
                    else
                    {
                        cop.LeaveRoad();
                        if (state == Pursuit.Chase && chased != null)
                        {
                            CopTask before = cop.Task;
                            cop.ChaseSlow(now, dt, prey?.Driver ?? player, chased, config, heat, attacker, random);
                            if (before == CopTask.None || before == CopTask.Patrol || before == CopTask.Search)
                            {
                                cop.SetSiren(true, true);
                            }
                        }
                        else
                        {
                            cop.StopAttack();
                            Direct(cop, now, player, state);
                        }
                    }
                    cop.ShowBlip(config.CopBlips, state != Pursuit.Patrol, now);
                }
            }
            if (PlayerSeen || state == Pursuit.Patrol)
            {
                lastSeen = target.Position;
            }
            if (now >= nextTry)
            {
                nextTry = now + TryMs;
                Clean(now, target, state, config);
                Fill(now, target, state, config, heat);
            }
            return (rammed, shot);
        }

        /// <summary>In a race with a chase on, one police car goes after each rival, and at least one stays with the player.</summary>
        void ShareRivals(Pursuit state, IReadOnlyList<Rival> racing, Vector3 player)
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
            List<Cop> free = own.Where(c => c.Driving && !c.Attacking).ToList();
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
            trail.Clear();
            carName = null;
        }

        /// <summary>Deletes the cars out of view, and gives the others back to the game.</summary>
        public void ReleaseAll()
        {
            foreach (Cop cop in cops.ToList())
            {
                Remove(cop, "run ended", !cop.Exists || !PlayerView.Sees(cop.Car.Position));
            }
            trail.Clear();
            carName = null;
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
            var cop = new Cop(nextId++, car, officer, config, heat) { Sees = true, NextLook = now + HandedMs };
            cops.Add(cop);
            log(I($"cop {cop.Id} taken over from a speed trap: {car.DisplayName}"));
        }

        /// <summary>No new cars for a time, ms.</summary>
        public void Hold(int now, int ms) => nextSpawn = now + ms;

        bool CheckCondition(Cop cop, int now, float dt, Ped player, Entity target, HeatConfig config)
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
            bool holding = !cop.Driving || cop.Task == CopTask.Patrol || cop.Car.Position.DistanceTo(target.Position) < Beside;
            if (!cop.Condition.Update(dt, cop.Car.IsDead ? 0f : cop.Car.BodyHealth, cop.Car.Speed, cop.Car.IsUpsideDown, holding, cop.Officer.IsDead || cop.Car.IsDead, config))
            {
                return false;
            }
            bool takedown = cop.Condition.IsTakedown(config);
            log(I($"cop {cop.Id} disabled{(takedown ? cop.Condition.ByWeapon ? ", takedown with a weapon" : ", takedown" : "")}: body {cop.Car.BodyHealth:0}, engine {cop.Car.EngineHealth:0}, {cop.Car.Speed * ToKmh:0} km/h, officer dead {cop.Officer.IsDead}"));
            cop.Disable(now);
            if (takedown && config.Explode)
            {
                cop.LightFuse(now);
            }
            return takedown;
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

        static void Look(Cop cop, int now, Entity target, float range)
        {
            if (now < cop.NextLook)
            {
                return;
            }
            const int MapAndObjects = 17;
            cop.NextLook = now + LookMs;
            cop.Sees = cop.Body.Position.DistanceTo(target.Position) <= range
                && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, cop.Body.Handle, target.Handle, MapAndObjects);
        }

        /// <summary>Orders with no chase, and for a player on foot.</summary>
        void Direct(Cop cop, int now, Ped player, Pursuit state)
        {
            CopTask before = cop.Task;
            switch (state)
            {
                case Pursuit.Patrol:
                    cop.Order(CopTask.Patrol, player, Vector3.Zero, now);
                    break;
                case Pursuit.Chase:
                    bool close = cop.Body.Position.DistanceTo(player.Position) < FightRange;
                    cop.Order(close ? CopTask.Fight : CopTask.Approach, player, player.Position, now);
                    break;
                default:
                    cop.Order(CopTask.Search, player, lastSeen, now);
                    if (cop.Task == CopTask.Search && cop.Searching && cop.Car.Position.DistanceTo(lastSeen) < Reached)
                    {
                        cop.Wander();
                    }
                    break;
            }
            if (cop.Task != before)
            {
                cop.SetSiren(state != Pursuit.Patrol, state == Pursuit.Chase);
            }
        }

        /// <summary>Removes far patrols and old wrecks, and moves cars left behind in a chase, while any sees the player.</summary>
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
                }
                else if (state == Pursuit.Chase && cop.Driving)
                {
                    bool late = cop.Prey == null && PlayerSeen && (distance > config.LeaveBehind || (cop.Stuck > StuckTime && distance > StuckRange));
                    if (late && !PlayerView.Sees(cop.Car.Position) && Behind(target, config.ComeFrom, config.LeaveBehind, out Vector3 position, out float heading))
                    {
                        log(I($"cop {cop.Id} moved closer: {distance:0} m to {position.DistanceTo(target.Position):0} m, {cop.Car.Speed * ToKmh:0} km/h"));
                        cop.MoveTo(position, heading, CopTactics.StartSpeed(target.Speed));
                    }
                }
                else if (distance > PatrolEnd && !PlayerView.Sees(cop.Car.Position))
                {
                    Remove(cop, "far away", true);
                }
            }
        }

        /// <summary>Creates a car when there are too few: on patrol, around the player; in a chase, behind, while any sees the player.</summary>
        void Fill(int now, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            int wanted = state == Pursuit.Patrol ? config.Patrols[heat] : state == Pursuit.Chase && PlayerSeen ? config.Cops[heat] : 0;
            if (now < nextSpawn || Active.Count() >= wanted || !Load(now, config.Cars[heat]))
            {
                return;
            }
            bool found = state == Pursuit.Chase ? Behind(target, config.ComeFrom, config.LeaveBehind, out Vector3 position, out float heading) : Around(target, out position, out heading);
            if (!found)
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
            var cop = new Cop(nextId++, car, officer, config, heat);
            car.Velocity = car.ForwardVector * (state == Pursuit.Chase ? CopTactics.StartSpeed(target.Speed) : 10f);
            cops.Add(cop);
            log(I($"cop {cop.Id} created: {carName}, {state}, {position.DistanceTo(target.Position):0} m away"));
            carName = null;
            nextSpawn = now + SpawnGapMs;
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

        /// <summary>A free place out of view where the player has been.</summary>
        bool Behind(Entity target, float least, float most, out Vector3 position, out float heading)
        {
            foreach ((Vector3 place, float way) in trail.Behind(target.Position, target.ForwardVector, least, most))
            {
                if (IsFree(place))
                {
                    position = place;
                    heading = way;
                    return true;
                }
            }
            position = Vector3.Zero;
            heading = 0f;
            return false;
        }

        /// <summary>A free place out of view on a road around the player, ahead when they're fast; one try at random.</summary>
        bool Around(Entity target, out Vector3 position, out float heading)
        {
            position = Vector3.Zero;
            heading = 0f;
            GameApi.RequestNodes(target.Position, PatrolFar);
            Vector3 way = target.Velocity;
            double angle = target.Speed > FastPlayer ? Math.Atan2(way.Y, way.X) + (random.NextDouble() * 2.0 - 1.0) * AheadAngle : random.NextDouble() * Math.PI * 2.0;
            double away = PatrolNear + random.NextDouble() * (PatrolFar - PatrolNear);
            Vector3 near = target.Position + new Vector3((float)(Math.Cos(angle) * away), (float)(Math.Sin(angle) * away), 0f);
            if (!GameApi.TrafficHeading(near, out heading, out Vector3 node))
            {
                return false;
            }
            double turn = heading * Math.PI / 180.0;
            position = node + new Vector3((float)Math.Cos(turn), (float)Math.Sin(turn), 0f) * LaneOffset;
            float distance = position.DistanceTo(target.Position);
            return distance >= PatrolNear && distance <= PatrolEnd && IsFree(position);
        }

        static bool IsFree(Vector3 place) => World.GetNearbyVehicles(place, Clear).Length == 0 && !PlayerView.Sees(place);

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
