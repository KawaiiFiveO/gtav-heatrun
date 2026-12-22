using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// HeatRun: a run, from the Start key to the next, with Heat, points, and its own police in place of the game's. Reads
    /// HeatRun.ini at load and at each start, and saves the best score there; stations.csv is in scripts/RivalCars/.
    /// </summary>
    sealed class HeatRunner : IDisposable
    {
        const float ToKmh = 3.6f;
        const int LogMs = 500;
        /// <summary>No new police after a reset for this long, ms.</summary>
        const int QuietMs = 8000;
        const int RoadMs = 500, HighwayFlag = 64;

        readonly string iniPath;
        readonly HeatLog log;
        readonly CopFleet police;
        readonly StationList stations;
        readonly PursuitState pursuit = new PursuitState();
        readonly BustMeter bust = new BustMeter();
        readonly RoofTimer roof = new RoofTimer();
        readonly PlayerGuard guard = new PlayerGuard();
        readonly ResetScene scene;
        readonly DriveByWatch driveBy;
        HeatConfig config;
        HeatMeter heat;
        RunScore score;
        RunCar car;
        int now, nextLog, nextRoad;
        bool onHighway;

        /// <summary>dir is scripts/RivalCars/.</summary>
        public HeatRunner(string iniPath, string dir, Fleet fleet)
        {
            this.iniPath = iniPath;
            log = new HeatLog(dir);
            police = new CopFleet(fleet, log.Event);
            stations = StationList.Load(Path.Combine(dir, "stations.csv"));
            scene = new ResetScene(OnHidden);
            driveBy = new DriveByWatch(log.Event);
            config = HeatConfig.Load(iniPath);
        }

        /// <summary>A run is on.</summary>
        public bool On => car != null;

        /// <summary>True when the key is HeatRun's.</summary>
        public bool KeyDown(Keys key)
        {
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
            if (On)
            {
                Guard("update", () => Drive(dt));
            }
        }

        /// <summary>Ends a run with nothing banked, and sets the game back to normal, as at a script stop or an error.</summary>
        public void Stop(string why)
        {
            if (On)
            {
                log.Event("run ended by " + why);
                Close();
            }
        }

        public void Dispose()
        {
            Stop("script stop");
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
                Notify("Run ended by an error; see heat_events.log");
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
                if (pursuit.State == Pursuit.Patrol)
                {
                    End();
                }
                else
                {
                    Notify("Escape first");
                }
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
            int takedowns = police.Update(now, dt, player, pursuit.State, config, heat.Level);
            for (int i = 0; i < takedowns; i++)
            {
                pursuit.Takedown();
                Gain("Takedown!", score.Takedown(now, heat.Level), heat.Takedown());
            }
            Entity target = (Entity)player.CurrentVehicle ?? player;
            TakeClocks();
            UpdatePursuit(dt, player, target);
            bool busted = bust.Update(dt, target.Speed * ToKmh, pursuit.State == Pursuit.Chase ? police.Nearest(target.Position) : float.MaxValue, config);
            Write(target);
            if (busted)
            {
                Reset(player, true);
            }
            else if (car.IsWrecked || guard.Life.IsOut || player.IsDead)
            {
                Reset(player, false);
            }
            else if (!GameApi.IsHudHidden())
            {
                HeatHud.DrawHealth(config, police.Active, target.Position);
                HeatHud.Draw(config, now, heat, score, car.Health, player.IsInVehicle() ? 1f : guard.Life.Left, pursuit, police.Active.Count(), bust.Level);
                if (config.Overlay)
                {
                    HeatHud.DrawPolice(police.All, target.Position);
                }
            }
        }

        /// <summary>Banks points outside a chase only, as ending the run does.</summary>
        void Interrupt(string why)
        {
            log.Event("interrupted by " + why);
            if (pursuit.State != Pursuit.Patrol)
            {
                score.Lose();
            }
            End();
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
                Notify("No run during a " + busy);
                return;
            }
            config = HeatConfig.Load(iniPath);
            log.On = config.Log;
            heat = new HeatMeter(config);
            score = new RunScore(config);
            pursuit.End();
            bust.Clear();
            car = new RunCar(vehicle, config.PlayerDamage, config.CosmeticDamage, config.MostDent);
            guard.Start(player);
            PoliceOff.Start();
            HeatLink.Active = true;
            log.Event("run started in " + vehicle.DisplayName);
            Notify("Run started");
        }

        void End()
        {
            score.Bank();
            bool best = score.Banked > config.Best;
            if (best)
            {
                config.Best = score.Best;
                try
                {
                    IniEdit.Save(iniPath, "Score", "Best", score.Best.ToString(CultureInfo.InvariantCulture));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Notify("Best score not saved to the INI");
                }
            }
            log.Event(I($"run ended: Heat {heat.Level}, banked {score.Banked}, best {score.Best}"));
            Notify(I($"Run ended, {score.Banked:N0} banked{(best ? ", new best" : "")}"));
            Close();
        }

        void Close()
        {
            RunCar own = car;
            // Not on anymore, whatever fails below.
            car = null;
            Cleanup.Run(e => log.Error("cleanup", e),
                PoliceOff.End,
                () => HeatLink.Active = false,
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
                police.Adopt(now, officer, config, heat.Level);
                if (kmh >= config.TrapSpeed)
                {
                    Gain(I($"Speed trap, {kmh} km/h"), score.Trap(kmh, heat.Level), heat.Trap(kmh));
                }
            }
        }

        /// <summary>At Heat 0, police go after the player only for an offense they see.</summary>
        bool IsPursued(Ped player, Entity target)
        {
            if (!police.PlayerSeen || heat.Level > 0 || pursuit.State != Pursuit.Patrol)
            {
                return police.PlayerSeen;
            }
            if (now >= nextRoad)
            {
                nextRoad = now + RoadMs;
                int flags = GameApi.NodeFlags(target.Position);
                onHighway = flags >= 0 && (flags & HighwayFlag) != 0;
            }
            string offense = Offense.Of(target.Speed * ToKmh, onHighway, GameApi.IsShooting(player), GameApi.SinceHitPed(), GameApi.SinceHitVehicle(), config);
            if (offense != null)
            {
                Offend(offense);
            }
            return offense != null;
        }

        void Offend(string offense)
        {
            if (heat.Offend())
            {
                log.Event("first offense: " + offense);
                Notify(I($"Heat {heat.Level}"));
            }
        }

        void UpdatePursuit(float dt, Ped player, Entity target)
        {
            PursuitChange change = pursuit.Update(dt, IsPursued(player, target), config.LostAfter, config.Cooldown[heat.Level]);
            if (pursuit.State == Pursuit.Chase && heat.Chase(dt))
            {
                log.Event(I($"Heat {heat.Level} by time in the chase"));
                Notify(I($"Heat {heat.Level}"));
            }
            if (change == PursuitChange.None)
            {
                return;
            }
            log.Event(I($"pursuit: {change}, Heat {heat.Level}, {pursuit.ChaseTime:0} s"));
            if (change == PursuitChange.Escaped)
            {
                Gain("Escaped", score.Escape(pursuit.ChaseTime, heat.Level), heat.Escape(pursuit.Takedowns));
            }
        }

        void Gain(string what, int points, bool levelUp)
        {
            log.Event(I($"{what} +{points}, Heat {heat.Level}, meter {heat.Meter:0}"));
            Notify(I($"{what} +{points:N0}"));
            if (levelUp)
            {
                Notify(I($"Heat {heat.Level}"));
            }
        }

        // Busted and wasted

        void Reset(Ped player, bool busted)
        {
            int lost = score.Lose();
            Vector3 at = player.Position;
            Vector3 place = stations.Nearest(at) ?? (GameApi.TrafficHeading(at, out _, out Vector3 node) ? node : at);
            log.Event(I($"{(busted ? "busted" : "wasted")}: {lost} lost, car {car.Health:0.00}, life {guard.Life.Left:0.00}, dead {player.IsDead}, on fire {car.OnFire}, at {at.X:0}, {at.Y:0}, to {place.X:0}, {place.Y:0}"));
            driveBy.Reset("before the reset", now);
            scene.Start(busted, place);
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
            guard.Refill(player);
            police.Hold(now, QuietMs);
            driveBy.Reset("after the reset", now);
            log.Event(I($"reset done: car {scene.Restored}, dead {player.IsDead}, at {player.Position.X:0}, {player.Position.Y:0}"));
            if (!scene.Restored)
            {
                Notify("Car not created");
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
            string run = I($"{pursuit.State},{heat.Level},{pursuit.Cooldown:0.00},{bust.Level:0.00},{guard.Life.Left:0.00},{car.Health:0.00},{target.Speed * ToKmh:0}");
            foreach (Cop cop in police.All)
            {
                log.Cop(run, cop, target);
            }
        }

        static void Notify(string message) => GameApi.Notify("~b~HeatRun~w~: " + message);

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
