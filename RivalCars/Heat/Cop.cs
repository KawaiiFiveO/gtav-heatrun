using System;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    enum CopTask { None, Patrol, Road, Chase, Ram, Block, Approach, Fight, Search, Return }

    /// <summary>A police car created by HeatRun, and its officer.</summary>
    sealed class Cop
    {
        const int NormalStyle = 786603, SwerveAroundAll = 786468;
        const float PatrolSpeed = 18f, ApproachSpeed = 35f, SearchSpeed = 25f;
        const int Red = 1, Blue = 3, FlashMs = 400;
        /// <summary>A car this slow isn't getting anywhere, m/s.</summary>
        const float StuckSpeed = 1f;
        /// <summary>After a road driver gave up, ms.</summary>
        const int NoRoadMs = 3000;
        /// <summary>From a takedown to the explosion, ms.</summary>
        const int FuseMs = 400;
        /// <summary>Damage factor away from the player, for crashes of its own.</summary>
        const float OwnDamage = 0.5f;
        /// <summary>After driving into the player, damage stays low for this long, ms: cars hit more than once in a crash.</summary>
        const int RamMs = 700;
        /// <summary>Highest engine power factor in the game's chase.</summary>
        const float MostPower = 2f;
        /// <summary>Changes of the damage factor smaller than this are left out.</summary>
        const float DamageStep = 0.1f;

        public readonly int Id;
        public readonly Vehicle Car;
        public readonly Ped Officer;
        public readonly CopCondition Condition;
        readonly float power, fullDamage, rammedDamage;
        Blip blip;
        int blipColor, nextOrder, explodeAt;
        float damage = OwnDamage;
        int lowUntil, noRoadUntil;
        CopDriver road;
        Style profile;
        CopTactics tactics;
        SlowTactics slow;
        readonly RoadChoice choice = new RoadChoice();
        /// <summary>Closing speeds toward each other before a hit, m/s.</summary>
        float playerClosing, copClosing;
        /// <summary>The chased car's, m/s.</summary>
        float rideSpeed;
        /// <summary>More engine power to catch up in the game's chase, as a share.</summary>
        float boost;
        Rival prey;

        public Cop(int id, Vehicle car, Ped officer, HeatConfig config, int heat)
        {
            Id = id;
            Car = car;
            Officer = officer;
            Condition = new CopCondition(car.BodyHealth);
            power = config.CopPower[heat];
            const int CanLeaveVehicle = 3, AlwaysFight = 5;
            fullDamage = config.Damage[heat];
            rammedDamage = config.RammedDamage;
            Function.Call(Hash.SET_VEHICLE_DAMAGE_SCALE, car.Handle, OwnDamage);
            Function.Call(Hash.MODIFY_VEHICLE_TOP_SPEED, car.Handle, power * 100f);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car.Handle, true, true, false);
            Function.Call(Hash.SET_PED_AS_COP, officer.Handle, true);
            Function.Call(Hash.SET_PED_KEEP_TASK, officer.Handle, true);
            Function.Call(Hash.SET_DRIVER_ABILITY, officer.Handle, 1f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, officer.Handle, 1f);
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, officer.Handle, CanLeaveVehicle, true);
            Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, officer.Handle, AlwaysFight, true);
            officer.Weapons.Give(WeaponHash.Pistol, 250, false, true);
        }

        public CopTask Task { get; private set; }

        /// <summary>At the last look.</summary>
        public bool Sees { get; set; }

        /// <summary>Game time, ms.</summary>
        public int NextLook { get; set; }

        /// <summary>On the way to the place it searches.</summary>
        public bool Searching { get; private set; }

        public int DisabledAt { get; private set; }

        /// <summary>Time a car told to drive has stood still, s.</summary>
        public float Stuck { get; private set; }

        public bool Exists => Car.Exists() && Officer.Exists();

        /// <summary>For the log and the overlay.</summary>
        public string Doing => (prey != null ? "Rival:" : "") + (road != null ? "Road:" + road.Move : Task.ToString());

        /// <summary>A rival it chases in place of the player; null for none.</summary>
        public Rival Prey
        {
            get => prey;
            set
            {
                if (value != prey)
                {
                    prey = value;
                    slow?.Stop();
                    LeaveRoad();
                    // The next order is given even if it's the same task.
                    Task = CopTask.None;
                }
            }
        }

        /// <summary>Prey is on a road of the map, at the last look.</summary>
        public bool PreyOnMap { get; set; }

        /// <summary>In an attack.</summary>
        public bool Attacking => road != null ? road.Attacking : slow != null && slow.Attacking;

        /// <summary>On a road of the map, at the last look.</summary>
        public bool OnMap { get; set; }

        public bool Driving => Officer.IsInVehicle(Car);

        /// <summary>The officer once out of the car.</summary>
        public Entity Body => Driving ? (Entity)Car : Officer;

        /// <summary>Sets the damage factor for the next hit: the Heat level's near the player only, and less for driving into them.</summary>
        public void SetDamage(int now, Entity player, float nearRange)
        {
            Vector3 to = player.Position - Car.Position;
            float distance = to.Length(), factor = OwnDamage;
            if (distance < nearRange)
            {
                Vector3 way = to / Math.Max(0.1f, distance);
                playerClosing = -Vector3.Dot(player.Velocity, way);
                copClosing = Vector3.Dot(Car.Velocity, way);
                factor = HitDamage.Factor(fullDamage, rammedDamage, player.Speed * 3.6f, playerClosing, copClosing);
                if (factor < damage)
                {
                    lowUntil = now + RamMs;
                }
                else if (now < lowUntil)
                {
                    return;
                }
            }
            if (Math.Abs(factor - damage) >= DamageStep)
            {
                damage = factor;
                Function.Call(Hash.SET_VEHICLE_DAMAGE_SCALE, Car.Handle, factor);
            }
        }

        /// <summary>Call each frame while the car can drive.</summary>
        public void Update(float dt)
        {
            if (!Driving)
            {
                Stuck = 0f;
                return;
            }
            if (road != null)
            {
                Stuck = Car.Speed < StuckSpeed ? Stuck + dt : 0f;
                return;
            }
            if (Task != CopTask.Patrol)
            {
                Function.Call(Hash.SET_VEHICLE_CHEAT_POWER_INCREASE, Car.Handle, Math.Min(MostPower, 1f + power + boost));
            }
            Stuck = Car.Speed < StuckSpeed ? Stuck + dt : 0f;
            KeepGear();
        }

        /// <summary>Whether to drive by RoadDriver in this chase, rather than by the game's task.</summary>
        public bool TakesRoad(int now, float dt, Vehicle player, bool playerOnMap)
        {
            const float Near = 120f;
            Vector3 gap = player.Position - Car.Position, way = CopDriver.WayOf(Car);
            bool near = gap.Length() < Near;
            return choice.Update(dt, OnMap && Driving && now >= noRoadUntil, playerOnMap, player.Speed * 3.6f, near ? Vector3.Dot(gap, way) : 0f,
                near ? Vector3.Dot(way, CopDriver.WayOf(player)) : 1f);
        }

        /// <summary>One frame on the freeway after the player. slot is the place in line by distance.</summary>
        public void DriveRoad(int now, float dt, Vehicle player, Fleet fleet, HeatConfig config, int heat, bool attacker, int slot, float weather, Action<string> log)
        {
            slow?.Stop();
            if (road == null)
            {
                profile = profile ?? CopDriver.Pick(fleet, config);
                tactics = tactics ?? new CopTactics(config, heat, fleet.Random);
                road = new CopDriver(fleet, Id, Car, Officer, config, heat, profile, tactics, log);
                Task = CopTask.Road;
            }
            tactics.Heat = heat;
            road.Update(now, dt, player, attacker, slot, weather);
            if (road.Wrecked)
            {
                Condition.Break();
            }
            if (road.Lost)
            {
                noRoadUntil = now + NoRoadMs;
                choice.Set(false);
                LeaveRoad();
            }
        }

        /// <summary>One frame of the game's chase, with attacks near a slow player. player is the ped driving ride.</summary>
        public void ChaseSlow(int now, float dt, Ped player, Vehicle ride, HeatConfig config, int heat, bool attacker, Random random)
        {
            slow = slow ?? new SlowTactics(config, random);
            bool touching = Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, Car.Handle, ride.Handle);
            slow.Update(dt, ride.Speed * 3.6f, Car.Position.DistanceTo(ride.Position), attacker && Driving, touching, heat);
            rideSpeed = ride.Speed;
            boost = CopTactics.BoostAt(config, heat, Car.Position.DistanceTo(ride.Position));
            Order(slow.Move == SlowMove.Ram ? CopTask.Ram : slow.Move == SlowMove.Block ? CopTask.Block : CopTask.Chase, player, Vector3.Zero, now);
        }

        /// <summary>No chase now.</summary>
        public void StopAttack()
        {
            slow?.Stop();
            boost = 0f;
        }

        /// <summary>The game's tasks drive again.</summary>
        public void LeaveRoad()
        {
            if (road != null)
            {
                road = null;
                Task = CopTask.None;
            }
        }

        /// <summary>The player drove into the car.</summary>
        public void Hit() => road?.Knock(HitDamage.Knock(playerClosing, copClosing));

        /// <summary>
        /// Gives a task when it's another one than before, or to a place that moves, every few seconds. An officer out of the
        /// car gets back in first, aside from a fight.
        /// </summary>
        public void Order(CopTask task, Ped player, Vector3 place, int now)
        {
            if (task != CopTask.Fight && !Driving)
            {
                task = CopTask.Return;
            }
            bool attack = task == CopTask.Ram || task == CopTask.Block;
            bool again = (attack || task == CopTask.Approach || task == CopTask.Return) && now >= nextOrder;
            if (task == Task && !again)
            {
                return;
            }
            Task = task;
            Searching = task == CopTask.Search;
            nextOrder = now + (attack ? 1500 : 4000);
            int officer = Officer.Handle, car = Car.Handle;
            switch (task)
            {
                case CopTask.Patrol:
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, officer, car, PatrolSpeed, NormalStyle);
                    break;
                case CopTask.Chase:
                    const int Ram = 1;
                    Function.Call(Hash.TASK_VEHICLE_CHASE, officer, player.Handle);
                    Function.Call(Hash.SET_TASK_VEHICLE_CHASE_BEHAVIOR_FLAG, officer, Ram, true);
                    Function.Call(Hash.SET_TASK_VEHICLE_CHASE_IDEAL_PURSUIT_DISTANCE, officer, 0f);
                    break;
                case CopTask.Ram:
                case CopTask.Block:
                    const int RamMission = 2, BlockMission = 3;
                    // Straight at the player from this close, off the road's nodes, m; and faster than them, m/s.
                    const float Straight = 80f, Faster = 9f, Least = 14f, Most = 40f;
                    Function.Call(Hash.TASK_VEHICLE_MISSION_PED_TARGET, officer, car, player.Handle, task == CopTask.Ram ? RamMission : BlockMission,
                        Math.Max(Least, Math.Min(Most, rideSpeed + Faster)), SwerveAroundAll, 0f, Straight, true);
                    break;
                case CopTask.Approach:
                case CopTask.Search:
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, officer, car, place.X, place.Y, place.Z,
                        task == CopTask.Approach ? ApproachSpeed : SearchSpeed, SwerveAroundAll, 15f);
                    break;
                case CopTask.Fight:
                    const int Threat = 16;
                    Function.Call(Hash.TASK_COMBAT_PED, officer, player.Handle, 0, Threat);
                    break;
                case CopTask.Return:
                    const int DriverSeat = -1, Normal = 1;
                    Function.Call(Hash.TASK_ENTER_VEHICLE, officer, car, 15000, DriverSeat, 2f, Normal, 0);
                    break;
            }
        }

        /// <summary>After a search has reached its place.</summary>
        public void Wander()
        {
            Searching = false;
            Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, Officer.Handle, Car.Handle, SearchSpeed, SwerveAroundAll);
        }

        /// <summary>Lights, and the siren's sound.</summary>
        public void SetSiren(bool lights, bool sound)
        {
            GameApi.SetSiren(Car, lights);
            Function.Call(Hash.SET_VEHICLE_HAS_MUTED_SIRENS, Car.Handle, !sound);
        }

        /// <summary>Blue, or red and blue in turn.</summary>
        public void ShowBlip(bool shown, bool flashing, int now)
        {
            if (!shown)
            {
                RemoveBlip();
                return;
            }
            if (blip == null || !blip.Exists())
            {
                blip = Car.AddBlip();
                if (blip == null)
                {
                    return;
                }
                blipColor = 0;
                Function.Call(Hash.SET_BLIP_SCALE, blip.Handle, 0.8f);
                Function.Call(Hash.SET_BLIP_AS_SHORT_RANGE, blip.Handle, true);
            }
            int color = flashing && (now / FlashMs + Id) % 2 == 0 ? Red : Blue;
            if (color != blipColor)
            {
                blipColor = color;
                Function.Call(Hash.SET_BLIP_COLOUR, blip.Handle, color);
            }
        }

        /// <summary>Stops the car for good.</summary>
        public void Disable(int now)
        {
            Prey = null;
            LeaveRoad();
            DisabledAt = now;
            Sees = false;
            Task = CopTask.None;
            RemoveBlip();
            SetSiren(false, false);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, Car.Handle, false, true, true);
            Function.Call(Hash.SET_VEHICLE_UNDRIVEABLE, Car.Handle, true);
            if (!Officer.IsDead)
            {
                Function.Call(Hash.CLEAR_PED_TASKS, Officer.Handle);
            }
        }

        /// <summary>Explodes the car soon.</summary>
        public void LightFuse(int now) => explodeAt = now + FuseMs;

        /// <summary>Call each frame once disabled.</summary>
        public void UpdateFuse(int now)
        {
            if (explodeAt > 0 && now >= explodeAt && Car.Exists())
            {
                explodeAt = 0;
                Function.Call(Hash.EXPLODE_VEHICLE, Car.Handle, true, false);
            }
        }

        public void MoveTo(Vector3 position, float heading, float speed)
        {
            Car.Position = position;
            Car.Heading = heading;
            Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, Car.Handle, 5f);
            Car.Velocity = Car.ForwardVector * speed;
            Stuck = 0f;
            road = null;
            // The task starts over from here.
            Task = CopTask.None;
        }

        public void Delete()
        {
            RemoveBlip();
            if (Officer != null && Officer.Exists())
            {
                Officer.Delete();
            }
            if (Car.Exists())
            {
                Car.Delete();
            }
        }

        /// <summary>Gives both back to the game, driving on.</summary>
        public void Release()
        {
            RemoveBlip();
            LeaveRoad();
            if (Exists && !Condition.Disabled)
            {
                SetSiren(false, false);
                if (Driving)
                {
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, Officer.Handle, Car.Handle, PatrolSpeed, NormalStyle);
                }
                else
                {
                    Function.Call(Hash.CLEAR_PED_TASKS, Officer.Handle);
                }
            }
            GameApi.Release(Officer);
            GameApi.Release(Car);
        }

        void RemoveBlip()
        {
            if (blip != null && blip.Exists())
            {
                blip.Delete();
            }
            blip = null;
        }

        /// <summary>A car moved at speed can stay in gear 0, reverse, which slows it down.</summary>
        void KeepGear()
        {
            if (Car.CurrentGear == 0 && Vector3.Dot(Car.Velocity, Car.ForwardVector) > 5f)
            {
                int gear = Math.Max(1, Math.Min(Car.HighGear, (int)(Car.Speed / 12f) + 1));
                Car.CurrentGear = gear;
                Car.NextGear = gear;
            }
        }
    }
}
