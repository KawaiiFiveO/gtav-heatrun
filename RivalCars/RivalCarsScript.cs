using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;
using RivalCars.Heat;

namespace RivalCars
{
    /// <summary>
    /// Runs the rivals, and the test features. Reads RivalCars.ini, and from scripts/RivalCars/, roads.csv and shortcuts.csv,
    /// the recorded lines; roadmap.csv, the freeways; names.txt, rivals' names; and profiles/, driving styles.
    /// Writes the player's own profile there, and its code to player_code.txt. HeatRun is in Heat/, with its settings in
    /// HeatRun.ini.
    /// </summary>
    /// <remarks>
    /// Keys, with TestKeys:
    ///   Ctrl+F5     adds a rival, in sight or not; behind the player when slower than the rival or parked, otherwise ahead
    ///   Ctrl+Shift+F5  removes every rival
    ///   F5          ride test: starts or stops; the player rides in a rival with each profile, then 2 long runs of the fast one
    ///   Shift+F5    ride test: skips to the next run
    ///   F12         parks a police car ahead of the nearest rival, which chases it once it passes, by the game's chase
    ///   Shift+F12   the same, with RoadDriver driving the police car
    ///   Ctrl+F12    shows or hides rivals' paths; while recording laps, shows the first lap in the player's direction, all of
    ///               them, or none
    ///   F11         records laps with no traffic, or stops
    ///   Ctrl+F11    records laps with traffic, or stops
    ///   Shift+F11   while recording, puts the car back before the last mistake; again, further back
    ///   Ctrl+Shift+F11  measures cars from where the player is parked, facing along a long empty road, or stops
    /// </remarks>
    // Disposes its logs in OnAborted, when ScriptHookVDotNet stops the script.
#pragma warning disable CA1001
    public class RivalCarsScript : Script
#pragma warning restore CA1001
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const int LogMs = 200, TimingMs = 10000;

        readonly Fleet fleet;
        readonly DebugLog log;
        readonly Spawner spawner;
        readonly PlayerProfile profile;
        readonly DebugView view = new DebugView();
        readonly AdvantageMeter advantage = new AdvantageMeter();
        readonly RideTest ride;
        readonly ChaseTest chase;
        readonly LapRecorder laps;
        readonly CarMeter meter;
        readonly HeatRunner heat;
        readonly Autopilot autopilot;
        readonly List<string> text = new List<string>();
        readonly string iniPath;
        readonly Stopwatch watch = new Stopwatch();
        readonly FrameWatch frameWatch = new FrameWatch();
        int now, nextLog, nextTiming, wanted, wantedSince, frames;
        double slowest, total;
        bool started, on, linesShown;

        public RivalCarsScript()
        {
            string dir = Path.Combine(BaseDirectory, "RivalCars");
            iniPath = Path.Combine(BaseDirectory, "RivalCars.ini");
            Directory.CreateDirectory(dir);
            log = new DebugLog(dir);
            fleet = new Fleet(dir, iniPath, log.Event);
            log.On = fleet.Config.Log;
            on = fleet.Config.On;
            Warmup.Start();
            spawner = new Spawner(fleet, log.Event);
            profile = new PlayerProfile(dir, iniPath, log);
            ride = new RideTest(fleet, log);
            chase = new ChaseTest(fleet, log.Event);
            laps = new LapRecorder(dir, log.Event);
            meter = new CarMeter(dir, log.Event);
            heat = new HeatRunner(Path.Combine(BaseDirectory, "HeatRun.ini"), dir, fleet, spawner, ReadSettings);
            autopilot = new Autopilot(fleet, log);
            heat.Starting = StopAutopilot;
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
        }

        bool Testing => ride.On || laps.On || meter.On;

        /// <summary>The rivals, and the autopilot while it's on.</summary>
        IEnumerable<Rival> Driven => autopilot.On ? fleet.Rivals.Append(autopilot.Driver) : fleet.Rivals;

