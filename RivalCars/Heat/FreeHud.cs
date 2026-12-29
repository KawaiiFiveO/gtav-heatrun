using System;
using GTA;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// The HUD outside a run, on the road and with no mission: the round map with the game's blips, the compass, the car's health,
    /// and the GPS, to the player's own waypoint only. On foot, the map and the player's health.
    /// </summary>
    sealed class FreeHud
    {
        /// <summary>Vehicle classes: boats, helicopters, planes, and trains.</summary>
        const int Boats = 14, Helicopters = 15, Planes = 16, Trains = 21;

        static readonly RunRules NoRules = new RunRules(RunMode.Endless, 0);

        readonly StationList stations = new StationList();
        readonly RunGps gps;
        readonly RunMap map;
        readonly HeatLog log;
        readonly HurtWatch hurt = new HurtWatch();
        bool failed, onFoot;

        public FreeHud(Fleet fleet, CopFleet police, HeatRace race, HeatLog log)
        {
            this.log = log;
            var spots = new RaceSpots();
            gps = new RunGps(fleet, stations, spots, race, log.Event);
            map = new RunMap(fleet, police, stations, spots, race, gps, log, new GameBlips());
        }

        /// <summary>It showed in the last frame.</summary>
        public bool On { get; private set; }

        /// <summary>Its textures are needed.</summary>
        public bool Wanted(HeatConfig config) => config.On && config.FreeHud && !failed;

        public bool GpsSwitches(HeatConfig config) => On && !onFoot && config.Gps != GpsUse.Off && config.Gps != GpsUse.InRace;

        /// <summary>Turns the GPS on or off. Gives which, for the player to read.</summary>
        public string SwitchGps() => gps.Toggle();

        /// <summary>The waypoint is all that the compass marks outside a run; it's for driving there.</summary>
        public static bool ShowsCompass(HeatConfig config, bool hasWaypoint, bool walking = false) => config.ShowCompass && ((hasWaypoint && !walking) || config.FreeCompassAlways);

        /// <summary>Call each frame outside a run.</summary>
        public void Update(int now, float dt, HeatConfig config)
        {
            Ped player = Game.Player.Character;
            Vehicle car = player.CurrentVehicle;
            onFoot = car == null;
            if (!Wanted(config) || !(onFoot ? ShowsOnFoot(player, config) : IsOnRoad(car)) || player.IsDead || FreeRoam.Interruption() != null)
            {
                Stop();
                return;
            }
            if (!On)
            {
                On = true;
                log.On = config.Log;
                map.Reset();
                hurt.Reset();
            }
            if (!GameApi.IsHudHidden())
            {
                Draw(now, dt, player, car, config);
            }
        }

        /// <summary>Gives the game its minimap back.</summary>
        public void Stop()
        {
            if (On)
            {
                On = false;
                gps.Clear();
                GameHud.Show();
            }
        }

        /// <summary>After an error; off until Retry.</summary>
        public void Fail()
        {
            failed = true;
            Stop();
        }

        public void Retry() => failed = false;

        /// <summary>car is null on foot.</summary>
        void Draw(int now, float dt, Ped player, Vehicle car, HeatConfig config)
        {
            Entity target = (Entity)car ?? player;
            gps.Update(now, dt, target, new GpsNeeds { Health = 1f }, config);
            if (ShowsCompass(config, gps.Waypoint.HasValue, onFoot))
            {
                HeatHud.DrawCompass(config, stations, now, target.Position, GameplayCamera.Rotation.Z, null, gps.Waypoint);
            }
            if (gps.NextTurn(target.Speed, config) is GpsRow turn)
            {
                HeatHud.DrawNext(config, turn, false, true);
            }
            bool round = config.ShowMap && HeatHud.Draw.HasMap;
            if (round)
            {
                HeatHud.Draw.Opacity = HeatHud.Draw.MapOpacity(now, config.MapFadeIn);
                // The ring flashes while police see the player.
                map.Draw(now, dt, target, GameApi.WantedLevel() > 0 && !GameApi.PoliceSearching() ? Pursuit.Chase : Pursuit.Patrol, config);
            }
            float? health = null;
            if (car == null)
            {
                hurt.Reset();
            }
            else
            {
                health = Share(Math.Min(car.BodyHealth, car.EngineHealth) / 1000f);
                hurt.Update(now, health.Value, config.CarHealthTime);
            }
            // Its place depends on the map.
            if (!HeatHud.Draw.AwaitsMap)
            {
                HeatHud.DrawCar(config, NoRules, health, LifeOf(player), round, map.Sway, hurt.Shown);
            }
            HeatHud.Draw.Opacity = 1f;
            HeatHud.DrawGps(config, gps.View, target.Position, GameplayCamera.Rotation.Z, config.FreeGpsDown);
        }

        /// <summary>The game's minimap has plans of interiors, and maps of some minigames.</summary>
        static bool ShowsOnFoot(Ped player, HeatConfig config) => config.FreeOnFoot && config.ShowMap && HeatHud.Draw.HasMap
            && Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, player.Handle) == 0 && !Function.Call<bool>(Hash.IS_MINIGAME_IN_PROGRESS);

        static bool IsOnRoad(Vehicle car)
        {
            if (car == null || !car.Exists())
            {
                return false;
            }
            int kind = GameApi.VehicleClass(car);
            return kind != Boats && kind != Helicopters && kind != Planes && kind != Trains;
        }

        /// <summary>The player's health, 0 to 1; the game's dead at 100.</summary>
        static float LifeOf(Ped player)
        {
            const float Dead = 100f;
            float most = Function.Call<int>(Hash.GET_ENTITY_MAX_HEALTH, player.Handle), health = Function.Call<int>(Hash.GET_ENTITY_HEALTH, player.Handle);
            return most <= Dead ? 1f : Share((health - Dead) / (most - Dead));
        }

        static float Share(float value) => Math.Max(0f, Math.Min(1f, value));
    }
}
