using System;

namespace RivalCars.Heat
{
    /// <summary>When the police helicopter is around: for a limited time, then not for a while. No game calls.</summary>
    sealed class HeliShift
    {
        /// <summary>From the start of a chase, at least, s.</summary>
        const float First = 15f;
        float rest = First;

        public bool On { get; private set; }

        /// <summary>s.</summary>
        public float Left { get; private set; }

        /// <summary>
        /// chase is one at a Heat level with a helicopter; looking is while police are after the player or search for them. It
        /// stays for time, and comes again after every, s.
        /// </summary>
        public void Update(float dt, bool chase, bool looking, float time, float every)
        {
            if (On)
            {
                Left -= dt;
                if (Left <= 0f || !looking)
                {
                    End(every);
                }
                return;
            }
            rest = Math.Max(chase ? 0f : First, rest - dt);
            if (chase && rest <= 0f)
            {
                On = true;
                Left = time;
            }
        }

        public void End(float every)
        {
            On = false;
            Left = 0f;
            rest = Math.Max(First, every);
        }

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            End(First);
        }
    }
}