        void OnAborted(object sender, EventArgs e)
        {
            heat.Dispose();
            ride.Abort();
            autopilot.Stop("script stop");
            laps.Stop("script stop");
            meter.Stop("script stop");
            chase.EndChase("script stop", true);
            spawner.Cancel();
            RemoveAll("script stop");
            fleet.Radar.Clear();
            profile.Save();
            log.Event("stop");
            log.Dispose();
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (started && fleet.Config.Power != Keys.None && e.KeyData == fleet.Config.Power)
            {
                TogglePower();
                return;
            }
            if (started && fleet.Config.Autopilot != Keys.None && e.KeyData == fleet.Config.Autopilot)
            {
                ToggleAutopilot();
                return;
            }
            if (started && !Testing && heat.KeyDown(e.KeyData))
            {
                return;
            }
            if (!started || !fleet.Config.TestKeys)
            {
                return;
            }
            switch (e.KeyData)
            {
                case Keys.F11:
                case Keys.F11 | Keys.Control:
                    ToggleLaps(e.Control);
                    break;
                case Keys.F11 | Keys.Shift:
                    if (laps.On && !laps.Rewind(now))
                    {
                        Notify("nothing to go back to yet.");
                    }
                    break;
                case Keys.F11 | Keys.Control | Keys.Shift:
                    ToggleMeter();
                    break;
                case Keys.F5 when ride.On:
                    ride.Stop("stopped by player");
                    break;
                case Keys.F5:
                    if (ReadyToTest())
                    {
                        ride.Start();
                    }
                    break;
                case Keys.F5 | Keys.Shift:
                    ride.Skip();
                    break;
                case Keys.F5 | Keys.Control:
                    if (Testing)
                    {
                        Notify("end the other test first.");
                    }
                    else if (!spawner.Busy)
                    {
                        ReadSettings();
                        spawner.Force(now, Game.Player.Character);
                    }
                    break;
                case Keys.F5 | Keys.Control | Keys.Shift:
                    if (!ride.On)
                    {
                        RemoveAll("ended by player");
                    }
                    break;
                case Keys.F12:
                    chase.Start(false);
                    break;
                case Keys.F12 | Keys.Shift:
                    chase.Start(true);
                    break;
                case Keys.F12 | Keys.Control when laps.On:
                    Notify(laps.Guide.NextMode());
                    break;
                case Keys.F12 | Keys.Control:
                    linesShown = !linesShown;
                    break;
            }
        }

        void OnTick(object sender, EventArgs e)
        {
            try
            {
                Run();
            }
            catch
            {
                // The script can stop here, with a run's changes to the game still on.
                heat.Stop("script error");
                throw;
            }
        }

