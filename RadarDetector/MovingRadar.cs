using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Moving radar: an ambient police car on a highway, marked as radar unit by chance once, kept loaded while it's a
    /// unit. At most one unit at a time, and none for MovingCooldown after one is released.
    /// </summary>
    sealed class MovingRadar
    {
        const int ScanMs = 500, HighwayFlag = 64;
        /// <summary>Police cars this far from the player are checked, m.</summary>
        const float ScanRadius = 400f;
        /// <summary>Released beyond this, m, or after OutOfRangeTime out of detection range, s.</summary>
        const float ReleaseDistance = 800f, OutOfRangeTime = 30f;
        /// <summary>Slower than this, m/s, a police car isn't patrolling.</summary>
        const float MinSpeed = 5f;

        readonly HashSet<int> decided = new HashSet<int>();
        readonly Random random = new Random();
        int nextScan;
        float cooldown, outOfRange;

        /// <summary>The radar unit; null for none.</summary>
        public Source Unit { get; private set; }

        /// <summary>chance is the chance a police car on a highway is a unit, 0 to 1.</summary>
        public void Update(int now, float dt, Vector3 player, float chance, Func<int> nextId, Config config)
        {
            if (Unit != null)
            {
                Vehicle v = Unit.Vehicle;
                if (!v.Exists() || v.IsDead)
                {
                    Release(config);
                    return;
                }
                float distance = v.Position.DistanceTo(player);
                outOfRange = distance > Unit.Range ? outOfRange + dt : 0f;
                if (distance > ReleaseDistance || outOfRange > OutOfRangeTime)
                {
                    Release(config);
                    return;
                }
                Unit.Beams = new[] { Signal.Flat(v.ForwardVector) };
                return;
            }
            cooldown = Math.Max(0f, Math.Min(cooldown, config.MovingCooldown) - dt);
            if (now < nextScan)
            {
                return;
            }
            nextScan = now + ScanMs;
            if (decided.Count > 1000)
            {
                decided.RemoveWhere(h => !GameApi.Exists(h));
            }
            foreach (Vehicle v in World.GetNearbyVehicles(player, ScanRadius))
            {
                if (cooldown > 0f || decided.Contains(v.Handle) || !Sources.IsPolice(v))
                {
                    continue;
                }
                int cls = GameApi.VehicleClass(v);
                if (cls == Sources.HelicopterClass || cls == Sources.BoatClass || GameApi.IsMissionEntity(v) || v.Speed < MinSpeed)
                {
                    continue;
                }
                int flags = GameApi.NodeFlags(v.Position);
                if (flags < 0 || (flags & HighwayFlag) == 0)
                {
                    continue;
                }
                decided.Add(v.Handle);
                if (random.NextDouble() < chance)
                {
                    Mark(v, now, nextId, config);
                    return;
                }
            }
        }

        void Mark(Vehicle v, int now, Func<int> nextId, Config config)
        {
            GameApi.Claim(v);
            if (v.Driver != null && v.Driver.Exists())
            {
                GameApi.Claim(v.Driver);
            }
            outOfRange = 0f;
            Unit = new Source
            {
                Id = nextId(),
                Kind = SourceKind.Moving,
                Band = Band.K,
                Range = config.MovingRange,
                ClockRange = config.MovingClockRange,
                Mode = RadarMode.Approaching,
                Vehicle = v,
                Beams = new[] { Signal.Flat(v.ForwardVector) },
                Sight = new Sight(now),
            };
        }

        /// <summary>Gives the unit back to the game; the cooldown starts.</summary>
        public void Release(Config config)
        {
            if (Unit == null)
            {
                return;
            }
            Vehicle v = Unit.Vehicle;
            if (v != null && v.Exists())
            {
                GameApi.Release(v.Driver);
                GameApi.Release(v);
            }
            Unit = null;
            cooldown = config.MovingCooldown;
        }

        /// <summary>The unit leaves to chase another vehicle; the cooldown starts.</summary>
        public void HandOver(Config config)
        {
            Unit = null;
            cooldown = config.MovingCooldown;
        }

        public IEnumerable<Source> Transmitting() => Unit == null ? Enumerable.Empty<Source>() : new[] { Unit };
    }
}
