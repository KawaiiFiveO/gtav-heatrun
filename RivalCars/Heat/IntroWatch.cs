using System;
using System.Globalization;

namespace RivalCars.Heat
{
    /// <summary>What IntroWatch looks at in a frame.</summary>
    struct IntroFrame
    {
        public bool HudHidden, MinimapDrawn;
        /// <summary>The camera on the screen; -1 for the game's.</summary>
        public int Camera;
        public int Gear;
        /// <summary>0.2 at idle to 1 at the limiter.</summary>
        public float Revs;
        /// <summary>s.</summary>
        public float Length;
    }

    /// <summary>For logs: what changes from frame to frame in a part of a duel's start animation, to find what flickers. No game calls.</summary>
    sealed class IntroWatch
    {
        /// <summary>Where OutRunGauge's rev lamp flashes, by default.</summary>
        const float Red = 0.95f;
        /// <summary>Times the frame before.</summary>
        const float Uneven = 1.5f;

        readonly string part;
        readonly int camera;
        IntroFrame last;
        int frames, hidden, hudChanges, minimap, cameraChanges, others, gears, reds, uneven;
        float longest, total;
        string other;

        /// <summary>camera is the one that should show; -1 for the game's.</summary>
        public IntroWatch(string part, int camera)
        {
            this.part = part;
            this.camera = camera;
        }

        /// <summary>Call each frame. describe is for the first camera that shouldn't show.</summary>
        public void Update(IntroFrame frame, Func<int, string> describe)
        {
            if (frames > 0)
            {
                hudChanges += frame.HudHidden != last.HudHidden ? 1 : 0;
                cameraChanges += frame.Camera != last.Camera ? 1 : 0;
                gears += frame.Gear != last.Gear ? 1 : 0;
                reds += frame.Revs >= Red && last.Revs < Red ? 1 : 0;
                uneven += frame.Length > last.Length * Uneven ? 1 : 0;
            }
            if (frame.Camera != camera)
            {
                others++;
                other = other ?? describe(frame.Camera);
            }
            frames++;
            hidden += frame.HudHidden ? 1 : 0;
            minimap += frame.MinimapDrawn ? 1 : 0;
            longest = Math.Max(longest, frame.Length);
            total += frame.Length;
            last = frame;
        }

        public string Describe()
        {
            if (frames == 0)
            {
                return I($"intro: {part}, no frames");
            }
            return I($"intro: {part}, {frames} frames; HUD hidden in {hidden}, changed {hudChanges} times; minimap drawn in {minimap}; camera changed {cameraChanges} times, another in {others}{(other == null ? "" : ", first " + other)}; ")
                + I($"gear changed {gears} times, into the red {reds} times; frames {total / frames * 1000f:0.0} ms on average, longest {longest * 1000f:0} ms, {uneven} over {Uneven} times the one before");
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
