using System;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>The player rides in a rival with each profile, then in 2 long runs of the fast one.</summary>
    sealed class RideTest
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const float ToKmh = Rival.ToKmh;
        const int LoadMs = 15000, SettleMs = 8000, MinSettleMs = 1500;
        /// <summary>Short and long ride runs, s, and the braking check at the end of a short run.</summary>
        const float ShortRun = 75f, LongRun = 300f, BrakeTime = 12f, SlowKmh = 130f;
        const int LongRuns = 2;
        /// <summary>Starting speed of a ride run's car, m/s.</summary>
        const float RideStart = 25f;
        /// <summary>Spawned to the right of the node, m.</summary>
        const float LaneOffset = 3f;
        /// <summary>Ped config flag: can fly through the windshield.</summary>
        const int WindshieldFlag = 32;
        /// <summary>Control: get out of the vehicle.</summary>
        const int VehicleExit = 75;

        enum Stage { None, Load, Settle, Drive, Return }

        readonly Fleet fleet;
        readonly DebugLog log;
        Stage stage;
        int stageStart, run, now;
        RoadNode origin, start;
        bool brakeDone, claimed;
        Vehicle ownCar, newCar;
        Vector3 ownPosition;
        float brakeTime, brakeDistance, brakeFrom;
        Rival rival;

        public RideTest(Fleet fleet, DebugLog log)
        {
            this.fleet = fleet;
            this.log = log;
        }

        public bool On => stage != Stage.None;

        /// <summary>Line of text on screen.</summary>
        public string State => stage == Stage.Return ? "Returning to own car"
            : I($"Run {run + 1}/{Tested.Length + LongRuns}: {RunSetup}{(stage == Stage.Drive ? I($", {Math.Max(0f, Planned - rival.Time):0} s left") : "")}");

        public string Name => Long ? "ride-long" : "ride";

        public void Start()
        {
            Ped player = Game.Player.Character;
            Vehicle car = player.CurrentVehicle;
            if (car == null || car.Driver != player || !Roads.Nearest(car.Position, car.ForwardVector, out origin))
            {
                GameApi.Notify("~b~Rival Cars~w~: start in a car on a highway, facing along it.");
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
            fleet.LoadSettings();
            start = origin;
            run = 0;
            log.Event("ride test started at " + GameApi.StreetName(origin.Position));
            Go(Stage.Load);
        }

        /// <summary>The basic profiles, and players' own; variants have a dash in their names.</summary>
        Style[] Tested => fleet.Styles.Where(s => s.Name.IndexOf('-') < 0).ToArray();

        bool Long => run >= Tested.Length;

        Style RunSetup => Long ? fleet.Fast : Tested[run];

        float Planned => Long ? LongRun : ShortRun;

        void Go(Stage next)
        {
            stage = next;
            stageStart = now;
        }

        public void Update(int time, Ped player, float dt)
        {
            now = time;
            if (stage == Stage.None)
            {
                return;
            }
            if (GameApi.WantedLevel() > 0)
            {
                Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player.Handle);
            }
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, VehicleExit, true);
            int waited = now - stageStart;
            switch (stage)
            {
                case Stage.Load:
                    var model = fleet.RideModel();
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
                    else if (waited > SettleMs || (waited > MinSettleMs && Fleet.CollisionLoaded(newCar)))
                    {
                        Settled(player);
                    }
                    break;
                case Stage.Drive:
                    Ride(dt);
                    break;
                case Stage.Return:
                    if (ownCar == null || !ownCar.Exists() || waited > SettleMs || (waited > MinSettleMs && Fleet.CollisionLoaded(ownCar)))
                    {
                        FreeOwnCar();
                        stage = Stage.None;
                        GameApi.Notify("~b~Rival Cars~w~: ride test ended.");
                    }
                    break;
            }
        }

        /// <summary>Puts the player in a new car at the run's start, frozen until map collision loads.</summary>
        void Place(Ped player, Model model)
        {
            newCar = Fleet.CreateAt(model, start, LaneOffset);
            if (newCar == null)
            {
                StopRide("no room for a car");
                return;
            }
            newCar.IsPositionFrozen = true;
            player.SetIntoVehicle(newCar, VehicleSeat.Passenger);
            HideOwnCar(true);
            RemoveRival();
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
            Ped driver = Fleet.CreateDriver(newCar);
            if (driver == null)
            {
                StopRide("no driver created");
                return;
            }
            driver.IsInvincible = true;
            Function.Call(Hash.SET_PED_CONFIG_FLAG, driver.Handle, WindshieldFlag, false);
            Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, newCar.Handle, RideStart);
            rival = fleet.Add(newCar, driver, RunSetup);
            newCar = null;
            brakeDone = false;
            brakeFrom = brakeTime = brakeDistance = 0f;
            log.Event(I($"run {run + 1}/{Tested.Length + LongRuns}: {RunSetup}, {Planned:0} s"));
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

        void FinishRun(string ended)
        {
            string brake = brakeDone && brakeFrom > SlowKmh + 20f ? I($"{brakeFrom:0},{brakeTime:0.0},{brakeDistance:0}") : ",,";
            log.Run(rival, Name, Planned, ended, brake);
        }

        void RemoveRival()
        {
            if (rival != null)
            {
                fleet.Remove(rival, true);
            }
            rival = null;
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
            if (run >= Tested.Length + LongRuns)
            {
                StopRide("finished");
                return;
            }
            Go(Stage.Load);
        }

        public void Skip()
        {
            if (stage == Stage.Drive)
            {
                FinishRun("skipped");
                NextRun();
            }
        }

        public void Stop(string why)
        {
            if (stage == Stage.None || stage == Stage.Return)
            {
                return;
            }
            if (stage == Stage.Drive)
            {
                FinishRun(why);
            }
            StopRide(why);
        }

        /// <summary>Puts the player back at once, as the script stops.</summary>
        public void Abort()
        {
            if (stage != Stage.None)
            {
                ReturnPlayer();
                FreeOwnCar();
            }
            DeleteNewCar();
        }

        void StopRide(string why)
        {
            log.Event("ride test ended: " + why);
            ReturnPlayer();
            RemoveRival();
            DeleteNewCar();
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

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
