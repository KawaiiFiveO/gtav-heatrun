using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

namespace RadarDetector
{
    // Disposes its fields in OnAborted, when ScriptHookVDotNet stops the script.
#pragma warning disable CA1001
    public class RadarDetectorScript : Script
#pragma warning restore CA1001
    {
        /// <summary>Realistic mode mutes beeps this long into a wanted level, s.</summary>
        const float WantedMuteDelay = 2f;
        const int PruneMs = 30000, LogMs = 200, RoadMs = 1000;
        /// <summary>Continuous driving: hitting someone on foot within this, ms, is another crime.</summary>
        const int HitPedMs = 1000;
        /// <summary>Debug: a highest wanted level raised again and again is logged once, with this long between, ms.</summary>
        const int RaisedLogMs = 1000;
        /// <summary>Unmark removes the nearest spot within this, m.</summary>
        const float UnmarkRange = 30f;
        /// <summary>Debug: blips of spots marked since load.</summary>
        readonly List<(Vector3 Position, Blip Blip)> marked = new List<(Vector3, Blip)>();

        /// <summary>Read again when the mod is powered on.</summary>
        Config config;
        readonly ScriptAudio audio;
        readonly DisplayDraw display = new DisplayDraw();
        readonly Sources sources;
        readonly Traps traps;
        readonly MovingRadar moving = new MovingRadar();
        readonly Clocker clocker = new Clocker();
        readonly Pursuits pursuits;
        readonly RivalAlerts rivalAlerts = new RivalAlerts();
        readonly ContinuousDriving continuous = new ContinuousDriving();
        readonly FrameWatch frames = new FrameWatch();
        /// <summary>Highest wanted level, aside from the mod holding it at 1.</summary>
        int maxWanted;
        /// <summary>Debug: last level logged, and when the player was clocked, and the highest level raised, ms.</summary>
        int loggedWanted, clockedAt = -1, raisedAt;
        readonly string spotsPath, iniPath;
        readonly PowerSwitch power;
        int lastId, nextRoad;
        bool onHighway;
        readonly AlertBeeper beeper = new AlertBeeper();
        /// <summary>Cars entered, by handle, as they were then, for the car's life; the game reuses handles.</summary>
        readonly Dictionary<int, (int Model, bool Own, string Plate, bool? Rival)> entered = new Dictionary<int, (int, bool, string, bool?)>();
        readonly List<TextElement> overlay = new List<TextElement>();
        /// <summary>Speed traps and moving radar transmitting this frame.</summary>
        readonly HashSet<Source> transmitting = new HashSet<Source>();

        SoundVoice laserVoice, alertVoice;
        string alertClip;
        /// <summary>K's and Ka's beep lengths, s, from the sound files.</summary>
        float kLength = 0.052f, kaLength = 0.126f;
        StreamWriter soundLog;
        int vehicle, nextPrune, nextLog, audioMessages, priority = -1;
        StreamWriter debugLog;
        readonly string logDir;
        /// <summary>Debug: logs that couldn't be written; each is told once.</summary>
        readonly HashSet<string> unwritten = new HashSet<string>();
        DisplayMode shownMode;
        /// <summary>HeatRun's police chase the player; and a run is on, as of the last settings.</summary>
        bool chased, inRun;
        bool detectorOn, missingReported, hidden, searching, starReported, spotsReported;
        /// <summary>Null until the mod sets it.</summary>
        bool? policeShown;
        float time, wantedTime, modeTime, laserTime, sweepTime = -1f;
        /// <summary>Helicopters whose Laser alert has sounded, and the one sounding; -1 for none.</summary>
        readonly HashSet<int> lasersHeard = new HashSet<int>();
        int laserId = -1;
        bool laserHeardBefore;

        public RadarDetectorScript()
        {
            string dataDir = Path.Combine(BaseDirectory, "RadarDetector");
            logDir = dataDir;
            iniPath = Path.Combine(BaseDirectory, "RadarDetector.ini");
            config = Config.Load(iniPath);
            power = new PowerSwitch(config.On);
            audio = new ScriptAudio(Path.Combine(dataDir, "sounds"));
            SoundClip k = audio.Load("k"), ka = audio.Load("ka");
            kLength = k != null ? k.Frames / (float)ScriptAudio.Rate : kLength;
            kaLength = ka != null ? ka.Frames / (float)ScriptAudio.Rate : kaLength;
            spotsPath = Path.Combine(dataDir, "spots.txt");
            sources = new Sources(NextId);
            traps = new Traps(SpotFile.Load(spotsPath), NextId);
            pursuits = new Pursuits(LogEvent);
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
        }

        void OnAborted(object sender, EventArgs e)
        {
            if (policeShown == false)
            {
                GameApi.SetPoliceOnMinimap(true);
            }
            Stop("script stop");
            marked.ForEach(m => m.Blip?.Delete());
            audio.Dispose();
            debugLog?.Dispose();
            soundLog?.Dispose();
            DisplayDraw.Release();
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (config.MuteKey != Keys.None && e.KeyData == config.MuteKey)
            {
                beeper.Mute();
            }
            else if (config.HideKey != Keys.None && e.KeyData == config.HideKey)
            {
                hidden = !hidden;
            }
            else if (config.PowerKey != Keys.None && e.KeyData == config.PowerKey)
            {
                TogglePower();
            }
            else if (config.DebugMarkSpots && config.MarkKey != Keys.None && e.KeyData == config.MarkKey)
            {
                MarkSpot();
            }
            else if (config.DebugMarkSpots && config.UnmarkKey != Keys.None && e.KeyData == config.UnmarkKey)
            {
                UnmarkSpot();
            }
        }

        void OnTick(object sender, EventArgs e)
        {
            string slow = frames.Begin();
            if (slow != null)
            {
                LogEvent(slow);
            }
            Run();
            frames.Mark("display and sound");
        }

        void Run()
        {
            float dt = Game.LastFrameTime;
            int now = Game.GameTime;
            time += dt;
            audio.Update();
            ReportAudio();

            bool heat = HeatLink.Active;
            if (heat != inRun)
            {
                inRun = heat;
                ReloadConfig();
                bool wasOn = power.On;
                power.SetRun(heat);
                if (wasOn && !power.On)
                {
                    TurnOff("run ended");
                }
                if (heat && config.Placement == Placement.None)
                {
                    traps.Clear("run with no traps");
                    pursuits.Clear("run with no traps");
                }
                LogEvent("run " + (heat ? "started, settings: " + string.Join(", ", (HeatLink.Settings ?? new Dictionary<string, string>()).Select(s => s.Key + " = " + s.Value)) : "ended"));
            }
            // HeatRun clears the wanted level itself.
            int wanted = heat ? 0 : GameApi.WantedLevel();
            wantedTime = wanted > 0 ? wantedTime + dt : 0f;
            bool allBogeys = !heat && (config.DebugAlwaysAllBogeys || (config.Mode == DetectorMode.Arcade && wanted > 0));
            DisplayMode mode = heat ? DisplayMode.Heat : allBogeys ? DisplayMode.AllBogeys : DisplayMode.Radar;
            int[] heatCops = HeatLink.Cops(out int chasing);
            bool wasChased = chased;
            chased = chasing > 0;
            bool wasSearching = searching;
            searching = wanted > 0 && GameApi.PoliceSearching();
            bool spotted = heat ? chased && !wasChased : allBogeys && wanted > 0 && wasSearching && !searching;
            modeTime = mode == shownMode ? modeTime + dt : 0f;
            shownMode = mode;
            SetPoliceShown(power.On && heat ? HeatLink.Blips : !(power.On && wanted > 0 && (allBogeys || config.HidePoliceRealistic)));
            Prune(now);

            Ped ped = Game.Player.Character;
            Vehicle car = ped.CurrentVehicle;
            car = car != null && car.Exists() ? car : null;
            if (power.On)
            {
                UpdateWorld(now, dt, ped, car, wanted);
            }
            frames.Mark("traps, radar, and chases");
            bool on = power.On && car != null && HasDetector(car);
            if (on && (!detectorOn || car.Handle != vehicle))
            {
                sweepTime = 0f;
                audio.Play(audio.Load("power_on"), false, config.Volume);
            }
            detectorOn = on;
            vehicle = on ? car.Handle : 0;
            if (!on)
            {
                StopLaser();
                StopAlert();
                beeper.Update(dt, Array.Empty<Bogey>(), 0f, -1, out _);
                priority = -1;
                rivalAlerts.SharePlayer(null);
                return;
            }

            display.Probe(now);
            if (display.Missing && !missingReported)
            {
                missingReported = true;
                GameApi.Notify("~b~Radar Detector~w~: radardetector.ytd not found.");
            }
            sources.Update(now, dt, car, mode, transmitting, heatCops, config);
            rivalAlerts.SharePlayer(RivalAlerts.PlayerAlert(mode != DisplayMode.Radar ? Array.Empty<Bogey>() : (IReadOnlyList<Bogey>)sources.Bogeys, config.ClockSpeed));
            frames.Mark("detector");
            if (config.DebugLog && traps.SpotReport.Count > 0)
            {
                // Starts over with each load of the script.
                spotsReported |= AppendLog("spots_debug.csv", "spot,x,y,heading,node_found,traffic_heading,node_distance,lanes_forward,lanes_back,median,node_flags,two_way,on_median,two_antennas,beam,beam_turn,mode,instant_on,wait_ms,band",
                    traps.SpotReport, !spotsReported);
                traps.SpotReport.Clear();
            }

            DisplayFrame frame;
            bool sweeping = sweepTime >= 0f && sweepTime < 2f * DisplayState.SweepHalf;
            if (sweeping)
            {
                frame = new DisplayFrame { Strength = DisplayState.SweepStrength(sweepTime) };
                sweepTime += dt;
            }
            else
            {
                frame = DisplayState.Compose(sources.Bogeys, mode, modeTime, time, config.FrontPriorityDb, priority, chasing);
            }
            priority = frame.Priority;
            Sound(sweeping, allBogeys, chased, spotted, dt);
            if (config.DebugLog && now >= nextLog)
            {
                nextLog = now + LogMs;
                WriteLog();
            }
            if (!GameApi.IsHudHidden())
            {
                if (!hidden)
                {
                    display.Draw(frame, clocker.Readout, config);
                }
                if (config.DebugOverlay)
                {
                    DrawOverlay(frame);
                }
            }
        }

        int NextId() => ++lastId;

        /// <summary>Ends speed traps, moving radar, chases, and alerts for rivals; a held wanted level is the game's again.</summary>
        void Stop(string why)
        {
            traps.Clear(why);
            moving.Release(config);
            pursuits.Clear(why);
            rivalAlerts.Clear();
            if (continuous.End())
            {
                GameApi.MaxWantedLevel = maxWanted;
            }
        }

        void TurnOff(string why)
        {
            Stop(why);
            transmitting.Clear();
            clocker.Readout.Clear();
        }

        /// <summary>
        /// Powers the mod on or off, with a notification, and saves it to the INI, which is read again on powering on; off,
        /// there are no speed traps, moving radar, or clocking.
        /// </summary>
        void TogglePower()
        {
            power.Toggle();
            if (!power.On)
            {
                TurnOff("power off");
            }
            try
            {
                IniEdit.Save(iniPath, "Detector", "On", power.On ? "true" : "false");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                GameApi.Notify("~b~Radar Detector~w~: power not saved to the INI.");
            }
            if (power.On)
            {
                ReloadConfig();
            }
            GameApi.Notify(power.On ? "~b~Radar Detector~w~: on." : "~b~Radar Detector~w~: off.");
        }

        /// <summary>Reads the INI again, with HeatRun's settings in a run; settings stay as they are if it can't be opened.</summary>
        void ReloadConfig()
        {
            try
            {
                // ScriptSettings gives defaults, with no exception, for a file it can't open.
                using (new StreamReader(iniPath))
                {
                }
                config = Config.Load(iniPath, HeatLink.Settings);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                GameApi.Notify("~b~Radar Detector~w~: settings not read from the INI.");
                return;
            }
            for (int i = 0; i < marked.Count; i++)
            {
                marked[i].Blip?.Delete();
                marked[i] = (marked[i].Position, config.DebugMarkSpots ? GameApi.CreateBlip(marked[i].Position) : null);
            }
        }

        /// <summary>HeatRun's run started: its police take the place of moving radar and wanted levels.</summary>
        void StandDown()
        {
            moving.Release(config);
            if (continuous.End())
            {
                GameApi.MaxWantedLevel = maxWanted;
            }
        }

        /// <summary>
        /// Speed traps, moving radar, and clocking, in any car: the detector only hears them. Encounters, a trap or moving
        /// radar at 3 segments or more, reset adversarial placement.
        /// </summary>
        void UpdateWorld(int now, float dt, Ped ped, Vehicle car, int wanted)
        {
            bool heat = HeatLink.Active;
            if (heat)
            {
                StandDown();
                wanted = 0;
            }
            if (now >= nextRoad)
            {
                nextRoad = now + RoadMs;
                int flags = car != null ? GameApi.NodeFlags(car.Position) : -1;
                onHighway = flags >= 0 && (flags & GameApi.HighwayFlag) != 0;
            }
            Vector3 travel = car != null && car.Speed > 2f ? car.Velocity : ped.ForwardVector;
            bool encounter = sources.InRange.Any(s => (s.Kind == SourceKind.Trap || s.Kind == SourceKind.Moving)
                && Signal.SegmentsFor(Math.Max(s.FrontDb, s.RearDb)) >= 3);
            traps.Update(now, dt, ped.Position, travel, onHighway, encounter, config);
            if (wanted > 0)
            {
                traps.LetGoCops();
            }
            if (config.DebugSpotsTransmit || config.DebugTrapBlips)
            {
                traps.DrawDebug(ped.Position);
            }
            if (config.DebugLog && traps.Events.Count > 0)
            {
                AppendLog("traps_debug.csv", "time,spot,event,distance,active,desired,adversarial,clocked,car", traps.Events);
                traps.Events.Clear();
            }
            if (!heat)
            {
                moving.Update(now, dt, ped.Position, Math.Max(config.MovingChance, traps.AdversaryChance(config)), NextId, config);
            }
            transmitting.Clear();
            transmitting.UnionWith(traps.Transmitting(now, config));
            transmitting.UnionWith(moving.Transmitting());
            (Source Unit, Vehicle Car, float Speed)? other = null;
            if (car != null && clocker.Update(now, dt, car, wanted > 0, config.Mode == DetectorMode.Arcade, !heat, traps.Units().Concat(moving.Transmitting()),
                transmitting, traps.CopOf, pursuits.IsChased, config, out other))
            {
                if (heat)
                {
                    Vehicle officer = clocker.LastUnit.Vehicle;
                    traps.HandOver(clocker.LastUnit);
                    transmitting.Remove(clocker.LastUnit);
                    HeatLink.Clocked(clocker.LastKmh, officer?.Handle ?? 0);
                }
                else
                {
                    continuous.Clocked();
                }
                clockedAt = now;
                LogEvent("clocked the player");
            }
            if (other is (Source unit, Vehicle speeder, float speed))
            {
                Vehicle police = unit.Vehicle;
                Ped cop = traps.HandOver(unit);
                if (unit == moving.Unit)
                {
                    moving.HandOver(config);
                }
                transmitting.Remove(unit);
                pursuits.Start(police, cop, speeder, speed);
            }
            pursuits.Update(dt, ped.Position, wanted > 0);
            rivalAlerts.Update(now, car, transmitting, config);
            LogWanted(now, car, wanted);
            if (!heat)
            {
                KeepDriving(now, dt, ped, car, wanted);
                DrawHalfStar(now);
            }
        }

        /// <summary>Continuous driving: half a star while the wanted level is one that will be dropped.</summary>
        void DrawHalfStar(int now)
        {
            if (!config.HalfStar || config.DropWantedAfter <= 0f)
            {
                return;
            }
            // Loads before it's needed, also in a car with no detector.
            display.Probe(now);
            if (!continuous.Holding || GameApi.IsHudHidden() || display.DrawHalfStar(now, GameApi.PoliceSearching(), config) || !display.StarMissing || starReported)
            {
                return;
            }
            starReported = true;
            GameApi.Notify("~b~Radar Detector~w~: half star needs radardetector.ytd from this version.");
        }

        /// <summary>Continuous driving: a wanted level of 1 from being clocked stays at 1, then is dropped.</summary>
        void KeepDriving(int now, float dt, Ped ped, Vehicle car, int wanted)
        {
            int highest = GameApi.MaxWantedLevel;
            bool raised = continuous.Raised(highest);
            if (raised)
            {
                maxWanted = highest;
                GameApi.MaxWantedLevel = 1;
                if (now - raisedAt > RaisedLogMs)
                {
                    LogEvent(string.Format(CultureInfo.InvariantCulture, "highest wanted level raised to {0} by something else, set to 1 again", highest));
                }
                raisedAt = now;
            }
            bool atWheel = car != null && car.Driver == ped;
            int hitPed = GameApi.SinceHitPed();
            string crime = !atWheel ? "not at the wheel" : GameApi.IsShooting(ped) ? "shooting" : hitPed >= 0 && hitPed < HitPedMs ? "hit someone on foot" : null;
            switch (continuous.Update(dt, wanted, raised, atWheel ? car.Speed : 0f, crime != null, config.DropWantedAfter, config.DropWantedSpeed / 3.6f))
            {
                case WantedAction.Hold:
                    maxWanted = GameApi.MaxWantedLevel;
                    GameApi.MaxWantedLevel = 1;
                    LogEvent(string.Format(CultureInfo.InvariantCulture, "wanted level held at 1, highest was {0}, is {1}", maxWanted, GameApi.MaxWantedLevel));
                    break;
                case WantedAction.PutBack:
                    GameApi.SetWantedLevel(1);
                    LogEvent(string.Format(CultureInfo.InvariantCulture, "wanted level put back to 1 from {0}, is {1}", wanted, GameApi.WantedLevel()));
                    break;
                case WantedAction.Release:
                    LogEvent(string.Format(CultureInfo.InvariantCulture, "wanted level released at {0}: {1}, highest {2}", wanted, crime ?? "level changed", GameApi.MaxWantedLevel));
                    GameApi.MaxWantedLevel = maxWanted;
                    break;
                case WantedAction.Drop:
                    GameApi.MaxWantedLevel = maxWanted;
                    GameApi.ClearWantedLevel();
                    LogEvent("wanted level dropped");
                    break;
            }
        }

        /// <summary>Debug: changes of the wanted level.</summary>
        void LogWanted(int now, Vehicle car, int wanted)
        {
            if (!config.DebugLog)
            {
                return;
            }
            if (wanted != loggedWanted)
            {
                LogEvent(string.Format(CultureInfo.InvariantCulture,
                    "wanted level {0} to {1}: highest {2}, clocked {3:0.0} s ago, hit a vehicle {4:0.0} s ago, hit someone on foot {5:0.0} s ago, {6:0} km/h, {7}",
                    loggedWanted, wanted, GameApi.MaxWantedLevel, clockedAt < 0 ? -1.0 : (now - clockedAt) / 1000.0, GameApi.SinceHitVehicle() / 1000.0, GameApi.SinceHitPed() / 1000.0,
                    car != null ? car.Speed * 3.6f : 0f, GameApi.PoliceSearching() ? "police searching" : "police see the player"));
                loggedWanted = wanted;
            }
        }

        /// <summary>Debug: clocking, chases, the wanted level, and continuous driving, in events_debug.csv.</summary>
        void LogEvent(string what)
        {
            if (!config.DebugLog)
            {
                return;
            }
            AppendLog("events_debug.csv", "time,event", new[] { string.Format(CultureInfo.InvariantCulture, "{0:0.00},\"{1}\"", Game.GameTime / 1000.0, what) });
        }

        /// <summary>Debug: adds lines to a CSV; fresh starts it over. False when they weren't written.</summary>
        bool AppendLog(string name, string header, IEnumerable<string> lines, bool fresh = false)
        {
            string path = Path.Combine(logDir, name), text = string.Join("\n", lines) + "\n";
            return TryLog(name, () =>
            {
                if (fresh || !File.Exists(path))
                {
                    File.WriteAllText(path, header + "\n" + text);
                }
                else
                {
                    File.AppendAllText(path, text);
                }
            });
        }

        /// <summary>Debug: a CSV that stays open, with the header if it's new.</summary>
        StreamWriter OpenLog(string name, string header)
        {
            string path = Path.Combine(logDir, name);
            bool fresh = !File.Exists(path);
            var log = new StreamWriter(path, true) { AutoFlush = true, NewLine = "\n" };
            if (fresh)
            {
                log.WriteLine(header);
            }
            return log;
        }

        /// <summary>Debug: false when the file can't be written, such as while another program has it locked; those lines are lost.</summary>
        bool TryLog(string name, Action write)
        {
            try
            {
                write();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (unwritten.Add(name))
                {
                    GameApi.Notify("~b~Radar Detector~w~: " + name + " not written.");
                }
                return false;
            }
        }

        /// <summary>Debug: adds a spot where the car is, as the police car would park, to the spot file, with a blip.</summary>
        void MarkSpot()
        {
            Ped ped = Game.Player.Character;
            Entity at = (Entity)ped.CurrentVehicle ?? ped;
            Vector3 pos = at.Position;
            GameApi.ClosestRoad(pos, out int lanesForward, out int lanesBack, out float median);
            string line = string.Format(CultureInfo.InvariantCulture, "{0:0.00}, {1:0.00}, {2:0.00}, {3:0.0}  # {4}, flags 0x{5:X}, lanes {6}/{7}, median {8:0.0}",
                pos.X, pos.Y, pos.Z, at.Heading, GameApi.StreetName(pos), GameApi.NodeFlags(pos), lanesForward, lanesBack, median);
            File.AppendAllText(spotsPath, line + "\n");
            marked.Add((pos, GameApi.CreateBlip(pos)));
            GameApi.Notify("~b~Radar Detector~w~: spot marked.");
        }

        /// <summary>Debug: removes the spot nearest the player within UnmarkRange from the spot file, and its blip.</summary>
        void UnmarkSpot()
        {
            Vector3 pos = Game.Player.Character.Position;
            if (!File.Exists(spotsPath))
            {
                return;
            }
            List<string> lines = File.ReadAllLines(spotsPath).ToList();
            int nearest = -1;
            float best = UnmarkRange;
            Vector3 removed = Vector3.Zero;
            for (int i = 0; i < lines.Count; i++)
            {
                if (SpotFile.TryParse(lines[i], out Spot spot) && spot.Position.DistanceTo(pos) < best)
                {
                    best = spot.Position.DistanceTo(pos);
                    nearest = i;
                    removed = spot.Position;
                }
            }
            if (nearest < 0)
            {
                GameApi.Notify(string.Format(CultureInfo.InvariantCulture, "~b~Radar Detector~w~: no spot within {0:0} m.", UnmarkRange));
                return;
            }
            lines.RemoveAt(nearest);
            File.WriteAllText(spotsPath, lines.Count == 0 ? "" : string.Join("\n", lines) + "\n");
            traps.Unmark(removed);
            int blip = marked.FindIndex(m => m.Position.DistanceTo(removed) < Traps.SameSpot);
            if (blip >= 0)
            {
                marked[blip].Blip?.Delete();
                marked.RemoveAt(blip);
            }
            GameApi.Notify("~b~Radar Detector~w~: spot removed.");
        }

        /// <summary>
        /// One alert sound at a time, for the source that sounds: K or Ka beeps repeating, timed by the mixer, or the
        /// Laser loop. The bogey lock tone plays over them when a bogey joins. In All Bogeys, there are no K or Ka beeps;
        /// a new bogey gets a single beep, the lock tone sounds when police spot the player again, and the strongest
        /// Laser source sounds, whichever bogey leads the display, fading to silence. In a chase of HeatRun's, it's the same,
        /// aside from speed traps, which beep.
        /// </summary>
        void Sound(bool sweeping, bool allBogeys, bool heatChase, bool spotted, float dt)
        {
            IReadOnlyList<Bogey> bogeys = sweeping ? (IReadOnlyList<Bogey>)Array.Empty<Bogey>() : sources.Bogeys;
            bool start = beeper.Update(dt, bogeys, config.FrontPriorityDb, priority, out int sound);
            bool muted = beeper.Muted || (config.Mode == DetectorMode.Realistic && wantedTime > WantedMuteDelay);
            float volume = config.Volume * (muted ? config.MutedVolume : 1f);
            allBogeys |= heatChase && (sound < 0 || bogeys[sound].Band != Band.Ka);
            if ((allBogeys || heatChase ? spotted : beeper.Locked) && volume > 0f)
            {
                audio.Play(audio.Load("lock"), false, volume);
                LogSound("lock", -1, volume);
            }
            if (allBogeys && beeper.NewBogey && volume > 0f)
            {
                audio.Play(audio.Load("k"), false, volume);
                LogSound("k", -1, volume);
            }
            int laser = allBogeys ? StrongestLaser(bogeys) : sound;
            if (laser >= 0 && bogeys[laser].Band == Band.Laser)
            {
                StopAlert();
                int id = bogeys[laser].Id;
                if (id != laserId)
                {
                    laserId = id;
                    laserTime = 0f;
                    laserHeardBefore = !lasersHeard.Add(id);
                }
                laserTime += dt;
                float quiet = allBogeys ? 0f : config.LaserQuietVolume;
                float laserVolume = volume * AlertBeeper.LaserVolume(laserTime, config.LaserQuietAfter, config.LaserVolume, quiet, laserHeardBefore);
                if (laserVoice == null)
                {
                    laserVoice = audio.Play(audio.Load("laser"), true, 0f);
                    LogSound("laser", id, laserVolume);
                }
                audio.SetVolume(laserVoice, laserVolume);
                return;
            }
            StopLaser();
            if (sound < 0 || allBogeys)
            {
                StopAlert();
                return;
            }
            bool ka = bogeys[sound].Band == Band.Ka;
            string clip = ka ? "ka" : "k";
            float interval = Signal.BeepInterval(DisplayState.Strength(bogeys[sound]), ka ? kaLength : kLength);
            if (start || alertVoice == null || clip != alertClip)
            {
                StopAlert();
                alertVoice = audio.PlayRepeating(audio.Load(clip), interval, volume);
                alertClip = clip;
                LogSound(clip, bogeys[sound].Id, volume);
            }
            else
            {
                audio.SetInterval(alertVoice, interval);
                audio.SetVolume(alertVoice, volume);
            }
        }

        /// <summary>Index in bogeys of the strongest Laser source in range; -1 for none.</summary>
        static int StrongestLaser(IReadOnlyList<Bogey> bogeys)
        {
            int best = -1;
            for (int i = 0; i < bogeys.Count; i++)
            {
                if (bogeys[i].Band == Band.Laser && bogeys[i].Margin >= 0f && (best < 0 || bogeys[i].Margin > bogeys[best].Margin))
                {
                    best = i;
                }
            }
            return best;
        }

        void StopAlert()
        {
            audio.Stop(alertVoice, 0.005f);
            alertVoice = null;
            alertClip = null;
        }

        void StopLaser()
        {
            audio.Stop(laserVoice, 0.005f);
            laserVoice = null;
            laserTime = 0f;
            laserId = -1;
        }

        /// <summary>Debug: each sound started, with the source and the display's priority.</summary>
        void LogSound(string clip, int source, float volume)
        {
            if (!config.DebugLog)
            {
                return;
            }
            string line = string.Format(CultureInfo.InvariantCulture, "{0:0.000},{1},{2},{3},{4:0.00}", Game.GameTime / 1000.0, clip, source, priority, volume);
            TryLog("sounds_debug.csv", () =>
            {
                soundLog = soundLog ?? OpenLog("sounds_debug.csv", "time,sound,source,priority,volume");
                soundLog.WriteLine(line);
            });
        }

        /// <summary>Every car in a run of HeatRun. Otherwise, own cars always; a rival's if the rival had one; others by their class's chance.</summary>
        bool HasDetector(Vehicle car)
        {
            int model = car.Model.Hash;
            if (!entered.TryGetValue(car.Handle, out (int Model, bool Own, string Plate, bool? Rival) known) || known.Model != model)
            {
                known = (model, GameApi.IsPersonalVehicle(car), GameApi.Plate(car), RivalAlerts.DetectorIn(car));
                entered[car.Handle] = known;
            }
            return inRun || config.DebugAlwaysDetector || (config.OwnCars && known.Own)
                || (known.Rival ?? DetectorChoice.Has(model, known.Plate, config.ChanceFor(GameApi.VehicleClass(car))));
        }

        /// <summary>Drops cars that no longer exist.</summary>
        void Prune(int now)
        {
            if (now < nextPrune)
            {
                return;
            }
            nextPrune = now + PruneMs;
            foreach (int handle in entered.Keys.Where(h => !Function.Call<bool>(Hash.DOES_ENTITY_EXIST, h)).ToList())
            {
                entered.Remove(handle);
            }
        }

        void SetPoliceShown(bool shown)
        {
            if (policeShown == shown || (policeShown == null && shown))
            {
                return;
            }
            GameApi.SetPoliceOnMinimap(shown);
            policeShown = shown;
        }

        void ReportAudio()
        {
            if (audio.Messages.Count > audioMessages)
            {
                GameApi.Notify("~b~Radar Detector~w~: sound files~n~" + string.Join("~n~", audio.Messages.GetRange(audioMessages, audio.Messages.Count - audioMessages)));
                audioMessages = audio.Messages.Count;
            }
        }

        /// <summary>Debug: which checks blocked, roof, hood, and high rays, and heightmap, as letters, or - for none.</summary>
        static string Hits(Sight sight)
        {
            string hits = (sight.RoofHit ? "R" : "") + (sight.HoodHit ? "H" : "") + (sight.HighHit ? "T" : "") + (sight.HeightBlocked ? "M" : "");
            return hits.Length == 0 ? "-" : hits;
        }

        /// <summary>Debug: each source in range, as the overlay shows it, with game time, s.</summary>
        void WriteLog()
        {
            TryLog("debug.csv", () =>
            {
                debugLog = debugLog ?? OpenLog("debug.csv", "time,id,kind,band,distance,angle,arrow,front_db,rear_db,block,hits,priority");
                foreach (Source s in sources.InRange)
                {
                    debugLog.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1},{2},{3},{4:0.0},{5:0.0},{6},{7:0.0},{8:0.0},{9:0.00},{10},{11}",
                        Game.GameTime / 1000.0, s.Id, s.Kind, s.Band, s.Distance, s.Angle, s.Arrow, s.FrontDb, s.RearDb, s.Sight.Block, Hits(s.Sight), s.Id == priority ? 1 : 0));
                }
            });
        }

        /// <summary>Debug: each source in range; * marks the priority.</summary>
        void DrawOverlay(DisplayFrame frame)
        {
            var text = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "count {0}, strength {1}, band {2}", frame.Count, frame.Strength, frame.Band?.ToString() ?? "-"),
            };
            foreach (Source s in sources.InRange.OrderBy(s => s.Distance).Take(12))
            {
                text.Add(string.Format(CultureInfo.InvariantCulture, "{0}{1} {2} {3}: {4:0} m, {5:0} deg {6}, front {7:0.0}, rear {8:0.0} dB, block {9:0.00} {10}",
                    s.Id == priority ? "* " : "", s.Kind, s.Id, s.Band, s.Distance, s.Angle, s.Arrow, s.FrontDb, s.RearDb, s.Sight.Block, Hits(s.Sight)));
            }
            while (overlay.Count < text.Count)
            {
                overlay.Add(new TextElement("", PointF.Empty, 0.3f, Color.White, GTA.UI.Font.ChaletLondon) { Shadow = true, Outline = true });
            }
            for (int i = 0; i < text.Count; i++)
            {
                overlay[i].Caption = text[i];
                overlay[i].Position = new PointF(20f, 200f + i * 18f);
                overlay[i].Draw();
            }
        }
    }
}
