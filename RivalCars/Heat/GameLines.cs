using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>
    /// The game's own police lines for events, by speech name, for when there are no voice files. Names and voices are from
    /// https://github.com/DurtyFree/gta-v-data-dumps/blob/master/speeches.json. No game calls.
    /// </summary>
    static class GameLines
    {
        static string[] Of(params string[] kinds) => kinds;

        /// <summary>The game has none for the others.</summary>
        static readonly Dictionary<CopLine, VoiceLine> Lines = new Dictionary<CopLine, VoiceLine>
        {
            [CopLine.Order] = new VoiceLine(Of("STOP_VEHICLE_CAR_MEGAPHONE", "STOP_VEHICLE_GENERIC_MEGAPHONE", "STOP_VEHICLE_CAR_WARNING_MEGAPHONE", "STOP_VEHICLE_GENERIC_WARNING_MEGAPHONE")),
            [CopLine.Ram] = new VoiceLine(Of("MOVE_IN", "GET_HIM")),
            [CopLine.Swipe] = new VoiceLine(Of("MOVE_IN")),
            [CopLine.Block] = new VoiceLine(Of("MOVE_IN")),
            [CopLine.Pit] = new VoiceLine(Of("MOVE_IN")),
            [CopLine.Rammed] = new VoiceLine(Of("CRASH_GENERIC", "GENERIC_CURSE_HIGH")),
            [CopLine.HelicopterThere] = new VoiceLine(Of("SPOT_SUSPECT_CHOPPER_MEGAPHONE")),
            [CopLine.BackupDenied] = new VoiceLine(Of("NEED_SOME_HELP")),
            [CopLine.Backup] = new VoiceLine(Of("REQUEST_BACKUP"), Of("UNIT_RESPONDING_DISPATCH")),
            [CopLine.BackupStrong] = new VoiceLine(Of("REQUEST_NOOSE"), Of("UNIT_RESPONDING_DISPATCH")),
            [CopLine.RoadblockHit] = new VoiceLine(Of("REPORT_SUSPECT_CRASHED_VEHICLE")),
            [CopLine.Takedown] = new VoiceLine(Of("OFFICER_DOWN", "BUDDY_DOWN")),
            [CopLine.LeadTakedown] = new VoiceLine(Of("OFFICER_DOWN", "BUDDY_DOWN")),
            [CopLine.HeatUp] = new VoiceLine(Of("CHASE_VEHICLE_MEGAPHONE")),
            [CopLine.Helicopter] = new VoiceLine(Of("HELI_APPROACHING_DISPATCH")),
            [CopLine.Lost] = new VoiceLine(Of("SUSPECT_LOST")),
            [CopLine.Found] = new VoiceLine(Of("SUSPECT_SPOTTED", "CHASE_VEHICLE_MEGAPHONE")),
            [CopLine.Chase] = new VoiceLine(Of("SUSPECT_SPOTTED")),
            [CopLine.ChaseAgain] = new VoiceLine(Of("SUSPECT_SPOTTED")),
            [CopLine.BustFailed] = new VoiceLine(Of("GENERIC_CURSE_HIGH")),
            [CopLine.Busting] = new VoiceLine(Of("SURROUNDED")),
            [CopLine.Busted] = new VoiceLine(Of("ARREST_PLAYER", "CRIMINAL_APPREHENDED")),
        };

        /// <summary>The one with reports and dispatch lines.</summary>
        const string Reporter = "S_M_Y_COP_01_WHITE_FULL_01";

        /// <summary>Those that have every other line.</summary>
        public static readonly IReadOnlyList<string> Voices = new[]
        {
            Reporter, "S_M_Y_HWAYCOP_01_BLACK_FULL_01", "S_M_Y_COP_01_BLACK_FULL_01", "S_M_Y_HWAYCOP_01_WHITE_FULL_01",
            "S_M_Y_COP_01_WHITE_FULL_02", "S_M_Y_HWAYCOP_01_BLACK_FULL_02", "S_M_Y_COP_01_BLACK_FULL_02", "S_M_Y_HWAYCOP_01_WHITE_FULL_02",
        };

        /// <summary>With no kinds where the game has none.</summary>
        public static VoiceLine Of(CopLine line, bool always)
        {
            VoiceLine own = Lines.TryGetValue(line, out VoiceLine found) ? found : new VoiceLine(Array.Empty<string>());
            return new VoiceLine(own.Kinds, own.Answers) { Always = always };
        }

        /// <summary>From the helicopter.</summary>
        public static bool IsHelicopter(string kind) => kind.Contains("CHOPPER");

        /// <summary>Heard from the car or the helicopter; the others are as on the radio.</summary>
        public static bool IsMegaphone(string kind) => kind.EndsWith("_MEGAPHONE", StringComparison.Ordinal);

        /// <summary>Officers keep theirs, by number.</summary>
        public static string VoiceOf(string kind, int officer) =>
            kind.EndsWith("_DISPATCH", StringComparison.Ordinal) || kind.StartsWith("REPORT_", StringComparison.Ordinal) ? Reporter : Voices[Math.Abs(officer) % Voices.Count];

        /// <summary>How the game plays it: by megaphone, or with no place, however far the officer is.</summary>
        public static string ParamsOf(string kind) => IsHelicopter(kind) ? "SPEECH_PARAMS_FORCE_HELI" : IsMegaphone(kind) ? "SPEECH_PARAMS_FORCE_MEGAPHONE" : "SPEECH_PARAMS_FORCE_FRONTEND";
    }
}
