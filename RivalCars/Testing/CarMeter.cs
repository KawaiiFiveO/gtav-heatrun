using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Measures cars where the player is parked, facing along a long empty road or runway: acceleration at a set of speeds,
    /// braking, and cornering, each from a fresh start, to meter.csv. An NPC drives, with the player as passenger.
    /// </summary>
    sealed class CarMeter
    {
        const float ToKmh = 3.6f;
        const string Header = "model,name,top_estimate,accel_estimate,brake_estimate,traction_estimate,top,brake,corner,accel_at_speeds";
        /// <summary>Time at each speed, s; acceleration is measured over the last part of it.</summary>
        const float RunTime = 2.2f, SkipTime = 1.2f, SettleTime = 0.4f;
        const int LoadMs = 15000;
        static readonly float[] Speeds = { 0f, 15f, 30f, 45f, 55f, 65f, 75f, 85f, 95f };
        const float BrakeSpeed = 45f, CornerSpeed = 40f;
        /// <summary>Top speed is where acceleration falls to this, m/s².</summary>
        const float TopAccel = 0.15f;
        /// <summary>TASK_VEHICLE_TEMP_ACTION: full throttle, and brake to a stop.</summary>
        const int FullThrottle = 32, Brake = 27;

        static readonly string[] GameCars = { "adder", "zentorno", "infernus", "cheetah", "entityxf", "comet2", "elegy2", "banshee", "ninef", "sultan", "buffalo", "futo" };

        enum Phase { Load, Settle, Run }

        readonly string path;
        readonly Action<string> log;
        readonly List<Model> queue = new List<Model>();
        readonly List<string> accels = new List<string>();
        Phase phase;
        Vehicle car, own;
        Ped driver;
        Vector3 place, ownPlace;
        float heading, ownHeading, clock, speedAt, peakSide, brakeAccel;
        int index, step, total, phaseStart, nextClear;
        double topSpeed;
        float lastSpeed, lastAccel;

        public CarMeter(string dir, Action<string> log)
        {
            path = Path.Combine(dir, "meter.csv");
            this.log = log;
        }

        public bool On { get; private set; }
        public string State => I($"Car {index + 1}/{total}, {(step < Speeds.Length ? I($"{Speeds[step] * ToKmh:0} km/h") : step == Speeds.Length ? "braking" : "cornering")}");

        /// <summary>False when the player isn't driving.</summary>
        public bool Start(IEnumerable<Model> addOns)
        {
            Ped player = Game.Player.Character;
            own = player.CurrentVehicle;
            if (own == null || own.Driver != player)
            {
                return false;
            }
            queue.Clear();
            queue.AddRange(addOns);
            queue.AddRange(GameCars.Select(n => new Model(n)));
            total = queue.Count;
            index = 0;
            ownPlace = own.Position;
            ownHeading = heading = own.Heading;
            place = own.Position;
            own.IsPositionFrozen = true;
            own.IsVisible = false;
            own.IsCollisionEnabled = false;
            player.IsInvincible = true;
            On = true;
            log(I($"meter: {total} cars at {GameApi.StreetName(place)}"));
            Next(Game.GameTime);
            return true;
        }

        void Next(int now)
        {
            phase = Phase.Load;
            phaseStart = now;
            step = 0;
            accels.Clear();
            topSpeed = 0;
            lastSpeed = lastAccel = peakSide = brakeAccel = 0f;
        }

        public void Update(int now, float dt)
        {
            if (!On)
            {
                return;
            }
            Ped player = Game.Player.Character;
            LapRecorder.NoTraffic(now, car ?? own, ref nextClear);
            switch (phase)
            {
                case Phase.Load:
                    Load(now, player);
                    break;
                case Phase.Settle:
                    clock += dt;
                    if (clock >= SettleTime)
                    {
                        clock = 0f;
                        car.ForwardSpeed = StartSpeed;
                        speedAt = -1f;
                        phase = Phase.Run;
                        Task(step == Speeds.Length ? Brake : FullThrottle);
                    }
                    break;
                case Phase.Run:
                    Run(now, dt);
                    break;
            }
        }

        float StartSpeed => step < Speeds.Length ? Speeds[step] : step == Speeds.Length ? BrakeSpeed : CornerSpeed;

        void Load(int now, Ped player)
        {
            Model model = queue[index];
            if (!GameApi.Load(model))
            {
                if (now - phaseStart > LoadMs)
                {
                    log(I($"meter: model 0x{model.Hash:X8} not loaded"));
                    Finish(now);
                }
                return;
            }
            Vehicle last = car;
            Ped lastDriver = driver;
            if (last != null && last.Exists())
            {
                last.IsCollisionEnabled = false;
            }
            car = GameApi.CreateVehicle(model, place + Vector3.WorldUp * 0.5f, heading);
            if (car != null)
            {
                player.SetIntoVehicle(car, VehicleSeat.Passenger);
                driver = Entity.FromHandle(Function.Call<int>(Hash.CREATE_RANDOM_PED_AS_DRIVER, car.Handle, true)) as Ped;
                if (driver != null)
                {
                    Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
                }
            }
            lastDriver?.Delete();
            last?.Delete();
            if (car == null || driver == null)
            {
                log("meter: car not created");
                Finish(now);
                return;
            }
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car.Handle, true, true, false);
            Reset();
        }

        void Reset()
        {
            car.Position = place + Vector3.WorldUp * 0.3f;
            car.Rotation = new Vector3(0f, 0f, heading);
            car.Velocity = Vector3.Zero;
            car.WorldRotationVelocity = Vector3.Zero;
            car.PlaceOnGround();
            clock = 0f;
            phase = Phase.Settle;
        }

        void Task(int action) => Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, driver.Handle, car.Handle, action, 10000);

        void Run(int now, float dt)
        {
            if (!car.Exists() || !driver.Exists())
            {
                log("meter: car gone");
                Finish(now);
                return;
            }
            clock += dt;
            float v = Vector3.Dot(car.Velocity, car.ForwardVector);
            if (step < Speeds.Length)
            {
                car.ThrottlePower = 1f;
                car.BrakePower = 0f;
            }
            else if (step == Speeds.Length)
            {
                car.ThrottlePower = 0f;
                car.BrakePower = 1f;
            }
            else
            {
                car.ThrottlePower = 0.6f;
                car.SteeringAngle = 35f;
                if (clock > 0.6f)
                {
                    peakSide = Math.Max(peakSide, car.Velocity.Length() * Math.Abs(car.WorldRotationVelocity.Z) * 0.2f + peakSide * 0.8f);
                }
            }
            float skip = step == Speeds.Length ? 0.3f : SkipTime, end = step == Speeds.Length ? 1.3f : RunTime;
            if (speedAt < 0f && clock >= skip)
            {
                speedAt = v;
            }
            if (clock < end)
            {
                return;
            }
            float accel = (v - speedAt) / (end - skip), middle = (v + speedAt) / 2f;
            if (step < Speeds.Length)
            {
                accels.Add(I($"{middle * ToKmh:0}:{accel:0.00}:g{car.CurrentGear}"));
                if (topSpeed <= 0 && step > 0 && accel < TopAccel)
                {
                    // Between the last speed it gained and this one.
                    float part = lastAccel > accel ? (lastAccel - TopAccel) / (lastAccel - accel) : 0f;
                    topSpeed = lastSpeed + (middle - lastSpeed) * part;
                    step = Speeds.Length - 1;
                }
                lastSpeed = middle;
                lastAccel = accel;
            }
            else if (step == Speeds.Length)
            {
                brakeAccel = -accel;
            }
            else
            {
                Save();
                Finish(now);
                return;
            }
            step++;
            Reset();
        }

        void Save()
        {
            int m = car.Model.Hash;
            float Native(Hash h) => Function.Call<float>(h, m);
            string line = I($"0x{m:X8},{car.DisplayName},{Native(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED) * ToKmh:0.0},{Native(Hash.GET_VEHICLE_MODEL_ACCELERATION):0.000},")
                + I($"{Native(Hash.GET_VEHICLE_MODEL_MAX_BRAKING):0.000},{Native(Hash.GET_VEHICLE_MODEL_MAX_TRACTION):0.000},{topSpeed * ToKmh:0},{brakeAccel:0.0},{peakSide:0.0},")
                + string.Join(" ", accels);
            log("meter: " + line);
            try
            {
                File.AppendAllText(path, (File.Exists(path) ? "" : Header + "\n") + line + "\n");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Locked by another program.
                GameApi.Notify("~b~Rival Cars~w~: meter.csv not written.");
            }
        }

        void Finish(int now)
        {
            index++;
            if (index >= total)
            {
                Stop("finished");
                return;
            }
            Next(now);
        }

        public void Stop(string why)
        {
            if (!On)
            {
                return;
            }
            On = false;
            Ped player = Game.Player.Character;
            player.IsInvincible = false;
            if (own != null && own.Exists())
            {
                own.IsVisible = true;
                own.IsCollisionEnabled = true;
                own.IsPositionFrozen = false;
                own.Position = ownPlace;
                own.Heading = ownHeading;
                player.SetIntoVehicle(own, VehicleSeat.Driver);
            }
            driver?.Delete();
            car?.Delete();
            car = null;
            driver = null;
            log("meter: ended, " + why);
            GameApi.Notify("~b~Rival Cars~w~: measuring ended.");
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
