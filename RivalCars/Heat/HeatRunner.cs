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
    /// HeatRun.ini at load and at each start; best_scores.txt, duel_records.txt, stations.csv, and race_spots.csv are in scripts/RivalCars/.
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

        readonly string iniPath;
        readonly Action readSettings;
        readonly HeatLog log;
        readonly CopFleet police;
        readonly StationList stations;
        readonly BestScores bests;
        readonly DuelRecords records;
        readonly DuelPlan duels = new DuelPlan();
        readonly DuelWait duelWait = new DuelWait();
        readonly Dogfight dogfight = new Dogfight();
        readonly ForkSounds forkSounds = new ForkSounds();
        readonly RunVoices voices;
        readonly RunGps gps;
        readonly RunMap map;
        readonly PursuitState pursuit = new PursuitState();
        readonly BustMeter bust = new BustMeter();
        readonly RoofTimer roof = new RoofTimer();
        readonly RideWatch rideWatch = new RideWatch();
        readonly PlayerGuard guard;
        readonly BigMessage message = new BigMessage();
        readonly MessageBar messages = new MessageBar();
        readonly RunSounds sounds = new RunSounds();
        readonly ResetScene scene;
        readonly RaceSpots spots;
        readonly PlaceBlips stationBlips = new PlaceBlips(), spotBlips = new PlaceBlips();
        readonly Fleet fleet;
        readonly HeatRace race;
        readonly RivalPressure pressure;
        readonly IntroScene intro;
        readonly GearSense gears = new GearSense();
        /// <summary>For the start animation's own sound.</summary>
        readonly ScriptAudio audio;
        readonly string driftIni;
        SoundVoice introSound;
        IntroText introText = new IntroText();
        bool introSounded;
        int counted, goAt = -1;
        /// <summary>DriftPhysicsV's manual transmission is on.</summary>
        bool manual;
        /// <summary>By rival, game time the player last hit them, ms.</summary>
        readonly Dictionary<int, int> rivalHits = new Dictionary<int, int>();
        readonly DriveByWatch driveBy;
        readonly HeatBar heatBar = new HeatBar();
        readonly HurtWatch hurt = new HurtWatch();
        /// <summary>By the rival's Id.</summary>
        readonly Dictionary<int, EdgeArrow> arrows = new Dictionary<int, EdgeArrow>();
        readonly PadButtons gpsPad = new PadButtons();
        readonly FreeHud freeHud;
        HeatConfig config;
        HeatMeter heat;
        RunScore score;
        RunRules rules = new RunRules(RunMode.Endless, 0);
        RunCar car;
        Stunts stunts;
        StuntWatch stuntWatch;
        /// <summary>Null away from stations.</summary>
        StationVisit visit;
        int now, nextLog, nextRoad, nextShare, trapUntil;
        /// <summary>Textures and rectangles of the HUD in the last frame, and the most in a frame of the run, as of the last log of it.</summary>
        int lastDrawn, mostDrawn;
        bool onHighway;
        /// <summary>As of the last frame: a helicopter is there, and the way through a roadblock shows.</summary>
        bool helicopter, blockShown;
        /// <summary>The call for a helicopter was said already.</summary>
        bool helicopterCalled;
        float onFoot;
        /// <summary>Why a duel of a Dogfight run can't start yet, as of the last look; null for none.</summary>
        string noPlace;
        /// <summary>A lost duel ends the run in this frame.</summary>
        bool over;
        /// <summary>The headlights and time of day, as last logged.</summary>
        string lights;
        /// <summary>Game time the brake pedal was last pressed, ms.</summary>
        int brakedAt;

        /// <summary>dir is scripts/RivalCars/; readSettings has Rival Cars read its settings again.</summary>
        public HeatRunner(string iniPath, string dir, Fleet fleet, Spawner spawner, Action readSettings)
        {
            this.readSettings = readSettings;
            this.iniPath = iniPath;
            this.fleet = fleet;
            log = new HeatLog(dir);
            police = new CopFleet(fleet, log.Event);
            stations = StationList.Load(Path.Combine(dir, "stations.csv"));
            spots = RaceSpots.Load(Path.Combine(dir, "race_spots.csv"));
            scene = new ResetScene(message, OnHidden);
            race = new HeatRace(fleet, spawner, spots, log.Event);
            pressure = new RivalPressure(fleet.Random);
            intro = new IntroScene(fleet, log.Event);
            audio = new ScriptAudio(Path.Combine(dir, "sounds"));
            driftIni = Path.Combine(Path.GetDirectoryName(iniPath), "DriftPhysicsV.ini");
            driveBy = new DriveByWatch(log.Event);
            guard = new PlayerGuard(log.Event);
            voices = new RunVoices(dir, fleet.Random, police, log.Event);
            gps = new RunGps(fleet, stations, spots, race, log.Event);
            map = new RunMap(fleet, police, stations, spots, race, gps, log);
            freeHud = new FreeHud(fleet, police, race, log);
            config = HeatConfig.Load(iniPath);
            bests = new BestScores(Path.Combine(dir, "best_scores.txt"));
            bests.Load();
            records = new DuelRecords(Path.Combine(dir, "duel_records.txt"));
        }

        /// <summary>A run is on.</summary>
        public bool On => car != null;

        /// <summary>Called right before a run starts.</summary>
        public Action Starting { get; set; }

        /// <summary>No rivals of Rival Cars' own come meanwhile.</summary>
        public bool Racing => race.Busy || intro.On || (On && rules.DuelsOnly);

        /// <summary>True when the key is HeatRun's.</summary>
        public bool KeyDown(Keys key)
        {
            if (On && config.Race != Keys.None && key == config.Race)
            {
                Guard("race key", CallRace);
                return true;
            }
            if (On && config.Intro != Keys.None && key == config.Intro)
            {
                Guard("intro key", CallIntro);
                return true;
            }
            if (On && config.EndRun != Keys.None && key == config.EndRun)
            {
                Guard("end key", GiveUp);
                return true;
            }
            if (GpsSwitches && config.GpsKey != Keys.None && key == config.GpsKey)
            {
                Guard("GPS key", SwitchGps);
                return true;
            }
            if (config.On && config.SwitchMode != Keys.None && key == config.SwitchMode)
            {
                Guard("mode key", SwitchMode);
                return true;
            }
            if (config.On && config.FreeHudKey != Keys.None && key == config.FreeHudKey)
            {
                Guard("HUD key", SwitchFreeHud);
                return true;
            }
            if (!config.On || config.Start == Keys.None || key != config.Start)
            {
                return false;
            }
            Guard("key", Toggle);
            return true;
        }

        bool GpsSwitches => On ? config.Gps != GpsUse.Off : freeHud.GpsSwitches(config);

        void SwitchGps() => Say("GPS", MessageKind.Info, RunSound.None, On ? gps.Switch(config) : freeHud.SwitchGps());

        public void Update(int gameTime, float dt)
        {
            now = gameTime;
            if (gpsPad.Update(config.GpsPad, config.PadComboOrder, GpsSwitches))
            {
                Guard("GPS buttons", SwitchGps);
            }
            if (GameHud.Lingers())
            {
                log.Event("game's HUD not hidden whole in this run: it still counts as hidden a frame later");
            }
            if (config.On)
            {
                HeatHud.Draw.Load(now, config.ShowMap && (On || freeHud.Wanted(config)));
            }
            lastDrawn = HeatHud.Draw.Count;
            LogMostDrawn();
            HeatHud.Draw.Begin(config);
            if (On)
            {
                Guard("update", () =>
                {
                    Drive(dt);
                    voices.Update(now, config, On && Game.Player.Character.IsInVehicle(car.Car));
                });
            }
            else
            {
                UpdateFreeHud(dt);
            }
            if (!scene.On && !GameApi.IsHudHidden())
            {
                HeatHud.DrawMessages(config, messages, now);
            }
            PlaySound(sounds.Next(now));
        }

        void UpdateFreeHud(float dt)
        {
            try
            {
                freeHud.Update(now, dt, config);
            }
            catch (Exception e)
            {
                log.Error("HUD outside a run", e);
                freeHud.Fail();
                GameApi.Notify("~b~HeatRun~w~: HUD turned off by an error; see heat_events.log");
            }
        }

        /// <summary>The game leaves out what all scripts draw past its limit, about 399 in a frame.</summary>
        void LogMostDrawn()
        {
            const int Step = 10;
            if (On && lastDrawn >= mostDrawn + Step)
            {
                mostDrawn = lastDrawn;
                log.Event(I($"HUD: {lastDrawn} textures and rectangles in a frame, the most in this run"));
            }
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
            freeHud.Stop();
            HeatHud.Draw.Release();
            audio.Dispose();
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
            RunMode mode = RunRules.Next(config.Mode);
            string name = RunRules.NameOf(mode);
            if (read && Save("HeatRun", "Mode", name))
            {
                Say("Mode", MessageKind.Info, RunSound.Start, name);
            }
            else
            {
                Deny("Mode not saved to the INI");
            }
        }

        void SwitchFreeHud()
        {
            if (On)
            {
                Deny("End the run first");
                return;
            }
            bool read = ReadConfig(), on = !config.FreeHud;
            if (!read || !Save("FreeRoam", "Hud", on ? "true" : "false"))
            {
                Deny("HUD not saved to the INI");
                return;
            }
            config.FreeHud = on;
            freeHud.Retry();
            HeatHud.Draw.Retry();
            Say("HUD", MessageKind.Info, RunSound.Start, on ? "On" : "Off");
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

        bool Save(string section, string name, string value)
        {
            try
            {
                IniEdit.Save(iniPath, section, name, value);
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
            WatchRide(player);
            LookAtLights(player);
            foreach (TakedownKind kind in police.Update(now, dt, player, pursuit.State, race.Rivals, config, heat.Level))
            {
                Take(kind);
            }
            for (int i = 0; i < police.Sneaked; i++)
            {
                Gain("Blind Attack", score.BlindAttack(heat.Level), false, RunSound.Points);
            }
            Entity target = (Entity)player.CurrentVehicle ?? player;
            if (!intro.On && police.UpdateRoadblock(now, dt, target, pursuit.State, race.Route, config, heat.Level))
            {
                Gain("Roadblock", score.Roadblock(), false, RunSound.Points);
                voices.Want(now, police.BlockHit ? CopLine.RoadblockHit : CopLine.RoadblockPassed);
            }
            if (!intro.On)
            {
                police.UpdateRoadPatrols(now, dt, target, pursuit.State, race.Route, race.On && race.Duel == null ? race.Left : (float?)null, config, heat.Level);
            }
            TakeClocks();
            UpdatePursuit(dt, player, target);
            UpdateRivals(target);
            if (intro.On)
            {
                UpdateIntro(dt, player.CurrentVehicle);
            }
            else
            {
                LearnGears(dt, player);
                UpdateRace(dt, player.CurrentVehicle);
                if (over)
                {
                    End();
                    return;
                }
                UpdatePressure(dt, player.CurrentVehicle);
                UpdateStunts(dt, player);
            }
            if (goAt >= 0)
            {
                IntroHud.DrawCount(config, (goAt - now) / 1000f, null);
                goAt = now - goAt > 2000 ? -1 : goAt;
            }
            UseStation(dt, player);
            float bustLevel = bust.Level;
            bool busted = bust.Update(dt, target.Speed * ToKmh, pursuit.State == Pursuit.Chase ? police.Nearest(target.Position) : float.MaxValue, config);
            sounds.Tick(now, bust.Level, bust.Level > bustLevel);
            if (police.Reinforced)
            {
                Say("Reinforcements arriving", MessageKind.Police, RunSound.Reinforcements);
                voices.Want(now, ChaseCalls.Backup(heat.Level));
            }
            if (police.Heli.Coming && !helicopterCalled)
            {
                Say("Helicopter inbound", MessageKind.Police, RunSound.None);
                voices.Want(now, CopLine.Helicopter);
            }
            helicopterCalled = police.Heli.Coming;
            if (police.Heli.On != helicopter)
            {
                helicopter = police.Heli.On;
                Say(helicopter ? "Police helicopter" : "Helicopter left", MessageKind.Police, helicopter ? RunSound.Helicopter : RunSound.None);
                if (!helicopter)
                {
                    voices.Want(now, CopLine.HelicopterLeaves);
                }
            }
            voices.Comment(now, dt, ViewOf(target), config);
            if (now >= nextShare)
            {
                nextShare = now + ShareMs;
                List<int> cars = police.Handles(now, out int chasing);
                HeatLink.ShareCops(chasing, cars);
            }
            Write(target);
            stationBlips.Update(i => stations.IsReady(i, now, config.StationCooldown));
            if (spots.Update(dt, target.Position, rules.DuelsOnly ? 0 : config.Spots, config.SpotsMove, race.Spot, fleet.Random))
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
                map.Watch(now, dt, target.Position, hiddenBy, lastDrawn, config);
            }
        }

        /// <summary>Marks the run car while the player is out of it, and warns them in another one.</summary>
        void WatchRide(Ped player)
        {
            Vehicle current = player.CurrentVehicle;
            if (rideWatch.Update(current?.Handle ?? 0, car.Car.Handle))
            {
                log.Event("in another car: " + current.DisplayName);
                Deny(rules.DuelsOnly ? "Not your run car" : "Not your run car: no repairs or cashing out");
            }
            car.ShowBlip(config.CarMark && rideWatch.Away);
        }

        void DrawHud(float dt, Ped player, Entity target)
        {
            Vector3? own = config.CarMark && rideWatch.Away && car.IsUsable ? car.Car.Position : (Vector3?)null;
            race.DrawSpots(target.Position);
            gps.Update(now, dt, target, new GpsNeeds { Health = car.Health, Stake = score.Stakes, CanRepair = rules.CanRepair, CanCashOut = pursuit.Free }, config);
            if (config.ShowCompass)
            {
                HeatHud.DrawCompass(config, stations, now, target.Position, GameplayCamera.Rotation.Z, race.On ? race.Goal : NearestSpot(target.Position), gps.Waypoint, own);
            }
            if (race.On)
            {
                if (race.Duel != null)
                {
                    HeatHud.DrawDuel(config, race.Duel, race.ForfeitIn, police.Ride.On);
                }
                else
                {
                    HeatHud.DrawRace(config, race.Place, race.Field, race.Left, race.ForfeitIn, race.LastIn, race.BehindIn);
                }
            }
            DrawWay(target);
            if (own is Vector3 parked)
            {
                const float Over = 1.5f;
                PlayerView.DrawAt(parked + Vector3.WorldUp * Over, (x, y) => HeatHud.DrawRunCar(config, x, y, parked.DistanceTo(target.Position)));
            }
            HeatHud.DrawHealth(config, police.Active, now, dt, target.Position);
            heatBar.Update(dt, heat, config.HeatBarSpeed);
            HeatHud.DrawScore(config, heatBar, score);
            bool round = config.ShowMap && HeatHud.Draw.HasMap;
            if (round)
            {
                HeatHud.Draw.Opacity = HeatHud.Draw.MapOpacity(now, config.MapFadeIn);
                map.Draw(now, dt, target, pursuit.State, config, own);
            }
            hurt.Update(now, car.Health, config.CarHealthTime);
            // Its place depends on the map.
            if (!HeatHud.Draw.AwaitsMap)
            {
                HeatHud.DrawCar(config, rules, car.Health, player.IsInVehicle() ? 1f : guard.Life.Left, round, map.Sway, hurt.Shown);
            }
            HeatHud.Draw.Opacity = 1f;
            HeatHud.DrawPursuit(config, pursuit, police.Active.Count(), police.Heli, bust.Level);
            DrawArrows(dt, target.Position);
            // Past the game's limit, what's drawn last is left out.
            HeatHud.DrawGps(config, gps.View, target.Position, GameplayCamera.Rotation.Z);
            if (config.Overlay)
            {
                HeatHud.DrawPolice(police.All, target.Position);
            }
        }

        /// <summary>To the race's rivals out of view.</summary>
        void DrawArrows(float dt, Vector3 player)
        {
            IReadOnlyList<(Rival Rival, float Lead)> racing = race.Leads;
            foreach (int gone in arrows.Keys.Where(id => !racing.Any(r => r.Rival.Id == id)).ToList())
            {
                arrows.Remove(gone);
            }
            if (config.RivalArrows <= 0f || racing.Count == 0)
            {
                return;
            }
            CameraView view = PlayerView.Camera();
            foreach ((Rival rival, float lead) in racing.Where(r => r.Rival.Car.Exists()))
            {
                if (!arrows.TryGetValue(rival.Id, out EdgeArrow arrow))
                {
                    arrows[rival.Id] = arrow = new EdgeArrow { Name = rival.Name };
                }
                Vector3 at = rival.Car.Position;
                arrow.Leading = lead >= 0f;
                arrow.Update(dt, EdgeArrow.PlaceOf(view, at), at.DistanceTo(player), config.RivalArrowRange);
            }
            HeatHud.DrawArrows(config, arrows.Values, pursuit.State != Pursuit.Patrol || bust.Level > 0f);
        }

        /// <summary>Call at the end of each frame.</summary>
        public void EndFrame() => GameHud.HideAll(now);

        /// <summary>The HUD shows, in a run or outside one; rivals are in its style then.</summary>
        public bool ShowsHud => On || freeHud.On;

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
            HeatHud.DrawRivals(config, fleet.Config.AdvantageX, fleet.Config.AdvantageY, RivalRow.Shown(race.Standings, near, Most), race.On, On && police.Ride.On);
        }

        /// <summary>A rival's name over its car, in the HUD's style, with its gauge.</summary>
        public void DrawName(Rival rival, float x, float y, float size, float shown)
        {
            if (rival.Name.Length > 0)
            {
                HeatHud.DrawName(config, rival.Name, x, y, size, shown);
            }
            if (rival == pressure.Shown && race.On)
            {
                HeatHud.DrawPressure(config, pressure.Gauge, now, x, y, size, shown);
            }
        }

        /// <summary>For the compass; null for none.</summary>
        Vector3? NearestSpot(Vector3 at)
        {
            int spot = spots.Nearest(at);
            return spot < 0 ? (Vector3?)null : spots.Place(spot);
        }

        /// <summary>The next thing to steer for: a fork or a turn on the way, or the gap in a roadblock.</summary>
        void DrawWay(Entity target)
        {
            const float BlockTime = 8f, LeastRange = 300f, Same = 5f;
            Fork? block = police.BlockGap;
            GpsRow? turn = NextTurn(target);
            ForkSign? sign = target is Vehicle ? race.Sign : null;
            if (sign?.Picked == true && turn?.Distance < sign.Value.Distance - Same)
            {
                sign = null;
            }
            if (block?.Distance > Math.Max(LeastRange, target.Speed * BlockTime))
            {
                block = null;
            }
            if (block.HasValue && !blockShown)
            {
                sounds.Want(now, RunSound.Roadblock);
                voices.Want(now, CopLine.Roadblock);
            }
            blockShown = block.HasValue;
            if (block.HasValue && !((sign?.Distance ?? turn?.Distance) < block.Value.Distance))
            {
                HeatHud.DrawWay(config, block.Value, "ROADBLOCK, GAP ", race.On);
            }
            else if (sign.HasValue)
            {
                HeatHud.DrawFork(config, sign.Value);
            }
            else if (turn.HasValue)
            {
                HeatHud.DrawNext(config, turn.Value, race.On);
            }
        }

        /// <summary>Close enough to show in the middle; null for none.</summary>
        GpsRow? NextTurn(Entity target)
        {
            if (config.ForkArrow <= 0f || !(target is Vehicle) || gps.View.Join.HasValue)
            {
                return null;
            }
            if (gps.View.Aim != GpsAim.None)
            {
                return gps.NextTurn(target.Speed, config);
            }
            return race.On && race.Fork is Fork fork ? new GpsRow { Distance = fork.Distance, Kind = fork.Side < 0 ? TurnKind.KeepLeft : fork.Side > 0 ? TurnKind.KeepRight : TurnKind.Straight } : (GpsRow?)null;
        }

        CallView ViewOf(Entity target) => new CallView
        {
            Chase = pursuit.State == Pursuit.Chase,
            ChaseTime = pursuit.ChaseTime,
            Car = car.Health,
            Bust = bust.Level,
            InAir = target.IsInAir,
            Race = race.On,
            Helicopter = helicopter,
            HelicopterSees = police.HelicopterSees,
            PlayerSeen = police.PlayerSeen,
            Nearest = police.Nearest(target.Position),
            Contact = police.Contact,
            Rammed = police.Rammed,
            Attack = police.Attack,
        };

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
            Starting?.Invoke();
            log.Retry();
            freeHud.Stop();
            ReadConfig();
            log.On = config.Log;
            heat = new HeatMeter(config);
            rules = new RunRules(config.Mode, config.Repairs);
            bests.Load();
            records.Load();
            score = new RunScore(config, bests[rules.Mode], !rules.DuelsOnly);
            stations.Open = !rules.DuelsOnly;
            race.DuelsOnly = rules.DuelsOnly;
            intro.LongChance = config.DuelLongIntro;
            race.CanStart = rules.DuelsOnly && config.DuelIntro ? CanDuelStart : (Func<Vehicle, Rival, RaceRoute, bool>)null;
            dogfight.Reset();
            noPlace = null;
            over = false;
            lights = null;
            brakedAt = now - 1000;
            stunts = new Stunts(config);
            stuntWatch = new StuntWatch(config);
            pursuit.End();
            bust.Clear();
            car = new RunCar(vehicle, config.PlayerDamage, config.CosmeticDamage, config.MostDent);
            car.Repair();
            rideWatch.Reset();
            guard.Start(player);
            PoliceOff.Start();
            HeatLink.Active = true;
            HeatLink.Blips = config.CopBlips;
            UseRunSettings();
            message.Load();
            HeatHud.Draw.Retry();
            map.Reset();
            gps.Reset();
            mostDrawn = 0;
            hurt.Reset();
            fleet.Messages = text => Say(text, MessageKind.Info, RunSound.None);
            helicopter = blockShown = helicopterCalled = false;
            voices.Start(config, vehicle, RunSettings.Lines(TextOf(iniPath)).Where(l => l.Section.Equals("VoiceCars", StringComparison.OrdinalIgnoreCase)).Select(l => new KeyValuePair<string, string>(l.Name, l.Value)));
            stations.Reset();
            visit = null;
            spots.Reset();
            duels.Reset(config.DuelEvery);
            gears.Reset();
            goAt = -1;
            rivalHits.Clear();
            if (config.StationBlips && stations.Open)
            {
                stationBlips.Show(Enumerable.Range(0, stations.Count).Select(i => (stations.Middle(i), stations.IsGarage(i) ? PlaceBlips.Garage : PlaceBlips.GasStation)));
            }
            log.Event("run started in " + vehicle.DisplayName + ", " + RunRules.NameOf(rules.Mode));
            bool yolo = rules.Mode == RunMode.Yolo;
            Say(rules.DuelsOnly ? "Dogfight started" : yolo ? "YOLO run started" : "Run started", MessageKind.Info, RunSound.Start, yolo ? I($"{rules.RepairsLeft} repairs") : rules.DuelsOnly && !CopDriver.OnMap(fleet, vehicle) ? "Get on the freeway" : "");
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
            fleet.Duelists.Names = config.DuelRivals;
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

        /// <summary>Debug: ends the run at once, in a chase, too.</summary>
        void GiveUp()
        {
            log.Event(I($"ended by the debug key: {score.Lose()} lost"));
            End();
        }

        void End()
        {
            score.CashOut();
            bool best = SaveBest();
            log.Event(I($"run ended: Heat {heat.Level}, {(score.HasPoints ? "winnings" : "wins")} {score.Total}, best {bests[rules.Mode]}"));
            if (!score.HasPoints)
            {
                Say(best ? "Dogfight over, new best" : "Dogfight over", MessageKind.Money, best ? RunSound.CashOut : RunSound.None, RunScore.WinsText(score.Wins));
                if (!best && bests[rules.Mode] > 0)
                {
                    Say("Best", MessageKind.Info, RunSound.None, RunScore.WinsText(bests[rules.Mode]));
                }
                Close();
                return;
            }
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
            bool best = bests.Beat(rules.Mode, score.Total, out bool saved);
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
            if (rules.DuelsOnly)
            {
                Deny("Only duels in a dogfight");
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

        /// <summary>Debug: the start animation alone.</summary>
        void CallIntro()
        {
            Ped player = Game.Player.Character;
            Vehicle ride = player.CurrentVehicle;
            if (scene.On || intro.On || race.Busy || ride == null || ride != car.Car)
            {
                Deny("Not now");
                return;
            }
            string why = InWay(ride) ?? intro.Call(now, ride);
            if (why != null)
            {
                log.Event("intro: not started, " + why);
                Deny(why);
            }
            else if (intro.Shows)
            {
                BeginIntro(ride);
            }
        }

        /// <summary>Police or a roadblock too close for the start animation; null for none.</summary>
        string InWay(Vehicle ride)
        {
            const float Crash = 150f;
            return pursuit.State != Pursuit.Patrol && police.Nearest(ride.Position) < Crash ? "Police too close" : police.RoadblockPlace.HasValue ? "Roadblock ahead" : null;
        }

        /// <summary>In the first frame of the start animation: what it says.</summary>
        void BeginIntro(Vehicle ride)
        {
            Rival rival = intro.Rival;
            (int won, int lost) = records.Against(rival.Name);
            string street = GameApi.StreetName(ride.Position);
            GameApi.Clock(out _, out _, out _, out int minute);
            introText = new IntroText
            {
                Name = rival.Name,
                Car = rival.CarName,
                Won = won,
                Lost = lost,
                Place = street.Length > 0 ? street : GameApi.AreaName(ride.Position),
                Direction = IntroText.DirectionOf(intro.Way),
                Weather = IntroText.WeatherOf(Function.Call<float>(Hash.GET_RAIN_LEVEL)),
                Time = IntroText.TimeOf(minute),
            };
            counted = 0;
            goAt = -1;
            manual = File.Exists(driftIni) && IniFile.Load(driftIni).GetValue("Transmission", "Mode", "Auto").Trim().Equals("Manual", StringComparison.OrdinalIgnoreCase);
            introSound = null;
            introSounded = false;
            SoundIntro();
        }

        /// <summary>The start animation's sound, once its nameplate comes.</summary>
        void SoundIntro()
        {
            if (introSounded || intro.Time < intro.Film.CardFrom)
            {
                return;
            }
            introSounded = true;
            introSound = config.DuelVolume > 0f ? audio.Play(audio.Load("duel_start"), false, config.DuelVolume) : null;
            LogAudio();
        }

        void LogAudio()
        {
            foreach (string problem in audio.Messages)
            {
                log.Event("duel sound: " + problem);
            }
            audio.Messages.Clear();
        }

        /// <summary>One frame of the start animation; the duel starts at its end.</summary>
        void UpdateIntro(float dt, Vehicle ride)
        {
            const float FadeTime = 0.3f;
            bool loading = !intro.Shows && !intro.Left.HasValue, over = intro.Update(now, dt, out string failed);
            if (failed != null)
            {
                Deny(failed);
                return;
            }
            if (loading && intro.Shows)
            {
                BeginIntro(ride);
            }
            audio.Update();
            LogAudio();
            if (over)
            {
                goAt = now;
                if (race.Duel != null)
                {
                    race.Go(now);
                    SayRace();
                }
                else
                {
                    sounds.Want(now, RunSound.Race);
                }
                return;
            }
            if (intro.Rival != null)
            {
                police.HoldBack(dt, new[] { ride.Position, intro.Rival.Car.Position }, CopDriver.WayOf(ride), intro.Speed, rules.DuelsOnly);
            }
            if (intro.Shows)
            {
                SoundIntro();
                IntroHud.Show(config, introText, intro.Film, intro.Time);
            }
            else if (intro.Left is float left)
            {
                int second = (int)Math.Ceiling(left);
                if (second != counted)
                {
                    counted = second;
                    sounds.Want(now, RunSound.Countdown);
                    audio.Stop(introSound, FadeTime);
                }
                IntroHud.DrawCount(config, left, manual ? gears.Advice(ride.CurrentGear, ride.HighGear, ride.Speed, ride.CurrentRPM) : null);
            }
        }

        void LearnGears(float dt, Ped player)
        {
            Vehicle ride = player.CurrentVehicle;
            if (ride != null && ride == car.Car && ride.IsOnAllWheels)
            {
                gears.Learn(dt, ride.CurrentGear, Vector3.Dot(ride.Velocity, ride.ForwardVector), ride.CurrentRPM);
            }
        }

        /// <summary>A race's start.</summary>
        void SayRace()
        {
            string kind = race.Duel != null ? "Duel" : race.Free ? "Free race" : "Race";
            Say(race.Hot ? "Hot " + kind.ToLowerInvariant() : kind, MessageKind.Info, RunSound.Race, race.Duel != null ? I($"{race.Duel.Win:0} m ahead wins") : Compass.Distance(race.Left));
        }

        /// <summary>The start animation of a duel; false when there's none, and it starts at once.</summary>
        bool StartsWithIntro(Vehicle ride)
        {
            if (race.Duel == null || !config.DuelIntro)
            {
                return false;
            }
            if (rules.DuelsOnly)
            {
                police.RemoveRoadblock(config);
            }
            string why = (rules.DuelsOnly ? null : InWay(ride)) ?? intro.Start(ride, race.Opponent, race.FullRoute, IntroScene.IsAhead(ride, race.Opponent.Car), rules.DuelsOnly);
            if (why != null)
            {
                log.Event("intro: left out, " + why);
                return false;
            }
            BeginIntro(ride);
            return true;
        }

        /// <summary>In Dogfight, a duel waits for a place with room for its start animation.</summary>
        bool CanDuelStart(Vehicle ride, Rival rival, RaceRoute route)
        {
            string why = intro.Check(ride, rival, route, IntroScene.IsAhead(ride, rival.Car));
            if (why != noPlace && why != null)
            {
                log.Event("duel waits for a place to start: " + why);
            }
            noPlace = why;
            return why == null;
        }

        /// <summary>The next rival of a Dogfight run, once the break is over.</summary>
        void CallNext(float dt)
        {
            dogfight.Update(dt, race.Busy);
            if (dogfight.Due && race.CallDuel(now, Game.Player.Character) == null)
            {
                log.Event("dogfight: rival called");
                if (dogfight.Called())
                {
                    Say("Duel ahead", MessageKind.Info, RunSound.Start);
                }
            }
        }

        /// <summary>Calls a rival once a duel is due, aside from Dogfight runs.</summary>
        void CallDuel(float dt)
        {
            if (!duels.TimeUp)
            {
                duelWait.Reset();
                return;
            }
            string held = race.On ? "race" : !pursuit.Free ? "chase" : !duels.Due ? "after a race" : race.CallDuel(now, Game.Player.Character);
            if (duelWait.Update(dt, held) is string wait)
            {
                log.Event(wait);
            }
            if (held == null)
            {
                duels.Called();
                Say("Duel ahead", MessageKind.Info, RunSound.Start);
            }
        }

        /// <summary>A duel of a Dogfight run is over; a loss ends the run.</summary>
        void EndDuel(bool won, string lost)
        {
            if (!won)
            {
                Say(lost, MessageKind.Bad, RunSound.RaceLost);
                over = true;
                return;
            }
            score.Win();
            car.Mend(config.DogfightRepair);
            dogfight.Rest(config.DogfightBreak);
            log.Event(I($"dogfight: {score.Wins} wins, car {car.Health:0.00}"));
            bool levelUp = heat.Race(1);
            Say("Rival defeated", MessageKind.Points, RunSound.RaceWon, RunScore.WinsText(score.Wins));
            if (levelUp)
            {
                SayHeat();
            }
        }

        void UpdateRace(float dt, Vehicle ride)
        {
            onFoot = ride == null ? onFoot + dt : 0f;
            if (ride == null)
            {
                if (race.On && onFoot > MostOnFoot)
                {
                    log.Event("race over: on foot");
                    Record(false);
                    race.End();
                    if (rules.DuelsOnly)
                    {
                        EndDuel(false, "Duel lost");
                        return;
                    }
                    Say("Race lost", MessageKind.Bad, RunSound.RaceLost);
                }
                return;
            }
            if (race.Approach(now, Game.Player.Character, config))
            {
                Say("Race ahead", MessageKind.Info, RunSound.Start);
            }
            duels.Update(dt, race.Duel != null, race.On, config.DuelEvery);
            if (rules.DuelsOnly)
            {
                CallNext(dt);
            }
            else if (config.DuelEvery > 0f && (config.DuelChance > 0f || config.DuelRivals.Length > 0))
            {
                CallDuel(dt);
            }
            if (race.Look(now, dt, ride, config, !pursuit.Free))
            {
                if (StartsWithIntro(ride))
                {
                    return;
                }
                SayRace();
            }
            if (!race.On)
            {
                forkSounds.Clear();
                return;
            }
            RaceEnd end = race.Update(now, dt, ride, config);
            sounds.Want(now, forkSounds.Next(race.Sign));
            foreach (Rival rival in race.Joined)
            {
                Say((rival.Name.Length > 0 ? rival.Name : "A rival") + " joined the race", MessageKind.Info, RunSound.Start);
            }
            if (end == RaceEnd.None)
            {
                return;
            }
            int place = race.Place;
            bool hot = race.Hot, alone = race.Duel != null;
            log.Event(I($"race over: {end}, place {place} of {race.Field}"));
            Record(end == RaceEnd.Finished);
            race.End();
            if (rules.DuelsOnly)
            {
                EndDuel(end == RaceEnd.Finished, end == RaceEnd.Forfeit ? "Duel forfeited" : "Duel lost");
                return;
            }
            if (end != RaceEnd.Finished)
            {
                Say(end == RaceEnd.Forfeit || end == RaceEnd.Behind ? "Race forfeited" : alone ? "Duel lost" : "Race lost", MessageKind.Bad, RunSound.RaceLost);
            }
            else if (place <= config.Races.Length)
            {
                Gain(alone ? "Rival defeated" : Race.Ordinal(place) + " place", score.Race(place, hot, heat.Level), heat.Race(place), place == 1 ? RunSound.RaceWon : RunSound.RacePlaced);
            }
            else
            {
                Say(Race.Ordinal(place) + " place", MessageKind.Info, RunSound.RacePlaced);
            }
        }

        /// <summary>Counts a duel that's over for the record against its rival. Call before the race's End.</summary>
        void Record(bool won)
        {
            string name = race.DuelRival;
            if (name.Length == 0)
            {
                return;
            }
            bool saved = records.Add(name, won);
            (int wins, int losses) = records.Against(name);
            log.Event(I($"duel record against {name}: {wins} - {losses}{(saved ? "" : ", not saved yet")}"));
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

        /// <summary>Rivals of a race that the player follows, with none in duels, and the slipstream.</summary>
        void UpdatePressure(float dt, Vehicle ride)
        {
            if (!config.Pressure || !race.On || ride == null)
            {
                pressure.Clear();
                return;
            }
            List<Rival> racing = race.Leads.Select(l => l.Rival).Where(r => r.Car.Exists()).ToList();
            pressure.Boost(dt, ride, racing, config);
            if (race.Duel != null)
            {
                pressure.Clear();
                return;
            }
            foreach ((Rival rival, PressureChange change) in pressure.Update(dt, ride, racing, config))
            {
                log.Event(I($"pressure: {rival.Label}, {rival.Setup.Name}, composure {rival.Setup.Composure:0.00}: {change} at {rival.Kmh:0} km/h, grip {rival.GripUsed * 100f:0}%"));
                if (change == PressureChange.SpinsOut || change == PressureChange.FallsBack)
                {
                    Gain((rival.Name.Length > 0 ? rival.Name : "A rival") + (change == PressureChange.FallsBack ? " fell back" : " spun out"), score.RivalMistake(heat.Level), false, RunSound.Takedown);
                }
            }
        }

        /// <summary>Points for drifts, time in the air, and near misses in the run car, each with a message that counts up.</summary>
        void UpdateStunts(float dt, Ped player)
        {
            StuntView view = default;
            if (config.StuntPoints > 0f && score.HasPoints && car.IsUsable && car.Car.Driver == player && StuntWatch.Counts(car.Car))
            {
                view = stuntWatch.Look(now, car.Car);
            }
            else
            {
                stuntWatch.Clear();
            }
            Stunt stunt = stunts.Update(dt, view);
            if (stunt != null)
            {
                stunt.Points += score.Stunt(dt, heat.Level);
                if (stunt.Shows(config.LeastShown))
                {
                    stunt.Message = messages.Hold(now, stunt.Message, stunt.Name, I($"+{stunt.Points:N0}"), MessageKind.Points);
                }
            }
            foreach (Stunt over in stunts.Ended.Where(s => s.Points > 0))
            {
                log.Event(I($"{over.Name.ToLowerInvariant()}: {over.Time:0.0} s, +{over.Points}"));
            }
        }

        /// <summary>
        /// At a gas station or garage, driven through slowly: repairs the run car, and cashes out the stakes with no police
        /// looking.
        /// </summary>
        void UseStation(float dt, Ped player)
        {
            bool own = car.IsUsable && player.IsInVehicle(car.Car);
            int station = stations.At(own ? car.Car.Position : player.Position, StationReach);
            if (visit?.IsOver(dt, station) == true)
            {
                EndVisit();
            }
            if (station < 0)
            {
                return;
            }
            visit = visit ?? new StationVisit(station);
            if (!own)
            {
                LogUnused("not in the run car", player.CurrentVehicle is Vehicle other ? "in " + other.DisplayName : "on foot");
                return;
            }
            float kmh = car.Car.Speed * ToKmh;
            visit.Pass(kmh);
            if (kmh > config.StationSpeed)
            {
                return;
            }
            bool damaged = car.Health < config.RepairUnder, ready = stations.IsReady(station, now, config.StationCooldown), repairs = damaged && ready && rules.CanRepair;
            if (damaged && ready && !rules.CanRepair)
            {
                // Said once in each cooldown.
                stations.Use(station, now);
                Deny("No repairs left");
            }
            string blocked = pursuit.State == Pursuit.Chase ? "chase" : police.PlayerSeen ? "seen by police" : null;
            bool cashes = score.Stakes > 0 && blocked == null;
            if (repairs)
            {
                stations.Use(station, now);
                car.Repair();
                rules.Repair();
                visit.Repaired = true;
            }
            if (cashes)
            {
                CashOut(repairs);
            }
            else if (repairs)
            {
                log.Event(I($"{NameOf(station)}: repaired, stakes {score.Stakes}, {blocked ?? "nothing to cash out"}"));
                Say("Repaired", MessageKind.Info, RunSound.Repair);
            }
            else
            {
                LogUnused("no repair: " + (!damaged ? "health" : !rules.CanRepair ? "none left" : "cooldown") + "; no cashing out: " + (blocked ?? "no stake"), I($"health {car.Health:0.000}, stakes {score.Stakes}, {pursuit.State}"));
            }
            if (score.Stakes > 0 && blocked != null && visit.IsNew("police"))
            {
                Say("No cashing out with police around", MessageKind.Police, RunSound.None);
            }
        }

        /// <summary>One message and sound in a visit, with the sum.</summary>
        void CashOut(bool repairs)
        {
            int points = score.CashOut();
            bool first = visit.Cash(points);
            visit.Unsaved = true;
            if (first)
            {
                SaveVisit();
                log.Event(I($"{NameOf(visit.Station)}: {(repairs ? "repaired, " : "")}{points} cashed out, winnings {score.Winnings}, {pursuit.State}"));
                sounds.Want(now, RunSound.CashOut);
            }
            string text = (visit.Repaired ? "Repaired, cashed out" : "Cashed out") + (score.IsBest && bests.Known ? ", new best" : "");
            visit.Message = messages.Hold(now, visit.Message, text, I($"{visit.Cashed:N0}"), MessageKind.Money, MessageBar.ShownMs);
        }

        void SaveVisit()
        {
            visit.Unsaved = false;
            SaveBest();
        }

        void EndVisit()
        {
            if (visit.Unsaved)
            {
                SaveVisit();
                log.Event(I($"{NameOf(visit.Station)}: left, {visit.Cashed} cashed out in all, winnings {score.Winnings}"));
            }
            else if (!visit.Used && visit.Slowest < float.MaxValue && visit.Slowest > config.StationSpeed)
            {
                LogUnused("too fast", I($"{visit.Slowest:0} km/h at the slowest"));
            }
            visit = null;
        }

        /// <summary>Why a station does nothing, each reason once in a visit.</summary>
        void LogUnused(string why, string details)
        {
            if (!visit.Used && visit.IsNew(why))
            {
                log.Event(I($"{NameOf(visit.Station)} not used, {why} ({details}), run car {(car.IsUsable ? car.Car.DisplayName : "gone")}"));
            }
        }

        string NameOf(int station) => I($"{(stations.IsGarage(station) ? "garage" : "gas station")} {station + 1}");

        void Take(TakedownKind kind)
        {
            int others = police.Active.Count();
            voices.Want(now, ChaseCalls.Takedown(others, pursuit.State == Pursuit.Chase, police.NextWave));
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
                () => fleet.Duelists.Names = Array.Empty<string>(),
                readSettings,
                () => fleet.Messages = null,
                () => intro.End("run over"),
                pressure.Clear,
                race.End,
                GameHud.Show,
                map.LogScripts,
                stationBlips.Remove,
                spotBlips.Remove,
                message.Release,
                voices.Stop,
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
                if (config.NoPolice)
                {
                    CopFleet.Dismiss(officer);
                }
                else
                {
                    trapUntil = now + TrapMs;
                    police.Adopt(now, officer, config, heat.Level);
                }
                if (kmh >= config.TrapSpeed)
                {
                    int points = score.Trap(kmh, heat.Level);
                    Gain(I($"Speed trap, {kmh} km/h"), points, heat.Trap(kmh), RunSound.SpeedTrap, points < config.LeastShown);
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

        /// <summary>How visible the player drives. A speed trap's reading tells police where they are, lights or not.</summary>
        void LookAtLights(Ped player)
        {
            Vehicle ride = player.CurrentVehicle;
            if (ride == null || ride.Driver != player)
            {
                police.Ride = default;
                return;
            }
            GameApi.Clock(out _, out _, out _, out int minute);
            GameApi.Headlights(ride, out bool on, out bool high);
            bool night = BlindRide.IsNight(minute, config.NightFrom, config.NightTo);
            string state = I($"headlights {(on ? "on" : "off")}, high beams {(high ? "on" : "off")}, {(night ? "night" : "day")}");
            if (state != lights)
            {
                lights = state;
                log.Event(I($"{state}, {minute / 60}:{minute % 60:00}"));
            }
            // Kept a little longer than a cop's looks are apart, for a tap.
            const int BrakeMs = 250;
            const float Pressed = 0.05f;
            brakedAt = GameApi.BrakePedal() > Pressed ? now : brakedAt;
            bool blind = night && !on && !high;
            police.Ride = new BlindRide { On = blind, Brakes = now >= brakedAt && now - brakedAt < BrakeMs, Clocked = now < trapUntil, Offends = blind && police.InView && OffenseOf(player, ride) != null };
        }

        /// <summary>What police on patrol would start a chase for now; null for nothing.</summary>
        string OffenseOf(Ped player, Entity target)
        {
            if (now >= nextRoad)
            {
                nextRoad = now + RoadMs;
                int flags = GameApi.NodeFlags(target.Position);
                onHighway = flags >= 0 && (flags & HighwayFlag) != 0;
            }
            return Offense.Of(heat.Level, target.Speed * ToKmh, onHighway, race.On, GameApi.IsShooting(player), GameApi.SinceHitPed(), GameApi.SinceHitVehicle(), config);
        }

        /// <summary>Police on patrol go after the player only for an offense they see, or a speed trap.</summary>
        bool IsPursued(Ped player, Entity target)
        {
            if (!police.PlayerSeen || pursuit.State != Pursuit.Patrol || now < trapUntil)
            {
                return police.PlayerSeen;
            }
            string offense = OffenseOf(player, target);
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
            if (pursuit.State == Pursuit.Chase)
            {
                if (heat.Chase(dt))
                {
                    log.Event(I($"Heat {heat.Level} by time in the chase"));
                    SayHeat();
                }
                // With no message, as it comes all the time.
                score.ExcessHeat(heat.TakeExcess());
            }
            if (change == PursuitChange.None)
            {
                return;
            }
            log.Event(I($"pursuit: {change}, Heat {heat.Level}, {pursuit.ChaseTime:0} s"));
            voices.Want(now, change);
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

        /// <summary>quiet is for no message.</summary>
        void Gain(string what, int points, bool levelUp, RunSound sound, bool quiet = false)
        {
            int excess = score.ExcessHeat(heat.TakeExcess());
            log.Event(I($"{what} +{points}, excess Heat +{excess}, Heat {heat.Level}, meter {heat.Meter:0}"));
            if (!quiet)
            {
                Say(what, MessageKind.Points, sound, score.HasPoints ? I($"+{points:N0}") : "", excess > 0 ? I($"+{excess:N0}") : "");
            }
            if (levelUp)
            {
                SayHeat();
            }
        }

        // Busted and wasted

        void Reset(Ped player, bool busted)
        {
            int lost = score.Lose();
            intro.End("reset");
            goAt = -1;
            rideWatch.Reset();
            car.ShowBlip(false);
            pressure.Clear();
            race.End();
            voices.Lose(now, busted);
            Vector3 at = player.Position;
            Vector3 place = stations.Nearest(at) ?? (GameApi.TrafficHeading(at, out _, out Vector3 node) ? node : at);
            log.Event(I($"{(busted ? "busted" : "wasted")}: {lost} lost, car {car.Health:0.00}, life {guard.Life.Left:0.00}, dead {player.IsDead}, on fire {car.OnFire}, at {at.X:0}, {at.Y:0}, to {place.X:0}, {place.Y:0}"));
            driveBy.Reset("before the reset", now);
            HeatLink.ShareCops(0, Array.Empty<int>());
            scene.Start(busted, !score.HasPoints ? RunScore.WinsText(score.Wins) : lost > 0 ? I($"Stake lost: {lost:N0}") : "", place);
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
            log.Event(I($"reset done: car {scene.Restored}, dead {player.IsDead}, at {player.Position.X:0}, {player.Position.Y:0}"));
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

        /// <summary>A message at the bottom of the screen, with a value on its right, a smaller one after it, and a sound.</summary>
        void Say(string text, MessageKind kind, RunSound sound, string value = "", string extra = "")
        {
            messages.Add(now, text, value, kind, extra);
            sounds.Want(now, sound);
        }

        void SayHeat()
        {
            Say(I($"Heat {heat.Level}"), MessageKind.Heat, RunSound.HeatUp);
            if (pursuit.State == Pursuit.Chase)
            {
                voices.Want(now, CopLine.HeatUp);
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
