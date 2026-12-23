using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Which police cars go after rivals during a race: one each, the closest. No game calls.</summary>
    static class RivalChase
    {
        /// <summary>A rival farther than Range from a police car isn't chased; one chased is let go past Lost, m.</summary>
        public const float Range = 200f, Lost = 350f;

        /// <summary>
        /// Pairs of a police car and a rival, by index. police are those free to go, rivals those with none after them, and
        /// most is how many can go.
        /// </summary>
        public static List<(int Cop, int Rival)> Share(IReadOnlyList<Vector3> police, IReadOnlyList<Vector3> rivals, int most)
        {
            var shared = new List<(int Cop, int Rival)>();
            var pairs = from c in Enumerable.Range(0, police.Count)
                        from r in Enumerable.Range(0, rivals.Count)
                        let distance = police[c].DistanceTo(rivals[r])
                        where distance <= Range
                        orderby distance
                        select (Cop: c, Rival: r);
            foreach ((int cop, int rival) in pairs)
            {
                if (shared.Count < most && !shared.Any(s => s.Cop == cop || s.Rival == rival))
                {
                    shared.Add((cop, rival));
                }
            }
            return shared;
        }
    }
}
