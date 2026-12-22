using System;

namespace RivalCars.Heat
{
    enum Pursuit { Patrol, Chase, Cooldown }

    enum PursuitChange { None, Started, Lost, Found, Escaped }

    /// <summary>Whether police are after the player, from whether any of them sees the player. No game calls.</summary>
    sealed class PursuitState
    {
        /// <summary>Cooldown starts once no one has seen the player for this long, s.</summary>
        const float LostAfter = 1f;
        float unseen;

        public Pursuit State { get; private set; }

        /// <summary>0 to 1; full is an escape.</summary>
        public float Cooldown { get; private set; }

        /// <summary>Time in sight since the chase started, s; kept after an escape until the next chase.</summary>
        public float ChaseTime { get; private set; }

        /// <summary>In this chase; kept as ChaseTime is.</summary>
        public int Takedowns { get; private set; }

        /// <summary>cooldownTime is the Heat level's, s.</summary>
        public PursuitChange Update(float dt, bool seen, float cooldownTime)
        {
            if (seen)
            {
                Pursuit before = State;
                unseen = Cooldown = 0f;
                if (before == Pursuit.Patrol)
                {
                    ChaseTime = 0f;
                    Takedowns = 0;
                }
                State = Pursuit.Chase;
                ChaseTime += dt;
                return before == Pursuit.Patrol ? PursuitChange.Started : before == Pursuit.Cooldown ? PursuitChange.Found : PursuitChange.None;
            }
            switch (State)
            {
                case Pursuit.Chase:
                    unseen += dt;
                    ChaseTime += dt;
                    if (unseen < LostAfter)
                    {
                        return PursuitChange.None;
                    }
                    State = Pursuit.Cooldown;
                    return PursuitChange.Lost;
                case Pursuit.Cooldown:
                    Cooldown = Math.Min(1f, Cooldown + dt / Math.Max(0.1f, cooldownTime));
                    if (Cooldown < 1f)
                    {
                        return PursuitChange.None;
                    }
                    End();
                    return PursuitChange.Escaped;
                default:
                    return PursuitChange.None;
            }
        }

        public void Takedown()
        {
            if (State != Pursuit.Patrol)
            {
                Takedowns++;
            }
        }

        public void End()
        {
            State = Pursuit.Patrol;
            unseen = Cooldown = 0f;
        }
    }
}
