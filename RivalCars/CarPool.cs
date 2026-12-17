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
        /// <summary>In the INI's Models or Exclude.</summary>
        public bool Listed, Excluded;
        /// <summary>Not a car that's used without Models.</summary>
        public bool OnlyListed;
        public float Top;
    }

    /// <summary>The cars rivals can use, and the choice of one. No game calls.</summary>
    sealed class CarPool
    {
        /// <summary>Matching cars are this close to the player's top speed, as a share; the next is tried with fewer than Least cars.</summary>
        static readonly float[] Close = { 0.08f, 0.12f, 0.18f };
        const int Least = 3;

        public List<PoolCar> Cars { get; } = new List<PoolCar>();

        /// <summary>
        /// A car for a rival, from those the settings allow. To match, one that's close to the player's top speed when driven at
        /// the style's pace, a share of its own top speed, and another model than the player's where there is one; playerTop of 0
        /// is no car to match. Otherwise any, with AddOnShare of them add-ons. Null with no cars.
        /// </summary>
        public PoolCar Pick(Random random, Config config, int playerHash, float playerTop, float pace)
        {
            List<PoolCar> addOns = Cars.Where(c => !c.Excluded && (c.Listed || (!c.OnlyListed && c.AddOn && config.AddOnCars))).ToList(),
                game = Cars.Where(c => !c.Excluded && !c.Listed && !c.OnlyListed && !c.AddOn && config.GameCars).ToList();
            if (addOns.Count + game.Count == 0)
            {
                return null;
            }
            if (config.CarChoice == CarChoice.Match && playerTop > 0f)
            {
                return Any(random, Matching(game.Concat(addOns).ToList(), playerHash, playerTop / pace));
            }
            return addOns.Count > 0 && (game.Count == 0 || random.NextDouble() < config.AddOnShare) ? Any(random, addOns) : Any(random, game);
        }

        public static List<PoolCar> Matching(List<PoolCar> cars, int playerHash, float playerTop)
        {
            List<PoolCar> others = cars.Where(c => c.Hash != playerHash).ToList();
            if (others.Count == 0)
            {
                return cars;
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
