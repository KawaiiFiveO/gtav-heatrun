using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>A rival in the list on the HUD. No game calls.</summary>
    sealed class RivalRow
    {
        public string Name, Car;
        /// <summary>In the race, 1 for first; 0 for a rival that's not in it.</summary>
        public int Place;
        /// <summary>How far the player is ahead, m; below 0 behind.</summary>
        public float Lead;
        /// <summary>At the goal already.</summary>
        public bool Done;

        /// <summary>
        /// Rivals of a race by place, which count the player, who isn't among them. own and Left are distances to the goal, m;
        /// those at the goal keep the order given.
        /// </summary>
        public static IReadOnlyList<RivalRow> Order(float own, IEnumerable<(string Name, string Car, float Left, bool Done)> rivals)
        {
            List<RivalRow> rows = rivals.OrderBy(r => r.Done ? 0 : 1).ThenBy(r => r.Done ? 0f : r.Left)
                .Select(r => new RivalRow { Name = r.Name, Car = r.Car, Lead = r.Left - own, Done = r.Done }).ToList();
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Place = i + 1 + (!rows[i].Done && rows[i].Lead >= 0f ? 1 : 0);
            }
            return rows;
        }

        /// <summary>All of the race's rivals first, then others near the player, up to most in all.</summary>
        public static List<RivalRow> Shown(IReadOnlyList<RivalRow> race, IEnumerable<RivalRow> near, int most) => race.Concat(near).Take(Math.Max(most, race.Count)).ToList();
    }
}
