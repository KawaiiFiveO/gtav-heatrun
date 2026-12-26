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

    /// <summary>An event's lines, by kinds, of which one is said.</summary>
    sealed class VoiceLine
    {
        public readonly string[] Kinds;
        /// <summary>Said after it, one of each step, by the dispatcher and the officer in turns.</summary>
        public readonly string[][] Answers;
        /// <summary>Said each time, however short the time since the last one.</summary>
        public bool Always;

        public VoiceLine(string[] kinds, params string[][] answers)
        {
            Kinds = kinds;
            Answers = answers;
        }
    }

    /// <summary>
    /// Which voice file plays, and when. Files are named by kind and number, as in "bBACKUP_REQUEST_Track #7"; an event with
    /// no files of its kinds is silent. The kinds aren't those that name streets, places, directions, or cars; those with
    /// the player's car are in CarVoices. With the game's own lines, GameLines, a kind is one, and the game picks among its recordings. No game calls.
    /// </summary>
    sealed class CopVoices
    {
        /// <summary>From a line to its answer, and longest time a line waits for others, ms.</summary>
        const int AnswerMs = 250, WaitMs = 4000;
        const string NumberMark = "_Track";

        static string[] Of(params string[] kinds) => kinds;

        static readonly Dictionary<CopLine, VoiceLine> Lines = new Dictionary<CopLine, VoiceLine>
        {
            [CopLine.Order] = new VoiceLine(Of("bREQUEST_SURRENDER_GENERIC", "bREQUEST_SURRENDER_REPEAT", "bREQUEST_SURRENDER_EXCESSIVE_SPEEDING")),
            [CopLine.Status] = new VoiceLine(Of("bCONTROL_BUSTING_FAILED_STATUS_REQUEST_P1"), Of("bBUSTING_FAILED_STATUS_REQUEST_P2")),
            [CopLine.Ram] = new VoiceLine(Of("bRAM_ATTEMPT_STARTED", "bRAM_ATTEMPT_STARTED_LOUDHAILER")),
            [CopLine.Swipe] = new VoiceLine(Of("bGRIND_ATTEMPT_STARTED")),
            [CopLine.Block] = new VoiceLine(Of("bBLOCK_ATTEMPT_STARTED")),
            [CopLine.Pit] = new VoiceLine(Of("bPIT_ATTEMPT_STARTED")),
            [CopLine.Contact] = new VoiceLine(Of("bRAM_ATTEMPT_FINISHED", "bCOLLISION_COP_TO_PLAYER_AGGRESSION")),
            [CopLine.Rammed] = new VoiceLine(Of("bCOLLISION_PLAYER_TO_COP_AGGRESSION", "bREQUEST_SURRENDER_POLICE_COLLISION"), Of("bCOLLISION_CONTROL_CONFIRMATION")),
            [CopLine.Landed] = new VoiceLine(Of("bPLAYER_JUMPED")),
            [CopLine.CarLow] = new VoiceLine(Of("bCOLLISION_HEALTH_LOW_PLAYER")),
            [CopLine.Race] = new VoiceLine(Of("bCHASE_TIMED_THREATEN_RACING")) { Always = true },
            [CopLine.HelicopterLeaves] = new VoiceLine(Of("bHELICOPTER_DEPARTS"), Of("bCONTROL_CONFIRMATION_HELI")) { Always = true },
            [CopLine.HelicopterThere] = new VoiceLine(Of("bHELICOPTER_ARRIVES"), Of("bCONTROL_CONFIRMATION_HELI")) { Always = true },
            [CopLine.BackupDenied] = new VoiceLine(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_NEGATIVE")),
            [CopLine.Backup] = new VoiceLine(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_AFFIRMATIVE")) { Always = true },
            [CopLine.BackupStrong] = new VoiceLine(Of("bBACKUP_REQUEST"), Of("bCONTROL_BACKUP_REQUEST_AFFIRMATIVE_UPGRADED")) { Always = true },
            [CopLine.Roadblock] = new VoiceLine(Of("bCONTROL_ROADBLOCK_PROPS_SETUP_HIGHWAY_PATROL"), Of("bGENERIC_CONFIRMATION")) { Always = true },
            [CopLine.RoadblockHit] = new VoiceLine(Of("bROADBLOCK_PROPS_HIT_STILL_GOING")) { Always = true },
            [CopLine.RoadblockPassed] = new VoiceLine(Of("bROADBLOCK_PROPS_AVOIDED")) { Always = true },
            [CopLine.Takedown] = new VoiceLine(Of("bPATROL_CAR_DISABLED_GENERIC"), Of("bCONTROL_GENERIC_CONFIRMATION")),
            [CopLine.LeadTakedown] = new VoiceLine(Of("bPATROL_CAR_DISABLED_GENERIC"), Of("bCONTROL_NEW_LEAD_CAR_REQUIRED"), Of("bNEW_LEAD_CAR_AVAILABLE")),
            [CopLine.HeatUp] = new VoiceLine(Of("bESCALATION")) { Always = true },
            [CopLine.Helicopter] = new VoiceLine(Of("bHELICOPTER_DISPATCHED"), Of("bHELICOPTER_DISPATCHED_CONTROL")) { Always = true },
            [CopLine.GaveUp] = new VoiceLine(Of("bCONTROL_ESCAPED_COOLDOWN_GENERIC"), Of("bESCAPED_COOLDOWN_GENERIC")) { Always = true },
            [CopLine.Lost] = new VoiceLine(Of("bLOST_GENERIC"), Of("bSEARCH_STARTED_GENERIC")) { Always = true },
            [CopLine.Found] = new VoiceLine(Of("bFOUND_GENERIC", "bFOUND_GENERIC_HIGH", "bFOUND_LOUDHAILER"), Of("bCONTROL_FOUND_GENERIC")) { Always = true },
            [CopLine.Chase] = new VoiceLine(Of("bPURSUIT_START_GENERIC"), Of("bCONTROL_PURSUIT_START_GENERIC", "bCONTROL_PURSUIT_START_GENERIC_NIGHT")) { Always = true },
            [CopLine.ChaseAgain] = new VoiceLine(Of("bPURSUIT_START_SAME_DAY_OR_NIGHT"), Of("bPURSUIT_START_SAME_DAY_OR_NIGHT_CONTROL_GENERIC")) { Always = true },
            [CopLine.BustFailed] = new VoiceLine(Of("bBUSTING_FAILED_P1"), Of("bCONTROL_BUSTING_FAILED_GENERIC")),
            [CopLine.Busting] = new VoiceLine(Of("bBUSTING")),
            [CopLine.Busted] = new VoiceLine(Of("bBUSTED"), Of("bPURSUIT_END_SURRENDER")) { Always = true },
        };

        /// <summary>By kind.</summary>
        readonly Dictionary<string, List<string>> files;
        readonly ISet<string> heard;
        /// <summary>Some events have files that name the player's car.</summary>
        readonly bool named;
        string latest;
        readonly IReadOnlyDictionary<CopLine, VoiceLine> lines;
        readonly Random random;
        /// <summary>By line, game time it was wanted at, and last said at, ms.</summary>
        readonly Dictionary<CopLine, int> wanted = new Dictionary<CopLine, int>(), said = new Dictionary<CopLine, int>();
        /// <summary>Still to come after the last line.</summary>
        readonly Queue<string[]> answers = new Queue<string[]>();
        CopLine last;
        bool wasPlaying;
        int free;

        /// <summary>names are those of the files there, without their extension; heard has those played already, and is kept up to date. carFiles is CarVoices.Files.</summary>
        public CopVoices(IEnumerable<string> names, Random random, ISet<string> heard = null, IReadOnlyDictionary<string, List<string>> carFiles = null) : this(names, random, Lines, heard)
        {
            foreach (KeyValuePair<string, List<string>> kind in carFiles ?? new Dictionary<string, List<string>>())
            {
                files[kind.Key] = kind.Value;
                named = true;
            }
        }

        CopVoices(IEnumerable<string> names, Random random, IReadOnlyDictionary<CopLine, VoiceLine> lines, ISet<string> heard)
        {
            this.random = random;
            this.heard = heard ?? new HashSet<string>();
            this.lines = lines;
            var used = new HashSet<string>(KindsOf(lines));
            files = names.GroupBy(KindOf).Where(g => used.Contains(g.Key)).ToDictionary(g => g.Key, g => g.ToList());
        }

        /// <summary>Every kind of file that's used.</summary>
        public static IEnumerable<string> Kinds => KindsOf(Lines);

        /// <summary>With the game's own lines.</summary>
        public static CopVoices OfGame(Random random)
        {
            // Those the game has no line for are silent, and the rest repeat as the files do.
            Dictionary<CopLine, VoiceLine> lines = Lines.ToDictionary(l => l.Key, l => GameLines.Of(l.Key, l.Value.Always));
            return new CopVoices(KindsOf(lines), random, lines, null);
        }

        static IEnumerable<string> KindsOf(IReadOnlyDictionary<CopLine, VoiceLine> lines) => lines.Values.SelectMany(l => l.Kinds.Concat(l.Answers.SelectMany(a => a))).Distinct();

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
        /// With inCar, the player is in the car that lines can name.
        /// </summary>
        public string Next(int now, bool playing, HeatConfig config, bool inCar = false)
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
            VoiceLine voice = inCar && named ? NamedLine(line, line == CopLine.Order ? config.VoiceCarOrders : line == CopLine.ChaseAgain ? config.VoiceCarChaseAgain : config.VoiceCarChase) ?? lines[line] : lines[line];
            string file = Pick(voice.Kinds);
            if (file != null)
            {
                said[line] = now;
                last = line;
                answers.Clear();
                foreach (string[] answer in voice.Answers)
                {
                    answers.Enqueue(answer);
                }
            }
            return file;
        }

        /// <summary>In share of the events, one that names the car; null for none.</summary>
        VoiceLine NamedLine(CopLine line, float share)
        {
            if (!CarVoices.Lines.TryGetValue(line, out VoiceLine[] all) || random.NextDouble() >= share)
            {
                return null;
            }
            bool IsThere(VoiceLine l) => l.Answers.Concat(new[] { l.Kinds }).All(step => step.Any(files.ContainsKey));
            VoiceLine[] there = all.Where(IsThere).ToArray();
            return there.Length > 0 ? there[random.Next(there.Length)] : CarVoices.Spare.TryGetValue(line, out VoiceLine spare) && IsThere(spare) ? spare : null;
        }

        bool IsRepeat(CopLine line, int now, HeatConfig config) =>
            !lines[line].Always && said.TryGetValue(line, out int at) && now >= at && now - at < (line == CopLine.Order ? config.VoiceOrders : line == CopLine.Status ? config.VoiceStatus : config.VoiceRepeat) * 1000f;

        /// <summary>One of any of the kinds, at random of those not heard yet; once all were, they start over. Null for no files.</summary>
        string Pick(string[] kinds)
        {
            List<string> all = kinds.Where(files.ContainsKey).SelectMany(k => files[k]).ToList(), rest = all.Where(f => !heard.Contains(f)).ToList();
            if (all.Count == 0)
            {
                return null;
            }
            if (rest.Count == 0)
            {
                heard.ExceptWith(all);
                // Not the same one twice in a row.
                rest = all.Count > 1 ? all.Where(f => f != latest).ToList() : all;
            }
            latest = rest[random.Next(rest.Count)];
            heard.Add(latest);
            return latest;
        }
    }
}
