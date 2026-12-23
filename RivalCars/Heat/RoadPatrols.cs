using System;

namespace RivalCars.Heat
{
    /// <summary>
    /// When police on patrol are put on the player's own road ahead: around the middle of a race, and every few km outside one.
    /// No game calls.
    /// </summary>
    sealed class RoadPatrols
    {
        /// <summary>Ahead of the player: at least this far, m, and by their speed, s.</summary>
        const float Nearest = 550f, AheadTime = 7f;
        /// <summary>Part of a race before them, at random between both; and none this close to its goal, m.</summary>
        const float RaceFrom = 0.4f, RaceTo = 0.6f, Finish = 700f;
        /// <summary>Least part of the usual distance between them.</summary>
        const float LeastRest = 0.5f;

        readonly Random random;
        /// <summary>The player's driving up to the next ones, m.</summary>
        float left;

        public RoadPatrols(Random random)
        {
            this.random = random;
        }

        /// <summary>length is the race's, m.</summary>
        public void StartRace(float length) => left = length * BackupWaves.Between(random, RaceFrom, RaceTo);

        /// <summary>The next ones are up to every, m, past a place this far ahead of the player, m, such as that of the last ones.</summary>
        public void Rest(float every, float ahead = 0f) => left = ahead + every * BackupWaves.Between(random, LeastRest, 1f);

        /// <summary>The player drove distance, m.</summary>
        public void Drive(float distance) => left = Math.Max(0f, left - distance);

        /// <summary>How far ahead of the player to put them now, m; null for not now. speed is the player's, m/s; toGoal is null with no race on.</summary>
        public float? Due(float speed, float? toGoal)
        {
            float ahead = Math.Max(Nearest, speed * AheadTime);
            return left > ahead || toGoal - ahead < Finish ? (float?)null : ahead;
        }
    }
}
