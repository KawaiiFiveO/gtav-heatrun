using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>
    /// Lines that name the player's car, from voices-addon.zip, for some of the events of CopVoices. tools/cop-voices/pack_voices.py
    /// packs the kinds here. No game calls.
    /// </summary>
    static class CarVoices
    {
        const string Start = "vPURSUIT_START_VL_VEHICLE", Request = "bCONTROL_VEHICLE_REQUEST", Name = "vPURSUIT_START_VEHICLE", Order = "vREQUEST_SURRENDER_MAKE",
            Whole = "vCONTROL_PURSUIT_START_VL_VEHICLE_NIGHT", FirstHalf = "bCONTROL_PURSUIT_START_VL_UNIT", SecondHalf = "vCONTROL_PURSUIT_START_VL_VEHICLE";

        /// <summary>Between the names of two files that are one sentence.</summary>
        public const char Joint = '|';

        static readonly VoiceLine[] Starts =
        {
            new VoiceLine(new[] { Start }, new[] { Whole }),
            new VoiceLine(new[] { Start }, new[] { FirstHalf }),
            new VoiceLine(new[] { "bPURSUIT_START_GENERIC" }, new[] { Request }, new[] { Name }),
        };

        static readonly VoiceLine SpareStart = new VoiceLine(new[] { Start }, new[] { "bCONTROL_PURSUIT_START_GENERIC", "bCONTROL_PURSUIT_START_GENERIC_NIGHT" });

        /// <summary>
        /// Each event has one of its lines, of those with files for every step, equally often. The dispatcher's answers are apart, as a
        /// car has one whole sentence, and as many joined ones as there are first halves.
        /// </summary>
        public static readonly Dictionary<CopLine, VoiceLine[]> Lines = new Dictionary<CopLine, VoiceLine[]>
        {
            [CopLine.Chase] = Starts,
            [CopLine.ChaseAgain] = Starts,
            [CopLine.Order] = new[] { new VoiceLine(new[] { Order }) },
        };

        /// <summary>For an event with none of those, as for a car that only officers name.</summary>
        public static readonly Dictionary<CopLine, VoiceLine> Spare = new Dictionary<CopLine, VoiceLine>
        {
            [CopLine.Chase] = SpareStart,
            [CopLine.ChaseAgain] = SpareStart,
        };

        /// <summary>By kind, the files for a car; there is every file in the pack.</summary>
        public static Dictionary<string, List<string>> Files(VoiceCars cars, VoiceCar car, IEnumerable<string> there)
        {
            var files = new Dictionary<string, List<string>>();
            if (car == null)
            {
                return files;
            }
            var all = new HashSet<string>(there);
            foreach (string kind in new[] { Start, Name, Order, Whole })
            {
                files[kind] = cars.Files(car, kind).Where(all.Contains).ToList();
            }
            files[Request] = all.Where(f => CopVoices.KindOf(f) == Request).ToList();
            List<string> ends = cars.Files(car, SecondHalf).Where(all.Contains).ToList();
            files[FirstHalf] = all.Where(f => CopVoices.KindOf(f) == FirstHalf).SelectMany(f => ends.Select(e => f + Joint + e)).ToList();
            return files.Where(f => f.Value.Count > 0).ToDictionary(f => f.Key, f => f.Value);
        }
    }
}
