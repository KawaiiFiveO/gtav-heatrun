using System.Collections.Generic;

namespace RadarDetector
{
    enum WantedAction { None, Hold, PutBack, Release, Drop }

    /// <summary>
    /// Holds a wanted level of 1 that came from being clocked, and drops it once the player has kept up a high average
    /// speed for a time. Another crime, or another level, gives it back to the game. No game calls.
    /// </summary>
    sealed class ContinuousDriving
    {
        /// <summary>A wanted level up to this long after being clocked came from it, s.</summary>
        const float ReportTime = 20f;
        /// <summary>Length of a stretch, s.</summary>
        const float StretchTime = 1f;
        /// <summary>A level put back to 1 can stay higher this long, s; after that, something keeps it there.</summary>
        const float SettleTime = 0.5f;

        /// <summary>The latest stretches driven, dropAfter long together, and their totals; s and m.</summary>
        readonly Queue<(float Time, float Distance)> stretches = new Queue<(float, float)>();
        float totalTime, totalDistance, time, distance, reported, higher;

        public bool Holding { get; private set; }

        /// <summary>A unit clocked the player, who wasn't wanted.</summary>
        public void Clocked() => reported = ReportTime;

        /// <summary>
        /// The level is dropped once the average speed over the last dropAfter, s, is over dropSpeed; 0 s for off. Speeds are
        /// m/s; raised is from Raised, this frame. Hold: keep the level from rising. PutBack: set it to 1 again, as it rose
        /// together with the highest level. Release: let it rise again. Drop: release, and clear it.
        /// </summary>
        public WantedAction Update(float dt, int wanted, bool raised, float speed, bool otherCrime, float dropAfter, float dropSpeed)
        {
            if (!Holding)
            {
                reported = dropAfter <= 0f || otherCrime || wanted > 1 ? 0f : reported - dt;
                if (reported <= 0f || wanted != 1)
                {
                    return WantedAction.None;
                }
                Holding = true;
                stretches.Clear();
                totalTime = totalDistance = time = distance = higher = 0f;
                return WantedAction.Hold;
            }
            higher = wanted > 1 && (raised || higher > 0f) ? higher + dt : 0f;
            if (dropAfter <= 0f || otherCrime || wanted < 1 || wanted > 1 && (higher <= 0f || higher > SettleTime))
            {
                End();
                return WantedAction.Release;
            }
            if (wanted > 1)
            {
                return WantedAction.PutBack;
            }
            if (!Ran(dt, speed, dropAfter, dropSpeed))
            {
                return WantedAction.None;
            }
            End();
            return WantedAction.Drop;
        }

        bool Ran(float dt, float speed, float dropAfter, float dropSpeed)
        {
            time += dt;
            distance += speed * dt;
            if (time < StretchTime)
            {
                return false;
            }
            stretches.Enqueue((time, distance));
            totalTime += time;
            totalDistance += distance;
            time = distance = 0f;
            while (totalTime - stretches.Peek().Time >= dropAfter)
            {
                (float oldTime, float oldDistance) = stretches.Dequeue();
                totalTime -= oldTime;
                totalDistance -= oldDistance;
            }
            return totalTime >= dropAfter && totalDistance > dropSpeed * totalTime;
        }

        /// <summary>
        /// The highest wanted level was raised while the level is held, so it has to be set to 1 again: the game or another
        /// script does that now and then. A level of 0, such as from a trainer, is left alone.
        /// </summary>
        public bool Raised(int highest) => Holding && highest > 1;

        /// <summary>Stops; true when the level was held.</summary>
        public bool End()
        {
            bool held = Holding;
            Holding = false;
            reported = 0f;
            return held;
        }
    }
}
