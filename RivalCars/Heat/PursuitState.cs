using System;

namespace RivalCars.Heat
{
    /// <summary>Searching is after an escape, while police still look for the player.</summary>
    enum Pursuit { Patrol, Chase, Escaping, Searching }

    enum PursuitChange { None, Started, Lost, Found, Escaped, GaveUp }

    /// <summary>Whether police are after the player, from whether any of them sees the player. No game calls.</summary>
    sealed class PursuitState
    {
        float unseen, searched;

        public Pursuit State { get; private set; }

        /// <summary>No police are after the player, though they may still search.</summary>
        public bool Free => State == Pursuit.Patrol || State == Pursuit.Searching;

        /// <summary>0 to 1; full is an escape.</summary>
        public float Escape { get; private set; }

        /// <summary>Time in sight since the chase started, s; kept after an escape until the next chase.</summary>
        public float ChaseTime { get; private set; }

        /// <summary>In this chase; kept as ChaseTime is.</summary>
        public int Takedowns { get; private set; }

        /// <summary>
        /// An escape starts after lostAfter with no one seeing the player, s, and takes escapeTime, s; police search for
        /// searchTime, s, from its start. seen is a sight that starts a chase, or goes on with one.
        /// </summary>
        public PursuitChange Update(float dt, bool seen, float lostAfter, float escapeTime, float searchTime)
        {
            if (seen)
            {
                Pursuit before = State;
                bool fresh = Free;
                unseen = Escape = searched = 0f;
                if (fresh)
                {
                    ChaseTime = 0f;
                    Takedowns = 0;
                }
                State = Pursuit.Chase;
                ChaseTime += dt;
                return fresh ? PursuitChange.Started : before == Pursuit.Escaping ? PursuitChange.Found : PursuitChange.None;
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
                    searched += dt;
                    Escape = Math.Min(1f, Escape + dt / Math.Max(0.1f, escapeTime));
                    if (Escape < 1f)
                    {
                        return PursuitChange.None;
                    }
                    Escape = 0f;
                    State = Pursuit.Searching;
                    return PursuitChange.Escaped;
                case Pursuit.Searching:
                    searched += dt;
                    if (searched < searchTime)
                    {
                        return PursuitChange.None;
                    }
                    End();
                    return PursuitChange.GaveUp;
                default:
                    return PursuitChange.None;
            }
        }

        public void Takedown()
        {
            if (!Free)
            {
                Takedowns++;
            }
        }

        public void End()
        {
            State = Pursuit.Patrol;
            unseen = Escape = searched = 0f;
        }
    }
}
