using System;

namespace RivalCars.Heat
{
    enum Pursuit { Patrol, Chase, Escaping }

    enum PursuitChange { None, Started, Lost, Found, Escaped }

    /// <summary>Whether police are after the player, from whether any of them sees the player. No game calls.</summary>
    sealed class PursuitState
    {
        float unseen;

        public Pursuit State { get; private set; }

        /// <summary>0 to 1; full is an escape.</summary>
        public float Escape { get; private set; }

        /// <summary>Time in sight since the chase started, s; kept after an escape until the next chase.</summary>
        public float ChaseTime { get; private set; }

        /// <summary>In this chase; kept as ChaseTime is.</summary>
        public int Takedowns { get; private set; }

        /// <summary>An escape starts after lostAfter with no one seeing the player, s, and takes escapeTime, s.</summary>
        public PursuitChange Update(float dt, bool seen, float lostAfter, float escapeTime)
        {
            if (seen)
            {
                Pursuit before = State;
                unseen = Escape = 0f;
                if (before == Pursuit.Patrol)
                {
                    ChaseTime = 0f;
                    Takedowns = 0;
                }
                State = Pursuit.Chase;
                ChaseTime += dt;
                return before == Pursuit.Patrol ? PursuitChange.Started : before == Pursuit.Escaping ? PursuitChange.Found : PursuitChange.None;
            }
            switch (State)
            {
                case Pursuit.Chase:
                    unseen += dt;
                    ChaseTime += dt;
                    if (unseen < lostAfter)
                    {
                        return PursuitChange.None;
                    }
                    State = Pursuit.Escaping;
                    return PursuitChange.Lost;
                case Pursuit.Escaping:
                    Escape = Math.Min(1f, Escape + dt / Math.Max(0.1f, escapeTime));
                    if (Escape < 1f)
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
            unseen = Escape = 0f;
        }
    }
}
