using System;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>A police car parked ahead of the rival nearest the player, which chases it once it passes.</summary>
    sealed class ChaseTest
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string CopCar = "police3", Cop = "s_m_y_cop_01";
        const float ToKmh = Rival.ToKmh;
        /// <summary>Parked this far ahead of the rival, and to the right of the node, m.</summary>
        const float CopAhead = 250f, ShoulderOffset = 7f;
        /// <summary>The chase ends with the officer this far from the rival or the player, m, or after ChaseTime, s.</summary>
        const float ChaseRange = 500f, PlayerRange = 1500f, ChaseTime = 90f;
        /// <summary>RoadDriver's police car: faster than the rival by this, km/h, until this close, m.</summary>
        const float CopFaster = 50f, CopClose = 30f;
        /// <summary>The game's chase counts as not working when the car is slower than this after StallTime, km/h, s.</summary>
        const float StallKmh = 10f, StallTime = 4f;
        /// <summary>The game's normal driving style.</summary>
        const int NormalStyle = 786603;

        readonly Fleet fleet;
        readonly Action<string> log;
        Rival rival;
        Vehicle copCar;
        Ped cop;
        Rival copDriver;
        bool copLoading, copOwn, chasing, stalled;
        float chaseTime, copTop, copClosest;

        public ChaseTest(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            this.log = log;
        }

        /// <summary>Line of text on screen; null with no police car.</summary>
        public string State => copCar == null || !copCar.Exists() ? null
            : I($"Police {(chasing ? "chasing" : "parked")}: {copCar.Speed * ToKmh:0} km/h, {copCar.Position.DistanceTo(rival.Car.Position):0} m from rival {rival.Id}");

        /// <summary>Police car's speed, km/h, and distance, m, for a rival's line of drive.csv.</summary>
        public string Columns(Rival of) => copCar != null && copCar.Exists() && of == rival ? I($"{copCar.Speed * ToKmh:0},{copCar.Position.DistanceTo(of.Car.Position):0}") : ",";

        /// <summary>own has RoadDriver drive the police car, in place of the game's chase.</summary>
        public void Start(bool own)
        {
            Rival nearest = fleet.Nearest(Game.Player.Character.Position);
            if (nearest == null || copCar != null || copLoading)
            {
                GameApi.Notify("~b~Rival Cars~w~: needs a rival, with no police car yet.");
                return;
            }
            rival = nearest;
            copLoading = true;
            copOwn = own;
        }

        public void Update(int now, Ped player, float dt)
        {
            if (copLoading)
            {
                bool carLoaded = GameApi.Load(new Model(CopCar)), copLoaded = GameApi.Load(new Model(Cop));
                if (!fleet.Rivals.Contains(rival))
                {
                    copLoading = false;
                }
                else if (carLoaded && copLoaded)
                {
                    copLoading = false;
                    SpawnCop();
                }
                return;
            }
            if (copCar == null)
            {
                return;
            }
            if (!fleet.Rivals.Contains(rival) || rival.Wreck != null || !rival.Car.Exists())
            {
                EndChase("rival ended", false);
                return;
            }
            if (!copCar.Exists() || cop == null || !cop.Exists() || cop.IsDead)
            {
                EndChase("police car or officer gone", false);
                return;
            }
            Vector3 gap = rival.Car.Position - copCar.Position;
            float distance = gap.Length();
            if (!chasing)
            {
                if (Vector3.Dot(gap, copCar.ForwardVector) > 5f)
                {
                    chasing = true;
                    chaseTime = copTop = 0f;
                    copClosest = float.MaxValue;
                    stalled = false;
                    GameApi.SetSiren(copCar, true);
                    if (copOwn)
                    {
                        copDriver = fleet.Drive(copCar, cop, fleet.Fast);
                    }
                    else
                    {
                        Function.Call(Hash.TASK_VEHICLE_CHASE, cop.Handle, rival.Driver.Handle);
                    }
                    log(I($"chase started, {(copOwn ? "own driver" : "game's chase")}: rival {rival.Kmh:0} km/h, {distance:0} m"));
                }
                return;
            }
            chaseTime += dt;
            if (copDriver != null)
            {
                copDriver.Limits.Top = Math.Max(copDriver.Limits.Top, (rival.Kmh + CopFaster) / ToKmh);
                copDriver.SlowTo = Math.Max(30f, rival.Kmh + (distance > CopClose ? CopFaster : 0f));
                copDriver.Weather = rival.Weather;
                copDriver.Update(now, dt);
            }
            else if (!stalled && chaseTime > StallTime && copTop < StallKmh)
            {
                // Second try, with another task.
                stalled = true;
                const int Follow = 7, SwerveAroundAll = 786468;
                log("the game's chase didn't move the police car; trying a follow mission");
                Function.Call(Hash.TASK_VEHICLE_MISSION_PED_TARGET, cop.Handle, copCar.Handle, rival.Driver.Handle, Follow, 80f, SwerveAroundAll, 10f, 0f, true);
            }
            copTop = Math.Max(copTop, copCar.Speed * ToKmh);
            if (chaseTime > 5f)
            {
                copClosest = Math.Min(copClosest, distance);
            }
            if (distance > ChaseRange)
            {
                EndChase("rival got away", false);
            }
            else if (chaseTime > ChaseTime)
            {
                EndChase("time", false);
            }
            else if (copCar.Position.DistanceTo(player.Position) > PlayerRange)
            {
                EndChase("player out of range", false);
            }
        }

        void SpawnCop()
        {
            if (!Roads.Nearest(rival.Car.Position, rival.Car.ForwardVector, out RoadNode here)
                || !Roads.Walk(here, CopAhead, false, out RoadNode node))
            {
                GameApi.Notify("~b~Rival Cars~w~: no highway nodes for the police car.");
                return;
            }
            copCar = Fleet.CreateAt(new Model(CopCar), node, ShoulderOffset);
            if (copCar == null)
            {
                GameApi.Notify("~b~Rival Cars~w~: no room for the police car.");
                return;
            }
            cop = GameApi.CreateCop(copCar, new Model(Cop));
            chasing = false;
            copCar.AddBlip();
            log(I($"police car parked {copCar.Position.DistanceTo(rival.Car.Position):0} m from the rival"));
        }

        public void EndChase(string why, bool delete)
        {
            if (copCar == null)
            {
                return;
            }
            if (chasing)
            {
                log(I($"chase ended: {why}, {chaseTime:0} s, police car's top speed {copTop:0} km/h, closest after 5 s: ")
                    + (copClosest < float.MaxValue ? I($"{copClosest:0} m") : "none"));
            }
            bool car = copCar.Exists(), officer = cop != null && cop.Exists();
            if (car)
            {
                foreach (Blip blip in copCar.AttachedBlips)
                {
                    blip.Delete();
                }
                GameApi.SetSiren(copCar, false);
            }
            if (delete)
            {
                if (officer)
                {
                    cop.Delete();
                }
                if (car)
                {
                    copCar.Delete();
                }
            }
            else
            {
                if (car && officer && !cop.IsDead)
                {
                    GameApi.LetGo(cop);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, cop.Handle, copCar.Handle, 20f, NormalStyle);
                }
                GameApi.Release(cop);
                GameApi.Release(copCar);
            }
            copCar = null;
            cop = null;
            copDriver = null;
            chasing = false;
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
