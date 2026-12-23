using System;

namespace RivalCars.Heat
{
    /// <summary>Tells when a police car is out of the chase, and whether the player did it. No game calls.</summary>
    sealed class CopCondition
    {
        /// <summary>Body health lost at once in a crash.</summary>
        const float CrashLoss = 40f;
        /// <summary>m/s.</summary>
        const float Moving = 3f;
        /// <summary>Stopped after a crash, on the roof, and driving on after a crash, s.</summary>
        const float StoppedTime = 3f, RoofTime = 1f, RecoverTime = 2f;

        float lastBody, stopped, onRoof, moving, rammed, shot;
        bool crashed, broken, contact, armed, officerShot;
        float sinceContact = float.MaxValue;

        public CopCondition(float body)
        {
            lastBody = body;
        }

        public bool Disabled { get; private set; }

        /// <summary>Out at the next update, as after a very hard crash.</summary>
        public void Break() => broken = true;

        /// <summary>The player hit the car or the officer since the last update, with a weapon or with their own car.</summary>
        public void Contact(bool weapon)
        {
            sinceContact = 0f;
            contact = true;
            armed = weapon;
        }

        /// <summary>The player's weapons did more of the damage than their car, or killed the officer.</summary>
        public bool ByWeapon => officerShot || shot > rammed || (shot == rammed && armed);

        /// <summary>
        /// True once, when the car is disabled. holding is for a car that has a reason to stand still: beside the player, or
        /// with its officer out.
        /// </summary>
        public bool Update(float dt, float body, float speed, bool upsideDown, bool holding, bool officerDead, HeatConfig config)
        {
            if (Disabled)
            {
                return false;
            }
            if (sinceContact < float.MaxValue)
            {
                sinceContact += dt;
            }
            float loss = Math.Max(0f, lastBody - body);
            if (contact)
            {
                shot += armed ? loss : 0f;
                rammed += armed ? 0f : loss;
                officerShot |= armed && officerDead && body > 0f;
                contact = false;
            }
            crashed |= loss >= CrashLoss;
            lastBody = body;
            onRoof = upsideDown ? onRoof + dt : 0f;
            if (speed > Moving)
            {
                stopped = 0f;
                moving += dt;
                crashed &= moving < RecoverTime;
            }
            else
            {
                moving = 0f;
                stopped = crashed && !holding ? stopped + dt : 0f;
            }
            Disabled = broken || officerDead || body < config.WreckHealth || onRoof >= RoofTime || stopped >= StoppedTime;
            return Disabled;
        }

        /// <summary>The player hit it within TakedownWindow of its end.</summary>
        public bool IsTakedown(HeatConfig config) => Disabled && sinceContact <= config.TakedownWindow;
    }
}
