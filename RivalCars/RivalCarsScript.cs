using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Rivals on the player's command, for testing: to ride in, follow, and have police chase. Writes to scripts/RivalCars/:
    /// cars.csv, installed cars; runs.csv, a line per run; drive.csv, the rival 5 times a second; laps/, recorded laps;
    /// edges/, the road's cross-sections beside them; meter.csv, measured cars; events.log. Reads roads.csv, the recorded
    /// lines, and profiles/, driving styles, there, and RivalCars.ini.
    /// </summary>
    /// <remarks>
    /// Keys, with TestKeys:
    ///   F5          ride test: starts or stops; the player rides in a rival with each profile, then 2 long runs of the fast one
    ///   Shift+F5    ride test: skips to the next run
    ///   Ctrl+F5     follow test: spawns a rival for the player to follow, or ends it; behind the player when slower than
    ///               the rival or parked, otherwise ahead
    ///   F12         follow test: parks a police car ahead of the rival, which chases it once it passes, by the game's chase
    ///   Shift+F12   the same, with RoadDriver driving the police car
    ///   Ctrl+F12    shows or hides the rival's path: green, planned path; white, the line it follows; red, edges of the room;
    ///               while recording laps, shows the first lap in the player's direction, all of them, or none
    ///   F8          records laps with no traffic, or stops
    ///   Ctrl+F8     records laps with traffic, or stops
    ///   Shift+F8    while recording, puts the car back before the last mistake; again, further back
    ///   Ctrl+Shift+F8  measures cars from where the player is parked, facing along a long empty road, or stops
    /// </remarks>
    // Disposes its logs in OnAborted, when ScriptHookVDotNet stops the script.
#pragma warning disable CA1001
    public class RivalCarsScript : Script
