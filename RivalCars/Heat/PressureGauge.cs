using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What changed for a rival in a frame: it can make a mistake from now on, spins out in a curve or while it dodges a vehicle, falls back, or has calmed down.</summary>
    enum PressureChange { None, Rattled, SpinsOut, FallsBack, Calmed }

    /// <summary>
    /// The player behind a rival: Behind is by Rival.IsFollowedBy. Gap is between bumpers, and Side between middles, m; Grip is the
    /// share of the rival's grip in use, and Dodging is by RoadDriver.
    /// </summary>
    struct PressureView
    {
        public bool Behind, Dodging;
        public float Gap, Side, Grip;
    }

    /// <summary>A rival that falls back eases off for a time, then drives on. No game calls.</summary>
    sealed class FallBack
    {
        /// <summary>How hard it slows down, m/s², and slowest, as a share of its cruising speed.</summary>
        const float Ease = 6f, Slowest = 0.6f;

        readonly float time, speed, least;
        float passed;

        /// <summary>time is s; speed is the rival's now, and cruise with the road clear, m/s.</summary>
        public FallBack(float time, float speed, float cruise)
        {
            this.time = time;
            this.speed = speed;
            least = cruise * Slowest;
        }

        /// <summary>One frame. Returns the highest speed now, m/s; null once it's over.</summary>
        public float? Update(float dt)
        {
            passed += dt;
            return passed < time ? Math.Max(least, speed - Ease * passed) : (float?)null;
        }
    }

    /// <summary>Pressure on a rival of a race: fills while the player follows it, and once full, it's rattled for a time. No game calls.</summary>
    sealed class PressureGauge
    {
        /// <summary>In line with a rival, m; and share of RattledGrip under which a hard curve is over.</summary>
        const float InLine = 2f, CurveOver = 0.6f;
        /// <summary>A dodge is over after this long without one, s.</summary>
        const float DodgeOver = 1f;
        /// <summary>Left after a rival calms down.</summary>
        const float Half = 0.5f;

        readonly HeatConfig config;
        readonly Random random;
        float rattled, sinceDodge = float.MaxValue;
        bool inCurve;

        /// <summary>composure is the profile's.</summary>
        public PressureGauge(HeatConfig config, Random random, float composure)
        {
            this.config = config;
            this.random = random;
            Composure = composure;
        }

        public float Composure { get; }

        /// <summary>0 to 1.</summary>
        public float Level { get; private set; }

        public bool IsRattled => rattled > 0f;

        /// <summary>The player is in the rival's slipstream.</summary>
        public static bool IsInSlipstream(PressureView view, HeatConfig config) => view.Behind && view.Gap <= config.SlipRange && Math.Abs(view.Side) <= InLine;

        /// <summary>One frame.</summary>
        public PressureChange Update(float dt, PressureView view)
        {
            bool curve = view.Grip >= config.RattledGrip, enters = curve && !inCurve;
            inCurve = curve || (inCurve && view.Grip >= config.RattledGrip * CurveOver);
            bool dodges = view.Dodging && sinceDodge > DodgeOver;
            sinceDodge = view.Dodging ? 0f : sinceDodge + dt;
            if (!IsRattled)
            {
                Level += view.Behind ? dt / (config.PressureTime * Composure) * (IsInSlipstream(view, config) ? config.SlipFactor : 1f) : -dt / config.PressureFade;
                Level = Math.Max(0f, Math.Min(1f, Level));
                if (Level < 1f)
                {
                    return PressureChange.None;
                }
                rattled = config.RattledTime;
                return PressureChange.Rattled;
            }
            rattled -= dt;
            if ((enters && random.NextDouble() < config.RattledSpin) || (dodges && random.NextDouble() < config.RattledDodge))
            {
                Empty();
                return PressureChange.SpinsOut;
            }
            if (IsRattled)
            {
                return PressureChange.None;
            }
            if (random.NextDouble() < config.RattledFallBack)
            {
                Empty();
                return PressureChange.FallsBack;
            }
            Level = Half;
            return PressureChange.Calmed;
        }

        /// <summary>The rival made its mistake, and starts over.</summary>
        public void Empty() => Level = rattled = 0f;

        /// <summary>The player's hit, by closing speed, km/h, knocks the rival loose.</summary>
        public bool IsKnockedBy(float closing) => IsRattled && closing >= config.BumpSpeed;

        /// <summary>
        /// Way a hit turns a car: 1 for left, -1 for right. way is the car's direction, from its middle to the other car's is
        /// to, and push is the other's velocity against the car's; half is half its size.
        /// </summary>
        public static int TurnOf(Vector3 way, Vector3 to, Vector3 push, float halfWidth, float halfLength)
        {
            Vector3 right = Flatland.Right(way);
            float x = Math.Max(-halfWidth, Math.Min(halfWidth, Vector3.Dot(to, right))), y = Math.Max(-halfLength, Math.Min(halfLength, Vector3.Dot(to, way)));
            return x * Vector3.Dot(push, way) - y * Vector3.Dot(push, right) >= 0f ? 1 : -1;
        }
    }
}
