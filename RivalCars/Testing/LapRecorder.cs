using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Records the player's laps to laps/, a CSV file per car: 20 samples a second, with what cleaning needs to find hits,
    /// spins, and driving off the road. Rewind puts the car back where it last drove well.
    /// </summary>
    // Stop closes its file.
#pragma warning disable CA1001
    sealed class LapRecorder
#pragma warning restore CA1001
    {
        const int SampleMs = 50, ClearMs = 1500, HandbrakeControl = 76;
        /// <summary>Ped config flag: can fly through the windshield.</summary>
        const int WindshieldFlag = 32;
        const float ClearRange = 300f;
        /// <summary>A lap ends this close to where it started, m, after at least MinLap, m.</summary>
        const float LapEnd = 45f, MinLap = 3000f;
        /// <summary>
        /// Rewind goes back this long before the mistake began, s, to a steady moment with this long of good driving before
        /// it, s. Trouble less than Joined apart, s, is one mistake, which ended in the last Recent s.
        /// </summary>
        const float RewindTime = 4f, GoodTime = 1f, Joined = 3f, Recent = 6f;
        const float SteadySlide = 8f;
        /// <summary>The car is held this long after a rewind, ms, and until the road has loaded, at most MaxHoldMs.</summary>
        const int HoldMs = 1200, MaxHoldMs = 4000;
        /// <summary>Slide angle of a spin, deg; slowdown of an impact, m/s², while braking in the last BrakeMs, and not.</summary>
        const float SpinAngle = 80f, BrakingImpact = 50f, Impact = 25f;
        const int BrakeMs = 400;
        internal static readonly string[] RoughSurfaces =
        {
            "grass", "dirt", "sand", "gravel", "mud", "soil", "rock", "clay", "marsh", "bush", "leaves", "hay", "snow", "water", "track", "cobble", "woodchip",
        };

        struct Sample
        {
            /// <summary>Recording time, and driving time with rewound parts taken off, s.</summary>
            public double Time, Driven;
            public Vector3 Position, Velocity;
            public Quaternion Rotation;
            public int Gear;
            public bool Bad, Steady;
        }

        static readonly Func<VehicleWheel, MaterialHash> SurfaceMaterial = FindSurfaceMaterial();

        readonly string dir;
        readonly Action<string> log;
        readonly List<Sample> samples = new List<Sample>();
        readonly EdgeRecorder edges;
        StreamWriter file;
        Vehicle car;
        bool traffic;
        int nextSample, nextClear;
        double time, driven;
        Sample held;
        int holdStart = -1, lastBrake;
        bool gearNoted, waiting;
        float lapDistance, lapTime, lastSpeed;
        Vector3 lapStart, lapWay;

        public LapRecorder(string dir, Action<string> log)
        {
            this.dir = Path.Combine(dir, "laps");
            edges = new EdgeRecorder(dir, log);
            this.log = log;
            Guide = new LapGuide(log);
        }

        public bool On => file != null;
        public LapGuide Guide { get; }
        public int Laps { get; private set; }
        public string State { get; private set; } = "";

        /// <summary>False when the player isn't driving.</summary>
        public bool Start(bool withTraffic)
        {
            Ped player = Game.Player.Character;
            Vehicle v = player.CurrentVehicle;
            if (v == null || v.Driver != player)
            {
                return false;
            }
            car = v;
            traffic = withTraffic;
            Directory.CreateDirectory(dir);
            Guide.Load(dir);
            string path = Path.Combine(dir, I($"{DateTime.Now:yyyyMMdd-HHmmss}_{v.DisplayName}{(traffic ? "_traffic" : "")}.csv"));
            file = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
            file.WriteLine(I($"# model=0x{v.Model.Hash:X8} name={v.DisplayName} traffic={traffic}"));
            file.WriteLine("time,x,y,z,heading,vx,vy,vz,speed,slide,yaw_rate,throttle,brake,handbrake,hit_map,hit_vehicle,in_air,wheels_off,surface,flags,street,gear");
            edges.Start(Path.GetFileName(path));
            samples.Clear();
            time = driven = 0;
            holdStart = -1;
            waiting = false;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, player.Handle, WindshieldFlag, false);
            Laps = 0;
            nextSample = nextClear = 0;
            BeginLap();
            log(I($"laps: recording {Path.GetFileName(path)}"));
            return true;
        }

        public void Stop(string why)
        {
            if (!On)
            {
                return;
            }
            file.Dispose();
            file = null;
            edges.Stop();
            Function.Call(Hash.SET_PED_CONFIG_FLAG, Game.Player.Character.Handle, WindshieldFlag, true);
            if (holdStart >= 0 && car.Exists())
            {
                car.IsPositionFrozen = false;
            }
            holdStart = -1;
            log(I($"laps: stopped, {why}, {Laps} full laps, {lapDistance / 1000f:0.0} km of another"));
            car = null;
        }

        void BeginLap()
        {
            lapStart = car.Position;
            lapWay = Flatland.Flat(car.ForwardVector);
            lapDistance = lapTime = 0f;
        }

        public void Update(int now, float dt)
        {
            if (!On)
            {
                return;
            }
            Ped player = Game.Player.Character;
            if (!car.Exists() || player.IsDead)
            {
                Stop(car.Exists() ? "player died" : "car gone");
                return;
            }
            if (player.CurrentVehicle != car)
            {
                // Waits for the player to get back in, or to rewind.
                if (!waiting)
                {
                    waiting = true;
                    log("laps: waiting, out of the car");
                }
                State = "waiting: Shift+F11 puts you back";
                Guide.Draw(now, car);
                return;
            }
            waiting = false;
            if (!traffic)
            {
                NoTraffic(now, car, ref nextClear);
            }
            if (GameApi.WantedLevel() > 0)
            {
                Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player.Handle);
            }
            if (holdStart >= 0)
            {
                Hold(now);
                Guide.Draw(now, car);
                return;
            }
            KeepGear();
            if (car.BrakePower > 0.05f)
            {
                lastBrake = now;
            }
            time += dt;
            driven += dt;
            lapTime += dt;
            lapDistance += car.Speed * dt;
            if (lapDistance > MinLap && car.Position.DistanceTo(lapStart) < LapEnd && Vector3.Dot(Flatland.Flat(car.Velocity), lapWay) > 0.7f)
            {
                Laps++;
                log(I($"laps: lap {Laps} done, {lapDistance / 1000f:0.00} km in {lapTime:0.0} s"));
                GameApi.Notify(I($"~b~Rival Cars~w~: lap {Laps}, {(int)lapTime / 60}:{lapTime % 60f:00.0}"));
                BeginLap();
                // The lap just driven can be the guide for the next one.
                file.Flush();
                Guide.Load(dir);
            }
            Guide.Draw(now, car);
            edges.Update(time, car);
            if (now < nextSample)
            {
                return;
            }
            float since = (now - nextSample + SampleMs) / 1000f;
            nextSample = now + SampleMs;
            Write(Math.Min(0.2f, Math.Max(0.02f, since)));
        }

        void Write(float since)
        {
            Vector3 at = car.Position, v = car.Velocity, forward = car.ForwardVector, right = car.RightVector;
            float speed = v.Length(), ahead = Vector3.Dot(v, forward), side = Vector3.Dot(v, right);
            float slide = speed < 3f ? 0f : (float)(Math.Atan2(side, ahead) * 180.0 / Math.PI);
            bool touching = Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, car.Handle), vehicle = touching && TouchingVehicle();
            int off = 0, wheels = 0;
            string surface = "";
            foreach (VehicleWheel wheel in car.Wheels)
            {
                if (!wheel.IsTouchingSurface)
                {
                    continue;
                }
                wheels++;
                string name = SurfaceMaterial == null ? "" : SurfaceMaterial(wheel).ToString();
                surface = name;
                foreach (string rough in RoughSurfaces)
                {
                    if (name.IndexOf(rough, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        off++;
                        break;
                    }
                }
            }
            bool air = wheels == 0;
            bool impact = (lastSpeed - speed) / since > (Game.GameTime - lastBrake < BrakeMs ? BrakingImpact : Impact);
            lastSpeed = speed;
            bool bad = touching || impact || off >= 2 || Math.Abs(slide) > SpinAngle || speed < 5f || car.UpVector.Z < 0.7f;
            file.WriteLine(I($"{time:0.000},{at.X:0.000},{at.Y:0.000},{at.Z:0.000},{car.Heading:0.00},{v.X:0.000},{v.Y:0.000},{v.Z:0.000},{speed:0.00},{slide:0.0},")
                + I($"{car.WorldRotationVelocity.Z:0.000},{car.ThrottlePower:0.00},{car.BrakePower:0.00},{Bit(Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, HandbrakeControl))},")
                + I($"{Bit(touching && !vehicle)},{Bit(vehicle)},{Bit(air)},{off},{surface},{GameApi.NodeFlags(at)},{GameApi.StreetName(at)},{car.CurrentGear}"));
            samples.Add(new Sample
            {
                Time = time,
                Driven = driven,
                Position = at,
                Velocity = v,
                Rotation = car.Quaternion,
                Gear = car.CurrentGear,
                Bad = bad,
                Steady = wheels == 4 && off == 0 && Math.Abs(slide) < SteadySlide,
            });
            if (samples.Count > 1200)
            {
                samples.RemoveRange(0, 200);
            }
            State = I($"{(off >= 2 ? "off road, " : "")}{(touching ? "hit, " : "")}{lapDistance / 1000f:0.0} km{(Guide.Mode != GuideMode.Off && Guide.Car.Length > 0 ? ", showing " + Guide.Car : "")}{(edges.State.Length > 0 ? ", " + edges.State : "")}");
        }

        /// <summary>
        /// Puts the car back before the last mistake, and again before that on the next press. It's held for a moment, then
        /// goes on at the speed it had. The laps' file says so, for cleaning.
        /// </summary>
        public bool Rewind(int now)
        {
            if (!On)
            {
                return false;
            }
            int i = Choose(samples);
            if (i < 0)
            {
                return false;
            }
            Ped player = Game.Player.Character;
            if (player.CurrentVehicle != car)
            {
                Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, player.Handle);
                player.SetIntoVehicle(car, VehicleSeat.Driver);
            }
            Sample s = samples[i];
            float back = (float)(driven - s.Driven);
            file.WriteLine(I($"REWIND,{s.Time:0.000}"));
            log(I($"laps: rewound {back:0.0} s of driving"));
            lapTime = Math.Max(0f, lapTime - back);
            samples.RemoveRange(i + 1, samples.Count - i - 1);
            driven = s.Driven;
            held = s;
            holdStart = now;
            Function.Call(Hash.SET_VEHICLE_FIXED, car.Handle);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car.Handle, true, true, false);
            Place();
            car.IsPositionFrozen = true;
            return true;
        }

        void Place()
        {
            Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, car.Handle, held.Position.X, held.Position.Y, held.Position.Z, false, false, false);
            car.Quaternion = held.Rotation;
            car.WorldRotationVelocity = Vector3.Zero;
        }

        void Hold(int now)
        {
            int waited = now - holdStart;
            State = I($"rewound, going in {Math.Max(0f, (HoldMs - waited) / 1000f):0.0} s at {held.Velocity.Length() * 3.6f:0} km/h");
            if (waited < HoldMs || (waited < MaxHoldMs && !Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, car.Handle)))
            {
                return;
            }
            holdStart = -1;
            car.IsPositionFrozen = false;
            Place();
            car.Velocity = held.Velocity;
            gearNoted = false;
            KeepGear();
            lastSpeed = held.Velocity.Length();
        }

        /// <summary>
        /// Puts a car going forward back in gear when its gearbox shows reverse: one moved at once can keep it for a minute.
        /// </summary>
        void KeepGear()
        {
            if (car.CurrentGear != 0 || Vector3.Dot(car.Velocity, car.ForwardVector) < 2f)
            {
                return;
            }
            int gear = Math.Max(1, held.Gear);
            car.CurrentGear = gear;
            car.NextGear = gear;
            if (!gearNoted)
            {
                gearNoted = true;
                log(I($"laps: gear 0 set to {gear}, reads {car.CurrentGear}"));
            }
        }

        /// <summary>The sample to go back to; -1 with none.</summary>
        static int Choose(List<Sample> samples)
        {
            if (samples.Count == 0)
            {
                return -1;
            }
            double end = samples[samples.Count - 1].Driven, began = end;
            bool found = false;
            for (int i = samples.Count - 1; i >= 0 && (found || samples[i].Driven > end - Recent); i--)
            {
                if (!samples[i].Bad)
                {
                    continue;
                }
                if (found && began - samples[i].Driven > Joined)
                {
                    break;
                }
                found = true;
                began = samples[i].Driven;
            }
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                if (samples[i].Driven <= began - RewindTime && samples[i].Steady && Good(samples, i))
                {
                    return i;
                }
            }
            return -1;
        }

        static bool Good(List<Sample> samples, int i)
        {
            double from = samples[i].Driven - GoodTime;
            for (; i >= 0 && samples[i].Driven >= from; i--)
            {
                if (samples[i].Bad)
                {
                    return false;
                }
            }
            return true;
        }

        bool TouchingVehicle()
        {
            foreach (Vehicle v in World.GetNearbyVehicles(car.Position, 12f))
            {
                if (v != car && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, car.Handle, v.Handle))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>No traffic this frame, and none left near the car; call every frame.</summary>
        public static void NoTraffic(int now, Vehicle keep, ref int nextClear)
        {
            Function.Call(Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
            Function.Call(Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
            Function.Call(Hash.SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
            if (now < nextClear)
            {
                return;
            }
            nextClear = now + ClearMs;
            foreach (Vehicle v in World.GetNearbyVehicles(keep.Position, ClearRange))
            {
                if (v != keep && !GameApi.IsMissionEntity(v))
                {
                    v.Delete();
                }
            }
        }

        /// <summary>Missing from Enhanced's script hook.</summary>
        static Func<VehicleWheel, MaterialHash> FindSurfaceMaterial()
        {
            MethodInfo getter = typeof(VehicleWheel).GetProperty("SurfaceMaterial")?.GetGetMethod();
            return getter == null || getter.ReturnType != typeof(MaterialHash)
                ? null
                : (Func<VehicleWheel, MaterialHash>)Delegate.CreateDelegate(typeof(Func<VehicleWheel, MaterialHash>), getter);
        }

        static int Bit(bool b) => b ? 1 : 0;

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
