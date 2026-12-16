using System;
using System.Diagnostics;
using System.Globalization;

namespace RadarDetector
{
    /// <summary>Debug: finds slow frames by the real clock, as game time stands still in them, and this script's own part in them.</summary>
    sealed class FrameWatch
    {
        /// <summary>Frames longer than this are slow, ms.</summary>
        public const double Slow = 100.0;

        readonly Func<double> clock;
        double begun = -1.0, marked, own, longest;
        string part = "";
        int collections;

        public FrameWatch() : this(Stopwatch.StartNew())
        {
        }

        FrameWatch(Stopwatch watch) : this(() => watch.Elapsed.TotalMilliseconds)
        {
        }

        /// <summary>clock is the time now, ms.</summary>
        public FrameWatch(Func<double> clock)
        {
            this.clock = clock;
        }

        /// <summary>Call first in a tick. Describes the frame since the last call if it was slow; otherwise null.</summary>
        public string Begin()
        {
            double now = clock(), frame = now - begun;
            int full = GC.CollectionCount(2), collected = full - collections;
            string slow = begun < 0.0 || frame <= Slow ? null : string.Format(CultureInfo.InvariantCulture,
                "slow frame: {0:0} ms, this script {1:0.0} ms, most in {2} {3:0.0} ms, {4} full garbage collections", frame, own, part, longest, collected);
            begun = marked = now;
            own = longest = 0.0;
            part = "nothing";
            collections = full;
            return slow;
        }

        /// <summary>The time since the last mark was spent on this part.</summary>
        public void Mark(string done)
        {
            double now = clock(), took = now - marked;
            if (took > longest)
            {
                longest = took;
                part = done;
            }
            marked = now;
            own = now - begun;
        }
    }
}
