using System;

namespace RivalCars
{
    /// <summary>Strength and size of a tag over a car. No game calls.</summary>
    sealed class TagFade
    {
        /// <summary>s.</summary>
        const float FadeTime = 0.25f;
        /// <summary>At full strength this long after the car was last in view, ms.</summary>
        const int HoldMs = 400;
        /// <summary>Smallest change in size, as a share; smaller ones make text shimmer.</summary>
        const float SizeStep = 0.03f;

        int seenAt;
        bool holds;
        float size;

        /// <summary>0 to 1.</summary>
        public float Shown { get; private set; }

        public void Hide()
        {
            Shown = 0f;
            holds = false;
        }

        /// <summary>Call each frame. now is game time, ms.</summary>
        public void Update(int now, float dt, bool seen)
        {
            if (seen)
            {
                seenAt = now;
                holds = true;
            }
            holds &= now - seenAt <= HoldMs;
            Shown = Math.Max(0f, Math.Min(1f, Shown + (holds ? dt : -dt) / FadeTime));
        }

        /// <summary>The size to draw at, in steps.</summary>
        public float Size(float wanted)
        {
            if (Shown <= 0f || Math.Abs(wanted - size) >= size * SizeStep)
            {
                size = wanted;
            }
            return size;
        }
    }
}