#pragma warning restore CA1001
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string RideCar = "adder", CopCar = "police3", Cop = "s_m_y_cop_01";
        const float ToKmh = Rival.ToKmh;
        const int LogMs = 200, TrafficMs = 1000, LoadMs = 15000, SettleMs = 8000, MinSettleMs = 1500;
        /// <summary>Short and long ride runs, s, and the braking check at the end of a short run.</summary>
        const float ShortRun = 75f, LongRun = 300f, BrakeTime = 12f, SlowKmh = 130f;
        const int LongRuns = 2;
        /// <summary>Starting speed of a ride run's car, m/s.</summary>
        const float RideStart = 25f;
        /// <summary>Spawned to the right of the node, m.</summary>
        const float LaneOffset = 3f, ShoulderOffset = 7f;
        const float SpawnBehind = 300f, SpawnAhead = 350f, CopAhead = 250f;
        /// <summary>Follow test ends with the rival this far away, m.</summary>
        const float FollowRange = 1500f;
        /// <summary>The chase ends with the officer this far from the rival, m, or after ChaseTime, s.</summary>
        const float ChaseRange = 500f, ChaseTime = 90f;
        /// <summary>RoadDriver's police car: faster than the rival by this, km/h, until this close, m.</summary>
        const float CopFaster = 50f, CopClose = 30f;
        /// <summary>The game's chase counts as not working when the car is slower than this after StallTime, km/h, s.</summary>
        const float StallKmh = 10f, StallTime = 4f;
        /// <summary>Classes of rivals' cars: compact, sedan, coupe, muscle, sports classic, sports, and super.</summary>
        static readonly HashSet<int> RivalClasses = new HashSet<int> { 0, 1, 3, 4, 5, 6, 7 };
        /// <summary>Classes of the game's own cars used: sports and super.</summary>
        static readonly HashSet<int> GameClasses = new HashSet<int> { 6, 7 };
        /// <summary>Game cars never used: rocket, weapon, and arena cars.</summary>
        static readonly HashSet<string> NeverUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Voltic2", "Vigilante", "Scramjet", "ZR380", "ZR3802", "ZR3803", "Toreador" };
        const int EmergencyClass = 18;
        /// <summary>Ped config flag: can fly through the windshield.</summary>
        const int WindshieldFlag = 32;
        /// <summary>Control: get out of the vehicle.</summary>
        const int VehicleExit = 75;
        /// <summary>The game's normal driving style.</summary>
        const int NormalStyle = 786603;

        Style[] Setups = Style.Presets;
        /// <summary>The fast profile, for the long runs and the police.</summary>
        Style Fast => Setups.FirstOrDefault(s => s.Name.Equals("fast", StringComparison.OrdinalIgnoreCase)) ?? Setups[0];

        enum Stage { None, Load, Settle, Drive, Return }

        readonly string dir;
        readonly StreamWriter events, drive, runs;
        readonly List<TextElement> lines = new List<TextElement>();
        readonly List<Model> addOns = new List<Model>();
        /// <summary>Highest speed of each ambient vehicle on highways, km/h, by handle.</summary>
        readonly Dictionary<int, float> traffic = new Dictionary<int, float>();

        Rival rival;
        string test = "";
        int now, nextLog, nextTraffic;
        bool started;

        // Ride test.
        Stage stage;
        int stageStart, run;
        RoadNode origin, start;
        bool brakeDone, claimed;
        Vehicle ownCar, newCar;
        Vector3 ownPosition;
        float brakeTime, brakeDistance, brakeFrom;

        // Follow test.
        Model followCar;
        bool followLoading;
        int followStart;

        // Chase.
        Vehicle copCar;
        Ped cop;
        Rival copDriver;
        bool copLoading, copOwn, chasing, stalled;
        bool draw = true;
        HumanRoads human = new HumanRoads();
        readonly string iniPath;
        Config config;
        readonly CarPool pool = new CarPool();
        readonly Random random = new Random();

        readonly LapRecorder laps;
        readonly CarMeter meter;
        float chaseTime, copTop, copClosest;

        public RivalCarsScript()
        {
            dir = Path.Combine(BaseDirectory, "RivalCars");
            iniPath = Path.Combine(BaseDirectory, "RivalCars.ini");
            config = Config.Load(iniPath);
            Directory.CreateDirectory(dir);
            events = Open("events.log", null);
            drive = Open("drive.csv", "time,test,setup,model,speed,target,weather,limit,brake,throttle,player_distance,player_ahead,flags,street,side_offset,"
                + "lanes,side,error,blocked,nudging,pushing,room_left,room_right,following,off_line,sliding,tilt,wheels_down,limited_by,route_length,nodes_loaded,collision_loaded,hit,body,cop_speed,cop_distance,x,y,z");
            runs = Open("runs.csv", "test,setup,model,planned_s,time_s,average,max,at_speed_share,highway_share,hits,crashes,resets,off_highway,route_ends,"
                + "ended,brake_from,brake_s,brake_m,score");
            string exe;
            using (var process = Process.GetCurrentProcess())
            {
                exe = process.MainModule.FileName;
            }
            Log(I($"start: {Path.GetFileName(exe)} {FileVersionInfo.GetVersionInfo(exe).FileVersion}, ")
                + I($"ScriptHookVDotNet {typeof(Script).Assembly.GetName().Version}, ")
                + I($"Menyoo {(File.Exists(Path.Combine(Path.GetDirectoryName(exe), "Menyoo.asi")) ? "installed" : "not installed")}"));
            laps = new LapRecorder(dir, Log);
            meter = new CarMeter(dir, Log);
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
        }

        StreamWriter Open(string name, string header)
        {
            string path = Path.Combine(dir, name);
            if (header != null && File.Exists(path) && File.ReadLines(path).FirstOrDefault() != header)
            {
                // Keeps a log with other columns under another name.
                File.Move(path, Path.Combine(dir, I($"{Path.GetFileNameWithoutExtension(name)}-{DateTime.Now:yyyyMMdd-HHmmss}.csv")));
            }
            bool fresh = !File.Exists(path) || new FileInfo(path).Length == 0;
            var writer = new StreamWriter(path, true, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (fresh && header != null)
            {
                writer.WriteLine(header);
            }
            return writer;
        }

        void OnAborted(object sender, EventArgs e)
        {
            if (stage != Stage.None)
            {
                ReturnPlayer();
                FreeOwnCar();
            }
            DeleteNewCar();
            laps.Stop("script stop");
            meter.Stop("script stop");
            EndChase("script stop", true);
            rival?.Delete();
            TrafficSummary();
            Log("stop");
            events.Dispose();
            drive.Dispose();
            runs.Dispose();
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (!config.TestKeys)
            {
                return;
            }
            switch (e.KeyData)
            {
                case Keys.F8:
                case Keys.F8 | Keys.Control:
                    ToggleLaps(e.Control);
                    break;
                case Keys.F8 | Keys.Shift:
                    if (laps.On && !laps.Rewind(now))
                    {
                        Notify("nothing to go back to yet.");
                    }
                    break;
                case Keys.F8 | Keys.Control | Keys.Shift:
                    ToggleMeter();
                    break;
                case Keys.F5 when stage == Stage.None:
                    StartRide();
                    break;
                case Keys.F5 when stage != Stage.Return:
                    if (stage == Stage.Drive)
                    {
                        FinishRun("stopped by player");
                    }
                    StopRide("stopped by player");
                    break;
                case Keys.F5 | Keys.Shift when stage == Stage.Drive:
                    FinishRun("skipped");
                    NextRun();
                    break;
                case Keys.F5 | Keys.Control:
                    ToggleFollow();
                    break;
                case Keys.F12:
                    StartCop(false);
                    break;
                case Keys.F12 | Keys.Shift:
                    StartCop(true);
                    break;
                case Keys.F12 | Keys.Control when laps.On:
                    Notify(laps.Guide.NextMode());
                    break;
                case Keys.F12 | Keys.Control:
                    draw = !draw;
                    break;
            }
        }

        void OnTick(object sender, EventArgs e)
        {
            now = Game.GameTime;
            float dt = Game.LastFrameTime;
            if (!started && !Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT))
            {
                started = true;
                ListCars();
                LoadRoads();
                LoadSettings();
            }
            Ped player = Game.Player.Character;
            if (rival != null)
            {
                if (GameApi.WantedLevel() > 0)
                {
                    Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player.Handle);
                }
                rival.Weather = config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
                rival.Update(now, dt);
            }
            laps.Update(now, dt);
            meter.Update(now, dt);
            UpdateRide(player, dt);
            UpdateFollow(player);
            UpdateCop(player, dt);
            if (now >= nextLog)
            {
                nextLog = now + LogMs;
                WriteDrive(player);
            }
            if (now >= nextTraffic)
            {
                nextTraffic = now + TrafficMs;
                ScanTraffic(player);
            }
            if (draw)
            {
                DrawLines();
            }
            DrawOverlay(player);
        }

        // Roads, profiles, and settings

        void LoadRoads()
        {
            try
            {
                human = HumanRoads.Load(Path.Combine(dir, "roads.csv"));
                Log(I($"roads: {human.Courses.Count} recorded") + string.Concat(human.Courses.Select(c => I($", {c.Count * c.Step / 1000f:0.0} km with {c.Lines} lines"))));
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is IndexOutOfRangeException || e is NullReferenceException)
            {
                human = new HumanRoads();
                Log("roads: not read, " + e.Message);
                Notify("roads.csv not read.");
            }
        }

        /// <summary>Read again at the start of each test, so changes don't need a reload.</summary>
        void LoadSettings()
        {
            try
            {
                // ScriptSettings gives defaults, with no exception, for a file it can't open.
                using (new StreamReader(iniPath))
                {
                }
                config = Config.Load(iniPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log("settings: INI not read, " + e.Message);
            }
            try
            {
                Setups = Style.LoadAll(Path.Combine(dir, "profiles")).ToArray();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Setups = Style.Presets;
                Log("settings: profiles not read, " + e.Message);
            }
            Log(I($"settings: speed {config.Speed * 100f:0}%, up to {config.RainSlowdown * 100f:0}% slower in rain, cars {config.CarChoice}, ")
                + I($"profiles {string.Join(", ", Setups.Select(s => s.Name))}, used: {(config.Profile.Length > 0 ? config.Profile : "random")}"));
        }

        Model PickCar()
        {
            Vehicle own = Game.Player.Character.CurrentVehicle;
            float top = own == null ? 0f : Rival.LimitsOf(own.Model).Top * ToKmh;
            PoolCar car = pool.Pick(random, config.CarChoice == CarChoice.Match, own?.Model.Hash ?? 0, top);
            if (car == null)
            {
                return RideModel();
            }
            Log(I($"follow: picked {car.Name}, {car.Top:0} km/h, {(config.CarChoice == CarChoice.Match && top > 0f ? I($"to match {own.DisplayName}, {top:0} km/h, from {pool.Matching(own.Model.Hash, top).Count} cars") : "at random")}"));
            return new Model(car.Hash);
        }

        Style PickProfile() => Setups.FirstOrDefault(s => s.Name.Equals(config.Profile, StringComparison.OrdinalIgnoreCase)) ?? Setups[random.Next(Setups.Length)];

        // Cars

        /// <summary>
        /// Writes every installed car with its class to cars.csv, and fills the add-on cars used, slowest estimate first.
        /// New is a car not in VehicleHash; an add-on is a new car that's not in the game's list of GTA Online cars either.
        /// </summary>
        void ListCars()
        {
            var known = new HashSet<int>(Enum.GetValues(typeof(VehicleHash)).Cast<VehicleHash>().Select(h => unchecked((int)h)));
            var online = new HashSet<int>();
            int count = Function.Call<int>(Hash.GET_NUM_DLC_VEHICLES);
            for (int i = 0; i < count; i++)
            {
                online.Add(Function.Call<int>(Hash.GET_DLC_VEHICLE_MODEL, i));
            }
            var found = new List<KeyValuePair<float, Model>>();
            int total = 0, fresh = 0;
            using (var csv = new StreamWriter(Path.Combine(dir, "cars.csv"), false, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" })
            {
                csv.WriteLine("hash,name,display_name,class,new,online_list,add_on,top_speed,top,accel,brake,grip");
                pool.Cars.Clear();
                foreach (int hash in Vehicle.GetAllModelValues())
                {
                    total++;
                    var model = new Model(hash);
                    if (!model.IsCar)
                    {
                        continue;
                    }
                    bool isNew = !known.Contains(hash), listed = online.Contains(hash), addOn = isNew && !listed;
                    int cls = Function.Call<int>(Hash.GET_VEHICLE_CLASS_FROM_NAME, hash);
                    string display = Vehicle.GetModelDisplayName(model), name = isNew ? "" : ((VehicleHash)unchecked((uint)hash)).ToString();
                    // Written before the estimate, which crashes the game for a model with no handling data.
                    csv.Write(I($"0x{hash:X8},{name},{display},{cls},{isNew},{listed},{addOn},"));
                    float top = RivalClasses.Contains(cls) ? TopSpeed(model) : 0f;
                    CarLimits limits = top > 0f ? Rival.LimitsOf(model) : null;
                    csv.WriteLine(limits != null ? I($"{top:0.0},{limits.Top * ToKmh:0},{limits.Accel:0.0},{limits.Brake:0.0},{limits.Grip:0.0}") : ",,,,");
                    if (isNew)
                    {
                        fresh++;
                    }
                    if (top > 0f && (addOn ? RivalClasses : GameClasses).Contains(cls) && !NeverUsed.Contains(name))
                    {
                        pool.Cars.Add(new PoolCar { Hash = hash, Name = display, AddOn = addOn, Top = limits.Top * ToKmh });
                    }
                    if (addOn && RivalClasses.Contains(cls))
                    {
                        found.Add(new KeyValuePair<float, Model>(top, model));
                        Log(I($"add-on car: {display}, class {cls}, top speed {(limits != null ? limits.Top * ToKmh : 0f):0} km/h"));
                    }
                }
            }
            addOns.AddRange(found.OrderBy(f => f.Key).Select(f => f.Value));
            Log(I($"{total} vehicle models, {fresh} cars not in VehicleHash, {online.Count} in the GTA Online list, {addOns.Count} add-on cars used"));
        }

        /// <summary>The 959 when it's installed, for the pace the profiles are made for; otherwise a game car, which is much slower.</summary>
        Model RideModel()
        {
            var fast = new Model("por959");
            return addOns.Any(m => m.Hash == fast.Hash) ? fast : new Model(RideCar);
        }

        static float TopSpeed(Model model) => Function.Call<float>(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED, model.Hash) * ToKmh;

        /// <summary>Creates a car to the right of the node, removing ambient vehicles there; null with no room.</summary>
        static Vehicle CreateAt(Model model, RoadNode node, float offset)
        {
            Vector3 at = node.Position + new Vector3(node.Direction.Y, -node.Direction.X, 0f) * offset + Vector3.WorldUp * 0.5f;
            Vehicle own = Game.Player.Character.CurrentVehicle;
            foreach (Vehicle v in World.GetNearbyVehicles(at, 12f))
            {
                if (v != own && !GameApi.IsMissionEntity(v))
                {
                    v.Delete();
                }
            }
            Vehicle car = GameApi.CreateVehicle(model, at, Roads.HeadingOf(node.Direction));
            if (car != null)
            {
                Function.Call(Hash.SET_VEHICLE_ENGINE_ON, car.Handle, true, true, false);
            }
            return car;
        }

        static Ped CreateDriver(Vehicle car) =>
            Entity.FromHandle(Function.Call<int>(Hash.CREATE_RANDOM_PED_AS_DRIVER, car.Handle, true)) as Ped;

        static bool CollisionLoaded(Vehicle car) => Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, car.Handle);

        // Laps and measuring

        bool Busy => stage != Stage.None || rival != null || followLoading;

        void ToggleLaps(bool traffic)
        {
            if (laps.On)
            {
                int done = laps.Laps;
                laps.Stop("by player");
                Notify(I($"recording ended, {done} full laps."));
            }
            else if (Busy || meter.On)
            {
                Notify("end the other test first.");
            }
            else
            {
                Notify(laps.Start(traffic) ? "recording laps. Shift+F8 rewinds." : "start in a car.");
            }
        }

        void ToggleMeter()
        {
            if (meter.On)
            {
                meter.Stop("by player");
            }
            else if (Busy || laps.On)
            {
                Notify("end the other test first.");
            }
            else if (!meter.Start(addOns))
            {
                Notify("start in a car.");
            }
        }

        // Ride test

        void StartRide()
        {
            if (rival != null || followLoading || laps.On || meter.On)
            {
                Notify("end the other test first.");
                return;
            }
            Ped player = Game.Player.Character;
            Vehicle car = player.CurrentVehicle;
            if (car == null || car.Driver != player || !Roads.Nearest(car.Position, car.ForwardVector, out origin))
            {
                Notify("start in a car on a highway, facing along it.");
                return;
            }
            ownCar = car;
            ownPosition = car.Position;
            claimed = !GameApi.IsMissionEntity(car);
            if (claimed)
            {
                GameApi.Claim(car);
            }
            player.IsInvincible = true;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, player.Handle, WindshieldFlag, false);
            LoadSettings();
            start = origin;
            run = 0;
            test = "ride";
            Log("ride test started at " + GameApi.StreetName(origin.Position));
            Go(Stage.Load);
        }

        bool Long => run >= Setups.Length;

        Style RunSetup => Long ? Fast : Setups[run];

        float Planned => Long ? LongRun : ShortRun;

        void Go(Stage next)
        {
            stage = next;
            stageStart = now;
        }

        void UpdateRide(Ped player, float dt)
        {
            if (stage == Stage.None)
            {
                return;
            }
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, VehicleExit, true);
            int waited = now - stageStart;
            switch (stage)
            {
                case Stage.Load:
                    var model = RideModel();
                    if (GameApi.Load(model))
                    {
                        Place(player, model);
                    }
                    else if (waited > LoadMs)
                    {
                        StopRide("model not loaded");
                    }
                    break;
                case Stage.Settle:
                    if (!newCar.Exists())
                    {
                        StopRide("new car gone while settling");
                    }
                    else if (waited > SettleMs || (waited > MinSettleMs && CollisionLoaded(newCar)))
                    {
                        Settled(player);
                    }
                    break;
                case Stage.Drive:
                    Ride(dt);
                    break;
                case Stage.Return:
                    if (ownCar == null || !ownCar.Exists() || waited > SettleMs || (waited > MinSettleMs && CollisionLoaded(ownCar)))
                    {
                        FreeOwnCar();
                        stage = Stage.None;
                        test = "";
                        Notify("ride test ended.");
                    }
                    break;
            }
        }

        /// <summary>Puts the player in a new car at the run's start, frozen until map collision loads.</summary>
        void Place(Ped player, Model model)
        {
            newCar = CreateAt(model, start, LaneOffset);
            if (newCar == null)
            {
                StopRide("no room for a car");
                return;
            }
            newCar.IsPositionFrozen = true;
            player.SetIntoVehicle(newCar, VehicleSeat.Passenger);
            HideOwnCar(true);
            rival?.Delete();
            rival = null;
            Go(Stage.Settle);
        }

        /// <summary>Starts the run once the car has settled.</summary>
        void Settled(Ped player)
        {
            newCar.PlaceOnGround();
            newCar.IsPositionFrozen = false;
            if (!player.IsInVehicle(newCar))
            {
                player.SetIntoVehicle(newCar, VehicleSeat.Passenger);
            }
            Ped driver = CreateDriver(newCar);
            if (driver == null)
            {
                StopRide("no driver created");
                return;
            }
            driver.IsInvincible = true;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, driver.Handle, WindshieldFlag, false);
            Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, newCar.Handle, RideStart);
            rival = new Rival(newCar, driver, RunSetup, human, config.Speed, random.Next(), Rival.LimitsOf(newCar.Model), Log);
            newCar = null;
            brakeDone = false;
            brakeFrom = brakeTime = brakeDistance = 0f;
            Log(I($"run {run + 1}/{Setups.Length + LongRuns}: {RunSetup}, {Planned:0} s"));
            Go(Stage.Drive);
        }

        void Ride(float dt)
        {
            if (rival.Wreck != null || rival.Time >= Planned)
            {
                FinishRun(rival.Wreck ?? "");
                NextRun();
                return;
            }
            if (Long || rival.Time < ShortRun - BrakeTime)
            {
                return;
            }
            if (rival.SlowTo <= 0f)
            {
                rival.SlowTo = SlowKmh;
                brakeFrom = rival.Kmh;
            }
            else if (!brakeDone)
            {
                brakeTime += dt;
                brakeDistance += rival.Car.Speed * dt;
                brakeDone = rival.Kmh <= SlowKmh + 5f;
            }
        }

        /// <summary>Writes the rival's run to runs.csv.</summary>
        void FinishRun(string ended)
        {
            bool riding = stage == Stage.Drive;
            float planned = riding ? Planned : rival.Time;
            float score = rival.Score(planned), time = Math.Max(0.01f, rival.Time);
            float average = rival.Distance / time * ToKmh, highway = rival.HighwayTime / time;
            string name = rival.Car.Exists() ? rival.Car.DisplayName : "";
            string brake = riding && brakeDone && brakeFrom > SlowKmh + 20f ? I($"{brakeFrom:0},{brakeTime:0.0},{brakeDistance:0}") : ",,";
            runs.WriteLine(I($"{test}{(riding && Long ? "-long" : "")},{rival.Setup},{name},{planned:0},{rival.Time:0.0},{average:0},{rival.MaxSpeed:0},")
                + I($"{rival.AtSpeedTime / time:0.00},{highway:0.00},{rival.Hits},{rival.Crashes},{rival.Resets},{rival.OffHighway},{rival.RouteEnds},{ended},{brake},{score:0.0}"));
            Log(I($"run ended: {rival.Setup}, {(ended.Length > 0 ? ended : "full time")}, {rival.Time:0} s, average {average:0} km/h, ")
                + I($"{rival.Hits} hits, {rival.Crashes} crashes, {rival.Resets} resets, highway {highway * 100f:0}%, score {score:0.0}"));
        }

        /// <summary>Short runs start at the same place; long runs, where the last one ended if it's on a highway.</summary>
        void NextRun()
        {
            run++;
            start = origin;
            if (Long && rival.Car.Exists() && Roads.Nearest(rival.Car.Position, rival.Car.ForwardVector, out RoadNode here))
            {
                start = here;
            }
            if (run >= Setups.Length + LongRuns)
            {
                StopRide("finished");
                return;
            }
            Go(Stage.Load);
        }

        void StopRide(string why)
        {
            Log("ride test ended: " + why);
            ReturnPlayer();
            rival?.Delete();
            rival = null;
            DeleteNewCar();
            TrafficSummary();
            Go(Stage.Return);
        }

        /// <summary>The player's own car waits where the test started, frozen, out of traffic's way.</summary>
        void HideOwnCar(bool hide)
        {
            if (ownCar != null && ownCar.Exists())
            {
                ownCar.IsPositionFrozen = hide;
                ownCar.IsVisible = !hide;
                ownCar.IsCollisionEnabled = !hide;
            }
        }

        /// <summary>Puts the player in their own car, or where it was.</summary>
        void ReturnPlayer()
        {
            Ped player = Game.Player.Character;
            if (ownCar != null && ownCar.Exists())
            {
                player.SetIntoVehicle(ownCar, VehicleSeat.Driver);
            }
            else
            {
                player.Position = ownPosition;
            }
        }

        void FreeOwnCar()
        {
            Ped player = Game.Player.Character;
            player.IsInvincible = false;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, player.Handle, WindshieldFlag, true);
            HideOwnCar(false);
            if (claimed)
            {
                GameApi.Release(ownCar);
            }
            ownCar = null;
        }

        void DeleteNewCar()
        {
            if (newCar != null && newCar.Exists())
            {
                newCar.Delete();
            }
            newCar = null;
        }

        // Follow test

        void ToggleFollow()
        {
            if (stage != Stage.None || laps.On || meter.On)
            {
                Notify("end the other test first.");
            }
            else if (rival != null)
            {
                EndFollow("ended by player");
            }
            else if (!followLoading)
            {
                LoadSettings();
                followCar = PickCar();
                followLoading = true;
                followStart = now;
            }
        }

        void UpdateFollow(Ped player)
        {
            if (followLoading)
            {
                if (GameApi.Load(followCar))
                {
                    followLoading = false;
                    Log(I($"follow: model loaded in {(now - followStart) / 1000f:0.0} s"));
                    SpawnFollow(player);
                }
                else if (now - followStart > LoadMs)
                {
                    followLoading = false;
                    Notify("car model not loaded.");
                    Log("follow: model not loaded");
                }
            }
            else if (stage == Stage.None && rival != null)
            {
                if (rival.Wreck != null)
                {
                    EndFollow(rival.Wreck);
                }
                else if (rival.Car.Position.DistanceTo(player.Position) > FollowRange)
                {
                    EndFollow("out of range");
                }
            }
        }

        void SpawnFollow(Ped player)
        {
            Entity at = (Entity)player.CurrentVehicle ?? player;
            float top = Rival.LimitsOf(followCar).Top * ToKmh;
            Style setup = PickProfile();
            float cruise = top * setup.Pace * config.Speed;
            bool ahead = at.Speed * ToKmh > cruise - 10f;
            if (!Roads.Nearest(at.Position, at.ForwardVector, out RoadNode here)
                || !Roads.Walk(here, ahead ? SpawnAhead : SpawnBehind, !ahead, out RoadNode node))
            {
                Notify("no highway nodes to spawn on.");
                return;
            }
            Vehicle car = CreateAt(followCar, node, LaneOffset);
            Ped driver = car == null ? null : CreateDriver(car);
            if (driver == null)
            {
                car?.Delete();
                Notify("no room for a rival.");
                return;
            }
            Log(I($"follow: {car.DisplayName}, top speed {top:0} km/h, {setup}, {car.Position.DistanceTo(player.Position):0} m ")
                + I($"{(ahead ? "ahead" : "behind")}, on screen {car.IsOnScreen}, collision loaded {CollisionLoaded(car)}"));
            Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, car.Handle, cruise / ToKmh);
            rival = new Rival(car, driver, setup, human, config.Speed, random.Next(), Rival.LimitsOf(car.Model), Log);
            test = "follow";
        }

        void EndFollow(string why)
        {
            float distance = rival.Car.Exists() ? rival.Car.Position.DistanceTo(Game.Player.Character.Position) : -1f;
            FinishRun(why);
            Log(I($"follow ended at {distance:0} m: {why}"));
            rival.Release();
            rival = null;
            test = "";
            TrafficSummary();
        }

        // Chase

        void StartCop(bool own)
        {
            if (stage != Stage.None || rival == null || copCar != null || copLoading)
            {
                Notify("needs a follow test, with no police car yet.");
                return;
            }
            copLoading = true;
            copOwn = own;
        }

        void UpdateCop(Ped player, float dt)
        {
            if (copLoading)
            {
                bool carLoaded = GameApi.Load(new Model(CopCar)), copLoaded = GameApi.Load(new Model(Cop));
                if (rival == null)
                {
                    copLoading = false;
                }
                else if (carLoaded && copLoaded)
                {
                    copLoading = false;
                    SpawnCop();
                }
                return;
            }
            if (copCar == null)
            {
                return;
            }
            if (rival == null || rival.Wreck != null || !rival.Car.Exists())
            {
                EndChase("rival ended", false);
                return;
            }
            if (!copCar.Exists() || cop == null || !cop.Exists() || cop.IsDead)
            {
                EndChase("police car or officer gone", false);
                return;
            }
            Vector3 gap = rival.Car.Position - copCar.Position;
            float distance = gap.Length();
            if (!chasing)
            {
                if (Vector3.Dot(gap, copCar.ForwardVector) > 5f)
                {
                    chasing = true;
                    chaseTime = copTop = 0f;
                    copClosest = float.MaxValue;
                    stalled = false;
                    GameApi.SetSiren(copCar, true);
                    if (copOwn)
                    {
                        copDriver = new Rival(copCar, cop, Fast, human, config.Speed, random.Next(), Rival.LimitsOf(copCar.Model), m => Log("police: " + m));
                    }
                    else
                    {
                        Function.Call(Hash.TASK_VEHICLE_CHASE, cop.Handle, rival.Driver.Handle);
                    }
                    Log(I($"chase started, {(copOwn ? "own driver" : "game's chase")}: rival {rival.Kmh:0} km/h, {distance:0} m"));
                }
                return;
            }
            chaseTime += dt;
            if (copDriver != null)
            {
                copDriver.Limits.Top = Math.Max(copDriver.Limits.Top, (rival.Kmh + CopFaster) / ToKmh);
                copDriver.SlowTo = Math.Max(30f, rival.Kmh + (distance > CopClose ? CopFaster : 0f));
                copDriver.Weather = rival.Weather;
                copDriver.Update(now, dt);
            }
            else if (!stalled && chaseTime > StallTime && copTop < StallKmh)
            {
                // Second try, with another task.
                stalled = true;
                const int Follow = 7, SwerveAroundAll = 786468;
                Log("the game's chase didn't move the police car; trying a follow mission");
                Function.Call(Hash.TASK_VEHICLE_MISSION_PED_TARGET, cop.Handle, copCar.Handle, rival.Driver.Handle, Follow, 80f, SwerveAroundAll, 10f, 0f, true);
            }
            copTop = Math.Max(copTop, copCar.Speed * ToKmh);
            if (chaseTime > 5f)
            {
                copClosest = Math.Min(copClosest, distance);
            }
            if (distance > ChaseRange)
            {
                EndChase("rival got away", false);
            }
            else if (chaseTime > ChaseTime)
            {
                EndChase("time", false);
            }
            else if (copCar.Position.DistanceTo(player.Position) > FollowRange)
            {
                EndChase("player out of range", false);
            }
        }

        void SpawnCop()
        {
            if (!Roads.Nearest(rival.Car.Position, rival.Car.ForwardVector, out RoadNode here)
                || !Roads.Walk(here, CopAhead, false, out RoadNode node))
            {
                Notify("no highway nodes for the police car.");
                return;
            }
            copCar = CreateAt(new Model(CopCar), node, ShoulderOffset);
            if (copCar == null)
            {
                Notify("no room for the police car.");
                return;
            }
            cop = GameApi.CreateCop(copCar, new Model(Cop));
            chasing = false;
            copCar.AddBlip();
            Log(I($"police car parked {copCar.Position.DistanceTo(rival.Car.Position):0} m from the rival"));
        }

        void EndChase(string why, bool delete)
        {
            if (copCar == null)
            {
                return;
            }
            if (chasing)
            {
                Log(I($"chase ended: {why}, {chaseTime:0} s, police car's top speed {copTop:0} km/h, closest after 5 s: ")
                    + (copClosest < float.MaxValue ? I($"{copClosest:0} m") : "none"));
            }
            bool car = copCar.Exists(), officer = cop != null && cop.Exists();
            if (car)
            {
                foreach (Blip blip in copCar.AttachedBlips)
                {
                    blip.Delete();
                }
                GameApi.SetSiren(copCar, false);
            }
            if (delete)
            {
                if (officer)
                {
                    cop.Delete();
                }
                if (car)
                {
                    copCar.Delete();
                }
            }
            else
            {
                if (car && officer && !cop.IsDead)
                {
                    GameApi.LetGo(cop);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, cop.Handle, copCar.Handle, 20f, NormalStyle);
                }
                GameApi.Release(cop);
                GameApi.Release(copCar);
            }
            copCar = null;
            cop = null;
            copDriver = null;
            chasing = false;
        }

        // Logs

        /// <summary>Keeps the highest speed of each ambient vehicle on highway nodes within 300 m of the player.</summary>
        void ScanTraffic(Ped player)
        {
            foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 300f))
            {
                if (!v.Exists() || v == player.CurrentVehicle || GameApi.IsMissionEntity(v) || GameApi.VehicleClass(v) == EmergencyClass)
                {
                    continue;
                }
                Ped driver = v.Driver;
                float kmh = v.Speed * ToKmh;
                if (driver == null || !driver.Exists() || kmh < 20f || (traffic.TryGetValue(v.Handle, out float known) && known >= kmh))
                {
                    continue;
                }
                int flags = GameApi.NodeFlags(v.Position);
                if (flags < 0 || (flags & RoadNode.HighwayFlag) == 0)
                {
                    continue;
                }
                if (kmh > 140f && (!traffic.TryGetValue(v.Handle, out float before) || before <= 140f))
                {
                    Log(I($"fast traffic: {v.DisplayName}, {kmh:0} km/h"));
                }
                traffic[v.Handle] = kmh;
            }
        }

        void TrafficSummary()
        {
            if (traffic.Count == 0)
            {
                return;
            }
            List<float> speeds = traffic.Values.OrderBy(s => s).ToList();
            Log(I($"highway traffic so far: {speeds.Count} vehicles, top speeds: median {speeds[speeds.Count / 2]:0}, ")
                + I($"95% {speeds[speeds.Count * 95 / 100]:0}, highest {speeds[speeds.Count - 1]:0} km/h, {speeds.Count(s => s > 150f)} over 150"));
        }

        /// <summary>Columns of drive.csv from RoadDriver.</summary>
        static string RoadState(Rival r)
        {
            RoadDriver road = r.Road;
            if (road?.Road == null)
            {
                return ",,,,,,,,,,,,,game";
            }
            Lanes lanes = r.Route.Nodes.Count > 0 ? r.Route.Nodes[Math.Min(r.Route.Ahead, r.Route.Nodes.Count - 1)].Lanes : Lanes.OneWay(1);
            Room room = road.RoomAt(r.Car.Position);
            return I($"{lanes.Count}{(lanes.TwoWay ? I($" two-way {lanes.Median:0.0}") : "")},{road.Side:0.0},{road.Error:0.0},{road.Blocked},{road.Nudges.Count},")
                + I($"{r.Pushing},{room.Left:0.0},{room.Right:0.0},{road.Following},{road.OffLine(road.Road.Locate(r.Car.Position).Along):0.0},{road.Sliding:0},{r.Tilt:0.0},{r.Car.IsOnAllWheels},{r.Limiter()}");
        }

        void DrawLines()
        {
            RoadDriver road = rival?.Road;
            if (road == null || !rival.Car.Exists())
            {
                return;
            }
            if (road.Road == null)
            {
                return;
            }
            float along = road.Road.Locate(rival.Car.Position).Along;
            List<Vector3> left = new List<Vector3>(), right = new List<Vector3>(), racing = new List<Vector3>();
            road.Edges(along, left, right, racing);
            DrawPath(left, Color.FromArgb(200, 255, 60, 60));
            DrawPath(right, Color.FromArgb(200, 255, 60, 60));
            DrawPath(racing, Color.FromArgb(150, 255, 255, 255));
            DrawPath(road.Trail(along), Color.FromArgb(255, 40, 255, 80));
        }

        static void DrawPath(List<Vector3> points, Color color)
        {
            for (int i = 0; i + 1 < points.Count; i++)
            {
                GameApi.DrawLine(points[i] + Vector3.WorldUp * 0.4f, points[i + 1] + Vector3.WorldUp * 0.4f, color);
            }
        }

        void WriteDrive(Ped player)
        {
            if (rival == null || rival.Wreck != null || !rival.Car.Exists() || (stage != Stage.None && stage != Stage.Drive))
            {
                return;
            }
            Vehicle car = rival.Car;
            Entity from = (Entity)player.CurrentVehicle ?? player;
            Vector3 at = car.Position, gap = at - from.Position;
            string police = copCar != null && copCar.Exists() ? I($"{copCar.Speed * ToKmh:0},{copCar.Position.DistanceTo(at):0}") : ",";
            drive.WriteLine(I($"{now / 1000.0:0.00},{test},{rival.Setup},{car.DisplayName},{rival.Kmh:0.0},{rival.Target:0},{rival.Weather:0.00},{rival.LimitKmh:0},")
                + I($"{car.BrakePower:0.00},{car.ThrottlePower:0.00},{gap.Length():0},{Vector3.Dot(gap, from.ForwardVector):0},")
                + I($"0x{rival.Flags:X},{GameApi.StreetName(at)},{rival.Route.SideOffset(at):0.0},{RoadState(rival)},{rival.Route.Length:0},{rival.NodesLoaded},")
                + I($"{CollisionLoaded(car)},{rival.HitNow},{car.BodyHealth:0},{police},{at.X:0.0},{at.Y:0.0},{at.Z:0.0}"));
        }

        void DrawOverlay(Ped player)
        {
            if (!Busy && !laps.On && !meter.On)
            {
                return;
            }
            var text = new List<string>();
            if (laps.On)
            {
                text.Add(I($"Recording lap {laps.Laps + 1}: {laps.State}"));
            }
            else if (meter.On)
            {
                text.Add("Measuring: " + meter.State);
            }
            switch (laps.On || meter.On ? Stage.Settle : stage)
            {
                case Stage.None:
                    text.Add(rival == null ? "Follow: loading car" : I($"Follow: {rival.Setup}"));
                    break;
                case Stage.Settle when laps.On || meter.On:
                    break;
                case Stage.Return:
                    text.Add("Returning to own car");
                    break;
                default:
                    text.Add(I($"Run {run + 1}/{Setups.Length + LongRuns}: {RunSetup}"));
                    break;
            }
            if (rival != null && rival.Car.Exists())
            {
                string left = stage == Stage.Drive ? I($"{Math.Max(0f, Planned - rival.Time):0} s left") : I($"{rival.Car.Position.DistanceTo(player.Position):0} m away");
                text.Add(I($"{rival.Kmh:0} km/h, target {rival.Target:0}{(rival.Weather < 0.995f ? I($" in rain, {(1f - rival.Weather) * 100f:0}% slower") : "")}, {left}"));
                text.Add(I($"{rival.Hits} hits, {rival.Crashes} crashes, {rival.Resets} resets, route {rival.Route.Length:0} m"));
                if (rival.Road?.Road != null)
                {
                    text.Add(I($"{(rival.Road.Following.Length > 0 ? I($"line: {rival.Road.Following}, {Math.Abs(rival.Road.OffLine(rival.Road.Road.Locate(rival.Car.Position).Along)):0.0} m off") : "no recorded line")}{(rival.Road.WrongSide ? ", WRONG SIDE" : "")}{(Math.Abs(rival.Road.Sliding) > 5f ? I($", drifting {Math.Abs(rival.Road.Sliding):0}\u00b0") : "")}"));
                    text.Add(I($"{rival.Limiter()}{(rival.Road.Nudges.Count > 0 ? I($", nudging {rival.Road.Nudges.Count}") : "")}"));
                }
                if (copCar != null && copCar.Exists())
                {
                    text.Add(I($"Police {(chasing ? "chasing" : "parked")}: {copCar.Speed * ToKmh:0} km/h, {copCar.Position.DistanceTo(rival.Car.Position):0} m from rival"));
                }
            }
            for (int i = 0; i < text.Count; i++)
            {
                if (i >= lines.Count)
                {
                    lines.Add(new TextElement("", new PointF(20f, 200f + i * 22f), 0.35f, Color.White) { Outline = true });
                }
                lines[i].Caption = text[i];
                lines[i].Draw();
            }
        }

        static void Notify(string message) => GameApi.Notify("~b~Rival Cars~w~: " + message);

        void Log(string message)
        {
            events.WriteLine(I($"{DateTime.Now:HH:mm:ss} {now / 1000.0:0.00} {message}"));
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
