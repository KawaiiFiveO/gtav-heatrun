using System;
using System.Collections.Generic;

namespace RadarDetector
{
    /// <summary>A source's band, margin at each antenna, dB, and arrow; Id stays the same for the source's life.</summary>
    readonly struct Bogey
    {
        public readonly Band Band;
        public readonly float FrontDb, RearDb;
        public readonly Arrow Arrow;
        public readonly int Id;

        public Bogey(Band band, float frontDb, float rearDb, Arrow arrow, int id = 0)
        {
            Band = band;
            FrontDb = frontDb;
            RearDb = rearDb;
            Arrow = arrow;
            Id = id;
        }

        public float Margin => Math.Max(FrontDb, RearDb);
    }

    /// <summary>
    /// A source's margins, smoothed over SmoothTime; the source counts from 0 dB and stops below −DropDb, held at 0 dB
    /// between. No game calls.
    /// </summary>
    sealed class MarginFilter
    {
        public const float SmoothTime = 0.5f, DropDb = 3f;
        /// <summary>Lowest margin kept, dB; lower, such as none at all, counts as this.</summary>
        const float FloorDb = -60f;

        float front, rear;
        bool started;

        public bool Active { get; private set; }

        public void Reset()
        {
            started = false;
            Active = false;
        }

        public void Update(float dt, float frontDb, float rearDb, out float frontOut, out float rearOut)
        {
            frontDb = Math.Max(FloorDb, float.IsNaN(frontDb) ? FloorDb : frontDb);
            rearDb = Math.Max(FloorDb, float.IsNaN(rearDb) ? FloorDb : rearDb);
            if (!started)
            {
                front = frontDb;
                rear = rearDb;
                started = true;
            }
            else
            {
                float k = Math.Min(1f, dt / SmoothTime);
                front += (frontDb - front) * k;
                rear += (rearDb - rear) * k;
            }
            float margin = Math.Max(front, rear);
            Active = Active ? margin >= -DropDb : margin >= 0f;
            float lift = Active && margin < 0f ? -margin : 0f;
            frontOut = front + lift;
            rearOut = rear + lift;
        }
    }

    /// <summary>What the detector picks up: radar; with a wanted level in Arcade, police; and in a run of HeatRun, its police and speed traps.</summary>
    enum DisplayMode { Radar, AllBogeys, Heat }

    /// <summary>What the display shows in one frame.</summary>
    sealed class DisplayFrame
    {
        /// <summary>None during the power-on sweep.</summary>
        public char? Digit;
        public bool DecimalPoint;
        public int Strength;
        public bool Front, Side, Rear;
        /// <summary>Band lights.</summary>
        public bool Laser, Ka, K;
        /// <summary>Priority source's band.</summary>
        public Band? Band;
        public int Count;
        /// <summary>Priority source's id; -1 with no bogeys.</summary>
        public int Priority = -1;
    }

    /// <summary>No game calls.</summary>
    static class DisplayState
    {
        public const int MaxCount = 9;
        /// <summary>
        /// Flash rate of the priority's arrow, with bogeys on more than one arrow, and of its band, with more than one
        /// band; steady otherwise.
        /// </summary>
        public const float FlashHz = 4f;
        /// <summary>The priority keeps its place until another source scores this much more, dB.</summary>
        public const float PriorityHoldDb = 3f;
        /// <summary>All Bogeys shows A, and Heat H, this long on switching, s.</summary>
        public const float ModeLetterTime = 1f;
        /// <summary>Power-on sweep's fill time, and emptying time, s.</summary>
        public const float SweepHalf = 0.5f;

