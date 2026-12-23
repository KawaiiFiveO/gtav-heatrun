using System;

namespace RivalCars.Heat
{
    /// <summary>When the police helicopter is around: for a limited time, then not for a while. No game calls.</summary>
    sealed class HeliShift
    {
        /// <summary>From the start of a chase, at least, s.</summary>
        const float First = 15f;
        float rest = First, coming;

        /// <summary>Called over the radio, and not there yet.</summary>
        public bool Coming { get; private set; }

        public bool On { get; private set; }

        /// <summary>s.</summary>
        public float Left { get; private set; }

        /// <summary>
        /// chase is one at a Heat level with a helicopter; looking is while police are after the player or search for them. It
        /// comes delay after it's called, stays for time, and is called again after every, s.
        /// </summary>
        public void Update(float dt, bool chase, bool looking, float time, float every, float delay)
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
            if (Coming)
            {
                coming -= dt;
                if (!looking)
                {
                    End(First);
                }
                else if (coming <= 0f)
                {
                    Coming = false;
                    On = true;
                    Left = time;
                }
                return;
            }
            rest = Math.Max(chase ? 0f : First, rest - dt);
            if (chase && rest <= 0f)
            {
                Coming = true;
                coming = delay;
            }
        }

        public void End(float every)
        {
            On = Coming = false;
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
