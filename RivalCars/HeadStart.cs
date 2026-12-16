using System;

namespace RivalCars
{
    /// <summary>A rival that spawned ahead drives slower than the player until they've caught up, then speeds up. No game calls.</summary>
    sealed class HeadStart
    {
        /// <summary>The player has caught up this close, m.</summary>
        const float CaughtUp = 80f;
        /// <summary>It speeds up after this long in any case, s.</summary>
        const float Longest = 45f;
        /// <summary>Lowest speed, m/s, with the player slower or stopped.</summary>
        const float Slowest = 80f / 3.6f;
        /// <summary>Change of speed as the player's changes, m/s².</summary>
        const float Change = 5f;

        readonly float share;
        float time;

        /// <summary>share is the rival's speed as a share of the player's; playerSpeed and Cap are m/s.</summary>
        public HeadStart(float share, float playerSpeed)
        {
            this.share = share;
            Cap = Wanted(playerSpeed);
        }

        /// <summary>The rival's highest speed now.</summary>
        public float Cap { get; private set; }
        public bool Over { get; private set; }

        /// <summary>distance is between the cars, m.</summary>
        public void Update(float dt, float distance, float playerSpeed)
        {
            time += dt;
            if (Over || distance < CaughtUp || time > Longest)
            {
                Over = true;
                Cap = float.MaxValue;
                return;
            }
            Cap += Math.Max(-Change * dt, Math.Min(Change * dt, Wanted(playerSpeed) - Cap));
        }

        float Wanted(float playerSpeed) => Math.Max(Slowest, playerSpeed * share);
    }
}
