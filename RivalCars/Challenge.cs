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
        /// <summary>The player drives on a highway the same way as the rival, and isn't wanted.</summary>
        public bool Open;
        public bool RoomInFront, RoomBehind;
    }

    /// <summary>
    /// A rival coming up from behind matches the player's speed, in front or behind, signals, and pulls away: after a few
    /// seconds, or at once when the player speeds up with the rival in place. No game calls.
    /// </summary>
    sealed class Challenge
    {
        const float Kmh = 1f / 3.6f;
        /// <summary>It starts with the rival this far behind the player, m, and this much faster at its cruise speed, m/s.</summary>
        const float Nearest = 25f, Farthest = 150f, Faster = 40f * Kmh;
        /// <summary>It ends under this speed, m/s, or with the rival not in place after this long, s.</summary>
        const float Slowest = 60f * Kmh, MoveTime = 25f;
        /// <summary>The player takes it up by speeding up this much with the rival in place, m/s.</summary>
        const float TakenUp = 20f * Kmh;
        /// <summary>Places ahead of and behind the player, m, and how close to one counts as in place.</summary>
        const float FrontLead = 20f, BehindLead = -12f, Close = 5f, CloseSide = 1.8f;
        /// <summary>Speed toward the place, m/s per m left: faster, and the driver would dodge the player's car.</summary>
        const float Approach = 0.22f;
        /// <summary>It passes the player at this much over their speed at least, m/s, and moves over once this far ahead, m.</summary>
        const float PassSpeed = 12f, PassLead = 11f;

        readonly Random random;
        readonly float fastest;
        float time, hold, startSpeed;

        /// <summary>No challenge with the player over fastest, m/s: the rival keeps its own speed.</summary>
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
            if (Stage == ChallengeStage.Over)
            {
                return;
            }
            if (Stage == ChallengeStage.Waiting)
            {
                if (m.Lead > -Nearest)
                {
                    End("passed with no room or speed for one");
                }
                else if (m.Open && m.Lead > -Farthest && m.PlayerSpeed > Slowest && m.PlayerSpeed <= fastest && m.Cruise > m.PlayerSpeed + Faster && (m.RoomInFront || m.RoomBehind))
                {
                    Way = m.RoomInFront && (!m.RoomBehind || random.Next(2) == 0) ? ChallengeWay.InFront : ChallengeWay.Behind;
                    Stage = ChallengeStage.MovingIn;
                }
                return;
            }
            time += dt;
            if (!m.Open)
            {
                End("left the highway, or wanted");
                return;
            }
            if (m.PlayerSpeed < Slowest)
            {
                End("player slow");
                return;
            }
            if (m.PlayerSpeed > fastest)
            {
                End("player fast");
                return;
            }
            if (Stage == ChallengeStage.Holding && m.PlayerSpeed > startSpeed + TakenUp)
            {
                End("taken up");
                return;
            }
            bool front = Way == ChallengeWay.InFront;
            float left = (front ? FrontLead : BehindLead) - m.Lead, toward = left * Approach;
            bool passed = m.Lead > PassLead;
            Cap = Math.Max(0f, m.PlayerSpeed + (front && !passed ? Math.Max(PassSpeed, toward) : toward));
            LineUp = !front || passed;
            if (Stage == ChallengeStage.MovingIn)
            {
                if (Math.Abs(left) < Close && Math.Abs(m.Side) < CloseSide)
                {
                    Stage = ChallengeStage.Holding;
                    time = 0f;
                    startSpeed = m.PlayerSpeed;
                    hold = front ? 3f + 3f * (float)random.NextDouble() : 2f + 2f * (float)random.NextDouble();
                }
                else if (time > MoveTime)
                {
                    End("not in place in time");
                }
            }
            else if (time > hold)
            {
                End("not taken up");
            }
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
