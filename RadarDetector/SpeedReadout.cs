using System;

namespace RadarDetector
{
    enum SpeedUnit { Kph, Mph }

    /// <summary>
    /// Speed readout below the display: a locked speed flashes, then holds; a live reading shows until readings stop,
    /// with a locked speed over it. No game calls.
    /// </summary>
    sealed class SpeedReadout
    {
        /// <summary>Locked speed shows this long, flashes included, s.</summary>
        public const float HoldTime = 4f;
        /// <summary>Each flash is on, then off, this long, s.</summary>
        public const float FlashHalf = 0.25f;
        public const int Flashes = 3;
        /// <summary>Live reading shows this long after the last; longer than a clocking check, s.</summary>
        public const float LiveTime = 0.5f;
        const float MsToKmh = 3.6f, MsToMph = 2.23694f;

        int locked, live;
        float lockedLeft, liveLeft;

        /// <summary>Speed to show, or -1 for none.</summary>
        public int Value => lockedLeft > 0f ? locked : liveLeft > 0f ? live : -1;

        /// <summary>Digits are lit; off between flashes.</summary>
        public bool DigitsLit
        {
            get
            {
                if (lockedLeft <= 0f)
                {
                    return true;
                }
                float t = HoldTime - lockedLeft;
                return t >= Flashes * 2f * FlashHalf || t % (2f * FlashHalf) < FlashHalf;
            }
        }

        public static int InUnit(float metersPerSecond, SpeedUnit unit) =>
            (int)Math.Round(metersPerSecond * (unit == SpeedUnit.Mph ? MsToMph : MsToKmh));

        public void Update(float dt)
        {
            lockedLeft = Math.Max(0f, lockedLeft - dt);
            liveLeft = Math.Max(0f, liveLeft - dt);
        }

        public void Lock(int value)
        {
            locked = value;
            lockedLeft = HoldTime;
        }

        public void Live(int value)
        {
            live = value;
            liveLeft = LiveTime;
        }

        public void Clear()
        {
            lockedLeft = liveLeft = 0f;
        }
    }
}
