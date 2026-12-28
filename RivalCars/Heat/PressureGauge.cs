using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What changed for a rival in a frame: it can make a mistake from now on, spins out in a curve, gives up, or has calmed down.</summary>
    enum PressureChange { None, Rattled, SpinsOut, GivesUp, Calmed }

    /// <summary>
    /// The player behind a rival: Behind is by Rival.IsFollowedBy. Gap is between bumpers, and Side between middles, m; Grip is the
    /// share of the rival's grip in use.
    /// </summary>
    struct PressureView
    {
        public bool Behind;
        public float Gap, Side, Grip;
    }

    /// <summary>Pressure on a rival of a race: fills while the player follows it, and once full, it's rattled for a time. No game calls.</summary>
    sealed class PressureGauge
    {
        /// <summary>In line with a rival, m; and share of RattledGrip under which a hard curve is over.</summary>
        const float InLine = 2f, CurveOver = 0.6f;
        /// <summary>Left after a rival calms down.</summary>
        const float Half = 0.5f;

        readonly HeatConfig config;
        readonly Random random;
        float rattled;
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
            if (enters && random.NextDouble() < config.RattledSpin)
            {
                return PressureChange.SpinsOut;
            }
            if (IsRattled)
            {
                return PressureChange.None;
            }
            if (random.NextDouble() < config.RattledForfeit)
            {
                return PressureChange.GivesUp;
            }
            Level = Half;
            return PressureChange.Calmed;
        }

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
