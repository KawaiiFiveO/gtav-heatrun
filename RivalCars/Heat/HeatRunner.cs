using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// HeatRun: a run, from the Start key to the next, with Heat, points, and its own police in place of the game's. Reads
    /// HeatRun.ini at load and at each start; best_scores.txt, stations.csv, and race_spots.csv are in scripts/RivalCars/.
    /// </summary>
    sealed class HeatRunner : IDisposable
    {
        const float ToKmh = 3.6f;
        const int LogMs = 500;
        /// <summary>No new police after a reset for this long, ms.</summary>
        const int QuietMs = 8000;
        /// <summary>Between updates of the police cars for Radar Detector, ms.</summary>
        const int ShareMs = 200;
        const int RoadMs = 500, HighwayFlag = 64;
        /// <summary>From a gas station's middle to use it, m; and time after the player's hit that a wrecked rival counts, ms.</summary>
        const float StationReach = 16f;
        const int RivalHitMs = 6000;
        /// <summary>After a speed trap, police who see the player go after them for this long, ms.</summary>
        const int TrapMs = 3000;
        /// <summary>A race is lost after this long out of the car, s.</summary>
        const float MostOnFoot = 15f;

        /// <summary>Under this share of the run car's health, police call it out; and they order the player to stop from this close, m.</summary>
        const float LowCar = 0.3f, OrderRange = 60f;
        /// <summary>The busted meter has to fill to this before police say so, 0 to 1.</summary>
        const float BustingFrom = 0.1f;
        /// <summary>Police call out a landing after this long in the air, s.</summary>
        const float LongJump = 1.2f;
        /// <summary>From this Heat level, backup is of stronger units; and the last car left is denied it with this long to the next wave, s.</summary>
        const int StrongFrom = 4;
        const float FarWave = 15f;

        readonly string iniPath, voicePath, heardPath;
        readonly Action readSettings;
        readonly HeatLog log;
        readonly CopFleet police;
        readonly StationList stations;
        readonly BestScores bests;
        readonly PursuitState pursuit = new PursuitState();
        readonly BustMeter bust = new BustMeter();
        readonly RoofTimer roof = new RoofTimer();
        readonly PlayerGuard guard;
        readonly BigMessage message = new BigMessage();
        readonly MessageBar messages = new MessageBar();
        readonly RunSounds sounds = new RunSounds();
        readonly ResetScene scene;
        readonly RaceSpots spots;
        readonly PlaceBlips stationBlips = new PlaceBlips(), spotBlips = new PlaceBlips();
        readonly Fleet fleet;
        readonly HeatRace race;
        /// <summary>By rival, game time the player last hit them, ms.</summary>
        readonly Dictionary<int, int> rivalHits = new Dictionary<int, int>();
        readonly DriveByWatch driveBy;
        readonly MapZoom zoom = new MapZoom();
        readonly HeatBar heatBar = new HeatBar();
        readonly MapWatch mapWatch = new MapWatch();
        readonly ScriptWatch scriptWatch = new ScriptWatch();
        readonly WaypointGuide guide = new WaypointGuide();
        /// <summary>The player's own, outside a race; null for none.</summary>
        Vector3? waypoint;
        HeatConfig config;
        HeatMeter heat;
        RunScore score;
        RunRules rules = new RunRules(RunMode.Endless, 0);
        RunCar car;
        /// <summary>Null outside a run, and with voices off.</summary>
        IPoliceVoices voices;
        int now, nextLog, nextRoad, nextShare, nextName, trapUntil;
        /// <summary>Textures and rectangles of the HUD in the last frame.</summary>
        int lastDrawn;
        string street = "", areaName = "";
        bool onHighway;
        /// <summary>As of the last frame: a helicopter is there, and the way through a roadblock shows.</summary>
        bool helicopter, blockShown;
        /// <summary>Said already, until it's over: the helicopter sees the player, the run car is nearly wrecked, an arrest, and a race.</summary>
        bool helicopterSaw, carLow, busting, raceSeen;
        /// <summary>The call for a helicopter was said already.</summary>
        bool helicopterCalled;
        float onFoot, inAir;
        /// <summary>In this run.</summary>
        int chases;

        /// <summary>dir is scripts/RivalCars/; readSettings has Rival Cars read its settings again.</summary>
        public HeatRunner(string iniPath, string dir, Fleet fleet, Spawner spawner, Action readSettings)
        {
            this.readSettings = readSettings;
            this.iniPath = iniPath;
            this.fleet = fleet;
            voicePath = Path.Combine(dir, "voices.zip");
            heardPath = Path.Combine(dir, "voices_heard.txt");
            log = new HeatLog(dir);
            police = new CopFleet(fleet, log.Event);
            stations = StationList.Load(Path.Combine(dir, "stations.csv"));
            spots = RaceSpots.Load(Path.Combine(dir, "race_spots.csv"));
            scene = new ResetScene(message, OnHidden);
            race = new HeatRace(fleet, spawner, spots, log.Event);
            driveBy = new DriveByWatch(log.Event);
            guard = new PlayerGuard(log.Event);
            config = HeatConfig.Load(iniPath);
            bests = new BestScores(Path.Combine(dir, "best_scores.txt"));
            bests.Load();
        }

        /// <summary>A run is on.</summary>
        public bool On => car != null;

        /// <summary>No rivals of Rival Cars' own come meanwhile.</summary>
        public bool Racing => race.Busy;

        /// <summary>True when the key is HeatRun's.</summary>
        public bool KeyDown(Keys key)
        {
            if (On && config.Race != Keys.None && key == config.Race)
            {
                Guard("race key", CallRace);
                return true;
            }
            if (config.On && config.SwitchMode != Keys.None && key == config.SwitchMode)
            {
                Guard("mode key", SwitchMode);
                return true;
            }
            if (!config.On || config.Start == Keys.None || key != config.Start)
            {
                return false;
            }
            Guard("key", Toggle);
            return true;
        }

        public void Update(int gameTime, float dt)
        {
            now = gameTime;
            if (config.On)
            {
                HeatHud.Draw.Load(now, On && config.ShowMap);
            }
            lastDrawn = HeatHud.Draw.Count;
            HeatHud.Draw.Begin(config);
            if (On)
            {
                Guard("update", () =>
                {
                    Drive(dt);
                    voices?.Update(now, config);
                });
            }
            if (!scene.On && !GameApi.IsHudHidden())
            {
                HeatHud.DrawMessages(config, messages, now);
            }
            PlaySound(sounds.Next(now));
        }

        /// <summary>Ends a run with nothing cashed out, and sets the game back to normal, as at a script stop or an error.</summary>
        public void Stop(string why)
        {
            if (On)
            {
                Close();
                log.Event("run ended by " + why);
            }
        }

        public void Dispose()
        {
            Stop("script stop");
            HeatHud.Draw.Release();
            log.Dispose();
        }

        /// <summary>An error ends the run: the game's police, the player's health, and restarts can't stay changed.</summary>
        void Guard(string during, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                log.Error(during, e);
                Stop("error");
                GameApi.Notify("~b~HeatRun~w~: Run ended by an error; see heat_events.log");
            }
        }

        void Toggle()
        {
            if (!On)
            {
                Start(Game.Player.Character);
            }
            else if (!scene.On)
            {
                if (pursuit.Free)
                {
                    End();
                }
                else
                {
                    Deny("Escape first");
                }
            }
        }

        void SwitchMode()
        {
            if (On)
            {
                Deny("End the run first");
                return;
            }
            bool read = ReadConfig();
            RunMode mode = config.Mode == RunMode.Endless ? RunMode.Yolo : RunMode.Endless;
            string name = RunRules.NameOf(mode);
            if (read && SaveMode(name))
            {
                Say("Mode", MessageKind.Info, RunSound.Start, name);
            }
            else
            {
                Deny("Mode not saved to the INI");
            }
        }

        /// <summary>Settings stay as they are if the INI can't be opened.</summary>
        bool ReadConfig()
        {
            try
            {
                IniFile.Check(iniPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.Event("settings: INI not read, " + e.Message);
                return false;
            }
            config = HeatConfig.Load(iniPath);
            return true;
        }

        bool SaveMode(string name)
        {
            try
            {
                IniEdit.Save(iniPath, "HeatRun", "Mode", name);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        void Drive(float dt)
        {
            string interruption = FreeRoam.Interruption();
            if (interruption != null)
            {
                Interrupt(interruption);
                return;
            }
            PoliceOff.Keep();
            Ped player = Game.Player.Character;
            if (scene.On)
            {
                if (scene.Update(car))
                {
                    AfterReset(player);
                }
                return;
            }
            guard.Update(player, dt);
            if (log.On)
            {
                driveBy.Update(now, player);
            }
            float dent = car.Update(now);
            if (dent > 0f)
            {
                log.Event(I($"dents smoothed out, {dent * 100f:0.0} cm, health {car.Health:0.00}"));
            }
            if (car.IsUsable && roof.Update(dt, car.Car.UpVector.Z, car.Car.Speed, config.FlipAfter))
            {
                log.Event(I($"car flipped back, health {car.Health:0.00}"));
                car.Flip();
            }
            foreach (TakedownKind kind in police.Update(now, dt, player, pursuit.State, race.Rivals, config, heat.Level))
            {
                Take(kind);
            }
            Entity target = (Entity)player.CurrentVehicle ?? player;
            if (police.UpdateRoadblock(now, dt, target, pursuit.State, race.Route, config, heat.Level))
            {
                Gain("Roadblock", score.Roadblock(), false, RunSound.Points);
                voices?.Want(now, police.BlockHit ? CopLine.RoadblockHit : CopLine.RoadblockPassed);
            }
            police.UpdateRoadPatrols(now, dt, target, pursuit.State, race.Route, race.On ? race.Left : (float?)null, config, heat.Level);
            TakeClocks();
            UpdatePursuit(dt, player, target);
            UpdateRivals(target);
            UpdateRace(dt, player.CurrentVehicle);
            UseStation(player);
            float bustLevel = bust.Level;
            bool busted = bust.Update(dt, target.Speed * ToKmh, pursuit.State == Pursuit.Chase ? police.Nearest(target.Position) : float.MaxValue, config);
            sounds.Tick(now, bust.Level, bust.Level > bustLevel);
            if (police.Reinforced)
            {
                Say("Reinforcements arriving", MessageKind.Police, RunSound.Reinforcements);
                voices?.Want(now, heat.Level >= StrongFrom ? CopLine.BackupStrong : CopLine.Backup);
            }
            if (police.Heli.Coming && !helicopterCalled)
            {
                Say("Helicopter inbound", MessageKind.Police, RunSound.None);
                voices?.Want(now, CopLine.Helicopter);
            }
            helicopterCalled = police.Heli.Coming;
            if (police.Heli.On != helicopter)
            {
                helicopter = police.Heli.On;
                Say(helicopter ? "Police helicopter" : "Helicopter left", MessageKind.Police, helicopter ? RunSound.Helicopter : RunSound.None);
                if (!helicopter)
                {
                    voices?.Want(now, CopLine.HelicopterLeaves);
                }
                helicopterSaw = false;
            }
            if (voices != null)
            {
                CallOut(dt, target);
            }
            if (now >= nextShare)
            {
                nextShare = now + ShareMs;
                List<int> cars = police.Handles(now, out int chasing);
                HeatLink.ShareCops(chasing, cars);
            }
            Write(target);
            stationBlips.Update(i => stations.IsReady(i, now, config.StationCooldown));
            if (spots.Update(dt, target.Position, config.Spots, config.SpotsMove, race.Spot, fleet.Random))
            {
                spotBlips.Remove();
                spotBlips.Show(spots.Active.Select(i => (spots.Place(i), PlaceBlips.RaceSpot)));
                log.Event("race spots: " + string.Join(", ", spots.Active.Select(i => i + 1)));
            }
            if (busted)
            {
                Reset(player, true);
            }
            else if (car.IsWrecked || guard.Life.IsOut || player.IsDead)
            {
                Reset(player, false);
            }
            else
            {
                string hiddenBy = GameApi.HudHiddenBy();
                if (hiddenBy == null)
                {
                    DrawHud(dt, player, target);
                }
                WatchMap(dt, hiddenBy);
            }
        }

        void DrawHud(float dt, Ped player, Entity target)
        {
            race.DrawSpots(target.Position);
            FindWaypoint(target);
            if (config.ShowCompass)
            {
                HeatHud.DrawCompass(config, stations, now, target.Position, GameplayCamera.Rotation.Z, race.On ? race.Goal : NearestSpot(target.Position), waypoint);
            }
            if (race.On)
            {
                HeatHud.DrawRace(config, race.Place, race.Field, race.Left, race.ForfeitIn, race.LastIn);
            }
            DrawWay(target);
            HeatHud.DrawHealth(config, police.Active, target.Position);
            heatBar.Update(dt, heat, config.HeatBarSpeed);
            HeatHud.DrawScore(config, heatBar, score);
            bool map = config.ShowMap && HeatHud.Draw.HasMap;
            if (map)
            {
                HeatHud.Draw.Opacity = HeatHud.Draw.MapOpacity(now, config.MapFadeIn);
                DrawMap(dt, target);
            }
            // Its place depends on the map.
            if (!HeatHud.Draw.AwaitsMap)
            {
                HeatHud.DrawCar(config, rules, car.Health, player.IsInVehicle() ? 1f : guard.Life.Left, map);
            }
            HeatHud.Draw.Opacity = 1f;
            HeatHud.DrawPursuit(config, pursuit, police.Active.Count(), police.Heli, bust.Level);
            if (config.Overlay)
            {
                HeatHud.DrawPolice(police.All, target.Position);
            }
        }

        /// <summary>Logs the round map's load, and what makes it blink.</summary>
        void WatchMap(float dt, string hiddenBy)
        {
            if (!log.On || !config.ShowMap)
            {
                return;
            }
            // GameHud isn't called with the HUD hidden.
            bool back = hiddenBy == null && GameHud.CameBack, minimapDrawn = hiddenBy == null && GameHud.Drawn;
            string seen = mapWatch.Update(now, HeatHud.Draw.HasMap, hiddenBy, HeatHud.Draw.MapInMemory, back, minimapDrawn, dt, lastDrawn);
            if (seen != null)
            {
                log.Event(seen);
            }
            scriptWatch.Update(now, back, ScriptWatch.Running);
        }

        void LogScripts()
        {
            string scripts = scriptWatch.Describe();
            if (scripts != null)
            {
                log.Event(scripts);
            }
        }

        /// <summary>Rival Cars' list of rivals, in the HUD's style: those of the race first, by place.</summary>
        public void DrawRivals(AdvantageMeter meter)
        {
            const int Most = 4;
            if (!fleet.Config.Advantage || scene.On)
            {
                return;
            }
            IReadOnlyList<Rival> racing = race.Rivals;
            IEnumerable<RivalRow> near = meter.Leads.Where(l => !racing.Contains(l.Rival)).Select(l => new RivalRow { Name = l.Rival.Name, Car = l.Rival.CarName, Lead = l.Lead });
            HeatHud.DrawRivals(config, fleet.Config.AdvantageX, fleet.Config.AdvantageY, RivalRow.Shown(race.Standings, near, Most));
        }

        /// <summary>The player's own waypoint, and the way over the freeways toward it; a race has its own.</summary>
        void FindWaypoint(Entity target)
        {
            waypoint = !race.On && Game.IsWaypointActive ? World.WaypointPosition : (Vector3?)null;
            guide.Update(now, fleet.Map, target.Position, WayOf(target), waypoint);
        }

        static Vector3 WayOf(Entity target) => target is Vehicle car ? CopDriver.WayOf(car) : target.ForwardVector;

        /// <summary>On the way to the player's waypoint, as close as a race's forks show.</summary>
        Fork? NextFork(Entity target)
        {
            Fork? next = config.ForkArrow > 0f ? guide.NextFork(target.Position, WayOf(target)) : null;
            return next?.Distance < HeatRace.ForkRange(target.Speed, config) ? next : null;
        }

        /// <summary>The round map, in place of the game's.</summary>
        void DrawMap(float dt, Entity target)
        {
            const int NameMs = 500, FlashMs = 400, Stations = 3;
            if (config.MapAlone)
            {
                GameHud.Hide();
            }
            Vector3 at = target.Position;
            if (now >= nextName)
            {
                nextName = now + NameMs;
                street = GameApi.StreetName(at);
                areaName = GameApi.AreaName(at);
            }
            bool searched = pursuit.State == Pursuit.Escaping || pursuit.State == Pursuit.Searching;
            var scene = new MapScene
            {
                Player = at,
                Heading = target.Heading,
                View = GameplayCamera.Rotation.Z,
                Range = zoom.Update(dt, target.Speed, config.MapNear, config.MapFar),
                Way = race.On ? race.WayLine : guide.Line,
                Own = !race.On,
                State = pursuit.State,
                Flash = now / FlashMs % 2 == 0,
                Street = street,
                Area = areaName,
            };
            if (searched)
            {
                (scene.SearchMiddle, scene.SearchRadius) = police.SearchPlace;
            }
            if (waypoint is Vector3 own)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Waypoint, Place = own, OnEdge = true });
            }
            int nearest = 0;
            foreach (int station in stations.Nearby(at, Stations))
            {
                scene.Marks.Add(new MapMark { Kind = stations.IsGarage(station) ? MapMarkKind.Garage : MapMarkKind.Station, Place = stations.Middle(station), OnEdge = nearest++ == 0, Faint = !stations.IsReady(station, now, config.StationCooldown) });
            }
            if (race.On)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Goal, Place = race.Goal, OnEdge = true });
            }
            else
            {
                int spot = spots.Nearest(at);
                scene.Marks.AddRange(spots.Active.Select(s => new MapMark { Kind = MapMarkKind.Spot, Place = spots.Place(s), OnEdge = s == spot }));
            }
            scene.Marks.AddRange(fleet.Rivals.Where(r => r.Car.Exists() && r.Wreck == null).Select(r => new MapMark { Kind = MapMarkKind.Rival, Place = r.Car.Position, Heading = r.Car.Heading }));
            if (config.CopBlips)
            {
                scene.Marks.AddRange(police.Active.Select(c => new MapMark { Kind = MapMarkKind.Police, Place = c.Body.Position, Heading = c.Body.Heading }));
                if (police.HelicopterPlace is Vector3 heli)
                {
                    scene.Marks.Add(new MapMark { Kind = MapMarkKind.Helicopter, Place = heli });
                }
                if (police.RoadblockPlace is Vector3 block)
                {
                    scene.Marks.Add(new MapMark { Kind = MapMarkKind.Roadblock, Place = block, OnEdge = true });
                }
            }
            MapHud.Show(config, scene);
        }

        /// <summary>For the compass; null for none.</summary>
        Vector3? NearestSpot(Vector3 at)
        {
            int spot = spots.Nearest(at);
            return spot < 0 ? (Vector3?)null : spots.Place(spot);
        }

        /// <summary>The next thing to steer for: a fork on a race's route, or the gap in a roadblock.</summary>
        void DrawWay(Entity target)
        {
            const float BlockTime = 8f, LeastRange = 300f;
            Fork? block = police.BlockGap, fork = race.On ? race.Fork : NextFork(target);
            if (block?.Distance > Math.Max(LeastRange, target.Speed * BlockTime))
            {
                block = null;
            }
            if (block.HasValue && !blockShown)
            {
                sounds.Want(now, RunSound.Roadblock);
                voices?.Want(now, CopLine.Roadblock);
            }
            blockShown = block.HasValue;
            if (block.HasValue && !(fork?.Distance < block.Value.Distance))
            {
                HeatHud.DrawWay(config, block.Value, "ROADBLOCK, GAP ", race.On);
            }
            else if (fork.HasValue)
            {
                HeatHud.DrawWay(config, fork.Value, null, race.On);
            }
        }

        /// <summary>What police say about the chase as it goes on.</summary>
        void CallOut(float dt, Entity target)
        {
            bool chase = pursuit.State == Pursuit.Chase;
            if (helicopter && police.HelicopterSees && !helicopterSaw)
            {
                helicopterSaw = true;
                voices.Want(now, CopLine.HelicopterThere);
            }
            bool low = car.Health < LowCar;
            if (low && !carLow && chase)
            {
                voices.Want(now, CopLine.CarLow);
            }
            carLow = low;
            if (!busting && bust.Level >= BustingFrom)
            {
                busting = true;
                voices.Want(now, CopLine.Busting);
            }
            else if (busting && bust.Level <= 0f)
            {
                busting = false;
                if (chase)
                {
                    voices.Want(now, CopLine.BustFailed);
                }
            }
            bool landed = !target.IsInAir && inAir >= LongJump;
            inAir = target.IsInAir ? inAir + dt : 0f;
            raceSeen &= race.On;
            if (!chase)
            {
                return;
            }
            if (landed)
            {
                voices.Want(now, CopLine.Landed);
            }
            if (race.On && !raceSeen && police.PlayerSeen)
            {
                raceSeen = true;
                voices.Want(now, CopLine.Race);
            }
            if (police.Contact)
            {
                voices.Want(now, CopLine.Contact);
            }
            if (police.Rammed)
            {
                voices.Want(now, CopLine.Rammed);
            }
            if (police.Attack is CopMove move)
            {
                voices.Want(now, move == CopMove.Pit ? CopLine.Pit : move == CopMove.Block ? CopLine.Block : move == CopMove.Swipe ? CopLine.Swipe : CopLine.Ram);
            }
            if (config.VoiceOrders > 0f && !busting && police.PlayerSeen && police.Nearest(target.Position) < OrderRange)
            {
                voices.Want(now, CopLine.Order);
            }
            if (config.VoiceStatus > 0f && !busting && pursuit.ChaseTime > config.VoiceStatus)
            {
                voices.Want(now, CopLine.Status);
            }
        }

        /// <summary>Stakes are cashed out outside a chase, as when the player ends the run, and lost in one.</summary>
        void Interrupt(string why)
        {
            log.Event("interrupted by " + why);
            if (!pursuit.Free)
            {
                score.Lose();
            }
            End();
            // The game has its own at a mission's start.
            sounds.Clear();
        }

        void Start(Ped player)
        {
            Vehicle vehicle = player.CurrentVehicle;
            if (player.IsDead || vehicle == null || vehicle.Driver != player)
            {
                return;
            }
            if (FreeRoam.Interruption() is string busy)
            {
                Deny("No run during a " + busy);
                return;
            }
            log.Retry();
            ReadConfig();
            log.On = config.Log;
            heat = new HeatMeter(config);
            rules = new RunRules(config.Mode, config.Repairs);
            bests.Load();
            score = new RunScore(config, bests[rules.Mode]);
            pursuit.End();
            bust.Clear();
            car = new RunCar(vehicle, config.PlayerDamage, config.CosmeticDamage, config.MostDent);
            car.Repair();
            guard.Start(player);
            PoliceOff.Start();
            HeatLink.Active = true;
            HeatLink.Blips = config.CopBlips;
            UseRunSettings();
            message.Load();
            HeatHud.Draw.Retry();
            zoom.Reset();
            mapWatch.Reset();
            scriptWatch.Reset();
            nextName = 0;
            fleet.Messages = text => Say(text, MessageKind.Info, RunSound.None);
            helicopter = blockShown = helicopterSaw = carLow = busting = raceSeen = helicopterCalled = false;
            chases = 0;
            voices = config.Voices ? MakeVoices() : null;
            log.Event(voices == null ? "voices off" : I($"voices: {voices.Count} {(voices is GameVoices ? "kinds of the game's lines" : "files")}"));
            stations.Reset();
            spots.Reset();
            rivalHits.Clear();
            if (config.StationBlips)
            {
                stationBlips.Show(Enumerable.Range(0, stations.Count).Select(i => (stations.Middle(i), stations.IsGarage(i) ? PlaceBlips.Garage : PlaceBlips.GasStation)));
            }
            log.Event("run started in " + vehicle.DisplayName + ", " + RunRules.NameOf(rules.Mode));
            bool yolo = rules.Mode == RunMode.Yolo;
            Say(yolo ? "YOLO run started" : "Run started", MessageKind.Info, RunSound.Start, yolo ? I($"{rules.RepairsLeft} repairs") : "");
        }

        IPoliceVoices MakeVoices()
        {
            if (config.VoiceSource != VoiceSource.Game)
            {
                var files = new VoicePlayer(voicePath, heardPath, fleet.Random, log.Event);
                if (files.Count > 0 || config.VoiceSource == VoiceSource.Files)
                {
                    return files;
                }
                files.Dispose();
            }
            return new GameVoices(fleet.Random, pilot => police.Speaker(pilot, Game.Player.Character.Position), log.Event);
        }

        /// <summary>Gives Rival Cars and Radar Detector their settings for the run.</summary>
        void UseRunSettings()
        {
            string heatRun = TextOf(iniPath), folder = Path.GetDirectoryName(iniPath);
            RunSettings rivals = RunSettings.ForRivalCars(heatRun, TextOf(Path.Combine(folder, "RivalCars.ini"))),
                radar = RunSettings.ForRadarDetector(heatRun, TextOf(Path.Combine(folder, "RadarDetector.ini")));
            foreach ((string mod, RunSettings settings) in new[] { ("Rival Cars", rivals), ("Radar Detector", radar) })
            {
                log.Event("settings of " + mod + ": " + string.Join(", ", settings.Values.Select(v => v.Key + " = " + v.Value)));
                settings.Problems.ForEach(p => log.Event("settings of " + mod + ": " + p));
            }
            HeatLink.Settings = radar.Values;
            fleet.RunSettings = rivals.Values;
            readSettings();
        }

        /// <summary>Empty when it can't be read.</summary>
        static string TextOf(string path)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "";
            }
        }

        void End()
        {
            score.CashOut();
            bool best = SaveBest();
            log.Event(I($"run ended: Heat {heat.Level}, winnings {score.Winnings}, best {bests[rules.Mode]}"));
            Say(best ? "Run ended, new best" : "Run ended, payout", MessageKind.Money, score.Winnings > 0 ? RunSound.CashOut : RunSound.Start, I($"{score.Winnings:N0}"));
            if (!best && bests[rules.Mode] > 0)
            {
                Say("Best", MessageKind.Info, RunSound.None, I($"{bests[rules.Mode]:N0}"));
            }
            Close();
        }

        /// <summary>True when this run's winnings are the most so far.</summary>
        bool SaveBest()
        {
            bool best = bests.Beat(rules.Mode, score.Winnings, out bool saved);
            if (!saved)
            {
                Deny("Best score not saved");
            }
            return best;
        }

        // Races and gas stations

        void CallRace()
        {
            if (scene.On || race.Busy)
            {
                return;
            }
            if (!race.Call(now, Game.Player.Character))
            {
                Deny("Races start on the freeway");
                return;
            }
            log.Event("race called");
            Say("Rivals are on their way", MessageKind.Info, RunSound.Start);
        }

        void UpdateRace(float dt, Vehicle ride)
        {
            onFoot = ride == null ? onFoot + dt : 0f;
            if (ride == null)
            {
                if (race.On && onFoot > MostOnFoot)
                {
                    log.Event("race over: on foot");
                    race.End();
                    Say("Race lost", MessageKind.Bad, RunSound.RaceLost);
                }
                return;
            }
            if (race.Approach(now, Game.Player.Character, config))
            {
                Say("Race ahead", MessageKind.Info, RunSound.Start);
            }
            if (race.Look(now, dt, ride, config, !pursuit.Free))
            {
                Say(race.Hot ? "Hot race" : "Race", MessageKind.Info, RunSound.Race, Compass.Distance(race.Left));
            }
            if (!race.On)
            {
                return;
            }
            RaceEnd end = race.Update(now, dt, ride, config);
            if (end == RaceEnd.None)
            {
                return;
            }
            int place = race.Place;
            bool hot = race.Hot;
            log.Event(I($"race over: {end}, place {place} of {race.Field}"));
            race.End();
            if (end != RaceEnd.Finished)
            {
                Say(end == RaceEnd.Forfeit ? "Race forfeited" : "Race lost", MessageKind.Bad, RunSound.RaceLost);
            }
            else if (place <= config.Races.Length)
            {
                Gain(Race.Ordinal(place) + " place", score.Race(place, hot, heat.Level), heat.Race(place), place == 1 ? RunSound.RaceWon : RunSound.RacePlaced);
            }
            else
            {
                Say(Race.Ordinal(place) + " place", MessageKind.Info, RunSound.RacePlaced);
            }
        }

        /// <summary>Points for rivals wrecked soon after the player hit them.</summary>
        void UpdateRivals(Entity target)
        {
            foreach (Rival rival in fleet.Rivals)
            {
                if (rival.Car.Exists() && Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, rival.Car.Handle, target.Handle, true))
                {
                    rivalHits[rival.Id] = now;
                    Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, rival.Car.Handle);
                }
                if (rival.Wreck != null && rivalHits.TryGetValue(rival.Id, out int hit) && now - hit < RivalHitMs)
                {
                    rivalHits.Remove(rival.Id);
                    Gain("Rival wrecked", score.RivalWreck(heat.Level), false, RunSound.Takedown);
                }
            }
        }

        /// <summary>
        /// At a gas station or garage, driven through slowly: repairs the run car, and cashes out the stakes with no police
        /// looking.
        /// </summary>
        void UseStation(Ped player)
        {
            if (!car.IsUsable || !player.IsInVehicle(car.Car) || car.Car.Speed * ToKmh > config.StationSpeed)
            {
                return;
            }
            int station = stations.At(car.Car.Position, StationReach);
            if (station < 0)
            {
                return;
            }
            bool repairs = car.Health < 0.995f && stations.IsReady(station, now, config.StationCooldown);
            if (repairs && !rules.CanRepair)
            {
                // Said once in each cooldown.
                stations.Use(station, now);
                repairs = false;
                Deny("No repairs left");
            }
            bool cashes = score.Stakes > 0 && pursuit.State != Pursuit.Chase && !police.PlayerSeen;
            if (repairs)
            {
                stations.Use(station, now);
                car.Repair();
                rules.Repair();
            }
            if (!repairs && !cashes)
            {
                return;
            }
            int points = cashes ? score.CashOut() : 0;
            bool best = cashes && SaveBest();
            log.Event(I($"{(stations.IsGarage(station) ? "garage" : "gas station")} {station + 1}: {(repairs ? "repaired, " : "")}{points} cashed out, stakes {score.Stakes}, winnings {score.Winnings}, {pursuit.State}"));
            if (cashes)
            {
                Say((repairs ? "Repaired, cashed out" : "Cashed out") + (best ? ", new best" : ""), MessageKind.Money, RunSound.CashOut, I($"{points:N0}"));
                return;
            }
            Say("Repaired", MessageKind.Info, RunSound.Repair);
            if (score.Stakes > 0)
            {
                Say("No cashing out with police after you", MessageKind.Police, RunSound.None);
            }
        }

        void Take(TakedownKind kind)
        {
            int others = police.Active.Count();
            voices?.Want(now, others == 1 && pursuit.State == Pursuit.Chase && police.NextWave > FarWave ? CopLine.BackupDenied : others > 0 ? CopLine.LeadTakedown : CopLine.Takedown);
            if (kind == TakedownKind.Shot)
            {
                pursuit.Takedown();
                Gain("Police car destroyed", score.Shot(), heat.Takedown(false), RunSound.Takedown);
                return;
            }
            bool clean = kind == TakedownKind.Clean;
            if (!clean)
            {
                pursuit.Takedown();
            }
            int points = score.Takedown(now, heat.Level, clean);
            Gain((clean ? "Clean takedown" : "Takedown") + (score.Combo > 1 ? I($" x{score.Combo}") : ""), points, heat.Takedown(clean), RunSound.Takedown);
        }

        void Close()
        {
            RunCar own = car;
            // Not on anymore, whatever fails below.
            car = null;
            Cleanup.Run(e => log.Error("cleanup", e),
                PoliceOff.End,
                () => HeatLink.Active = false,
                () => fleet.RunSettings = null,
                readSettings,
                () => fleet.Messages = null,
                race.End,
                GameHud.Show,
                LogScripts,
                stationBlips.Remove,
                spotBlips.Remove,
                message.Release,
                () => voices?.Dispose(),
                () => voices = null,
                () => scene.Abort(own),
                guard.End,
                police.ReleaseAll,
                pursuit.End,
                own.Release);
        }

        /// <summary>Speed traps of Radar Detector.</summary>
        void TakeClocks()
        {
            while (HeatLink.Next(out int kmh, out int officer))
            {
                log.Event(I($"clocked at {kmh} km/h"));
                Offend("speed trap");
                trapUntil = now + TrapMs;
                police.Adopt(now, officer, config, heat.Level);
                if (kmh >= config.TrapSpeed)
                {
                    Gain(I($"Speed trap, {kmh} km/h"), score.Trap(kmh, heat.Level), heat.Trap(kmh), RunSound.SpeedTrap);
                }
            }
        }

        /// <summary>Speed traps' readings from before a respawn don't count.</summary>
        void DropClocks()
        {
            trapUntil = 0;
            while (HeatLink.Next(out int kmh, out int officer))
            {
                log.Event(I($"clocked at {kmh} km/h before the respawn, left out"));
                CopFleet.Dismiss(officer);
            }
        }

        /// <summary>Police on patrol go after the player only for an offense they see, or a speed trap.</summary>
        bool IsPursued(Ped player, Entity target)
        {
            if (!police.PlayerSeen || pursuit.State != Pursuit.Patrol || now < trapUntil)
            {
                return police.PlayerSeen;
            }
            if (now >= nextRoad)
            {
                nextRoad = now + RoadMs;
                int flags = GameApi.NodeFlags(target.Position);
                onHighway = flags >= 0 && (flags & HighwayFlag) != 0;
            }
            string offense = Offense.Of(heat.Level, target.Speed * ToKmh, onHighway, race.On, GameApi.IsShooting(player), GameApi.SinceHitPed(), GameApi.SinceHitVehicle(), config);
            if (offense != null)
            {
                log.Event("police see " + offense);
                Offend(offense);
            }
            return offense != null;
        }

        void Offend(string offense)
        {
            if (heat.Offend())
            {
                log.Event("first offense: " + offense);
                SayHeat();
            }
        }

        void UpdatePursuit(float dt, Ped player, Entity target)
        {
            PursuitChange change = pursuit.Update(dt, IsPursued(player, target), config.LostAfter, config.EscapeTime[heat.Level], config.SearchTime);
            if (pursuit.State == Pursuit.Chase && heat.Chase(dt))
            {
                log.Event(I($"Heat {heat.Level} by time in the chase"));
                SayHeat();
            }
            if (change == PursuitChange.None)
            {
                return;
            }
            log.Event(I($"pursuit: {change}, Heat {heat.Level}, {pursuit.ChaseTime:0} s"));
            if (change != PursuitChange.Escaped)
            {
                // Those before it don't fit anymore.
                voices?.Clear();
                voices?.Want(now, change == PursuitChange.Started ? chases++ > 0 ? CopLine.ChaseAgain : CopLine.Chase : change == PursuitChange.Found ? CopLine.Found : change == PursuitChange.Lost ? CopLine.Lost : CopLine.GaveUp);
            }
            if (change == PursuitChange.Escaped)
            {
                Gain("Escaped", score.Escape(pursuit.ChaseTime, heat.Level), heat.Escape(pursuit.Takedowns), RunSound.Escaped);
            }
            else if (change == PursuitChange.GaveUp)
            {
                Say("Police gave up the search", MessageKind.Police, RunSound.None);
            }
            else if (change == PursuitChange.Started || change == PursuitChange.Found)
            {
                sounds.Want(now, RunSound.Chase);
            }
        }

        void Gain(string what, int points, bool levelUp, RunSound sound)
        {
            log.Event(I($"{what} +{points}, Heat {heat.Level}, meter {heat.Meter:0}"));
            Say(what, MessageKind.Points, sound, I($"+{points:N0}"));
            if (levelUp)
            {
                SayHeat();
            }
        }

        // Busted and wasted

        void Reset(Ped player, bool busted)
        {
            int lost = score.Lose();
            race.End();
            voices?.Clear();
            busting = false;
            if (busted)
            {
                voices?.Want(now, CopLine.Busted);
            }
            Vector3 at = player.Position;
            Vector3 place = stations.Nearest(at) ?? (GameApi.TrafficHeading(at, out _, out Vector3 node) ? node : at);
            log.Event(I($"{(busted ? "busted" : "wasted")}: {lost} lost, car {car.Health:0.00}, life {guard.Life.Left:0.00}, dead {player.IsDead}, on fire {car.OnFire}, at {at.X:0}, {at.Y:0}, to {place.X:0}, {place.Y:0}"));
            driveBy.Reset("before the reset", now);
            HeatLink.ShareCops(0, Array.Empty<int>());
            scene.Start(busted, lost > 0 ? I($"Stake lost: {lost:N0}") : "", place);
        }

        /// <summary>The screen is faded out.</summary>
        void OnHidden()
        {
            police.DeleteAll();
            pursuit.End();
            bust.Clear();
        }

        void AfterReset(Ped player)
        {
            DropClocks();
            guard.Refill(player);
            police.Hold(now, QuietMs);
            driveBy.Reset("after the reset", now);
            if (rules.EndsWhenLost)
            {
                log.Event("run over: " + RunRules.NameOf(rules.Mode));
                End();
                return;
            }
            log.Event(I($"reset done: car {scene.Restored}, dead {player.IsDead}, at {player.Position.X:0}, {player.Position.Y:0}, game's blue {message.GameBlue.R} {message.GameBlue.G} {message.GameBlue.B}"));
            if (!scene.Restored)
            {
                Deny("Car not created");
                End();
            }
        }

        void Write(Entity target)
        {
            if (!log.On || now < nextLog)
            {
                return;
            }
            nextLog = now + LogMs;
            string run = I($"{pursuit.State},{heat.Level},{pursuit.Escape:0.00},{bust.Level:0.00},{guard.Life.Left:0.00},{car.Health:0.00},{target.Speed * ToKmh:0}");
            foreach (Cop cop in police.All)
            {
                log.Cop(run, cop, target);
            }
        }

        /// <summary>A message at the bottom of the screen, with a value on its right, and a sound.</summary>
        void Say(string text, MessageKind kind, RunSound sound, string value = "")
        {
            messages.Add(now, text, value, kind);
            sounds.Want(now, sound);
        }

        void SayHeat()
        {
            Say(I($"Heat {heat.Level}"), MessageKind.Heat, RunSound.HeatUp);
            if (pursuit.State == Pursuit.Chase)
            {
                voices?.Want(now, CopLine.HeatUp);
            }
        }

        /// <summary>What the player wanted can't be done.</summary>
        void Deny(string why) => Say(why, MessageKind.Bad, RunSound.Denied);

        void PlaySound(RunSound sound)
        {
            if (sound == RunSound.None || !config.Sounds.TryGetValue(sound, out string text))
            {
                return;
            }
            (string name, string set) = RunSounds.Parse(text);
            if (set != null)
            {
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, name, set, true);
            }
            else if (name != null)
            {
                Function.Call<bool>(Hash.PLAY_MISSION_COMPLETE_AUDIO, name);
            }
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
