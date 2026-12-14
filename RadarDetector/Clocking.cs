using System;
using System.Collections.Generic;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Which traffic a radar unit clocks: Approaching, cars closing on it; Receding, beam set downstream, cars moving
    /// either way.
    /// </summary>
    enum RadarMode { Approaching, Receding }

    /// <summary>A vehicle a radar can read: where it is, its velocity, and its radar cross section, m².</summary>
    readonly struct Target
    {
        public readonly Vector3 Position, Velocity;
        public readonly float Rcs;

        public Target(Vector3 position, Vector3 velocity, float rcs)
        {
            Position = position;
            Velocity = velocity;
            Rcs = rcs;
        }
    }

    /// <summary>
    /// Clocking: the radar reads the strongest target in its beam, moving the way its mode counts, and the player is
    /// clocked only when no stronger return is within CoverDistance of them. No game calls.
    /// </summary>
    static class Clocking
    {
        public const float CoverDistance = 20f;
        /// <summary>Closing or opening slower than this counts as neither, m/s.</summary>
        const float MinRadialSpeed = 1f;

        /// <summary>Radar cross section by vehicle class, m²: motorcycles small, cars 100, vans 200, trucks and buses 300.</summary>
        public static float Rcs(int vehicleClass)
        {
            switch (vehicleClass)
            {
                case 8: return 3f;
                case 13: return 1f;
                case 11:
                case 12: return 200f;
                case 10:
                case 17:
                case 20: return 300f;
                default: return Signal.CarRcs;
            }
        }

        /// <summary>A target closing on the radar at closing m/s, negative when moving away, is one mode clocks.</summary>
        public static bool Counts(RadarMode mode, float closing, float minSpeed) =>
            mode == RadarMode.Approaching ? closing > minSpeed : Math.Abs(closing) > minSpeed;

        /// <summary>
        /// Target's radar margin at the best of beams, dB; negative infinity when it isn't moving the way mode counts,
        /// relative to the radar's own velocity.
        /// </summary>
        public static float Margin(Vector3 radar, Vector3 radarVelocity, IReadOnlyList<Vector3> beams, RadarMode mode, Band band,
            float clockRange, float weatherDbPerKm, Target target)
        {
            Vector3 to = target.Position - radar;
            float distance = to.Length();
            if (distance <= 0f || beams.Count == 0)
            {
                return float.NegativeInfinity;
            }
            float closing = Vector3.Dot(target.Velocity - radarVelocity, -to / distance);
            if (!Counts(mode, closing, MinRadialSpeed))
            {
                return float.NegativeInfinity;
            }
            float best = float.NegativeInfinity;
            foreach (Vector3 beam in beams)
            {
                best = Math.Max(best, Signal.RadarMargin(clockRange, distance, Signal.MainLobeLoss(beam, to, band), weatherDbPerKm, target.Rcs));
            }
            return best;
        }

        /// <summary>The player's margin is at least 0, and no other target within CoverDistance of them has a stronger return.</summary>
        public static bool Clocks(Vector3 radar, Vector3 radarVelocity, IReadOnlyList<Vector3> beams, RadarMode mode, Band band,
            float clockRange, float weatherDbPerKm, Target player, IEnumerable<Target> others)
        {
            float margin = Margin(radar, radarVelocity, beams, mode, band, clockRange, weatherDbPerKm, player);
            if (!(margin >= 0f))
            {
                return false;
            }
            foreach (Target other in others)
            {
                if (other.Position.DistanceTo(player.Position) <= CoverDistance
                    && Margin(radar, radarVelocity, beams, mode, band, clockRange, weatherDbPerKm, other) > margin)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Speed a unit reads, m/s: a speed trap the speed along the line from it, a moving unit true speed.</summary>
        public static float MeasuredSpeed(bool moving, Vector3 radar, Target player)
        {
            return moving ? player.Velocity.Length() : Signal.MeasuredSpeed(player.Velocity, player.Position - radar);
        }
    }
}
