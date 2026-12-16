using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars
{
    /// <summary>Picks names at random, each once until every name in the list had its turn; then it starts over. No game calls.</summary>
    sealed class NameRound
    {
        readonly Random random;
        readonly HashSet<string> used;

        /// <summary>used has the names from this round so far.</summary>
        public NameRound(Random random, IEnumerable<string> used)
        {
            this.random = random;
            this.used = new HashSet<string>(used, StringComparer.OrdinalIgnoreCase);
        }

        public IEnumerable<string> Used => used;

        /// <summary>A name that had no turn yet, and isn't busy; null for none. It has had its turn once Use is called.</summary>
        public RivalName Pick(IReadOnlyCollection<RivalName> names, ICollection<string> busy)
        {
            List<RivalName> free = names.Where(n => !busy.Contains(n.Name)).ToList(), left = free.Where(n => !used.Contains(n.Name)).ToList();
            if (left.Count == 0)
            {
                used.Clear();
                left = free;
            }
            return left.Count > 0 ? left[random.Next(left.Count)] : null;
        }

        public void Use(RivalName name) => used.Add(name.Name);
    }
}