        /// <summary>
        /// Priority is the strongest bogey, with frontPriorityDb added ahead, by band first outside All Bogeys; held, last
        /// frame's priority id, keeps its place within PriorityHoldDb. time is any clock, s. In Heat, the count is of the police
        /// chasing the player, if any.
        /// </summary>
        public static DisplayFrame Compose(IReadOnlyList<Bogey> bogeys, DisplayMode mode, float modeTime, float time, float frontPriorityDb, int held = -1, int chasing = 0)
        {
            bool allBogeys = mode == DisplayMode.AllBogeys;
            char letter = allBogeys ? 'A' : mode == DisplayMode.Heat ? 'H' : 'R';
            var frame = new DisplayFrame { DecimalPoint = allBogeys };
            int priority = -1;
            float best = float.NegativeInfinity;
            for (int i = 0; i < bogeys.Count; i++)
            {
                Bogey b = bogeys[i];
                if (!(b.Margin >= 0f))
                {
                    continue;
                }
                frame.Count++;
                float score = Score(b, frontPriorityDb, !allBogeys);
                if (score > best)
                {
                    best = score;
                    priority = i;
                }
            }
            for (int i = 0; i < bogeys.Count; i++)
            {
                Bogey b = bogeys[i];
                if (i != priority && b.Id == held && b.Margin >= 0f && Score(b, frontPriorityDb, !allBogeys) >= best - PriorityHoldDb)
                {
                    priority = i;
                    break;
                }
            }
            int count = mode == DisplayMode.Heat && chasing > 0 ? chasing : frame.Count;
            bool switched = mode != DisplayMode.Radar && modeTime < ModeLetterTime;
            frame.Digit = switched || count == 0 ? letter : (char)('0' + Math.Min(MaxCount, count));
            if (priority < 0)
            {
                return frame;
            }

            Bogey top = bogeys[priority];
            frame.Priority = top.Id;
            frame.Band = top.Band;
            frame.Strength = Strength(top);
            bool elsewhere = false, otherBand = false;
            for (int i = 0; i < bogeys.Count; i++)
            {
                Bogey b = bogeys[i];
                if (i != priority && b.Margin >= 0f)
                {
                    Light(frame, b.Arrow, true);
                    Light(frame, b.Band, true);
                    elsewhere |= b.Arrow != top.Arrow;
                    otherBand |= b.Band != top.Band;
                }
            }
            // The priority's arrow and band flash over any other bogey on them.
            bool flash = (time * FlashHz) % 1f < 0.5f;
            Light(frame, top.Arrow, !elsewhere || flash);
            Light(frame, top.Band, !otherBand || flash);
            return frame;
        }

        /// <summary>
        /// Priority score: margin, with frontPriorityDb added for sources ahead; with byBand, Laser before Ka before K
        /// first.
        /// </summary>
        public static float Score(Bogey b, float frontPriorityDb, bool byBand = true)
        {
            float band = !byBand ? 0f : b.Band == Band.Laser ? 2f : b.Band == Band.Ka ? 1f : 0f;
            return band * BandScore + b.Margin + (b.Arrow == Arrow.Front ? frontPriorityDb : 0f);
        }

        /// <summary>Score between bands, more than any margin.</summary>
        const float BandScore = 1000f;

        public static int Strength(Bogey b) => Signal.SegmentsFor(b.Margin);

        /// <summary>Fills to all segments, then empties.</summary>
        public static int SweepStrength(float time)
        {
            if (time < 0f || time >= 2f * SweepHalf)
            {
                return 0;
            }
            float fill = time < SweepHalf ? time / SweepHalf : (2f * SweepHalf - time) / SweepHalf;
            return Math.Min(Signal.Segments, (int)Math.Ceiling(fill * Signal.Segments));
        }

        static void Light(DisplayFrame frame, Arrow arrow, bool on)
        {
            switch (arrow)
            {
                case Arrow.Front: frame.Front = on; break;
                case Arrow.Rear: frame.Rear = on; break;
                default: frame.Side = on; break;
            }
        }

        static void Light(DisplayFrame frame, Band band, bool on)
        {
            switch (band)
            {
                case Band.Laser: frame.Laser = on; break;
                case Band.Ka: frame.Ka = on; break;
                default: frame.K = on; break;
            }
        }
    }

    /// <summary>
    /// Which source sounds, and when its beeps start: when an alert starts, and at once when a new source breaks a mute.
    /// Mute mutes the sources alerting now. The strongest unmuted source sounds; with none, the priority sounds muted. A
    /// muted source that leaves and comes back within ForgetAfter stays muted. No game calls.
    /// </summary>
    sealed class AlertBeeper
    {
        /// <summary>Bogey lock tone at most this often, s.</summary>
        public const float LockInterval = 1f;
        /// <summary>A source out of range this long is forgotten: its mute ends, and it can lock again, s.</summary>
        public const float ForgetAfter = 30f;

