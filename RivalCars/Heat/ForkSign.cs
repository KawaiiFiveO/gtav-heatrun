using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What the HUD shows at a fork of a duel or free race: both roads, or the one that's picked. No game calls.</summary>
    struct ForkSign
    {
        public string Left, Right;
        /// <summary>The road that ends at the fork.</summary>
        public MapRoad From;
        /// <summary>-1 for the left road, 1 for the right: the one that's picked, or on the player's side while they choose; 0 for neither.</summary>
        public int Side;
        public bool Picked;
        /// <summary>To the fork once it's picked; before, from the first car to where it picks, m.</summary>
        public float Distance;
        /// <summary>The rival that chooses; empty for the player.</summary>
        public string Chooser;

        /// <summary>
        /// Names of a fork's two roads, from hashes of the names along each, in order. Where both start with the same one, the
        /// first that only that road leads to, or the same name with the roads' directions, or their sides for two that go the same way.
        /// </summary>
        public static (string Left, string Right) NamesOf(IReadOnlyList<uint> left, IReadOnlyList<uint> right, Vector3 leftWay, Vector3 rightWay, Func<uint, string> nameOf)
        {
            uint First(IReadOnlyList<uint> names, IReadOnlyList<uint> others) =>
                names.Count == 0 ? 0 : others.Count == 0 || names[0] != others[0] ? names[0] : names.FirstOrDefault(n => !others.Contains(n)) is uint own && own != 0 ? own : names[0];
            uint l = First(left, right), r = First(right, left);
            string leftName = l == 0 ? "" : nameOf(l), rightName = r == 0 ? "" : nameOf(r);
            if (l == r)
            {
                foreach (int points in new[] { 4, 8 })
                {
                    string leftPoint = PointOf(leftWay, points), rightPoint = PointOf(rightWay, points);
                    if (leftPoint != rightPoint)
                    {
                        return ((leftName + " " + leftPoint).Trim(), (rightName + " " + rightPoint).Trim());
                    }
                }
                return ((leftName + " Left").Trim(), (rightName + " Right").Trim());
            }
            return (leftName.Length > 0 ? leftName : "Left", rightName.Length > 0 ? rightName : "Right");
        }

        /// <summary>The nearest of 4 or 8 points of the compass.</summary>
        static string PointOf(Vector3 way, int points)
        {
            string[] names = { "North", "Northeast", "East", "Southeast", "South", "Southwest", "West", "Northwest" };
            int point = (int)Math.Round(Math.Atan2(way.X, way.Y) / (2.0 * Math.PI) * points);
            return names[(point + points) % points * (8 / points)];
        }
    }

    /// <summary>Sounds as a fork's signs come up, and as one is picked, once each for a fork. No game calls.</summary>
    sealed class ForkSounds
    {
        MapRoad from;
        bool picked;

        /// <summary>Call each frame, with null for no sign.</summary>
        public RunSound Next(ForkSign? sign)
        {
            // A sign can be gone for a moment, such as with the player off the route.
            if (!(sign is ForkSign shown) || (shown.From == from && shown.Picked == picked))
            {
                return RunSound.None;
            }
            from = shown.From;
            picked = shown.Picked;
            return picked ? RunSound.ForkPicked : RunSound.Fork;
        }

        /// <summary>For another race.</summary>
        public void Clear()
        {
            from = null;
            picked = false;
        }
    }
}
