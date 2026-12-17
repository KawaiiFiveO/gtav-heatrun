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
    /// <summary>Learns the player's Rival Profile during races, and writes it and its code.</summary>
    sealed class PlayerProfile
    {
        const string ProgressFile = "learning.txt", CodeFile = "player_code.txt", Profile = "player";
        /// <summary>Racing is within Range of a rival, m, over Fast, m/s, and for KeepMs after either.</summary>
        const float Range = 200f, Fast = 150f / Rival.ToKmh;
        const int KeepMs = 10000;
        const float Behind = 50f, TrafficRange = 250f;
        const int SampleMs = 50, SaveMs = 10000;
        const int Accelerate = 71;
        /// <summary>Change in velocity in one frame, m/s.</summary>
        const float HitChange = 2f;
        const int HitGapMs = 1500;
        /// <summary>Distance before the profile is first written, and between updates, m.</summary>
        const float First = 5000f, Step = 1000f;

        readonly string dir, iniPath;
        readonly DebugLog debug;
        readonly Action<string> log;
        readonly RoomFinder rooms = new RoomFinder();
        readonly RadarHabit radar = new RadarHabit();
        Learner learner = new Learner();
        DriveStudy study;
        int carHandle, nearUntil, fastUntil, nextSample, nextSave, lastHit, percent;
        float written;
        bool unsaved, loaded, racing, relearned;
        Vector3 lastVelocity;

        public PlayerProfile(string dir, string iniPath, DebugLog debug)
        {
            this.debug = debug;
            this.dir = dir;
            this.iniPath = iniPath;
            log = debug.Event;
        }

        public string State => string.Format(CultureInfo.InvariantCulture, "profile {0:0.0} km{1}", learner.Distance / 1000f, learner.Done ? ", done" : racing ? ", learning" : "");

        public void Configure(Config config)
        {
            if (!loaded)
            {
                loaded = true;
                Load();
            }
            if (config.Relearn && !relearned)
            {
                learner = new Learner { Again = File.Exists(PathOf(CodeFile)) };
                study = null;
                written = 0f;
                unsaved = false;
                Try("progress", () => learner.Save(PathOf(ProgressFile)));
                Try("Relearn", () => IniEdit.Save(iniPath, "RivalProfile", "Relearn", "false"));
                GameApi.Notify("~b~Rival Cars~w~: learning your Rival Profile again.");
                log("profile: learning again");
            }
            percent = learner.Percent(config.LearnDistance);
            // The INI may be read-only.
            relearned = config.Relearn;
            if (learner.Done)
            {
                WriteCode(config.PlayerName);
            }
        }

        string PathOf(string file) => Path.Combine(dir, file);

        void Load() => Try("progress", () =>
        {
            string path = PathOf(ProgressFile);
            learner = File.Exists(path) ? Learner.Load(path) : new Learner();
            written = learner.Distance;
            log("profile: " + State);
        });

        public void Save()
        {
            if (unsaved)
            {
                unsaved = false;
                Try("progress", () => learner.Save(PathOf(ProgressFile)));
            }
        }

        void Try(string what, Action write)
        {
            try
            {
                write();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("profile: " + what + " not read or saved, " + e.Message);
            }
        }

        public void Update(int now, Ped player, Fleet fleet)
        {
            Config config = fleet.Config;
            Vehicle car = player.CurrentVehicle;
            bool learning = config.Learn && !learner.Done && car != null && car.Driver == player && car.Model.IsCar;
            Listen(learning ? car : null);
            // Slowing for radar isn't the player's pace.
            racing = learning && Racing(now, car, fleet.Rivals) && !radar.Alerted;
            if (now >= nextSave)
            {
                nextSave = now + SaveMs;
                Save();
            }
            if (!racing)
            {
                return;
            }
            if (study == null || car.Handle != carHandle)
            {
                carHandle = car.Handle;
                Vector3 size = Rival.SizeOf(car);
                study = new DriveStudy(learner, fleet.Map, fleet.Human, Rival.LimitsOf(car.Model), size.X / 2f, size.Y / 2f);
                lastVelocity = car.Velocity;
            }
            LookForHits(now, car);
            if (now < nextSample)
            {
                return;
            }
            nextSample = now + SampleMs;
            study.Weather = config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
            rooms.Begin();
            float throttle = Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, Accelerate);
            bool pressed = Pressed(car, fleet.Rivals);
            debug.Player(car, throttle, pressed);
            study.Update(now / 1000.0, car.Position, car.Velocity, car.ForwardVector, throttle, pressed, () => Traffic(car), rooms.Measure);
            unsaved = true;
            if (learner.Distance >= config.LearnDistance * 1000f)
            {
                Finish(config);
                return;
            }
            if (learner.Percent(config.LearnDistance) > percent)
            {
                percent = learner.Percent(config.LearnDistance);
                GameApi.Notify("~b~Rival Cars~w~: Rival Profile " + percent.ToString(CultureInfo.InvariantCulture) + "% complete.");
            }
            if (learner.Distance >= First && learner.Distance - written >= Step)
            {
                written = learner.Distance;
                log("profile: " + ProfileCode.Of(learner.Style()) + ", " + learner.Evidence());
                if (!learner.Again)
                {
                    WriteProfile(learner.Style());
                }
            }
        }

        void Listen(Vehicle car)
        {
            if (car == null)
            {
                radar.Reset();
            }
            else if (radar.Update(Game.LastFrameTime, RadarLink.PlayerAlert, car.Speed, GameApi.WantedLevel() > 0) is bool slowed)
            {
                learner.Alert(slowed);
                unsaved = true;
                log("profile: " + (slowed ? "slowed" : "ran") + " for radar");
            }
        }

        bool Racing(int now, Vehicle car, List<Rival> rivals)
        {
            if (car.Speed > Fast)
            {
                fastUntil = now + KeepMs;
            }
            if (rivals.Any(r => r.Car.Exists() && r.Car.Position.DistanceTo(car.Position) < Range && Vector3.Dot(r.Car.ForwardVector, car.ForwardVector) > 0f))
            {
                nearUntil = now + KeepMs;
            }
            return now < fastUntil && now < nearUntil;
        }

        static bool Pressed(Vehicle car, List<Rival> rivals) => rivals.Any(r =>
        {
            float ahead = Vector3.Dot(r.Car.Position - car.Position, car.ForwardVector);
            return ahead < 0f && ahead > -Behind && r.Car.Position.DistanceTo(car.Position) < Behind && Vector3.Dot(r.Car.ForwardVector, car.ForwardVector) > 0.5f;
        });

        List<Obstacle> Traffic(Vehicle car)
        {
            var traffic = new List<Obstacle>();
            foreach (Vehicle v in World.GetNearbyVehicles(car.Position, TrafficRange))
            {
                if (v != car && v.Exists())
                {
                    Vector3 size = Rival.SizeOf(v);
                    traffic.Add(new Obstacle(v.Handle, v.Position, v.Velocity, size.X / 2f, size.Y / 2f, false));
                }
            }
            debug.Traffic(traffic, car.Position);
            return traffic;
        }

        void LookForHits(int now, Vehicle car)
        {
            Vector3 velocity = car.Velocity;
            bool sudden = velocity.DistanceTo(lastVelocity) > HitChange;
            lastVelocity = velocity;
            if (!sudden || now - lastHit < HitGapMs || !Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, car.Handle))
            {
                return;
            }
            lastHit = now;
            learner.Hit(World.GetNearbyVehicles(car.Position, 14f).Any(v => v != car && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, car.Handle, v.Handle)));
        }

        void Finish(Config config)
        {
            learner.Done = true;
            unsaved = false;
            Try("progress", () => learner.Save(PathOf(ProgressFile)));
            WriteProfile(ProfileCode.Rounded(learner.Style()));
            WriteCode(config.PlayerName);
            string code = ProfileCode.Of(learner.Style());
            log("profile: done, " + code + ", " + learner.Evidence());
            GameApi.Notify("~b~Rival Cars~w~: your Rival Profile is done: " + config.PlayerName + " = " + code);
        }

        void WriteProfile(Style style) => Try("profile", () => style.Save(Path.Combine(dir, "profiles", Profile + ".ini")));

        void WriteCode(string name) => Try("code", () =>
        {
            string line = name + " = " + ProfileCode.Of(learner.Style()) + "\n", path = PathOf(CodeFile);
            if (!File.Exists(path) || File.ReadAllText(path) != line)
            {
                File.WriteAllText(path, line);
            }
        });
    }
}