        readonly HashSet<int> muted = new HashSet<int>();
        readonly List<int> active = new List<int>();
        readonly HashSet<int> lastActive = new HashSet<int>();
        /// <summary>Sources alerted on, by id, and seconds since each was last in range; one that drops out and comes back is the same signal.</summary>
        readonly Dictionary<int, float> known = new Dictionary<int, float>();
        readonly HashSet<int> activeSet = new HashSet<int>();
        readonly List<int> knownIds = new List<int>();
        float sinceLock = float.MaxValue, sinceNew = float.MaxValue;
        bool alerting;

        /// <summary>Every source alerting is muted.</summary>
        public bool Muted { get; private set; }

        /// <summary>Bogey lock: a source never alerted on before joined an alert already on; at most each LockInterval.</summary>
        public bool Locked { get; private set; }

        /// <summary>A source never alerted on before is in range, the first one included; at most each LockInterval.</summary>
        public bool NewBogey { get; private set; }

        public void Mute()
        {
            muted.UnionWith(active);
        }

        /// <summary>
        /// True when beeps start: an alert starts, or a source breaks a mute. sound is the index in bogeys of the source
        /// that sounds: priority, the display's priority id, unless it's muted; -1 with no alert.
        /// </summary>
        public bool Update(float dt, IReadOnlyList<Bogey> bogeys, float frontPriorityDb, int priority, out int sound)
        {
            active.Clear();
            foreach (Bogey b in bogeys)
            {
                if (b.Margin >= 0f)
                {
                    active.Add(b.Id);
                }
            }
            activeSet.Clear();
            activeSet.UnionWith(active);
            knownIds.Clear();
            knownIds.AddRange(known.Keys);
            foreach (int id in knownIds)
            {
                float away = activeSet.Contains(id) ? 0f : known[id] + dt;
                if (away > ForgetAfter)
                {
                    known.Remove(id);
                    muted.Remove(id);
                }
                else
                {
                    known[id] = away;
                }
            }
            sinceLock = sinceLock == float.MaxValue ? sinceLock : sinceLock + dt;
            sinceNew = sinceNew == float.MaxValue ? sinceNew : sinceNew + dt;
            bool joined = false, added = false;
            foreach (int id in active)
            {
                if (!known.ContainsKey(id))
                {
                    known[id] = 0f;
                    added = true;
                    joined |= lastActive.Count > 0;
                }
            }
            Locked = joined && sinceLock >= LockInterval;
            if (Locked)
            {
                sinceLock = 0f;
            }
            NewBogey = added && sinceNew >= LockInterval;
            if (NewBogey)
            {
                sinceNew = 0f;
            }
            lastActive.Clear();
            lastActive.UnionWith(active);
            int best = -1, bestUnmuted = -1;
            float score = float.NegativeInfinity, unmutedScore = float.NegativeInfinity;
            for (int i = 0; i < bogeys.Count; i++)
            {
                Bogey b = bogeys[i];
                if (!(b.Margin >= 0f))
                {
                    continue;
                }
                float s = b.Id == priority ? float.PositiveInfinity : DisplayState.Score(b, frontPriorityDb);
                if (s > score)
                {
                    score = s;
                    best = i;
                }
                if (!muted.Contains(b.Id) && s > unmutedScore)
                {
                    unmutedScore = s;
                    bestUnmuted = i;
                }
            }
            bool wasMuted = Muted;
            sound = bestUnmuted >= 0 ? bestUnmuted : best;
            Muted = sound >= 0 && bestUnmuted < 0;
            bool started = sound >= 0 && (!alerting || (wasMuted && !Muted));
            alerting = sound >= 0;
            return started;
        }

        /// <summary>start, then quiet from quietAfter, faded over 0.5 s; quiet throughout for a source heard before.</summary>
        public static float LaserVolume(float time, float quietAfter, float start, float quiet, bool heardBefore = false)
        {
            if (heardBefore)
            {
                return quiet;
            }
            float t = Math.Max(0f, Math.Min(1f, (time - quietAfter) / 0.5f));
            return start + (quiet - start) * t;
        }
    }
}
