namespace RivalCars.Heat
{
    /// <summary>What police start a chase for at Heat 0. No game calls.</summary>
    static class Offense
    {
        /// <summary>A hit counts for this long, ms.</summary>
        const int HitMs = 1500;

        /// <summary>Short text for the log; null for none. Times since hits are ms, below 0 for never.</summary>
        public static string Of(float kmh, bool highway, bool shooting, int sinceHitPed, int sinceHitVehicle, HeatConfig config)
        {
            if (shooting)
            {
                return "shooting";
            }
            if (sinceHitPed >= 0 && sinceHitPed < HitMs)
            {
                return "hit someone";
            }
            if (sinceHitVehicle >= 0 && sinceHitVehicle < HitMs)
            {
                return "hit a vehicle";
            }
            return kmh > (highway ? config.HighwayLimit : config.SpeedLimit) ? "speeding" : null;
        }
    }
}
