namespace RadarDetector
{
    /// <summary>An officer's chase of another vehicle: when it starts after clocking, and why it ends. No game calls.</summary>
    sealed class Pursuit
    {
        /// <summary>The target got away this far from the officer, m; a supercar passes a parked one by a few hundred.</summary>
        const float Range = 500f;
        /// <summary>The chase ends with the officer this far from the player, m.</summary>
        const float PlayerRange = 700f;
        /// <summary>Longest chase, and longest wait for the target to pass, s.</summary>
        const float Longest = 90f, LongestWait = 15f;
        /// <summary>A target this close counts as having passed, m.</summary>
        const float Close = 25f;
        /// <summary>Stopped: under this speed, m/s, for this long, s.</summary>
        const float StopSpeed = 2f, StopTime = 3f;

        float time, stopped;

        /// <summary>The officer drives after the target; until it has passed, only the siren is on.</summary>
        public bool Chasing { get; private set; }

        /// <summary>Distances are from the officer, m; speeds m/s, closing toward the officer. Returns why the chase ends, or null.</summary>
        public string Update(float dt, float distance, float closing, float speed, float playerDistance)
        {
            time += dt;
            if (!Chasing && (closing <= 0f || distance < Close || time > LongestWait))
            {
                Chasing = true;
                time = 0f;
            }
            stopped = speed < StopSpeed ? stopped + dt : 0f;
            return stopped > StopTime ? "target stopped"
                : playerDistance > PlayerRange ? "player far away"
                : Chasing && distance > Range ? "target got away"
                : time > Longest ? "time"
                : null;
        }
    }
}
