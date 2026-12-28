using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>Most important first: one counts at a time.</summary>
    enum StuntKind { None, Drift, AirTime, NearMiss }

    /// <summary>What the run car does in a frame: speeds along the car, to its side, and in all, m/s.</summary>
    struct StuntView
    {
        public bool OnWheels, InAir;
        public float Forward, Side, Speed;
        /// <summary>Those that ended in this frame.</summary>
        public int NearMisses;
    }

    /// <summary>A stunt so far, for its message.</summary>
    sealed class Stunt
    {
        public StuntKind Kind;
        /// <summary>s, without pauses.</summary>
        public float Time;
        public int Points;
        public Message Message;
        /// <summary>Since it last counted, s.</summary>
        public float Idle;

        /// <summary>It has a message from this many points on; near misses have none.</summary>
        public bool Shows(int least) => Kind != StuntKind.NearMiss && Points > 0 && Points >= least;

        public string Name => Kind == StuntKind.AirTime ? "Air time" : Kind == StuntKind.NearMiss ? "Near miss" : "Drift";
    }

    /// <summary>Drifts, time in the air, and near misses, by the rules of DriftPhysicsV's nitro refill. No game calls.</summary>
    sealed class Stunts
    {
        /// <summary>A stunt goes on after a pause this short, such as a drift that changes sides, s.</summary>
        const float Pause = 1f;

        readonly HeatConfig config;
        readonly List<Stunt> going = new List<Stunt>();
        float air, nearMiss;

        public Stunts(HeatConfig config)
        {
            this.config = config;
        }

        /// <summary>Those going on, or in a pause.</summary>
        public IReadOnlyList<Stunt> Going => going;

        /// <summary>Over since the last frame.</summary>
        public IReadOnlyList<Stunt> Ended { get; private set; } = Array.Empty<Stunt>();

        /// <summary>One frame. Returns the stunt that counts in it; null for none.</summary>
        public Stunt Update(float dt, StuntView car)
        {
            StuntKind kind = KindOf(dt, car);
            going.ForEach(s => s.Idle += dt);
            Stunt stunt = null;
            if (kind != StuntKind.None)
            {
                stunt = going.FirstOrDefault(s => s.Kind == kind);
                if (stunt == null)
                {
                    going.Add(stunt = new Stunt { Kind = kind });
                }
                stunt.Idle = 0f;
                stunt.Time += dt;
            }
            Ended = going.Where(s => s.Idle > Pause).ToList();
            going.RemoveAll(s => s.Idle > Pause);
            return stunt;
        }

        StuntKind KindOf(float dt, StuntView car)
        {
            air = car.InAir ? air + dt : 0f;
            nearMiss = Math.Max(0f, nearMiss - dt) + car.NearMisses * config.NearMissTime;
            if (config.Drift && IsDrift(car))
            {
                return StuntKind.Drift;
            }
            if (config.AirTime && car.InAir && air >= config.AirMinTime && car.Speed >= config.AirSpeed)
            {
                return StuntKind.AirTime;
            }
            return config.NearMiss && nearMiss > 0f ? StuntKind.NearMiss : StuntKind.None;
        }

        bool IsDrift(StuntView car) => car.OnWheels && !car.InAir && car.Forward > 0f && car.Speed >= config.DriftSpeed
            && Math.Atan2(Math.Abs(car.Side), car.Forward) * 180.0 / Math.PI >= config.DriftAngle;
    }
}
