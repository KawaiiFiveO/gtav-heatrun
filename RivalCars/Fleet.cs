using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;
using RivalCars.Heat;

namespace RivalCars
{
    /// <summary>The rivals driving now, and what they're made from: settings, recorded roads, driving styles, and cars.</summary>
    sealed class Fleet
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string GameCar = "adder";
        const float ToKmh = Rival.ToKmh;
        /// <summary>Classes of rivals' cars: compact, sedan, coupe, muscle, sports classic, sports, and super.</summary>
        static readonly HashSet<int> RivalClasses = new HashSet<int> { 0, 1, 3, 4, 5, 6, 7 };
        /// <summary>Classes of the game's own cars used: sports and super.</summary>
        static readonly HashSet<int> GameClasses = new HashSet<int> { 6, 7 };
        /// <summary>Game cars never used: rocket, weapon, and arena cars.</summary>
        static readonly HashSet<string> NeverUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Voltic2", "Vigilante", "Scramjet", "ZR380", "ZR3802", "ZR3803", "Toreador" };

        /// <summary>Names that had their turn, so a round goes on after a restart.</summary>
        const string UsedFile = "names_used.txt";

        readonly string dir, iniPath;
        readonly NameRound round;
        readonly Action<string> log;
        readonly Task<RoadData> reading;
        int lastId;

        public Fleet(string dir, string iniPath, Action<string> log)
        {
            this.dir = dir;
            this.iniPath = iniPath;
            this.log = log;
            Config = Config.Load(iniPath);
            round = new NameRound(Random, ReadUsed());
            reading = Task.Run(() => RoadData.Read(dir));
        }

        public List<Rival> Rivals { get; } = new List<Rival>();
        public Config Config { get; private set; }
        /// <summary>Settings of a run of HeatRun, used in place of the INI's from the next LoadSettings on; null for none.</summary>
        public IReadOnlyDictionary<string, string> RunSettings { get; set; }
        public Style[] Styles { get; private set; } = Style.Presets;
        public List<RivalName> Names { get; private set; } = new List<RivalName>();
        /// <summary>In a run of HeatRun, the rivals that come for duels only; none for any.</summary>
        public DuelTurns Duelists { get; } = new DuelTurns();
        public HumanRoads Human { get; private set; } = new HumanRoads();
        public RoadMap Map { get; private set; } = new RoadMap();
        /// <summary>For HeatRun's GPS.</summary>
        public StreetMap Streets { get; private set; } = new StreetMap();
        public CarPool Pool { get; } = new CarPool();
        /// <summary>Installed add-on cars in rivals' classes, slowest estimate first.</summary>
        public List<Model> AddOns { get; } = new List<Model>();
        public Random Random { get; } = new Random();
        public RadarLink Radar { get; } = new RadarLink();

        /// <summary>The fast profile, for the long runs and the police.</summary>
        public Style Fast => Styles.FirstOrDefault(s => s.Name.Equals("fast", StringComparison.OrdinalIgnoreCase)) ?? Styles[0];

        /// <summary>A driver for a car, not one of Rivals.</summary>
        public Rival Drive(Vehicle car, Ped driver, Style style, RivalName name = null)
        {
            var rival = new Rival(++lastId, name?.Name ?? "", car, driver, style, Human, Map, Config.Speed, name?.Seed ?? Random.Next(), Rival.LimitsOf(car.Model), log);
            if (Config.Log)
            {
                rival.CheckRooms();
            }
            return rival;
        }

        /// <summary>Adds a rival; name is null for none.</summary>
        public Rival Add(Vehicle car, Ped driver, Style style, RivalName name = null)
        {
            Rival rival = Drive(car, driver, style, name);
            rival.ShowBlip(Config.Blips);
            Rivals.Add(rival);
            return rival;
        }

        /// <summary>Shows messages for the player in place of the game's notifications; null for those.</summary>
        public Action<string> Messages { get; set; }

        public void Say(string text) => (Messages ?? GameApi.Notify)(text);

        public Rival Nearest(Vector3 position) =>
            Rivals.Where(r => r.Car.Exists()).OrderBy(r => r.Car.Position.DistanceTo(position)).FirstOrDefault();

        /// <summary>Deletes the rival, or gives it back to the game.</summary>
        public void Remove(Rival rival, bool delete)
        {
            if (delete)
            {
                Radar.Forget(rival.Car.Handle);
                rival.Delete();
            }
            else
            {
                rival.Release();
            }
            Rivals.Remove(rival);
        }

