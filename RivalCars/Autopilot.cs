using System;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>Drives the player's own car as a rival's, with the player at the wheel. Not one of the fleet's rivals.</summary>
    sealed class Autopilot
    {
        /// <summary>Test column in the logs.</summary>
        public const string Name = "autopilot";
        /// <summary>Farthest from a road of the map for a start, m.</summary>
        const float Reach = 30f;
        /// <summary>Ped config flag: can fly through the windshield.</summary>
        const int WindshieldFlag = 32;

        readonly Fleet fleet;
        readonly DebugLog log;
        Ped player;
        bool invincible;
        float engine, tank;

        public Autopilot(Fleet fleet, DebugLog log)
        {
            this.fleet = fleet;
            this.log = log;
        }

        public bool On => Driver != null;

        /// <summary>Null while off.</summary>
        public Rival Driver { get; private set; }

        /// <summary>Uses the settings as last read. False when the player isn't driving a car on a freeway.</summary>
        public bool Start(Ped ped)
        {
            Vehicle car = ped.CurrentVehicle;
            if (!Spawner.Driving(ped) || !car.Model.IsCar || !OnFreeway(car))
            {
                return false;
            }
            string wanted = fleet.Config.AutopilotProfile;
            Style style = Style.Find(fleet.Styles, wanted);
            if (style == null)
            {
                style = fleet.Fast;
                GameApi.Notify("~b~Rival Cars~w~: profile " + wanted + " not found, using " + style.Name + ".");
            }
            player = ped;
            invincible = ped.IsInvincible;
            ped.IsInvincible = true;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, ped.Handle, WindshieldFlag, false);
            engine = car.EngineHealth;
            tank = car.PetrolTankHealth;
            Driver = fleet.Drive(car, ped, style);
            Driver.Brake = new RadarBrake(fleet.Random, style.Radar);
            log.Event("autopilot started: " + Driver.Label + ", " + style + ", " + car.DisplayName + ", " + GameApi.StreetName(car.Position));
            return true;
        }

        bool OnFreeway(Vehicle car) =>
            fleet.Map.Find(car.Position, Flatland.Flat(car.ForwardVector), Reach, out _, out _) || Roads.Nearest(car.Position, car.ForwardVector, out _);

        /// <summary>False once it has ended on its own.</summary>
        public bool Update(int now, Ped ped, float dt)
        {
            if (!On)
            {
                return true;
            }
            if (GameApi.WantedLevel() > 0)
            {
                GameApi.ClearWantedLevel();
            }
            if (!Spawner.Driving(ped))
            {
                Stop("player not driving");
                return false;
            }
            Vehicle car = Driver.Car;
            if (car.Exists())
            {
                car.EngineHealth = Math.Max(car.EngineHealth, engine);
                car.PetrolTankHealth = Math.Max(car.PetrolTankHealth, tank);
            }
            fleet.Update(Driver, now, dt);
            if (Driver.Wreck != null)
            {
                Stop(Driver.Wreck);
                return false;
            }
            return true;
        }

        public void Stop(string why)
        {
            if (!On)
            {
                return;
            }
            log.Run(Driver, Name, Driver.Time, why, ",,");
            Driver.HandBack();
            Driver = null;
            if (player.Exists())
            {
                player.IsInvincible = invincible;
                Function.Call(Hash.SET_PED_CONFIG_FLAG, player.Handle, WindshieldFlag, true);
            }
            player = null;
        }
    }
}
