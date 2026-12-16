using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RadarDetector
{
    /// <summary>Officers chasing other vehicles their unit clocked. Their cars belong to no trap or moving radar then.</summary>
    sealed class Pursuits
    {
        /// <summary>Behavior flag: stays behind the target, with no ramming.</summary>
        const int StayBack = 32;
        /// <summary>Distance kept behind the target, m.</summary>
        const float PursuitDistance = 20f;
        /// <summary>A chase task that leaves the car under StallSpeed, m/s, for StallTime, s, is replaced by a follow mission.</summary>
        const float StallSpeed = 3f, StallTime = 4f;
        /// <summary>Driving after the chase, m/s, and the game's normal driving style.</summary>
        const float WanderSpeed = 20f;
        const int NormalStyle = 786603, SwerveAroundAll = 786468, FollowMission = 7;
        const float MsToKmh = 3.6f;

        sealed class Chase
        {
            public Vehicle Car, Target;
            public Ped Cop;
            public readonly Pursuit State = new Pursuit();
            public bool Tasked, Stalled;
            public float Time, Top;
        }

        readonly List<Chase> chases = new List<Chase>();
        readonly Action<string> log;

        public Pursuits(Action<string> log)
        {
            this.log = log;
        }

        public bool IsChased(Vehicle v) => chases.Any(c => c.Target == v);

        /// <summary>cop is null for the car's own driver; measured is the target's speed, m/s.</summary>
        public void Start(Vehicle car, Ped cop, Vehicle target, float measured)
        {
            cop = cop ?? car.Driver;
            log(I($"clocked {target.DisplayName} at {measured * MsToKmh:0} km/h, {car.Position.DistanceTo(target.Position):0} m from {car.DisplayName}"));
            GameApi.SetSiren(car, true);
            if (cop != null && cop.Exists())
            {
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, cop.Handle, true);
            }
            chases.Add(new Chase { Car = car, Cop = cop, Target = target });
        }

        public void Update(float dt, Vector3 player, bool wanted)
        {
            foreach (Chase c in chases.ToList())
            {
                string end = wanted ? "player wanted" : Run(c, dt, player);
                if (end != null)
                {
                    End(c, end, wanted);
                }
            }
        }

        /// <summary>Ends every chase.</summary>
        public void Clear(string why)
        {
            foreach (Chase c in chases.ToList())
            {
                End(c, why, false);
            }
        }

        /// <summary>Returns why the chase ends, or null.</summary>
        string Run(Chase c, float dt, Vector3 player)
        {
            if (!c.Car.Exists() || c.Car.IsDead || c.Cop == null || !c.Cop.Exists() || c.Cop.IsDead)
            {
                return "officer gone";
            }
            Ped driver = c.Target.Exists() && !c.Target.IsDead ? c.Target.Driver : null;
            if (driver == null || !driver.Exists() || driver.IsDead)
            {
                return "target gone";
            }
            Vector3 to = c.Target.Position - c.Car.Position;
            float distance = to.Length();
            float closing = -Vector3.Dot(c.Target.Velocity - c.Car.Velocity, to / Math.Max(1f, distance));
            string end = c.State.Update(dt, distance, closing, c.Target.Speed, c.Car.Position.DistanceTo(player));
            if (end != null || !c.State.Chasing)
            {
                return end;
            }
            if (!c.Tasked)
            {
                c.Tasked = true;
                Function.Call(Hash.TASK_VEHICLE_CHASE, c.Cop.Handle, driver.Handle);
                Function.Call(Hash.SET_TASK_VEHICLE_CHASE_BEHAVIOR_FLAG, c.Cop.Handle, StayBack, true);
                Function.Call(Hash.SET_TASK_VEHICLE_CHASE_IDEAL_PURSUIT_DISTANCE, c.Cop.Handle, PursuitDistance);
                log(I($"chase of {c.Target.DisplayName} started, {distance:0} m"));
            }
            c.Time += dt;
            c.Top = Math.Max(c.Top, c.Car.Speed);
            if (!c.Stalled && c.Time > StallTime && c.Top < StallSpeed)
            {
                c.Stalled = true;
                Function.Call(Hash.TASK_VEHICLE_MISSION_PED_TARGET, c.Cop.Handle, c.Car.Handle, driver.Handle, FollowMission, 80f, SwerveAroundAll, 10f, 0f, true);
                log("chase task didn't move the police car; follow mission instead");
            }
            return null;
        }

        /// <summary>Gives the officer back to the game: to drive on, or with react, to go after a wanted player.</summary>
        void End(Chase c, string why, bool react)
        {
            chases.Remove(c);
            log(I($"chase ended: {why}, {c.Time:0} s, police car's top speed {c.Top * MsToKmh:0} km/h"));
            GameApi.LetGo(c.Cop);
            if (!react)
            {
                GameApi.SetSiren(c.Car, false);
            }
            if (c.Car.Exists() && c.Cop != null && c.Cop.Exists() && !c.Cop.IsDead)
            {
                if (react)
                {
                    Function.Call(Hash.CLEAR_PED_TASKS, c.Cop.Handle);
                }
                else
                {
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, c.Cop.Handle, c.Car.Handle, WanderSpeed, NormalStyle);
                }
            }
            GameApi.Release(c.Cop);
            GameApi.Release(c.Car);
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