        public void Update(int now, float dt)
        {
            Radar.Prune(now);
            foreach (Rival rival in Rivals)
            {
                Update(rival, now, dt);
            }
        }

        /// <summary>For one that's not in Rivals, too.</summary>
        public void Update(Rival rival, int now, float dt)
        {
            rival.Weather = Config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
            rival.SlowSpeed = Config.SlowSpeed;
            rival.FollowChance = Config.FollowChance;
            rival.Planned.Shortcuts = Config.ShortcutChance;
            rival.Challenger?.Update(now, dt);
            rival.Update(now, dt);
        }

        /// <summary>The roads have been read, in the background since the script started.</summary>
        public bool RoadsRead => reading.IsCompleted;

        public void UseRoads()
        {
            RoadData roads = reading.GetAwaiter().GetResult();
            Human = roads.Human;
            Map = roads.Map;
            Streets = roads.Streets;
            roads.Events.ForEach(log);
            roads.Unread.ForEach(files => GameApi.Notify("~b~Rival Cars~w~: " + files + " not read."));
        }

        /// <summary>Read again before each rival, so changes don't need a reload.</summary>
        public void LoadSettings()
        {
            try
            {
                // ScriptSettings gives defaults, with no exception, for a file it can't open.
                using (new StreamReader(iniPath))
                {
                }
                Config = Config.Load(iniPath, RunSettings);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("settings: INI not read, " + e.Message);
            }
            try
            {
                Styles = Style.LoadAll(Path.Combine(dir, "profiles")).ToArray();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Styles = Style.Presets;
                log("settings: profiles not read, " + e.Message);
            }
            string names = Path.Combine(dir, "names.txt");
            try
            {
                Names = File.Exists(names) ? RivalName.Load(names) : new List<RivalName>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("settings: names not read, " + e.Message);
            }
            log(I($"settings: {Names.Count} names, speed {Config.Speed * 100f:0}%, up to {Config.RainSlowdown * 100f:0}% slower in rain, cars {Config.CarChoice}, ")
                + I($"profiles {string.Join(", ", Styles.Select(s => s.Name))}, used: {(Config.Profile.Length > 0 ? Config.Profile : "random")}"));
            MarkCars();
        }

        /// <summary>The name's car in names.txt; null for none, or with its model not in the game.</summary>
        public PoolCar SetCar(RivalName name)
        {
            if (string.IsNullOrEmpty(name?.Car))
            {
                return null;
            }
            var model = new Model(name.Car);
            PoolCar car = Pool.Cars.FirstOrDefault(c => c.Hash == model.Hash) ?? Installed(model);
            log(car != null ? I($"{name.Name} drives {car.Name}, {car.Top:0} km/h, by names.txt") : I($"{name.Name}: not a car in the game: {name.Car}"));
            return car;
        }

        /// <summary>Gives a rival's new car the paint and livery of its name in names.txt.</summary>
        public void SetLook(Vehicle car, RivalName name)
        {
            bool isSetCar = name.Car.Length > 0 && new Model(name.Car).Hash == car.Model.Hash;
            name.Look.Apply(car, isSetCar).ForEach(p => log(name.Name + ": " + p));
        }

        /// <summary>The name's own car, or one for a rival that drives at pace, a share of its car's top speed; null with no cars to use.</summary>
        public PoolCar PickCar(RivalName name, float pace)
        {
            if (SetCar(name) is PoolCar set)
            {
                return set;
            }
            Vehicle own = Game.Player.Character.CurrentVehicle;
            float top = own == null ? 0f : Rival.LimitsOf(own.Model).Top * ToKmh;
            PoolCar car = Pool.Pick(Random, Config, own?.Model.Hash ?? 0, top, pace);
            if (car != null)
            {
                log(I($"picked {car.Name}, {car.Top:0} km/h, driven up to {car.Top * pace:0}, {(Config.CarChoice == CarChoice.Match && top > 0f ? I($"to match {own.DisplayName}, {top:0} km/h") : "at random")}"));
            }
            return car;
        }

        /// <summary>A name with no rival on the road, not in taken, and not of Duelists, that had no turn yet; null for none.</summary>
        public RivalName PickName(IEnumerable<RivalName> taken) =>
            round.Pick(Names, new HashSet<string>(Rivals.Select(r => r.Name).Concat(taken.Where(n => n != null).Select(n => n.Name)).Concat(Duelists.Names), StringComparer.OrdinalIgnoreCase));

