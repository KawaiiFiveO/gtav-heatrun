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
    /// <summary>A rival: car, driver, its driving, and the run's results.</summary>
    sealed class Rival
    {
        public const float ToKmh = 3.6f;
        const int DriveMs = 200;
        /// <summary>Map isn't used for MapOffMs after MapMisses checks with no game node near the one MapCheck ahead, m.</summary>
        const float MapCheck = 60f, MapReach = 5f;
        const int MapMisses = 8, MapOffMs = 15000;
        /// <summary>Player's least speed to be followed, m/s, and checks on another road before that.</summary>
        const float FollowSpeed = 12f;
        const int FollowTicks = 2;
        /// <summary>Range for people on foot, and distance before a shortcut's streets to look for them, m.</summary>
        const float PedRange = 130f, StreetsNear = 150f;
        /// <summary>m.</summary>
        const float PedHalf = 0.5f;
        /// <summary>Nodes are requested this far around the car, each way, m.</summary>
        const float NodeArea = 600f;
        /// <summary>Put back on the road after standing this long, s, out of the player's sight and farther than ResetRange, m.</summary>
        const float ResetTime = 2.5f, ResetRange = 60f;
        /// <summary>Nudged vehicles' speed sideways, m/s.</summary>
        const float NudgeSpeed = 1.6f;
        /// <summary>A vehicle this slow stands, m/s.</summary>
        const float Standing = 2f;
        const float StuckSpeed = 20f / ToKmh, StuckTime = 10f;
        /// <summary>For the player's controls: steering at full lock, deg, and speed under which the handbrake brakes, m/s.</summary>
        const float FullLock = 30f, ReverseSpeed = 5f;
        const int HitGapMs = 1000, PlanMs = 100, BrakeLightMs = 250;
        /// <summary>Oncoming cars close at over 100 m/s.</summary>
        const float TrafficRange = 380f;
        /// <summary>
        /// Speed lost in one hit, m/s, that's a crash: the driver loses control for CrashTime, s, and the game's physics takes
        /// over. Running into traffic from behind takes more than a wall or a head-on hit. Over WreckLoss, the rival is out; police are
        /// sooner.
        /// </summary>
        const float CrashLoss = 14f, RearEndLoss = 24f, WreckLoss = 42f, PoliceWreckLoss = 28f, CrashTime = 3f;
        /// <summary>A contact within this time before a sudden stop makes it a crash; with none, it's a hold.</summary>
        const int ContactMs = 150;
        const string Solid = "something solid";
        /// <summary>Least distance from the player to drive through a vehicle, and past it before collision is back on, m.</summary>
        const float Unseen = 50f, Beside = 15f;
        /// <summary>For the log of a crash: range, m, and entities listed of each kind.</summary>
        const float CrashNear = 15f;
        const int Listed = 3;
        /// <summary>The player is close behind: this far, m, to the side by this at most, and over this speed, m/s. Felt over PressedTime, s.</summary>
        const float PressedRange = 50f, PressedSide = 12f, PressedSpeed = 20f, PressedTime = 2f;

        /// <summary>Its number in the log.</summary>
        public readonly int Id;
        /// <summary>Empty with no names to pick from.</summary>
        public readonly string Name;
        public readonly NameTag Tag = new NameTag();
        /// <summary>For the player to read.</summary>
        public readonly string CarName;
        public readonly Vehicle Car;
        public readonly Ped Driver;
        public readonly Style Setup;
        /// <summary>The player drives this car on autopilot: moved through their controls, and handed back at the end.</summary>
        readonly bool own;
        readonly bool tiresBurst;
        readonly HumanRoads human;
        readonly int seed;
        /// <summary>Route on the road map, and from the game's nodes when off it.</summary>
        public readonly RoutePlan Planned;
        public readonly Route Route = new Route();
        readonly Action<string> log;
        Blip blip;

        readonly RoomFinder rooms = new RoomFinder();
        readonly WallEnds walls;
        readonly Sightings sightings = new Sightings();
        readonly List<Vehicle> near = new List<Vehicle>(), ghosts = new List<Vehicle>();
        bool wandering, offHighway, onMap;
        bool follows;
        int mapMisses, mapOffUntil, partings;
        readonly Random random;
        float stuck, standing, lastSpeed, offTime, crashed, pressed;
        Vector3 wanted;
        int nextDrive, nextPlan, brakeLightsUntil, lastHit = -HitGapMs, lastContact = -ContactMs, heldSince = -1;
        Vector3 heldAt, lastPosition;

        /// <summary>Overrides the setup's speed, km/h; 0 for none.</summary>
        public float SlowTo;
        /// <summary>Set by its challenge: highest speed, m/s, and the point it keeps in line with.</summary>
        public float ChallengeCap = float.MaxValue;
        public Vector3? InLineWith;
        /// <summary>A police car of HeatRun's: with no road, someone else drives it.</summary>
        public bool Police;
        /// <summary>Police, with no road to follow here.</summary>
        public bool NoRoad { get; private set; }
        /// <summary>Roads of a race, kept to; null for none.</summary>
        public IReadOnlyList<MapRoad> RaceRoads;
        /// <summary>As RoadDriver's.</summary>
        public float Boost;
        /// <summary>Whose road it takes at forks; null for the player's.</summary>
        public Vehicle Followed;
        /// <summary>A vehicle driven into, not around; null for none.</summary>
        public Vehicle RamTarget;
        /// <summary>Null when it doesn't challenge the player.</summary>
        public Challenger Challenger;
        /// <summary>Null when it didn't spawn ahead of the player, or once they've caught up.</summary>
        public HeadStart HeadStart;
        /// <summary>Null when it has no radar detector.</summary>
        public RadarBrake Brake;
        public float Time, Distance, HighwayTime, AtSpeedTime, MaxSpeed, LimitKmh;
        /// <summary>Target speed now, km/h.</summary>
        public float Target;
        public int Hits, OffHighway, RouteEnds, Flags;
        public bool NodesLoaded, HitNow;
        public int Resets, Crashes, Holds;
        /// <summary>The game stopped the car with no contact, and hasn't let it go yet.</summary>
        public bool Held => heldSince >= 0;
        /// <summary>Speed it brakes to for radar, km/h, set from outside.</summary>
        public float SlowSpeed;
        /// <summary>Speed factor in curves.</summary>
        public float Weather = 1f;
        /// <summary>The body's angle to the road, deg.</summary>
        public float Tilt;
        public bool Pushing;
        /// <summary>Turning now, rad/s, positive left.</summary>
        public float YawRate { get; private set; }
        /// <summary>Share of the car's grip used to turn.</summary>
        public float GripUsed => Math.Abs(YawRate) * Car.Speed / Limits.Grip;
        public readonly CarLimits Limits;
        /// <summary>Null while there's no route, and the game drives.</summary>
        public RoadDriver Road { get; private set; }
        public bool OnMap => onMap;
        /// <summary>Chance of taking the player's road, 0 to 1.</summary>
        public float FollowChance;
        /// <summary>m.</summary>
        public float RouteLength => onMap ? Planned.Length : Route.Length;
        /// <summary>Why the run ended early; null while the rival drives.</summary>
        public string Wreck { get; private set; }

        /// <summary>The start animation drives the car; after it, its driver starts over from there.</summary>
        public bool Led
        {
            get => led;
            set
            {
                led = value;
                Road = null;
                nextDrive = 0;
                wanted = Vector3.Zero;
                lastPosition = Car.Position;
            }
        }

        bool led;

        /// <summary>scale is the speed of every rival, 1 for as it is; seed makes its own lines and mistakes; limits are the car's, with no scale.</summary>
        public Rival(int id, string name, Vehicle car, Ped driver, Style setup, HumanRoads human, RoadMap map, float scale, int seed, CarLimits limits, Action<string> log)
        {
            Id = id;
            Name = name;
            Car = car;
            CarName = Advantage.CarName(car.LocalizedName, car.DisplayName);
            Driver = driver;
            own = driver == Game.Player.Character;
            Setup = setup;
            this.human = human;
            // Not the same ways each time.
            Planned = new RoutePlan(map, seed ^ Game.GameTime);
            random = new Random(seed ^ Game.GameTime ^ 0x5bd1e995);
            this.seed = seed;
            this.log = message => log(Label + ": " + message);
            walls = new WallEnds(this.log);
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
            Function.Call(Hash.SET_PED_KEEP_TASK, driver.Handle, true);
            Function.Call(Hash.SET_DRIVER_ABILITY, driver.Handle, 1f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, driver.Handle, 1f);
            Function.Call(Hash.SET_ENTITY_LOAD_COLLISION_FLAG, car.Handle, true, 1);
            Limits = limits.Scaled(scale);
            tiresBurst = car.CanTiresBurst;
            car.CanTiresBurst = false;
            car.CanEngineDegrade = false;
            Function.Call(Hash.SET_VEHICLE_STRONG, car.Handle, true);
        }

        /// <summary>Debug: logs measured rooms that cut into the lanes.</summary>
        public void CheckRooms() => rooms.Check = new RoomCheck(Car, log);

        /// <summary>For the log and the screen.</summary>
        public string Label => string.Format(CultureInfo.InvariantCulture, Name.Length > 0 ? "rival {0} {1}" : "rival {0}", Id, Name);
        public float Kmh => Car.Speed * ToKmh;
        /// <summary>Highest speed set from outside, m/s.</summary>
        float Cap => Math.Min(Math.Min(SlowTo > 0f ? SlowTo / ToKmh : float.MaxValue, ChallengeCap), Math.Min(HeadStart?.Cap ?? float.MaxValue, Brake?.Cap ?? float.MaxValue));
        /// <summary>Speed with the road clear, m/s.</summary>
        public float Cruise => Limits.Top * Setup.Pace;

        public void ShowBlip(bool shown)
        {
            if (!shown)
            {
                RemoveBlip();
            }
            else if (blip == null && Car.Exists())
            {
                blip = Car.AddBlip();
                blip.Color = BlipColor.Orange;
                blip.Scale = 0.8f;
                blip.Name = Name.Length > 0 ? Name : "Rival";
            }
        }

        /// <summary>Share of the planned time survived, on highways, times average speed, less 5 for each hit.</summary>
        public float Score(float planned) =>
            Time <= 0f ? 0f : Distance / Time * ToKmh * (HighwayTime / Time) * Math.Min(1f, Time / planned) - 5f * Hits;

        /// <summary>Sets off at a speed, m/s. If the game stops the car while map collision loads, it's a hold, and the speed is kept.</summary>
        public void Start(float speed)
        {
            Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, Car.Handle, speed);
            wanted = Flatland.Flat(Car.ForwardVector) * speed;
            lastPosition = Car.Position;
        }

        public void Update(int now, float dt)
        {
            if (Wreck != null)
            {
                return;
            }
            Wreck = Wrecked(dt);
            if (Wreck != null)
            {
                log("ended: " + Wreck);
                return;
            }
            if (Led)
            {
                Measure(now, dt);
                return;
            }
            Vector3 position = Car.Position;
            NodesLoaded = GameApi.RequestNodes(position, NodeArea);
            CatchUp(position, dt);
            Listen(dt);
            Measure(now, dt);
            if (now >= nextDrive)
            {
                nextDrive = now + DriveMs;
                Drive(now, position);
            }
            Steer(now, dt);
            SkipGhosts();
        }

        void CatchUp(Vector3 position, float dt)
        {
            if (HeadStart == null)
            {
                return;
            }
            Entity player = (Entity)Game.Player.Character.CurrentVehicle ?? Game.Player.Character;
            float distance = position.DistanceTo(player.Position);
            HeadStart.Update(dt, distance, player.Speed);
            if (HeadStart.Over)
            {
                HeadStart = null;
                log(string.Format(CultureInfo.InvariantCulture, "speeds up: {0:0} m from the player, player {1:0} km/h, rival {2:0} km/h", distance, player.Speed * ToKmh, Kmh));
            }
        }

        /// <summary>What its detector picks up, band and segments first; null for nothing.</summary>
        public int[] Alert => Brake == null ? null : !own ? RadarLink.AlertFor(Car.Handle) : RadarLink.PlayerAlert is int[] alert && alert[1] > 0 ? alert : null;

        /// <summary>Brakes for what its detector picks up.</summary>
        void Listen(float dt)
        {
            int[] alert = Alert;
            if (Brake != null && Brake.Update(dt, alert, Car.Speed, SlowSpeed / ToKmh))
            {
                string heard = alert == null ? "quiet" : string.Format(CultureInfo.InvariantCulture, "{0} {1}", new[] { "K", "Ka", "Laser" }[alert[0]], alert[1]);
                log(string.Format(CultureInfo.InvariantCulture, "detector {0}: {1} at {2:0} km/h", heard, Brake.Braking ? "brakes" : Brake.Running ? "runs" : "speeds up", Kmh));
            }
        }

        string Wrecked(float dt)
        {
            if (!Car.Exists() || !Driver.Exists())
            {
                return "gone";
            }
            if (Driver.IsDead || !Driver.IsInVehicle(Car))
            {
                return "driver dead or out";
            }
            if (Car.IsDead || !Car.IsDriveable)
            {
                return "car wrecked";
            }
            stuck = Car.Speed < StuckSpeed ? stuck + dt : 0f;
            return stuck > StuckTime ? Car.IsUpsideDown ? "upside down" : "stopped" : null;
        }

        void Measure(int now, float dt)
        {
            float speed = Car.Speed;
            Time += dt;
            Distance += speed * dt;
            MaxSpeed = Math.Max(MaxSpeed, speed * ToKmh);
            if (Target > 0f && speed * ToKmh >= Target * 0.9f)
            {
                AtSpeedTime += dt;
            }
            HitNow = Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, Car.Handle);
            if (HitNow)
            {
                lastContact = now;
                if (now - lastHit >= HitGapMs)
                {
                    Hits++;
                    log(string.Format(CultureInfo.InvariantCulture, "hit {0}: {1:0} km/h before, {2:0} after, body {3:0}", Hits,
                        lastSpeed * ToKmh, speed * ToKmh, Car.BodyHealth));
                }
                lastHit = now;
            }
            lastSpeed = speed;
            if (Flags >= 0 && (Flags & RoadNode.HighwayFlag) != 0)
            {
                HighwayTime += dt;
                offTime = 0f;
                offHighway = false;
                return;
            }
            offTime += dt;
            if (offTime > 3f && !offHighway)
            {
                offHighway = true;
                OffHighway++;
                log(string.Format(CultureInfo.InvariantCulture, "off highway nodes: {0}, flags 0x{1:X}", GameApi.StreetName(Car.Position), Flags));
            }
        }

        /// <summary>
        /// A car's limits from the handling in use, so with a mod that changes it, they're that mod's. Crashes the game for a
        /// model with no handling data; only for classes rivals use.
        /// </summary>
        public static CarLimits LimitsOf(Model model)
        {
            float estimate = Function.Call<float>(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED, model.Hash);
            HandlingData handling = HandlingData.GetByVehicleModel(model);
            return handling.IsValid
                ? CarLimits.FromHandling(handling.InitialDriveForce, handling.InitialDriveMaxFlatVelocity, handling.BrakeForce, handling.TractionCurveMax, estimate)
                : CarLimits.FromHandling(0.33f, estimate / 1.15f, 0.8f, 2.2f, estimate);
        }

        /// <summary>kg; a usual car's with no handling data.</summary>
        public static float MassOf(Model model)
        {
            HandlingData handling = HandlingData.GetByVehicleModel(model);
            return handling.IsValid ? handling.Mass : 1600f;
        }

        /// <summary>False with no road of the map here.</summary>
        bool FollowMap(int now, Vector3 position)
        {
            bool was = onMap;
            Planned.Straight = Challenger != null && Challenger.Active;
            onMap = now >= mapOffUntil && Planned.Update(position, Car.ForwardVector);
            if (onMap && !own)
            {
                if (RaceRoads != null && Planned.ChangeTo(RaceRoads, position, Car.ForwardVector))
                {
                    log("changes to the race's road beside its own");
                }
                if (RaceRoads == null || !Planned.KeepTo(RaceRoads))
                {
                    FollowPlayer(position);
                }
            }
            if (onMap && NodesLoaded)
            {
                Vector3? point = Planned.MapPoint(MapCheck);
                mapMisses = point.HasValue && !Roads.NodeAt(point.Value, MapReach) ? mapMisses + 1 : 0;
                if (mapMisses >= MapMisses)
                {
                    mapMisses = 0;
                    mapOffUntil = now + MapOffMs;
                    onMap = false;
                    Planned.Clear();
                    log(string.Format(CultureInfo.InvariantCulture, "road map differs from the game's nodes at {0:0}, {1:0}, {2:0}", point.Value.X, point.Value.Y, point.Value.Z));
                }
            }
            if (onMap != was)
            {
                log((onMap ? "on the road map: " : "off the road map: ") + GameApi.StreetName(position));
            }
            return onMap;
        }

        /// <summary>Takes the player's road at a fork, by FollowChance.</summary>
        void FollowPlayer(Vector3 position)
        {
            Vehicle player = Followed ?? Game.Player.Character.CurrentVehicle;
            Detour way = player == null || player.Speed < FollowSpeed || Vector3.Dot(Flatland.Flat(player.Velocity), Car.ForwardVector) < -0.5f
                ? null : Planned.WayTo(player.Position, player.Velocity, position);
            if (way == null)
            {
                partings = 0;
                return;
            }
            // The player may only be changing lanes.
            if (++partings == FollowTicks)
            {
                follows = random.NextDouble() < FollowChance;
                log(string.Format(CultureInfo.InvariantCulture, "{0}: {1}, {2:0} m from the player, at {3:0} km/h", follows ? "follows the player" : "goes its own way", GameApi.StreetName(player.Position),
                    position.DistanceTo(player.Position), Kmh));
            }
            if (partings >= FollowTicks && follows)
            {
                Planned.Take(way);
                partings = 0;
            }
        }

        void Drive(int now, Vector3 position)
        {
            Flags = GameApi.NodeFlags(position);
            bool planned = FollowMap(now, position);
            if (!planned)
            {
                Route.Update(position, Car.ForwardVector);
            }
            Target = Math.Min(Cruise, Cap) * ToKmh;
            if (planned || Route.Ready || human.Find(position, Flatland.Flat(Car.ForwardVector), out _) != null)
            {
                if (Road == null)
                {
                    // With no task, the driver leaves the controls alone.
                    Function.Call(Hash.CLEAR_PED_TASKS, Driver.Handle);
                    Function.Call(Hash.SET_DISABLE_SUPERDUMMY, Car.Handle, true);
                    wandering = false;
                    Road = new RoadDriver(SizeOf(Car).X / 2f, SizeOf(Car).Y / 2f, Limits, Setup, human, seed);
                    nextPlan = 0;
                }
                Road.Pacing = Weather;
                return;
            }
            if (Police)
            {
                NoRoad = true;
                Road = null;
                return;
            }
            if (!wandering)
            {
                if (Road != null)
                {
                    RouteEnds++;
                    log("route ended: " + GameApi.StreetName(position) + (NodesLoaded ? "" : ", nodes not loaded"));
                }
                wandering = true;
                Road = null;
                wanted = Vector3.Zero;
                const int SwerveAroundAll = 786468;
                Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, Driver.Handle, Car.Handle, 30f, SwerveAroundAll);
            }
        }

        bool PlayerBehind() => Game.Player.Character.CurrentVehicle is Vehicle player && IsFollowedBy(player, out _, out _);

        /// <summary>The player is close behind, going the same way. back and side, to the right, are between the cars' middles, m.</summary>
        public bool IsFollowedBy(Vehicle player, out float back, out float side)
        {
            Vector3 gap = player.Position - Car.Position, way = Flatland.Flat(Car.ForwardVector);
            back = -Vector3.Dot(gap, way);
            side = Vector3.Dot(gap, Flatland.Right(way));
            return player.Speed >= PressedSpeed && back > 0f && back < PressedRange && Math.Abs(side) < PressedSide
                && Vector3.Dot(way, Flatland.Flat(player.ForwardVector)) > 0.5f;
        }

        /// <summary>Plans PlanMs apart, and sets the car's motion and nudged vehicles every frame.</summary>
        void Steer(int now, float dt)
        {
            if (own)
            {
                // In place of what the player holds, on frames with no motion set.
                SetControls(0f, 0f, 0f);
            }
            if (Road == null || dt <= 0f)
            {
                return;
            }
            Road.Cap = Cap;
            Road.Boost = Boost;
            Road.InLineWith = InLineWith;
            pressed = Math.Max(0f, Math.Min(1f, pressed + (PlayerBehind() ? dt : -dt) / PressedTime));
            Road.Pressed = pressed;
            double time = now / 1000.0;
            Vector3 position = Car.Position, velocity = Car.Velocity, forward = Car.ForwardVector;
            if (Crashed(now, dt, position, ref velocity))
            {
                return;
            }
            if (now >= nextPlan)
            {
                nextPlan = now + PlanMs;
                rooms.Begin();
                Road.Plan(time, onMap ? Planned.Nodes : Route.Nodes, position, velocity, Traffic(now, position, velocity), rooms.Measure, onMap);
                if (Road.Road != null)
                {
                    walls.Look(position, Road.Trail(Road.Road.Locate(position).Along), SizeOf(Car).X / 2f);
                }
            }
            if (Road.Road == null)
            {
                return;
            }
            bool onRoof = Car.UpVector.Z < 0.3f;
            standing = Car.Speed < 2f || (own && onRoof) ? standing + dt : 0f;
            if (own ? standing > ResetTime : (standing > ResetTime || onRoof) && (position.DistanceTo(Game.Player.Character.Position) > ResetRange && !PlayerView.Sees(position)))
            {
                Reset(position);
                return;
            }
            if (onRoof)
            {
                return;
            }
            Pushing = false;
            foreach (Vehicle v in near)
            {
                if (v.Exists() && v.Position.DistanceTo(position) < 14f && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, Car.Handle, v.Handle))
                {
                    Pushing = true;
                    break;
                }
            }
            Motion m = Road.Step(time, dt, position, velocity, forward, Pushing);
            LimitKmh = Road.Limit * ToKmh;
            YawRate = m.YawRate;
            float climb = CarMotion.ClimbOf(velocity.Z, m, Car.IsOnAllWheels, dt);
            if (Bumps.Lift(position, Flatland.Flat(m.Velocity)) is float steeper)
            {
                climb = m.Climb + steeper * m.Velocity.Length();
            }
            Car.Velocity = new Vector3(m.Velocity.X, m.Velocity.Y, climb);
            wanted = m.Velocity;
            CarMotion.Turn(Car, m, dt, out Tilt);
            SetControls(m.Steering, m.Accel > -1f ? Math.Min(1f, 0.35f + Math.Max(0f, m.Accel) / 6f) : 0f, m.Accel < -2f ? Math.Min(0.3f, -m.Accel / 30f) : 0f);
            if (m.Accel < -2f)
            {
                brakeLightsUntil = now + BrakeLightMs;
            }
            Function.Call(Hash.SET_VEHICLE_BRAKE_LIGHTS, Car.Handle, now < brakeLightsUntil);
            PushAside(dt);
        }

        /// <summary>Front wheels' angle, deg, positive left; throttle and brake, 0 to 1.</summary>
        void SetControls(float steering, float throttle, float brake)
        {
            if (!own)
            {
                Car.SteeringAngle = steering;
                Car.ThrottlePower = throttle;
                Car.BrakePower = brake;
                return;
            }
            // The game sets the player's car from their controls each frame. The brake control reverses a slow car.
            bool slow = Car.Speed < ReverseSpeed;
            Function.Call(Hash.SET_CONTROL_VALUE_NEXT_FRAME, 0, (int)Control.VehicleMoveLeftRight, Math.Max(-1f, Math.Min(1f, -steering / FullLock)));
            Function.Call(Hash.SET_CONTROL_VALUE_NEXT_FRAME, 0, (int)Control.VehicleAccelerate, throttle);
            Function.Call(Hash.SET_CONTROL_VALUE_NEXT_FRAME, 0, (int)Control.VehicleBrake, slow ? 0f : brake);
            Function.Call(Hash.SET_CONTROL_VALUE_NEXT_FRAME, 0, (int)Control.VehicleHandbrake, slow && brake > 0f ? 1f : 0f);
        }

        /// <summary>
        /// A hard hit since the last frame leaves the car to the game's physics for a while; true meanwhile. With no contact,
        /// the game stopped the car: velocity is then the one it had, to drive on with once the game lets go.
        /// </summary>
        bool Crashed(int now, float dt, Vector3 position, ref Vector3 velocity)
        {
            if (crashed > 0f)
            {
                crashed -= dt;
                SetControls(0f, 0f, 1f);
                if (crashed <= 0f)
                {
                    // Starts over from where it ended up.
                    Road = null;
                    nextDrive = 0;
                }
                return true;
            }
            float lost = wanted.Length() - Vector3.Dot(Flatland.Flat(wanted), velocity);
            Vector3 before = wanted;
            wanted = Vector3.Zero;
            Vector3 from = lastPosition;
            lastPosition = position;
            if (before.Length() < 10f || lost < CrashLoss)
            {
                EndHold(now, position, velocity);
                return false;
            }
            bool rear = false;
            string what = Solid, seen = "";
            foreach (Vehicle v in World.GetNearbyVehicles(Car.Position, 14f))
            {
                if (v != Car && v.Exists() && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, Car.Handle, v.Handle))
                {
                    rear = Vector3.Dot(v.ForwardVector, Flatland.Flat(before)) > 0.3f;
                    what = (rear ? "the back of " : "head-on, ") + v.DisplayName;
                    seen = sightings.Of(v.Handle, now) + (v.IsVisible ? "" : ", invisible") + ", ";
                    break;
                }
            }
            if (rear && lost < RearEndLoss)
            {
                return false;
            }
            // The game can stop a car that's touching something, too.
            if (what == Solid && (now - lastContact > ContactMs || WaitingForCollision))
            {
                if (heldSince < 0)
                {
                    heldSince = now;
                    heldAt = position;
                    Holds++;
                    log(string.Format(CultureInfo.InvariantCulture, "hold {0}: {1:0} km/h to {2:0}, at {3:0}, {4:0}, {5:0}, moved {6:0.00} m in {7:0} ms, {8}", Holds,
                        before.Length() * ToKmh, velocity.Length() * ToKmh, position.X, position.Y, position.Z, position.DistanceTo(from), dt * 1000f, Streaming(position)));
                }
                velocity = new Vector3(before.X, before.Y, velocity.Z);
                return false;
            }
            EndHold(now, position, velocity);
            Crashes++;
            crashed = CrashTime;
            log(string.Format(CultureInfo.InvariantCulture, "crash {0}: {1}, {7}{2:0} km/h, {3:0} lost, at {4:0}, {5:0}, {6:0}", Crashes, what, before.Length() * ToKmh, lost * ToKmh,
                Car.Position.X, Car.Position.Y, Car.Position.Z, seen));
            if (what == Solid)
            {
                log("crash " + Crashes + " beside: " + Surroundings(Flatland.Flat(before), velocity));
            }
            if (lost > (Police ? PoliceWreckLoss : WreckLoss) && !own)
            {
                Wreck = "crashed out";
                Car.EngineHealth = 150f;
            }
            return true;
        }

        /// <summary>For the log; places are ahead, to the right, and up, m.</summary>
        string Surroundings(Vector3 way, Vector3 velocity)
        {
            Vector3 position = Car.Position, right = Flatland.Right(way);
            Vector3 normal = Function.Call<Vector3>(Hash.GET_COLLISION_NORMAL_OF_LAST_HIT_FOR_ENTITY, Car.Handle);
            string Place(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1:0.0} {2:0.0}", Vector3.Dot(v, way), Vector3.Dot(v, right), v.Z);
            string Near(IEnumerable<Entity> all, Func<Entity, string> name) => string.Join(", ", all.Where(e => e.Exists() && e != Car && e != Driver)
                .OrderBy(e => e.Position.DistanceTo(position)).Take(Listed).Select(e => string.Format(CultureInfo.InvariantCulture, "{0} at {1}, {2:0} km/h{3}{4}", name(e),
                    Place(e.Position - position), e.Speed * ToKmh, Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, Car.Handle, e.Handle) ? ", touching" : "", e.IsVisible ? "" : ", invisible")));
            string room = "none";
            if (Road?.Road != null)
            {
                Room edges = Road.RoomAt(position);
                room = string.Format(CultureInfo.InvariantCulture, "{0:0.0} to {1:0.0}, side {2:0.0}", edges.Left, edges.Right, Road.Side);
            }
            return string.Format(CultureInfo.InvariantCulture, "pushed {0}, moves {1} m/s, hit surface 0x{2:X8}, wheels down {3}, room {4}; vehicles: {5}; objects: {6}; people: {7}",
                Place(normal), Place(velocity), Function.Call<int>(Hash.GET_LAST_MATERIAL_HIT_BY_ENTITY, Car.Handle), Car.IsOnAllWheels, room,
                Near(World.GetNearbyVehicles(position, CrashNear), e => ((Vehicle)e).DisplayName), Near(World.GetNearbyProps(position, CrashNear), e => "0x" + e.Model.Hash.ToString("X8", CultureInfo.InvariantCulture)),
                Near(World.GetNearbyPeds(position, CrashNear), e => "person"));
        }

        /// <summary>Hit by the player: the game's physics takes over for a time, s, as after a crash.</summary>
        public void Knock(float seconds)
        {
            if (Road != null)
            {
                crashed = Math.Max(crashed, seconds);
                wanted = Vector3.Zero;
            }
        }

        /// <summary>Spins, left to the game's physics for a time, s: to the left with turn over 0, to the right under it, and otherwise to the inside of the curve.</summary>
        public void SpinOut(float seconds, int turn = 0)
        {
            const float Rate = 3.5f;
            if (Road == null || crashed > 0f)
            {
                return;
            }
            log(string.Format(CultureInfo.InvariantCulture, "spins out at {0:0} km/h", Kmh));
            Vector3 spin = Car.LocalRotationVelocity;
            Car.LocalRotationVelocity = new Vector3(spin.X, spin.Y, (turn != 0 ? turn : YawRate) < 0f ? -Rate : Rate);
            Knock(seconds);
        }

        void EndHold(int now, Vector3 position, Vector3 velocity)
        {
            if (heldSince < 0)
            {
                return;
            }
            log(string.Format(CultureInfo.InvariantCulture, "hold {0} ended after {1} ms: {2:0} km/h, moved {3:0.0} m, {4}", Holds, now - heldSince,
                velocity.Length() * ToKmh, position.DistanceTo(heldAt), Streaming(position)));
            heldSince = -1;
        }

        /// <summary>What can make the game stop a car far from the player, for the log.</summary>
        string Streaming(Vector3 position) => string.Format(CultureInfo.InvariantCulture,
            "{0:0} m from the player, collision loaded {1}, waiting for collision {2}, frozen {3}, on screen {4}, ground found {5}",
            position.DistanceTo(Game.Player.Character.Position), Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, Car.Handle), WaitingForCollision,
            Car.IsPositionFrozen, Car.IsOnScreen, GroundUnder(position));

        public bool WaitingForCollision => Function.Call<bool>(Hash.IS_ENTITY_WAITING_FOR_WORLD_COLLISION, Car.Handle);

        static bool GroundUnder(Vector3 position)
        {
            var z = new OutputArgument();
            var normal = new OutputArgument();
            return Function.Call<bool>(Hash.GET_GROUND_Z_AND_NORMAL_FOR_3D_COORD, position.X, position.Y, position.Z + 0.5f, z, normal);
        }

        /// <summary>Moves nudged vehicles sideways, and leaves their speed along the road alone.</summary>
        void PushAside(float dt)
        {
            foreach (Nudge n in Road.Nudges)
            {
                if (!(Entity.FromHandle(n.Id) is Vehicle v) || !v.Exists())
                {
                    continue;
                }
                Vector3 right = Flatland.Right(Road.Road.TangentAt(Road.Road.Locate(v.Position).Along)), velocity = v.Velocity;
                float side = velocity.X * right.X + velocity.Y * right.Y;
                v.Velocity = velocity + right * ((n.Side * NudgeSpeed - side) * Math.Min(1f, 6f * dt));
            }
        }

        /// <summary>Puts a car that's standing or on its roof back on the road ahead.</summary>
        void Reset(Vector3 position)
        {
            Resets++;
            standing = 0f;
            heldSince = -1;
            float along = Math.Min(Road.Road.Length - 10f, Road.Road.Locate(position).Along + 12f);
            Vector3 way = Road.Road.TangentAt(along);
            log(string.Format(CultureInfo.InvariantCulture, "reset {0} at {1:0}, {2:0}, {3:0}: {4}, side {5:0.0}", Resets, position.X, position.Y, position.Z, Road.LimitedBy, Road.Side));
            Car.Position = Road.OnLine(along) + Vector3.WorldUp * 0.8f;
            Car.Rotation = new Vector3(0f, 0f, Roads.HeadingOf(way));
            Car.PlaceOnGround();
            Car.Velocity = way * 15f;
            Road = null;
            nextDrive = 0;
        }

        List<Obstacle> Traffic(int now, Vector3 position, Vector3 velocity)
        {
            near.Clear();
            sightings.Begin(now);
            var traffic = new List<Obstacle>();
            Vehicle player = Game.Player.Character.CurrentVehicle;
            foreach (Vehicle v in World.GetNearbyVehicles(position, TrafficRange))
            {
                // The player's own car waits invisible during a ride test.
                if (v == Car || !v.Exists() || (!v.IsVisible && v.Speed < 1f))
                {
                    continue;
                }
                if (v != player && PassesThrough(v, position, velocity))
                {
                    continue;
                }
                near.Add(v);
                if (v == RamTarget)
                {
                    continue;
                }
                Vector3 size = SizeOf(v);
                (float halfWidth, float halfLength) = (size.X / 2f, size.Y / 2f);
                if (v.Speed < Standing && Road?.Road != null)
                {
                    // Such as wrecks and roadblocks, which can be across the road.
                    (halfWidth, halfLength) = Obstacle.Turned(halfWidth, halfLength, Flatland.Flat(v.ForwardVector), Flatland.Flat(Road.Road.TangentAt(Road.Road.Locate(v.Position).Along)));
                }
                traffic.Add(new Obstacle(v.Handle, v.Position, v.Velocity, halfWidth, halfLength, v != player && !GameApi.IsMissionEntity(v)));
            }
            traffic.AddRange(walls.Found);
            if (onMap && Planned.StreetAhead(StreetsNear))
            {
                foreach (Ped ped in World.GetNearbyPeds(position, PedRange))
                {
                    if (ped.Exists() && ped.IsOnFoot && ped.IsAlive)
                    {
                        traffic.Add(new Obstacle(ped.Handle, ped.Position, ped.Velocity, PedHalf, PedHalf, false));
                    }
                }
            }
            return traffic;
        }

        /// <summary>Vehicles spawned close ahead are driven through while the player can't see them; the game replaces removed ones at once.</summary>
        bool PassesThrough(Vehicle v, Vector3 position, Vector3 velocity)
        {
            Vector3 gap = v.Position - position, way = Flatland.Flat(velocity);
            float ahead = Vector3.Dot(gap, way), closing = Vector3.Dot(velocity - v.Velocity, way);
            bool sudden = sightings.Sudden(v.Handle, ahead, Vector3.Dot(gap, Flatland.Right(way)), closing);
            if (ghosts.Contains(v))
            {
                float distance = gap.Length();
                if (distance > Beside && (ahead < 0f || PlayerView.Sees(v.Position)))
                {
                    ghosts.Remove(v);
                }
            }
            else if (sudden)
            {
                float away = v.Position.DistanceTo(Game.Player.Character.Position);
                bool through = away > Unseen && !GameApi.IsMissionEntity(v) && !PlayerView.Sees(v.Position);
                log(string.Format(CultureInfo.InvariantCulture, "{0} appeared {1:0} m ahead, closing at {2:0} km/h, {3:0} m from the player{4}{5}", v.DisplayName, ahead, closing * ToKmh, away,
                    v.IsVisible ? "" : ", invisible", through ? ": drives through it" : ""));
                if (through)
                {
                    ghosts.Add(v);
                }
            }
            return ghosts.Contains(v);
        }

        void SkipGhosts()
        {
            ghosts.RemoveAll(v => !v.Exists());
            foreach (Vehicle v in ghosts)
            {
                Function.Call(Hash.SET_ENTITY_NO_COLLISION_ENTITY, Car.Handle, v.Handle, true);
                Function.Call(Hash.SET_ENTITY_NO_COLLISION_ENTITY, v.Handle, Car.Handle, true);
            }
        }

        /// <summary>For the log. FromHandle crashes the game for a number below 0.</summary>
        public string Limiter()
        {
            string by = Road?.LimitedBy ?? "game";
            string[] parts = by.Split(' ');
            return parts.Length > 1 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0
                && Entity.FromHandle(id) is Vehicle v && v.Exists() ? by.Replace(parts[1], v.DisplayName) : by;
        }

        static readonly Dictionary<int, Vector3> Sizes = new Dictionary<int, Vector3>();

        public static Vector3 SizeOf(Vehicle v)
        {
            int model = v.Model.Hash;
            if (!Sizes.TryGetValue(model, out Vector3 size))
            {
                var min = new OutputArgument();
                var max = new OutputArgument();
                Function.Call(Hash.GET_MODEL_DIMENSIONS, model, min, max);
                Sizes[model] = size = max.GetResult<Vector3>() - min.GetResult<Vector3>();
            }
            return size;
        }

        void RemoveBlip()
        {
            if (blip != null && blip.Exists())
            {
                blip.Delete();
            }
            blip = null;
        }

        public void Delete()
        {
            RemoveBlip();
            if (Driver.Exists())
            {
                Driver.Delete();
            }
            if (Car.Exists())
            {
                Car.Delete();
            }
        }

        /// <summary>Stops driving the player's car.</summary>
        public void HandBack()
        {
            RemoveBlip();
            if (Driver.Exists())
            {
                if (wandering && Driver.IsInVehicle(Car))
                {
                    Function.Call(Hash.CLEAR_PED_TASKS, Driver.Handle);
                }
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, Driver.Handle, false);
                Function.Call(Hash.SET_PED_KEEP_TASK, Driver.Handle, false);
            }
            if (Car.Exists())
            {
                Function.Call(Hash.SET_ENTITY_LOAD_COLLISION_FLAG, Car.Handle, false, 1);
                Function.Call(Hash.SET_DISABLE_SUPERDUMMY, Car.Handle, false);
                Function.Call(Hash.SET_VEHICLE_STRONG, Car.Handle, false);
                Car.CanTiresBurst = tiresBurst;
                Car.CanEngineDegrade = true;
            }
        }

        /// <summary>Gives the rival back to the game.</summary>
        public void Release()
        {
            RemoveBlip();
            if (Driver.Exists() && Car.Exists() && !Driver.IsDead)
            {
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, Driver.Handle, false);
                Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, Driver.Handle, Car.Handle, 20f, 786603);
            }
            GameApi.Release(Driver);
            GameApi.Release(Car);
        }
    }
}
