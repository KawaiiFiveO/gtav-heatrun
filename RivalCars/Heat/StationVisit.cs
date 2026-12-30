using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>One visit to a gas station or garage: points earned there, as in a drift, are cashed out in each frame, but shown as one sum. No game calls.</summary>
    sealed class StationVisit
    {
        /// <summary>Time out of reach that ends a visit, s; a drift can leave for a moment.</summary>
        const float Away = 3f;

        readonly HashSet<string> said = new HashSet<string>();
        float away;

        public StationVisit(int station)
        {
            Station = station;
        }

        public int Station { get; }

        public int Cashed { get; private set; }

        /// <summary>Lowest speed of the run car, km/h.</summary>
        public float Slowest { get; private set; } = float.MaxValue;

        /// <summary>The car was repaired.</summary>
        public bool Repaired { get; set; }

        /// <summary>Repaired or cashed out.</summary>
        public bool Used => Repaired || Cashed > 0;

        /// <summary>The best score doesn't have all of Cashed yet.</summary>
        public bool Unsaved { get; set; }

        /// <summary>For what's cashed out.</summary>
        public Message Message { get; set; }

        /// <summary>One frame. station is the one in reach, -1 for none; true when the visit is over.</summary>
        public bool IsOver(float dt, int station)
        {
            away = station == Station ? 0f : away + dt;
            return away > Away || (station >= 0 && station != Station);
        }

        public void Pass(float kmh) => Slowest = Math.Min(Slowest, kmh);

        /// <summary>True for the first points of the visit.</summary>
        public bool Cash(int points)
        {
            bool first = Cashed == 0;
            Cashed += points;
            return first;
        }

        /// <summary>True the first time in the visit, for what's said or logged once.</summary>
        public bool IsNew(string what) => said.Add(what);
    }
}
