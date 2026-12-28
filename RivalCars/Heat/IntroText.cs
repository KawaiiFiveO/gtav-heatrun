using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>What the start animation of a duel says. No game calls.</summary>
    sealed class IntroText
    {
        public string Name = "", Car = "", Place = "", Direction = "", Weather = "", Time = "";
        /// <summary>Duels before against this rival, by the player.</summary>
        public int Won, Lost;

        /// <summary>By the way over the next stretch of road.</summary>
        public static string DirectionOf(Vector3 way) =>
            Math.Abs(way.X) > Math.Abs(way.Y) ? way.X > 0f ? "Eastbound" : "Westbound" : way.Y > 0f ? "Northbound" : "Southbound";

        /// <summary>level is the game's, 0 to 1.</summary>
        public static string WeatherOf(float level) => level > 0.05f ? "Rain" : "Dry";

        /// <summary>By the game's clock, minutes from midnight.</summary>
        public static string TimeOf(int minute)
        {
            const int Hour = 60;
            return minute < 5 * Hour || minute >= 21 * Hour ? "Night" : minute < 7 * Hour ? "Dawn" : minute < 19 * Hour ? "Day" : "Dusk";
        }
    }
}
