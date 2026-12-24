using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>A frame of a run, as ChaseCalls needs it.</summary>
    struct CallView
    {
        public bool Chase;
        /// <summary>Length of the chase, s.</summary>
        public float ChaseTime;
        /// <summary>The run car's health, and the busted meter, 0 to 1.</summary>
        public float Car, Bust;
        /// <summary>The player is in the air; and in a race.</summary>
        public bool InAir, Race;
        /// <summary>A helicopter is there; and it sees the player.</summary>
        public bool Helicopter, HelicopterSees;
        /// <summary>Any police see the player; and distance of the nearest police car, m.</summary>
        public bool PlayerSeen;
        public float Nearest;
        /// <summary>In this frame, a police car drove into the player, or the player into one.</summary>
        public bool Contact, Rammed;
        /// <summary>An attack that began in this frame; null for none.</summary>
        public CopMove? Attack;
    }

    /// <summary>What police have to say about a run as it goes on; CopVoices picks what's said. No game calls.</summary>
    sealed class ChaseCalls
    {
        /// <summary>Under this share of the run car's health, police call it out; and they order the player to stop from this close, m.</summary>
        const float LowCar = 0.3f, OrderRange = 60f;
        /// <summary>The busted meter has to fill to this before police say so, 0 to 1.</summary>
        const float BustingFrom = 0.1f;
        /// <summary>Police call out a landing after this long in the air, s.</summary>
        const float LongJump = 1.2f;
        /// <summary>From this Heat level, backup is of stronger units; and the last car left is denied it with this long to the next wave, s.</summary>
        const int StrongFrom = 4;
        const float FarWave = 15f;

        /// <summary>Said already, until it's over: the helicopter sees the player, the run car is nearly wrecked, an arrest, and a race.</summary>
        bool helicopterSaw, carLow, busting, raceSeen;
        float inAir;
        /// <summary>In this run.</summary>
        int chases;

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            helicopterSaw = carLow = busting = raceSeen = false;
            inAir = 0f;
            chases = 0;
        }

        /// <summary>The player was busted or wasted.</summary>
        public void Lose() => busting = false;

        /// <summary>Call each frame of a run.</summary>
        public List<CopLine> Update(float dt, CallView view, HeatConfig config)
        {
            var lines = new List<CopLine>();
            helicopterSaw &= view.Helicopter;
            if (view.Helicopter && view.HelicopterSees && !helicopterSaw)
            {
                helicopterSaw = true;
                lines.Add(CopLine.HelicopterThere);
            }
            bool low = view.Car < LowCar;
            if (low && !carLow && view.Chase)
            {
                lines.Add(CopLine.CarLow);
            }
            carLow = low;
            if (!busting && view.Bust >= BustingFrom)
            {
                busting = true;
                lines.Add(CopLine.Busting);
            }
            else if (busting && view.Bust <= 0f)
            {
                busting = false;
                if (view.Chase)
                {
                    lines.Add(CopLine.BustFailed);
                }
            }
            bool landed = !view.InAir && inAir >= LongJump;
            inAir = view.InAir ? inAir + dt : 0f;
            raceSeen &= view.Race;
            if (!view.Chase)
            {
                return lines;
            }
            if (landed)
            {
                lines.Add(CopLine.Landed);
            }
            if (view.Race && !raceSeen && view.PlayerSeen)
            {
                raceSeen = true;
                lines.Add(CopLine.Race);
            }
            if (view.Contact)
            {
                lines.Add(CopLine.Contact);
            }
            if (view.Rammed)
            {
                lines.Add(CopLine.Rammed);
            }
            if (view.Attack is CopMove move)
            {
                lines.Add(move == CopMove.Pit ? CopLine.Pit : move == CopMove.Block ? CopLine.Block : move == CopMove.Swipe ? CopLine.Swipe : CopLine.Ram);
            }
            if (config.VoiceOrders > 0f && !busting && view.PlayerSeen && view.Nearest < OrderRange)
            {
                lines.Add(CopLine.Order);
            }
            if (config.VoiceStatus > 0f && !busting && view.ChaseTime > config.VoiceStatus)
            {
                lines.Add(CopLine.Status);
            }
            return lines;
        }

        /// <summary>Null for no change, and an escape.</summary>
        public CopLine? Of(PursuitChange change)
        {
            switch (change)
            {
                case PursuitChange.Started:
                    return chases++ > 0 ? CopLine.ChaseAgain : CopLine.Chase;
                case PursuitChange.Found:
                    return CopLine.Found;
                case PursuitChange.Lost:
                    return CopLine.Lost;
                case PursuitChange.GaveUp:
                    return CopLine.GaveUp;
                default:
                    return null;
            }
        }

        public static CopLine Backup(int heat) => heat >= StrongFrom ? CopLine.BackupStrong : CopLine.Backup;

        /// <summary>others are the police cars left; nextWave is the time to the next ones at least, s.</summary>
        public static CopLine Takedown(int others, bool chase, float nextWave) =>
            others == 1 && chase && nextWave > FarWave ? CopLine.BackupDenied : others > 0 ? CopLine.LeadTakedown : CopLine.Takedown;
    }
}
