using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars
{
    /// <summary>Rivals that come for duels only, one after another, and again from the first after the last. No game calls.</summary>
    sealed class DuelTurns
    {
        IReadOnlyList<string> names = Array.Empty<string>();
        int turn;

        /// <summary>In order; empty for duels with any rival. Setting them starts at the first.</summary>
        public IReadOnlyList<string> Names
        {
            get => names;
            set
            {
                names = value;
                turn = 0;
            }
        }

        public bool Any => names.Count > 0;

        /// <summary>Whose turn it is; empty with no names.</summary>
        public string Next => Any ? names[turn] : "";

        public bool Has(string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);

        public bool IsNext(string name) => Any && Next.Equals(name, StringComparison.OrdinalIgnoreCase);

        /// <summary>A duel with a rival started; the turn passes on if it was theirs.</summary>
        public void Use(string name)
        {
            if (IsNext(name))
            {
                turn = (turn + 1) % names.Count;
            }
        }
    }
}
