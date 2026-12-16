using System;
using System.Collections.Generic;
using System.Globalization;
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
        /// <summary>Nodes are requested this far around the car, each way, m.</summary>
        const float NodeArea = 600f;
        /// <summary>Put back on the road after standing this long, s, out of the player's sight and farther than ResetRange, m.</summary>
        const float ResetTime = 2.5f, ResetRange = 60f;
        /// <summary>Nudged vehicles' speed sideways, m/s.</summary>
        const float NudgeSpeed = 1.6f;
        const float StuckSpeed = 20f / ToKmh, StuckTime = 10f;
        const int HitGapMs = 1000, PlanMs = 100, BrakeLightMs = 250;
        /// <summary>Oncoming cars close at over 100 m/s.</summary>
        const float TrafficRange = 380f;
        /// <summary>
        /// Speed lost in one hit, m/s, that's a crash: the driver loses control for CrashTime, s, and the game's physics takes
        /// over. Running into traffic from behind takes more than a wall or a head-on hit. Over WreckLoss, the rival is out.
        /// </summary>
        const float CrashLoss = 14f, RearEndLoss = 24f, WreckLoss = 42f, CrashTime = 3f;
        /// <summary>Turns the body to the road, with the lean wanted, at this share of the gap per s, with this much of it per s
        /// on all wheels, where the suspension does the rest, and off them.</summary>
        const float UprightRate = 6f, OnWheels = 2f, OffWheels = 12f;
        /// <summary>Added to the game's gravity in the air, m/s².</summary>
        const float AirGravity = 10f;
        /// <summary>A contact within this time before a sudden stop makes it a crash; with none, it's a hold.</summary>
        const int ContactMs = 150;
        const string Solid = "something solid";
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
        readonly HumanRoads human;
        readonly int seed;
        public readonly Route Route = new Route();
        readonly Action<string> log;
        Blip blip;

        readonly RoomFinder rooms = new RoomFinder();
        readonly List<Vehicle> near = new List<Vehicle>();
        bool wandering, offHighway;
        float stuck, standing, lastSpeed, offTime, crashed, pressed;
        Vector3 wanted;
        int nextDrive, nextPlan, brakeLightsUntil, lastHit = -HitGapMs, lastContact = -ContactMs, heldSince = -1;
        Vector3 heldAt, lastPosition;

        /// <summary>Overrides the setup's speed, km/h; 0 for none.</summary>
        public float SlowTo;
        /// <summary>Set by its challenge: highest speed, m/s, and the point it keeps in line with.</summary>
        public float ChallengeCap = float.MaxValue;
        public Vector3? InLineWith;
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
        /// <summary>Speed factor for the weather, set from outside.</summary>
        public float Weather = 1f;
        /// <summary>The body's angle to the road, deg.</summary>
        public float Tilt;
        public bool Pushing;
        public readonly CarLimits Limits;
        /// <summary>Null while there's no route, and the game drives.</summary>
        public RoadDriver Road { get; private set; }
        /// <summary>Why the run ended early; null while the rival drives.</summary>
        public string Wreck { get; private set; }

        /// <summary>scale is the speed of every rival, 1 for as it is; seed makes its own lines and mistakes; limits are the car's, with no scale.</summary>
        public Rival(int id, string name, Vehicle car, Ped driver, Style setup, HumanRoads human, float scale, int seed, CarLimits limits, Action<string> log)
        {
            Id = id;
            Name = name;
            Car = car;
            CarName = Advantage.CarName(car.LocalizedName, car.DisplayName);
            Driver = driver;
            Setup = setup;
            this.human = human;
            this.seed = seed;
            this.log = message => log(Label + ": " + message);
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
            Function.Call(Hash.SET_PED_KEEP_TASK, driver.Handle, true);
            Function.Call(Hash.SET_DRIVER_ABILITY, driver.Handle, 1f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, driver.Handle, 1f);
            Function.Call(Hash.SET_ENTITY_LOAD_COLLISION_FLAG, car.Handle, true, 1);
            Limits = limits.Scaled(scale);
            car.CanTiresBurst = false;
            car.CanEngineDegrade = false;
            Function.Call(Hash.SET_VEHICLE_STRONG, car.Handle, true);
        }

        /// <summary>For the log and the screen.</summary>
        public string Label => string.Format(CultureInfo.InvariantCulture, Name.Length > 0 ? "rival {0} {1}" : "rival {0}", Id, Name);
        public float Kmh => Car.Speed * ToKmh;
        /// <summary>Highest speed set from outside, m/s.</summary>
        float Cap => Math.Min(Math.Min(SlowTo > 0f ? SlowTo / ToKmh : float.MaxValue, ChallengeCap), Math.Min(HeadStart?.Cap ?? float.MaxValue, Brake?.Cap ?? float.MaxValue));
        /// <summary>Speed with the road clear, m/s.</summary>
        public float Cruise => Limits.Top * Weather * Setup.Pace;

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
            Vector3 position = Car.Position;
            NodesLoaded = GameApi.RequestNodes(position, NodeArea);
            CatchUp(position, dt);
            Listen(dt);
            Measure(now, dt);
            if (now >= nextDrive)
            {
                nextDrive = now + DriveMs;
                Drive(position);
            }
            Steer(now, dt);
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

        /// <summary>Brakes for what its detector picks up.</summary>
        void Listen(float dt)
        {
            int[] alert = Brake == null ? null : RadarLink.AlertFor(Car.Handle);
            if (Brake != null && Brake.Update(dt, alert, Car.Speed, SlowSpeed / ToKmh))
            {
                string heard = alert == null ? "quiet" : string.Format(CultureInfo.InvariantCulture, "{0} {1}", new[] { "K", "Ka", "Laser" }[alert[0]], alert[1]);
                log(string.Format(CultureInfo.InvariantCulture, "detector {0}: {1} at {2:0} km/h", heard, Brake.Braking ? "brakes" : "speeds up", Kmh));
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

        void Drive(Vector3 position)
        {
            Flags = GameApi.NodeFlags(position);
            Route.Update(position, Car.ForwardVector);
            Target = Math.Min(Cruise, Cap) * ToKmh;
            if (Route.Ready || human.Find(position, Flatland.Flat(Car.ForwardVector), out _) != null)
            {
                if (Road == null)
                {
                    // With no task, the driver leaves the controls alone.
                    Function.Call(Hash.CLEAR_PED_TASKS, Driver.Handle);
                    Function.Call(Hash.SET_DISABLE_SUPERDUMMY, Car.Handle, true);
                    wandering = false;
                    Road = new RoadDriver(Size(Car).X / 2f, Size(Car).Y / 2f, Limits, Setup, human, seed);
                    nextPlan = 0;
                }
                Road.Pacing = Weather;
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

        bool PlayerBehind()
        {
            Vehicle player = Game.Player.Character.CurrentVehicle;
            if (player == null || player.Speed < PressedSpeed)
            {
                return false;
            }
            Vector3 gap = player.Position - Car.Position, way = Flatland.Flat(Car.ForwardVector);
            float ahead = Vector3.Dot(gap, way);
            return ahead < 0f && ahead > -PressedRange && Math.Abs(Vector3.Dot(gap, Flatland.Right(way))) < PressedSide
                && Vector3.Dot(way, Flatland.Flat(player.ForwardVector)) > 0.5f;
        }

        /// <summary>Plans PlanMs apart, and sets the car's motion and nudged vehicles every frame.</summary>
        void Steer(int now, float dt)
        {
            if (Road == null || dt <= 0f)
            {
                return;
            }
            Road.Cap = Cap;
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
                Road.Plan(time, Route.Nodes, position, velocity, Traffic(position), rooms.Measure);
            }
            if (Road.Road == null)
            {
                return;
            }
            standing = Car.Speed < 2f ? standing + dt : 0f;
            bool onRoof = Car.UpVector.Z < 0.3f;
            if ((standing > ResetTime || onRoof) && (position.DistanceTo(Game.Player.Character.Position) > ResetRange && !PlayerView.Sees(position)))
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
            // With every wheel down, the road's slope; otherwise extra gravity, to come down sooner.
            bool down = Car.IsOnAllWheels;
            float climb = !down ? velocity.Z - AirGravity * dt : velocity.Z + (m.Climb - velocity.Z) * Math.Min(1f, 8f * dt);
            Car.Velocity = new Vector3(m.Velocity.X, m.Velocity.Y, climb);
            wanted = m.Velocity;
            Vector3 right = Car.RightVector, up = Car.UpVector, local = Car.LocalRotationVelocity;
            Vector3 spin = right * local.X + forward * local.Y + up * local.Z;
            spin.Z = m.YawRate;
            spin += Upright(position, up, forward, m.Lean, spin) * Math.Min(1f, (down ? OnWheels : OffWheels) * dt);
            Car.LocalRotationVelocity = new Vector3(Vector3.Dot(spin, right), Vector3.Dot(spin, forward), Vector3.Dot(spin, up));
            Car.SteeringAngle = m.Steering;
            Car.ThrottlePower = m.Accel > -1f ? Math.Min(1f, 0.35f + Math.Max(0f, m.Accel) / 6f) : 0f;
            Car.BrakePower = m.Accel < -2f ? Math.Min(0.3f, -m.Accel / 30f) : 0f;
            if (m.Accel < -2f)
            {
                brakeLightsUntil = now + BrakeLightMs;
            }
            Function.Call(Hash.SET_VEHICLE_BRAKE_LIGHTS, Car.Handle, now < brakeLightsUntil);
            PushAside(dt);
        }

        /// <summary>The change of spin, rad/s, that turns the body to the road under it, leaning by lean, rad to the right; none about the up axis.</summary>
        Vector3 Upright(Vector3 position, Vector3 up, Vector3 forward, float lean, Vector3 spin)
        {
            var z = new OutputArgument();
            var normal = new OutputArgument();
            Vector3 road = Function.Call<bool>(Hash.GET_GROUND_Z_AND_NORMAL_FOR_3D_COORD, position.X, position.Y, position.Z + 0.5f, z, normal)
                ? normal.GetResult<Vector3>() : Vector3.WorldUp;
            // A wall or a curb isn't the road.
            road = road.Z > 0.8f ? road : Vector3.WorldUp;
            Vector3 target = Vector3.Normalize(road + Vector3.Cross(forward, road) * lean);
            Vector3 turn = Vector3.Cross(up, target);
            Tilt = (float)(Math.Asin(Math.Min(1f, Vector3.Cross(up, road).Length())) * 180.0 / Math.PI);
            Vector3 change = turn * UprightRate - spin;
            return change - up * Vector3.Dot(change, up);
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
                Car.ThrottlePower = 0f;
                Car.BrakePower = 1f;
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
            string what = Solid;
            foreach (Vehicle v in near)
            {
                if (v.Exists() && v.Position.DistanceTo(Car.Position) < 14f && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, Car.Handle, v.Handle))
                {
                    rear = Vector3.Dot(v.ForwardVector, Flatland.Flat(before)) > 0.3f;
                    what = (rear ? "the back of " : "head-on, ") + v.DisplayName;
                    break;
                }
            }
            if (rear && lost < RearEndLoss)
            {
                return false;
            }
            if (what == Solid && now - lastContact > ContactMs)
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
            log(string.Format(CultureInfo.InvariantCulture, "crash {0}: {1}, {2:0} km/h, {3:0} lost, at {4:0}, {5:0}, {6:0}", Crashes, what, before.Length() * ToKmh, lost * ToKmh,
                Car.Position.X, Car.Position.Y, Car.Position.Z));
            if (lost > WreckLoss)
            {
                Wreck = "crashed out";
                Car.EngineHealth = 150f;
            }
            return true;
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

        List<Obstacle> Traffic(Vector3 position)
        {
            near.Clear();
            var traffic = new List<Obstacle>();
            Vehicle player = Game.Player.Character.CurrentVehicle;
            foreach (Vehicle v in World.GetNearbyVehicles(position, TrafficRange))
            {
                // The player's own car waits invisible during a ride test.
                if (v == Car || !v.Exists() || !v.IsVisible)
                {
                    continue;
                }
                near.Add(v);
                Vector3 size = Size(v);
                traffic.Add(new Obstacle(v.Handle, v.Position, v.Velocity, size.X / 2f, size.Y / 2f, v != player && !GameApi.IsMissionEntity(v)));
            }
            return traffic;
        }

        /// <summary>The obstacle's name for the log.</summary>
        public string Limiter()
        {
            string by = Road?.LimitedBy ?? "game";
            string[] parts = by.Split(' ');
            return parts.Length > 1 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id)
                && Entity.FromHandle(id) is Vehicle v && v.Exists() ? by.Replace(parts[1], v.DisplayName) : by;
        }

        static readonly Dictionary<int, Vector3> Sizes = new Dictionary<int, Vector3>();

        static Vector3 Size(Vehicle v)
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
