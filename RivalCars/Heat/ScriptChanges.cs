using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>Debug: the game's scripts that started or stopped lately, by thread. No game calls.</summary>
    sealed class ScriptChanges
    {
        const int KeptMs = 250;

        readonly List<(int At, string What)> changes = new List<(int At, string What)>();
        IReadOnlyDictionary<int, string> last;

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            changes.Clear();
            last = null;
        }

        /// <summary>Call each frame of a run, with names of running scripts by thread ID.</summary>
        public void Update(int now, IReadOnlyDictionary<int, string> threads)
        {
            changes.RemoveAll(c => now - c.At > KeptMs);
            if (last != null)
            {
                changes.AddRange(last.Where(t => !threads.ContainsKey(t.Key)).OrderBy(t => t.Key).Select(t => (now, I($"{t.Value} {t.Key} stopped"))));
                changes.AddRange(threads.Where(t => !last.ContainsKey(t.Key)).OrderBy(t => t.Key).Select(t => (now, I($"{t.Value} {t.Key} started"))));
            }
            last = threads;
        }

        /// <summary>Oldest first, with ms since each was seen.</summary>
        public string Describe(int now) =>
            changes.Count == 0 ? "none" : string.Join(", ", changes.Select(c => I($"{c.What} {now - c.At} ms ago")));

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
