using System;

namespace RivalCars.Heat
{
    enum SlowMove { Close, Ram, Block }

    /// <summary>
    /// What a police car driven by the game does near a slow player: rams, or gets in front, in turns with the game's chase,
    /// which only follows. A stopped player is blocked, not rammed, to be busted. No game calls.
    /// </summary>
    sealed class SlowTactics
    {
        /// <summary>Farther from the player, the game's chase catches up, m.</summary>
        const float Range = 70f;
        /// <summary>km/h.</summary>
        const float Stopped = 12f;
        /// <summary>Longest time of each move, s; and share of AttackEvery between them, shorter than on the freeway.</summary>
        const float RamTime = 6f, BlockTime = 8f, RestShare = 0.5f;
        const double RamChance = 0.65;

        readonly HeatConfig config;
        readonly Random random;
        float time, rest;

        public SlowTactics(HeatConfig config, Random random)
        {
            this.config = config;
            this.random = random;
        }

        public SlowMove Move { get; private set; }

        public bool Attacking => Move != SlowMove.Close;

        /// <summary>attacker is one of those that can attack now.</summary>
        public void Update(float dt, float playerKmh, float distance, bool attacker, bool touching, int heat)
        {
            time += dt;
            rest = Math.Max(0f, rest - dt);
            SlowMove next = Choose(playerKmh, distance, attacker, touching);
            if (next == Move)
            {
                return;
            }
            if (next == SlowMove.Close)
            {
                rest = config.AttackEvery[heat] * RestShare;
            }
            Move = next;
            time = 0f;
        }

        public void Stop()
        {
            Move = SlowMove.Close;
            time = 0f;
        }

        SlowMove Choose(float playerKmh, float distance, bool attacker, bool touching)
        {
            bool stopped = playerKmh < Stopped;
            if (distance > Range)
            {
                return SlowMove.Close;
            }
            switch (Move)
            {
                case SlowMove.Ram:
                    return touching || stopped || time > RamTime ? SlowMove.Close : Move;
                case SlowMove.Block:
                    return time > BlockTime && !stopped ? SlowMove.Close : Move;
            }
            if (!attacker || rest > 0f)
            {
                return SlowMove.Close;
            }
            return !stopped && random.NextDouble() < RamChance ? SlowMove.Ram : SlowMove.Block;
        }
    }
}