        /// <summary>Of the next of Duelists; null with none.</summary>
        public RivalName DuelName => Duelists.Any ? RivalName.Find(Names, Duelists.Next) : null;

        /// <summary>The name had its turn.</summary>
        public void UseName(RivalName name)
        {
            round.Use(name);
            try
            {
                File.WriteAllLines(Path.Combine(dir, UsedFile), round.Used);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("names used not saved, " + e.Message);
            }
        }

        string[] ReadUsed()
        {
            string path = Path.Combine(dir, UsedFile);
            try
            {
                return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>The settings' profile, or the name's, as that name drives it; a random one with no name.</summary>
        public Style PickProfile(RivalName name)
        {
            Style all = Styles.FirstOrDefault(s => s.Name.Equals(Config.Profile, StringComparison.OrdinalIgnoreCase));
            if (name == null)
            {
                List<Style> random = Style.AtRandom(Styles);
                return all ?? random[Random.Next(random.Count)];
            }
            if (all == null && name.Profile.Length > 0 && !ProfileCode.TryRead(name.Profile, out _) && !Styles.Any(s => s.Name.Equals(name.Profile, StringComparison.OrdinalIgnoreCase)))
            {
                log(I($"{name.Name}: no profile, or code with a typo: {name.Profile}"));
            }
            return (all ?? name.Pick(Styles)).For(name.Name);
        }

        /// <summary>
        /// Fills Pool and AddOns, and writes every installed car with its class to csv.
        /// New is a car not in VehicleHash; an add-on is a new car that's not in the game's list of GTA Online cars either.
        /// </summary>
        public void ListCars(TextWriter csv)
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
            csv.WriteLine("hash,name,display_name,class,new,online_list,add_on,top_speed,top,accel,brake,grip");
            Pool.Cars.Clear();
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
                    Pool.Cars.Add(new PoolCar { Hash = hash, Name = display, AddOn = addOn, Top = limits.Top * ToKmh });
                }
                if (addOn && RivalClasses.Contains(cls))
                {
                    found.Add(new KeyValuePair<float, Model>(top, model));
                    log(I($"add-on car: {display}, class {cls}, top speed {(limits != null ? limits.Top * ToKmh : 0f):0} km/h"));
                }
            }
            MarkCars();
            AddOns.AddRange(found.OrderBy(f => f.Key).Select(f => f.Value));
            log(I($"{total} vehicle models, {fresh} cars not in VehicleHash, {online.Count} in the GTA Online list, {AddOns.Count} add-on cars used"));
        }

        /// <summary>Marks the cars in the INI's Models and Exclude, and adds those in Models that are missing.</summary>
        void MarkCars()
        {
            var listed = new HashSet<int>(Config.Models.Select(n => new Model(n).Hash));
            var excluded = new HashSet<int>(Config.Exclude.Select(n => new Model(n).Hash));
            foreach (int hash in listed.Where(h => !Pool.Cars.Any(c => c.Hash == h)))
            {
                if (Installed(new Model(hash)) is PoolCar car)
                {
                    Pool.Cars.Add(car);
                }
            }
            foreach (PoolCar car in Pool.Cars)
            {
                car.Listed = listed.Contains(car.Hash);
                car.Excluded = excluded.Contains(car.Hash);
            }
        }

        /// <summary>For a car that's not in Pool; null for a model that's not in the game, or not a car.</summary>
        static PoolCar Installed(Model model) => model.IsInCdImage && model.IsCar
            ? new PoolCar { Hash = model.Hash, OnlyListed = true, Name = Vehicle.GetModelDisplayName(model), Top = Rival.LimitsOf(model).Top * ToKmh } : null;

        /// <summary>The 959 when it's installed, for the pace the profiles are made for; otherwise a game car, which is much slower.</summary>
        public Model RideModel()
        {
            var fast = new Model("por959");
            return AddOns.Any(m => m.Hash == fast.Hash) ? fast : new Model(GameCar);
        }

        static float TopSpeed(Model model) => Function.Call<float>(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED, model.Hash) * ToKmh;

        /// <summary>Creates a car to the right of the node, removing ambient vehicles there; null with no room.</summary>
        public static Vehicle CreateAt(Model model, RoadNode node, float offset)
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

        public static Ped CreateDriver(Vehicle car) =>
            Entity.FromHandle(Function.Call<int>(Hash.CREATE_RANDOM_PED_AS_DRIVER, car.Handle, true)) as Ped;

        public static bool CollisionLoaded(Vehicle car) => Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, car.Handle);

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
