using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>What police say on the radio or by loudspeaker, least important first.</summary>
    enum CopLine
    {
        Order, Status, Ram, Swipe, Block, Pit, Contact, Rammed, Landed, CarLow, Race, HelicopterLeaves, HelicopterThere, BackupDenied, Backup, BackupStrong,
        Roadblock, RoadblockHit, RoadblockPassed, Takedown, LeadTakedown, HeatUp, Helicopter, GaveUp, Lost, Found, Chase, ChaseAgain, BustFailed, Busting, Busted
    }

    /// <summary>
    /// Which voice file plays, and when. Files are named by kind and number, as in "bBACKUP_REQUEST_Track #7"; an event with
    /// no files of its kinds is silent. No game calls.
    /// </summary>
    sealed class CopVoices
    {
        /// <summary>From a line to its answer, and longest time a line waits for others, ms.</summary>
        const int AnswerMs = 250, WaitMs = 4000;
        const string NumberMark = "_Track";

        /// <summary>Kinds of files of an event. Those that name streets, places, directions, or cars aren't here.</summary>
        sealed class Line
        {
            public readonly string[] Kinds;
            /// <summary>Said after it, one of each step, by the dispatcher and the officer in turns.</summary>
            public readonly string[][] Answers;
            /// <summary>Said each time, however short the time since the last one.</summary>
            public bool Always;

            public Line(string[] kinds, params string[][] answers)
            {
                Kinds = kinds;
                Answers = answers;
            }
        }

        static string[] Of(params string[] kinds) => kinds;

        static readonly Dictionary<CopLine, Line> Lines = new Dictionary<CopLine, Line>
        {
            [CopLine.Order] = new Line(Of("bREQUEST_SURRENDER_GENERIC", "bREQUEST_SURRENDER_REPEAT", "bREQUEST_SURRENDER_EXCESSIVE_SPEEDING")),
            [CopLine.Status] = new Line(Of("bCONTROL_BUSTING_FAILED_STATUS_REQUEST_P1"), Of("bBUSTING_FAILED_STATUS_REQUEST_P2")),
            [CopLine.Ram] = new Line(Of("bRAM_ATTEMPT_STARTED", "bRAM_ATTEMPT_STARTED_LOUDHAILER")),
            [CopLine.Swipe] = new Line(Of("bGRIND_ATTEMPT_STARTED")),
            [CopLine.Block] = new Line(Of("bBLOCK_ATTEMPT_STARTED")),
            [CopLine.Pit] = new Line(Of("bPIT_ATTEMPT_STARTED")),
            [CopLine.Contact] = new Line(Of("bRAM_ATTEMPT_FINISHED", "bCOLLISION_COP_TO_PLAYER_AGGRESSION")),
            [CopLine.Rammed] = new Line(Of("bCOLLISION_PLAYER_TO_COP_AGGRESSION", "bREQUEST_SURRENDER_POLICE_COLLISION"), Of("bCOLLISION_CONTROL_CONFIRMATION")),
            [CopLine.Landed] = new Line(Of("bPLAYER_JUMPED")),
            [CopLine.CarLow] = new Line(Of("bCOLLISION_HEALTH_LOW_PLAYER")),
            [CopLine.Race] = new Line(Of("bCHASE_TIMED_THREATEN_RACING")) { Always = true },
            [CopLine.HelicopterLeaves] = new Line(Of("bHELICOPTER_DEPARTS"), Of("bCONTROL_CONFIRMATION_HELI")) { Always = true },
            [CopLine.HelicopterThere] = new Line(Of("bHELICOPTER_ARRIVES"), Of("bCONTROL_CONFIRMATION_HELI")) { Always = true },
            [CopLine.BackupDenied] = new Line(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_NEGATIVE")),
            [CopLine.Backup] = new Line(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_AFFIRMATIVE")) { Always = true },
            [CopLine.BackupStrong] = new Line(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_AFFIRMATIVE_UPGRADED")) { Always = true },
            [CopLine.Roadblock] = new Line(Of("bCONTROL_ROADBLOCK_PROPS_SETUP_HIGHWAY_PATROL"), Of("bGENERIC_CONFIRMATION")) { Always = true },
            [CopLine.RoadblockHit] = new Line(Of("bROADBLOCK_PROPS_HIT_STILL_GOING")) { Always = true },
            [CopLine.RoadblockPassed] = new Line(Of("bROADBLOCK_PROPS_AVOIDED")) { Always = true },
            [CopLine.Takedown] = new Line(Of("bPATROL_CAR_DISABLED_GENERIC"), Of("bCONTROL_GENERIC_CONFIRMATION")),
            [CopLine.LeadTakedown] = new Line(Of("bPATROL_CAR_DISABLED_GENERIC"), Of("bCONTROL_NEW_LEAD_CAR_REQUIRED"), Of("bNEW_LEAD_CAR_AVAILABLE")),
            [CopLine.HeatUp] = new Line(Of("bESCALATION")) { Always = true },
            [CopLine.Helicopter] = new Line(Of("bHELICOPTER_DISPATCHED"), Of("bHELICOPTER_DISPATCHED_CONTROL")) { Always = true },
            [CopLine.GaveUp] = new Line(Of("bCONTROL_ESCAPED_COOLDOWN_GENERIC"), Of("bESCAPED_COOLDOWN_GENERIC")) { Always = true },
            [CopLine.Lost] = new Line(Of("bLOST_GENERIC"), Of("bSEARCH_STARTED_GENERIC")) { Always = true },
            [CopLine.Found] = new Line(Of("bFOUND_GENERIC", "bFOUND_GENERIC_HIGH", "bFOUND_LOUDHAILER"), Of("bCONTROL_FOUND_GENERIC")) { Always = true },
            [CopLine.Chase] = new Line(Of("bPURSUIT_START_GENERIC"), Of("bCONTROL_PURSUIT_START_GENERIC", "bCONTROL_PURSUIT_START_GENERIC_NIGHT")) { Always = true },
            [CopLine.ChaseAgain] = new Line(Of("bPURSUIT_START_SAME_DAY_OR_NIGHT"), Of("bPURSUIT_START_SAME_DAY_OR_NIGHT_CONTROL_GENERIC")) { Always = true },
            [CopLine.BustFailed] = new Line(Of("bBUSTING_FAILED_P1"), Of("bCONTROL_BUSTING_FAILED_GENERIC")),
            [CopLine.Busting] = new Line(Of("bBUSTING")),
            [CopLine.Busted] = new Line(Of("bBUSTED"), Of("bPURSUIT_END_SURRENDER")) { Always = true },
        };

        /// <summary>By kind, its files, and those not played yet in this round, in a random order.</summary>
        readonly Dictionary<string, List<string>> files, left;
        readonly Random random;
        /// <summary>By line, game time it was wanted at, and last said at, ms.</summary>
        readonly Dictionary<CopLine, int> wanted = new Dictionary<CopLine, int>(), said = new Dictionary<CopLine, int>();
        /// <summary>Still to come after the last line.</summary>
        readonly Queue<string[]> answers = new Queue<string[]>();
        CopLine last;
        bool wasPlaying;
        int free;

        /// <summary>names are those of the files there, without their extension.</summary>
        public CopVoices(IEnumerable<string> names, Random random)
        {
            this.random = random;
            var used = new HashSet<string>(Kinds);
            files = names.GroupBy(KindOf).Where(g => used.Contains(g.Key)).ToDictionary(g => g.Key, g => g.ToList());
            left = files.Keys.ToDictionary(k => k, k => new List<string>());
        }

        /// <summary>Every kind of file that's used.</summary>
        public static IEnumerable<string> Kinds => Lines.Values.SelectMany(l => l.Kinds.Concat(l.Answers.SelectMany(a => a))).Distinct();

        /// <summary>Files that can play.</summary>
        public int Count => files.Values.Sum(f => f.Count);

        public static string KindOf(string name)
        {
            int at = name.IndexOf(NumberMark, StringComparison.OrdinalIgnoreCase);
            return at < 0 ? name : name.Substring(0, at);
        }

        public void Want(int now, CopLine line) => wanted[line] = now;

        /// <summary>Leaves out lines that wait, and answers.</summary>
        public void Clear()
        {
            wanted.Clear();
            answers.Clear();
        }

        /// <summary>
        /// Call each frame, with whether a line plays now. Gives the file to play, or null. An arrest cuts off other lines; the
        /// rest wait for their end. A line's answers follow it, unless a more important line waits.
        /// </summary>
        public string Next(int now, bool playing, HeatConfig config)
        {
            if (wasPlaying && !playing)
            {
                free = now;
            }
            wasPlaying = playing;
            foreach (CopLine late in wanted.Where(w => now - w.Value > WaitMs || now < w.Value || IsRepeat(w.Key, now, config)).Select(w => w.Key).ToList())
            {
                wanted.Remove(late);
            }
            bool arrest = wanted.ContainsKey(CopLine.Busted);
            if (playing && !arrest)
            {
                return null;
            }
            // The game's time starts over when a save is loaded.
            int quiet = now < free ? int.MaxValue : now - free;
            if (wanted.Keys.Any(w => w > last))
            {
                answers.Clear();
            }
            if (answers.Count > 0)
            {
                if (quiet < AnswerMs)
                {
                    return null;
                }
                string answer = Pick(answers.Dequeue());
                if (answer != null)
                {
                    return answer;
                }
                answers.Clear();
            }
            if (wanted.Count == 0 || (!arrest && quiet < config.VoicePause * 1000f))
            {
                return null;
            }
            CopLine line = wanted.Keys.Max();
            wanted.Remove(line);
            string file = Pick(Lines[line].Kinds);
            if (file != null)
            {
                said[line] = now;
                last = line;
                answers.Clear();
                foreach (string[] answer in Lines[line].Answers)
                {
                    answers.Enqueue(answer);
                }
            }
            return file;
        }

        bool IsRepeat(CopLine line, int now, HeatConfig config) =>
            !Lines[line].Always && said.TryGetValue(line, out int at) && now >= at && now - at < (line == CopLine.Order ? config.VoiceOrders : line == CopLine.Status ? config.VoiceStatus : config.VoiceRepeat) * 1000f;

        /// <summary>One of any of the kinds, each file once before any comes again; null for no files.</summary>
        string Pick(string[] kinds)
        {
            List<string> there = kinds.Where(files.ContainsKey).ToList();
            if (there.Count == 0)
            {
                return null;
            }
            // Kinds with more files come more often.
            int at = random.Next(there.Sum(k => files[k].Count));
            string kind = there.First(k => (at -= files[k].Count) < 0);
            List<string> rest = left[kind];
            if (rest.Count == 0)
            {
                rest.AddRange(files[kind].OrderBy(f => random.Next()));
            }
            string file = rest[rest.Count - 1];
            rest.RemoveAt(rest.Count - 1);
            return file;
        }
    }
}
