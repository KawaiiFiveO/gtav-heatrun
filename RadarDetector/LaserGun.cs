using System.Collections.Generic;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Officer's laser gun: a shot at most each interval. The aim tracks the target where it would be with its velocity
    /// from Lag before, and is lost while the target is over MaxMiss off that across the line of fire, as after a
    /// handbrake turn or crash; it's back Reaim after. A reading takes Hold on target without a break; the shot ends at
    /// a reading, or after MaxShot. No game calls.
    /// </summary>
    sealed class LaserGun
    {
        public const float Hold = 0.5f, MaxShot = 3f, Lag = 0.3f, Reaim = 0.5f;
        /// <summary>m.</summary>
        public const float MaxMiss = 1f;

        readonly List<(float Time, Vector3 At, Vector3 Velocity)> history = new List<(float, Vector3, Vector3)>();
        float sinceStart = float.MaxValue, onFor, offFor;

        public bool Shooting { get; private set; }

        /// <summary>Beam is on the target.</summary>
        public bool On { get; private set; }

        /// <summary>Reading taken in the last Update.</summary>
        public bool Reading { get; private set; }

        /// <summary>Interval in s.</summary>
        public bool Ready(float interval) => !Shooting && sinceStart >= interval;

        public void Start()
        {
            Shooting = On = true;
            Reading = false;
            sinceStart = onFor = 0f;
            history.Clear();
        }

        public void Stop()
        {
            Shooting = On = false;
        }

        /// <summary>toTarget is from the gun; both are ignored between shots.</summary>
        public void Update(float dt, Vector3 toTarget, Vector3 targetVelocity)
        {
            Reading = false;
            if (sinceStart != float.MaxValue)
            {
                sinceStart += dt;
            }
            if (!Shooting)
            {
                return;
            }
            if (Miss(toTarget, targetVelocity) > MaxMiss)
            {
                On = false;
                offFor = 0f;
            }
            else if (!On)
            {
                offFor += dt;
                if (offFor >= Reaim)
                {
                    On = true;
                    onFor = 0f;
                }
            }
            else
            {
                onFor += dt;
                if (onFor >= Hold)
                {
                    Reading = true;
                    Stop();
                    return;
                }
            }
            if (sinceStart >= MaxShot)
            {
                Stop();
            }
        }

        /// <summary>Distance across the line of fire from where the target would be with its velocity from Lag before, m.</summary>
        float Miss(Vector3 toTarget, Vector3 targetVelocity)
        {
            history.Add((sinceStart, toTarget, targetVelocity));
            while (history.Count > 1 && history[1].Time <= sinceStart - Lag)
            {
                history.RemoveAt(0);
            }
            (float time, Vector3 at, Vector3 velocity) = history[0];
            Vector3 miss = toTarget - (at + velocity * (sinceStart - time));
            float length = toTarget.Length();
            if (length > 0f)
            {
                Vector3 line = toTarget / length;
                miss -= line * Vector3.Dot(miss, line);
            }
            return miss.Length();
        }
    }
}
