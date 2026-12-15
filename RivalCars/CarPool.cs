using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars
{
    /// <summary>A car rivals can use. Top is its top speed, km/h, with no speed setting.</summary>
    sealed class PoolCar
    {
        public int Hash;
        public string Name = "";
        public bool AddOn;
        public float Top;
    }

    /// <summary>The cars rivals can use, and the choice of one. No game calls.</summary>
    sealed class CarPool
    {
        /// <summary>Matching cars are this close to the player's top speed, as a share; the next is tried with fewer than Least cars.</summary>
        static readonly float[] Close = { 0.08f, 0.12f, 0.18f };
        const int Least = 3;
        /// <summary>Chance of an add-on car with a random choice, when there are both kinds.</summary>
        const double AddOnShare = 0.5;

        public List<PoolCar> Cars { get; } = new List<PoolCar>();

        /// <summary>
        /// A car for a rival. To match, one close to the player's top speed, and another model than the player's where there is
        /// one; playerTop of 0 is no car to match. Otherwise any, half of them add-ons. Null with no cars.
        /// </summary>
        public PoolCar Pick(Random random, bool match, int playerHash, float playerTop)
        {
            if (Cars.Count == 0)
            {
                return null;
            }
            if (match && playerTop > 0f)
            {
                return Any(random, Matching(playerHash, playerTop));
            }
            List<PoolCar> addOns = Cars.Where(c => c.AddOn).ToList(), game = Cars.Where(c => !c.AddOn).ToList();
            return addOns.Count > 0 && (game.Count == 0 || random.NextDouble() < AddOnShare) ? Any(random, addOns) : Any(random, game);
        }

        public List<PoolCar> Matching(int playerHash, float playerTop)
        {
            List<PoolCar> others = Cars.Where(c => c.Hash != playerHash).ToList();
            if (others.Count == 0)
            {
                return Cars;
            }
            foreach (float share in Close)
            {
                List<PoolCar> near = others.Where(c => Math.Abs(c.Top - playerTop) <= playerTop * share).ToList();
                if (near.Count >= Least)
                {
                    return near;
                }
            }
            return others.OrderBy(c => Math.Abs(c.Top - playerTop)).Take(Least).ToList();
        }

        static PoolCar Any(Random random, List<PoolCar> cars) => cars[random.Next(cars.Count)];
    }
}
