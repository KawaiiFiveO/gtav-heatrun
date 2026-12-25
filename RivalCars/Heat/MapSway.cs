using System;
using System.Drawing;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>The round map's movement with the car's acceleration, on a spring, the same as DriftPhysicsV's gauge. No game calls.</summary>
    sealed class MapSway
    {
        /// <summary>Distance for each g to the side and along the car, and the most, in pixels of a screen 1080 high; and the most g counted.</summary>
        const float Side = 6f, Along = 3f, Most = 12f, MostG = 1.5f, G = 9.81f;
        /// <summary>The spring's frequency, Hz, damping ratio, and longest step, s; and the acceleration's smoothing, s.</summary>
        const float Frequency = 3f, Damping = 0.4f, LongestStep = 1f / 120f, Smoothing = 0.04f;
        /// <summary>Without an update for this long, as while the map is hidden, the last velocity is too old, ms.</summary>
        const int Gap = 250;

        int lastCar, lastAt;
        Vector3 lastVelocity;
        float sideways, onward, x, y, speedX, speedY;

        /// <summary>To the right and down.</summary>
        public PointF Offset => new PointF(x, y);

        public void Reset()
        {
            lastCar = 0;
            sideways = onward = x = y = speedX = speedY = 0f;
        }

        /// <summary>car is its handle, right and forward its directions; amount scales the distance.</summary>
        public void Update(int now, float dt, int car, Vector3 velocity, Vector3 right, Vector3 forward, bool inAir, float amount)
        {
            if (car != lastCar || now - lastAt > Gap)
            {
                Reset();
                lastCar = car;
                lastAt = now;
                lastVelocity = velocity;
                return;
            }
            lastAt = now;
            if (dt <= 0f)
            {
                return;
            }
            Vector3 change = inAir ? Vector3.Zero : (velocity - lastVelocity) / (dt * G);
            lastVelocity = velocity;
            float share = 1f - (float)Math.Exp(-dt / Smoothing);
            sideways += (Limited(Vector3.Dot(change, right)) - sideways) * share;
            onward += (Limited(Vector3.Dot(change, forward)) - onward) * share;

            // Cornering right pushes it left; speeding up pushes it down.
            float toX = -sideways * Side * amount, toY = onward * Along * amount, w = 2f * (float)Math.PI * Frequency;
            for (float left = dt; left > 0f; left -= LongestStep)
            {
                float step = Math.Min(left, LongestStep);
                speedX += (w * w * (toX - x) - 2f * Damping * w * speedX) * step;
                speedY += (w * w * (toY - y) - 2f * Damping * w * speedY) * step;
                x += speedX * step;
                y += speedY * step;
            }
            float most = Most * amount, length = (float)Math.Sqrt(x * x + y * y);
            if (length > most)
            {
                x *= most / length;
                y *= most / length;
            }
        }

        static float Limited(float g) => Math.Max(-MostG, Math.Min(MostG, g));
    }
}
