using System;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using GTA;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// HeatRun: a run, from the Start key to the next, with Heat, points, and the game's police off. Reads HeatRun.ini at load
    /// and at each start, and saves the best score there.
    /// </summary>
    sealed class HeatRunner
    {
        readonly string iniPath;
        readonly Action<string> log;
        HeatConfig config;
        HeatMeter heat;
        RunScore score;
        RunCar car;

        public HeatRunner(string iniPath, Action<string> log)
        {
            this.iniPath = iniPath;
            this.log = log;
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
            if (On)
            {
                End();
            }
            else
            {
                Start(Game.Player.Character);
            }
            return true;
        }

        public void Update(int now)
        {
            if (!On)
            {
                return;
            }
            PoliceOff.Keep();
            if (!GameApi.IsHudHidden())
            {
                HeatHud.Draw(config, heat, score, car.Health, now);
            }
        }

        /// <summary>Ends a run with nothing banked.</summary>
        public void Abort()
        {
            if (On)
            {
                log("run ended by script stop");
                Close();
            }
        }

        void Start(Ped player)
        {
            Vehicle vehicle = player.CurrentVehicle;
            if (player.IsDead || vehicle == null || vehicle.Driver != player)
            {
                return;
            }
            config = HeatConfig.Load(iniPath);
            heat = new HeatMeter(config);
            score = new RunScore(config);
            car = new RunCar(vehicle);
            PoliceOff.Start();
            log("run started in " + vehicle.DisplayName);
            Notify("run started.");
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
                    Notify("best score not saved to the INI.");
                }
            }
            log(I($"run ended: Heat {heat.Level}, banked {score.Banked}, best {score.Best}"));
            Notify(I($"run ended, {score.Banked:N0} banked{(best ? ", new best" : "")}."));
            Close();
        }

        void Close()
        {
            PoliceOff.End();
            car.Release();
            car = null;
        }

        static void Notify(string message) => GameApi.Notify("~b~HeatRun~w~: " + message);

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
