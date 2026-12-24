using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Debug: which of the game's scripts run in the frames where the game's minimap is back, compared to the rest of the run.</summary>
    sealed class ScriptWatch
    {
        const int SampleMs = 1000;

        /// <summary>By script, times it was running with the minimap back, and in the other samples.</summary>
        readonly Dictionary<string, (int Back, int Other)> seen = new Dictionary<string, (int Back, int Other)>();
        int back, others, nextSample;

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            seen.Clear();
            back = others = nextSample = 0;
        }

        /// <summary>Call each frame of a run. running is called with the minimap back, and otherwise once a second.</summary>
        public void Update(int now, bool minimapBack, Func<IEnumerable<string>> running)
        {
            if (!minimapBack && now < nextSample)
            {
                return;
            }
            foreach (string script in running().Distinct())
            {
                seen.TryGetValue(script, out (int Back, int Other) times);
                seen[script] = minimapBack ? (times.Back + 1, times.Other) : (times.Back, times.Other + 1);
            }
            if (minimapBack)
            {
                back++;
            }
            else
            {
                others++;
                nextSample = now + SampleMs;
            }
        }

        /// <summary>Every script that ran with the minimap back, those that ran less in the rest of the run first; null if it never was.</summary>
        public string Describe()
        {
            if (back == 0)
            {
                return null;
            }
            IEnumerable<string> scripts = seen.Where(s => s.Value.Back > 0)
                .Select(s => (Name: s.Key, Then: Percent(s.Value.Back, back), Else: Percent(s.Value.Other, others)))
                .OrderByDescending(s => s.Then - s.Else).ThenBy(s => s.Name, StringComparer.Ordinal)
                .Select(s => I($"{s.Name} {s.Then}/{s.Else}"));
            return I($"game's minimap back in {back} frames; scripts running then/otherwise, % of {back} and {others} samples: ") + string.Join(", ", scripts);
        }

        /// <summary>Names of the game's running scripts; one with several threads comes several times.</summary>
        public static List<string> Running()
        {
            var names = new List<string>();
            Function.Call(Hash.SCRIPT_THREAD_ITERATOR_RESET);
            int thread;
            while ((thread = Function.Call<int>(Hash.SCRIPT_THREAD_ITERATOR_GET_NEXT_THREAD_ID)) != 0)
            {
                names.Add(Function.Call<string>(Hash.GET_NAME_OF_SCRIPT_WITH_THIS_ID, thread) ?? "");
            }
            return names;
        }

        static int Percent(int part, int of) => of == 0 ? 0 : (int)Math.Round(100.0 * part / of);

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
