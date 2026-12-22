using System;

namespace RivalCars
{
    enum ChallengeWay { InFront, Behind }

    enum ChallengeStage { Waiting, MovingIn, Holding, Over }

    /// <summary>Speeds are m/s.</summary>
    struct Meeting
    {
        /// <summary>Rival's distance ahead of the player, and to the right, m.</summary>
        public float Lead, Side;
        public float PlayerSpeed, Cruise;
        /// <summary>Player is on a highway, going the same way.</summary>
        public bool Open;
        public bool RoomInFront;
    }

    /// <summary>A rival matches the player's speed, in front or behind, then drives off, whatever the player does. No game calls.</summary>
    sealed class Challenge
    {
        public const string DrivesOff = "drives off";
        const float Kmh = 1f / 3.6f;
        /// <summary>Farthest behind the player for a start, m, and least speed over theirs, m/s.</summary>
        const float Farthest = 150f, Faster = 20f * Kmh;
        /// <summary>Lowest speed of the player for a start, and of the rival during it, m/s; and longest approach, s.</summary>
        const float Slowest = 60f * Kmh, MoveTime = 20f;
        /// <summary>Places ahead and behind, m, and how close counts as in place.</summary>
        const float FrontLead = 20f, BehindLead = -16f, Close = 9f, CloseSide = 5f;
        /// <summary>Also in place once this close, m, for this long, s: traffic can block its place.</summary>
        const float Near = 40f, NearTime = 4f;
        /// <summary>m/s per m left; the driver dodges the player's car at a faster approach.</summary>
        const float Approach = 0.22f;
        /// <summary>Least speed over the player's to pass, m/s, and lead before moving over, m.</summary>
        const float PassSpeed = 12f, PassLead = 11f;

        readonly Random random;
        readonly float fastest;
        float time, near, hold;

        /// <summary>fastest is the player's highest speed for a start, m/s.</summary>
        public Challenge(Random random, float fastest)
        {
            this.random = random;
            this.fastest = fastest;
        }

        public ChallengeStage Stage { get; private set; }
        public ChallengeWay Way { get; private set; }
        public string Result { get; private set; } = "";
        /// <summary>m/s.</summary>
        public float Cap { get; private set; } = float.MaxValue;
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
                        End(DrivesOff);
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
