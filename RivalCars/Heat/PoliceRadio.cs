using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What police with no sight of the player hear from those who see them: a place now and then, and a bit off. No game calls.</summary>
    sealed class PoliceRadio
    {
        /// <summary>From the first sight of a chase to the first report, ms.</summary>
        const int FirstMs = 1500;
        /// <summary>Between the places different cars go to, m.</summary>
        const float Apart = 25f;

        readonly Random random;
        int next = -1;

        public PoliceRadio(Random random)
        {
            this.random = random;
        }

        /// <summary>A report was made in this chase.</summary>
        public bool Heard { get; private set; }

        /// <summary>Where the player was at the last report, by which the road is known.</summary>
        public Vector3 Seen { get; private set; }

        /// <summary>The player's at the last report, m/s.</summary>
        public Vector3 Velocity { get; private set; }

        /// <summary>Where they were said to be.</summary>
        public Vector3 Place { get; private set; }

        /// <summary>True with a new report. seen is whether any police see the player now; every is s, and error the most a report is off, m.</summary>
        public bool Update(int now, bool seen, Vector3 player, Vector3 velocity, float every, float error)
        {
            if (!seen)
            {
                return false;
            }
            if (next < 0)
            {
                next = now + FirstMs;
            }
            if (now < next)
            {
                return false;
            }
            next = now + (int)(every * 1000f);
            Heard = true;
            Seen = player;
            Velocity = velocity;
            Place = player + Around((float)(random.NextDouble() * Math.PI * 2.0), error * (0.3f + 0.7f * (float)random.NextDouble()));
            return true;
        }

        /// <summary>Where a car goes by the last report, so that they don't all go to the same place.</summary>
        public Vector3 PlaceFor(int cop)
        {
            const float GoldenAngle = 2.39996f;
            return Place + Around(cop * GoldenAngle, Apart);
        }

        /// <summary>For the next chase.</summary>
        public void Clear()
        {
            next = -1;
            Heard = false;
        }

        static Vector3 Around(float angle, float away) => new Vector3((float)Math.Cos(angle) * away, (float)Math.Sin(angle) * away, 0f);
    }
}