        void Run()
        {
            now = Game.GameTime;
            string slow = frameWatch.Begin();
            if (slow != null)
            {
                log.Event(slow);
            }
            float dt = Game.LastFrameTime;
            if (!started)
            {
                if (!fleet.RoadsRead || Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT))
                {
                    return;
                }
                started = true;
                ReadSettings();
                using (TextWriter csv = log.Cars())
                {
                    fleet.ListCars(csv);
                }
                fleet.UseRoads();
            }
            Ped player = Game.Player.Character;
            watch.Restart();
            fleet.Update(now, dt);
            if (!autopilot.Update(now, player, dt))
            {
                Notify("autopilot off.");
            }
            LogTiming(watch.Elapsed.TotalMilliseconds);
            frameWatch.Mark("driving");
            LogWanted();
            heat.Update(now, dt);
            frameWatch.Mark("HeatRun");
            laps.Update(now, dt);
            meter.Update(now, dt);
            ride.Update(now, player, dt);
            if (!ride.On)
            {
                RemoveEnded(player);
            }
            if ((on && !Testing && !heat.Racing) || spawner.Busy)
            {
                spawner.SameWayOnly = heat.On;
                spawner.Challenges = !autopilot.On;
                spawner.Update(now, dt, player, ReadSettings);
            }
            frameWatch.Mark("spawning and removal");
            chase.Update(now, player, dt);
            if (!Testing && !autopilot.On)
            {
                profile.Update(now, player, fleet);
            }
            frameWatch.Mark("learning");
            if (now >= nextLog)
            {
                nextLog = now + LogMs;
                Entity from = (Entity)player.CurrentVehicle ?? player;
                foreach (Rival rival in Driven)
                {
                    log.Drive(rival, rival == autopilot.Driver ? Autopilot.Name : ride.On ? ride.Name : "", from, chase.Columns(rival));
                }
            }
            frameWatch.Mark("logging");
            Draw(player);
            heat.EndFrame();
            frameWatch.Mark("drawing");
        }

        /// <summary>Read again before each rival and on turning on, so changes don't need a reload.</summary>
        void ReadSettings()
        {
            fleet.LoadSettings();
            log.On = fleet.Config.Log;
            linesShown = fleet.Config.Lines;
            profile.Configure(fleet.Config);
        }

        // Rivals

        /// <summary>Turns rivals on or off, with a notification, and saves it to the INI, which is read again on turning on.</summary>
        void TogglePower()
        {
            on = !on;
            if (!on)
            {
                spawner.Cancel();
                if (!ride.On)
                {
                    RemoveAll("turned off");
                }
            }
            try
            {
                IniEdit.Save(iniPath, "Rivals", "On", on ? "true" : "false");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Notify("On not saved to the INI.");
            }
            if (on)
            {
                ReadSettings();
            }
            Notify(on ? "on." : "off.");
        }

        /// <summary>Starts or stops driving the player's car, with no challenges meanwhile.</summary>
        void ToggleAutopilot()
        {
            if (autopilot.On)
            {
                autopilot.Stop("by player");
                Notify("autopilot off.");
                return;
            }
            if (heat.On)
            {
                fleet.Say("No autopilot in a run");
                return;
            }
            if (Testing)
            {
                Notify("end the other test first.");
                return;
            }
            ReadSettings();
            if (!autopilot.Start(Game.Player.Character))
            {
                Notify("start in a car on a freeway.");
                return;
            }
            fleet.Rivals.ForEach(r => r.Challenger?.Cancel());
            Notify("autopilot on.");
        }

        /// <summary>As a run starts.</summary>
        void StopAutopilot()
        {
            if (autopilot.On)
            {
                autopilot.Stop("run started");
                Notify("autopilot off.");
            }
        }

        void RemoveEnded(Ped player)
        {
            foreach (Rival rival in fleet.Rivals.ToList())
            {
                if (rival.Wreck != null)
                {
                    Remove(rival, rival.Wreck, false);
                }
                else if (rival.RaceRoads == null && rival.Car.Position.DistanceTo(player.Position) > fleet.Config.Range)
                {
                    Remove(rival, "out of range", !PlayerView.Sees(rival.Car.Position));
                }
            }
        }

        void Remove(Rival rival, string why, bool delete)
        {
            log.Run(rival, ride.On ? ride.Name : "", rival.Time, why, ",,");
            fleet.Remove(rival, delete);
        }

        void RemoveAll(string why)
        {
            foreach (Rival rival in fleet.Rivals.ToList())
            {
                Remove(rival, why, !rival.Car.Exists() || !PlayerView.Sees(rival.Car.Position));
            }
        }

        // Logs

        /// <summary>Logs the time rivals take in a frame, TimingMs apart.</summary>
        void LogTiming(double ms)
        {
            if (fleet.Rivals.Count == 0)
            {
                return;
            }
            frames++;
            total += ms;
            slowest = Math.Max(slowest, ms);
            if (now >= nextTiming)
            {
                nextTiming = now + TimingMs;
                log.Event(I($"timing: {fleet.Rivals.Count} rivals, {total / frames:0.00} ms a frame, slowest {slowest:0.00} ms, {frames} frames"));
                frames = 0;
                total = slowest = 0.0;
            }
        }

        void LogWanted()
        {
            int level = GameApi.WantedLevel();
            if (level != wanted)
            {
                log.Event(I($"wanted level {wanted} to {level} after {(now - wantedSince) / 1000f:0.0} s"));
                wanted = level;
                wantedSince = now;
            }
        }

        // Tests

        bool ReadyToTest()
        {
            if (!Testing && !autopilot.On && !spawner.Busy && fleet.Rivals.Count == 0)
            {
                return true;
            }
            Notify("end the other test first; Ctrl+Shift+F5 removes rivals.");
            return false;
        }

        void ToggleLaps(bool traffic)
        {
            if (laps.On)
            {
                int done = laps.Laps;
                laps.Stop("by player");
                Notify(I($"recording ended, {done} full laps."));
            }
            else if (ReadyToTest())
            {
                Notify(laps.Start(traffic) ? "recording laps. Shift+F11 rewinds." : "start in a car.");
            }
        }

        void ToggleMeter()
        {
            if (meter.On)
            {
                meter.Stop("by player");
            }
            else if (ReadyToTest() && !meter.Start(fleet.AddOns))
            {
                Notify("start in a car.");
            }
        }

        // Screen

        void Draw(Ped player)
        {
            text.Clear();
            if (laps.On)
            {
                text.Add(I($"Recording lap {laps.Laps + 1}: {laps.State}"));
            }
            else if (meter.On)
            {
                text.Add("Measuring: " + meter.State);
            }
            else if (ride.On)
            {
                text.Add(ride.State);
            }
            if (fleet.Config.Overlay)
            {
                text.Add(profile.State);
                foreach (Rival rival in Driven)
                {
                    DebugView.Describe(rival, player, text);
                }
                if (chase.State != null)
                {
                    text.Add(chase.State);
                }
            }
            view.Draw(text);
            if (!autopilot.On)
            {
                advantage.Update(now, player, fleet);
            }
            if (!GameApi.IsHudHidden())
            {
                if (!autopilot.On)
                {
                    if (heat.ShowsHud)
                    {
                        heat.DrawRivals(advantage);
                    }
                    else
                    {
                        advantage.Draw(fleet.Config);
                    }
                }
                Action<Rival, float, float, float, float> name = heat.ShowsHud ? heat.DrawName : (Action<Rival, float, float, float, float>)DrawName;
                foreach (Rival rival in fleet.Rivals)
                {
                    rival.Tag.Draw(rival, now, Game.LastFrameTime, player.Position, fleet.Config.NameTags, name);
                }
            }
            if (linesShown)
            {
                foreach (Rival rival in Driven)
                {
                    DebugView.DrawLines(rival);
                }
            }
        }

        static void DrawName(Rival rival, float x, float y, float size, float shown)
        {
            if (rival.Name.Length > 0)
            {
                PlayerView.DrawTextOver(rival.Name, x, y, size, shown);
            }
        }

        static void Notify(string message) => GameApi.Notify("~b~Rival Cars~w~: " + message);

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
