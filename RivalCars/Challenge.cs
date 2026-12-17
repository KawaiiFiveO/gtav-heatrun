using System;

namespace RivalCars
{
    enum ChallengeWay { InFront, Behind }

    enum ChallengeStage { Waiting, MovingIn, Holding, Over }

    /// <summary>The rival and the player, as a challenge sees them. Speeds are m/s.</summary>
    struct Meeting
    {
        /// <summary>How far the rival is ahead of the player, and to the right, between the cars' middles, m.</summary>
        public float Lead, Side;
        public float PlayerSpeed, Cruise;
        /// <summary>The player drives on a highway the same way as the rival.</summary>
        public bool Open;
        public bool RoomInFront;
    }

    /// <summary>
    /// A rival coming up from behind matches the player's speed, in front or behind, signals, and drives off after a few
    /// seconds, whatever the player does. No game calls.
    /// </summary>
    sealed class Challenge
    {
        const float Kmh = 1f / 3.6f;
        /// <summary>It starts with the rival up to this far behind the player, m, and this much faster at its cruise speed, m/s.</summary>
        const float Farthest = 150f, Faster = 20f * Kmh;
        /// <summary>The player's lowest speed for one to start, and the rival's lowest during it, m/s; and the longest it tries to reach the player, s.</summary>
        const float Slowest = 60f * Kmh, MoveTime = 20f;
        /// <summary>Places ahead of and behind the player, m, and how close to one counts as in place, in any lane beside theirs.</summary>
        const float FrontLead = 20f, BehindLead = -16f, Close = 9f, CloseSide = 5f;
        /// <summary>This close to the player for this long, m and s, is in place too, as traffic can keep it from its place.</summary>
        const float Near = 40f, NearTime = 4f;
        /// <summary>Speed toward the place, m/s per m left: faster, and the driver would dodge the player's car.</summary>
        const float Approach = 0.22f;
        /// <summary>It passes the player at this much over their speed at least, m/s, and moves over once this far ahead, m.</summary>
        const float PassSpeed = 12f, PassLead = 11f;

        readonly Random random;
        readonly float fastest;
        float time, near, hold;

        /// <summary>No challenge starts with the player over fastest, m/s.</summary>
        public Challenge(Random random, float fastest)
        {
            this.random = random;
            this.fastest = fastest;
        }

        public ChallengeStage Stage { get; private set; }
        public ChallengeWay Way { get; private set; }
        /// <summary>Why it's over.</summary>
        public string Result { get; private set; } = "";
        /// <summary>The rival's highest speed now, m/s.</summary>
        public float Cap { get; private set; } = float.MaxValue;
        /// <summary>The rival keeps to the player's line.</summary>
        public bool LineUp { get; private set; }

        public void Update(float dt, Meeting m)
        {
            switch (Stage)
            {
                case ChallengeStage.Waiting:
                    Wait(m);
                    return;
                case ChallengeStage.MovingIn:
                    time += dt;
                    near = Math.Abs(m.Lead) < Near ? near + dt : 0f;
                    if (!m.Open)
                    {
                        End("left the highway");
                        return;
                    }
                    Match(m);
                    if ((Math.Abs(Left(m)) < Close && Math.Abs(m.Side) < CloseSide) || near > NearTime)
                    {
                        Stage = ChallengeStage.Holding;
                        time = 0f;
                        hold = 3f + 2f * (float)random.NextDouble();
                    }
                    else if (time > MoveTime)
                    {
                        End("didn't reach the player");
                    }
                    return;
                case ChallengeStage.Holding:
                    time += dt;
                    Match(m);
                    if (time > hold)
                    {
                        End("drives off");
                    }
                    return;
            }
        }

        void Wait(Meeting m)
        {
            string no = !m.Open ? "not on a highway the same way" : m.PlayerSpeed < Slowest ? "player slow" : m.PlayerSpeed > fastest ? "player fast"
                : m.Cruise < m.PlayerSpeed + Faster ? "rival slow" : "";
            if (m.Lead > 0f)
            {
                End("passed: " + (no.Length > 0 ? no : "too late"));
            }
            else if (m.Lead > -Farthest && no.Length == 0)
            {
                Way = m.RoomInFront && random.Next(2) == 0 ? ChallengeWay.InFront : ChallengeWay.Behind;
                Stage = ChallengeStage.MovingIn;
                Match(m);
            }
        }

        float Left(Meeting m) => (Way == ChallengeWay.InFront ? FrontLead : BehindLead) - m.Lead;

        void Match(Meeting m)
        {
            bool front = Way == ChallengeWay.InFront, passed = m.Lead > PassLead;
            float toward = Left(m) * Approach;
            Cap = Math.Max(Slowest, m.PlayerSpeed + (front && !passed ? Math.Max(PassSpeed, toward) : toward));
            LineUp = !front || passed;
        }

        public void End(string result)
        {
            Stage = ChallengeStage.Over;
            Result = result;
            Cap = float.MaxValue;
            LineUp = false;
        }
    }
}
