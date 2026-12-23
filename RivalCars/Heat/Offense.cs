namespace RivalCars.Heat
{
    /// <summary>What police on patrol start a chase for. No game calls.</summary>
    static class Offense
    {
        /// <summary>A hit counts for this long, ms.</summary>
        const int HitMs = 1500;

        /// <summary>Short text for the log; null for none. Above Heat 0, speeding counts with SpeedingAnyHeat only. Times since hits are ms, below 0 for never.</summary>
        public static string Of(int heat, float kmh, bool highway, bool racing, bool shooting, int sinceHitPed, int sinceHitVehicle, HeatConfig config)
        {
            if (racing)
            {
                return "racing";
            }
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
            return (heat == 0 || config.SpeedingAnyHeat) && kmh > (highway ? config.HighwayLimit : config.SpeedLimit) ? "speeding" : null;
        }
    }
}
