namespace RivalCars.Heat
{
    /// <summary>What the player set the GPS to.</summary>
    enum GpsMode { Auto, Race, Gas, Waypoint, Off }

    /// <summary>Where the GPS leads. Repair and CashOut are both a station.</summary>
    enum GpsAim { None, Goal, Race, Repair, CashOut, Station, Waypoint }

    /// <summary>What the best destination depends on.</summary>
    struct GpsNeeds
    {
        /// <summary>A race is on; and a waypoint, a race spot, and a station that's ready are there.</summary>
        public bool Racing, HasWaypoint, HasSpot, HasStation;
        /// <summary>The run car's, 0 to 1.</summary>
        public float Health;
        /// <summary>Points to cash out.</summary>
        public int Stake;
        /// <summary>The run's mode has repairs left; and no police see or chase the player.</summary>
        public bool CanRepair, CanCashOut;
    }

    /// <summary>Picks the kind of destination. No game calls.</summary>
    sealed class GpsChoice
    {
        /// <summary>On the way to a repair, health counts as low up to this much more.</summary>
        const float Margin = 0.1f;

        public GpsMode Mode { get; private set; }

        public GpsAim Aim { get; private set; }

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            Mode = GpsMode.Auto;
            Aim = GpsAim.None;
        }

        /// <summary>The key was pressed: the next mode, without Waypoint where there is none.</summary>
        public GpsMode Next(bool hasWaypoint)
        {
            Mode = Mode == GpsMode.Off ? GpsMode.Auto : Mode + 1;
            Mode = Mode == GpsMode.Waypoint && !hasWaypoint ? GpsMode.Off : Mode;
            return Mode;
        }

        public GpsAim Update(GpsNeeds needs, HeatConfig config)
        {
            Mode = Mode == GpsMode.Waypoint && !needs.HasWaypoint && !needs.Racing ? GpsMode.Auto : Mode;
            Aim = Pick(needs, config);
            return Aim;
        }

        GpsAim Pick(GpsNeeds needs, HeatConfig config)
        {
            GpsAim race = needs.HasSpot ? GpsAim.Race : GpsAim.None;
            if (Mode == GpsMode.Off)
            {
                return GpsAim.None;
            }
            if (needs.Racing)
            {
                return GpsAim.Goal;
            }
            bool repair = needs.CanRepair && needs.Health < config.GasHealth + (Aim == GpsAim.Repair ? Margin : 0f), cash = needs.CanCashOut && config.GasStake > 0 && needs.Stake >= config.GasStake;
            GpsAim station = !needs.HasStation ? GpsAim.None : repair ? GpsAim.Repair : cash ? GpsAim.CashOut : GpsAim.None;
            switch (Mode)
            {
                case GpsMode.Race:
                    return race;
                case GpsMode.Gas:
                    return station != GpsAim.None ? station : needs.HasStation ? GpsAim.Station : GpsAim.None;
                case GpsMode.Waypoint:
                    return GpsAim.Waypoint;
                default:
                    return needs.HasWaypoint ? GpsAim.Waypoint : station != GpsAim.None ? station : race;
            }
        }

        /// <summary>For the player to read.</summary>
        public static string NameOf(GpsMode mode) => mode == GpsMode.Gas ? "Gas station" : mode == GpsMode.Race ? "Nearest race" : mode.ToString();

        /// <summary>For the player to read.</summary>
        public static string NameOf(GpsAim aim)
        {
            switch (aim)
            {
                case GpsAim.Goal:
                    return "GOAL";
                case GpsAim.Race:
                    return "NEAREST RACE";
                case GpsAim.Repair:
                    return "GAS, REPAIR";
                case GpsAim.CashOut:
                    return "GAS, CASH OUT";
                case GpsAim.Station:
                    return "NEAREST GAS";
                case GpsAim.Waypoint:
                    return "WAYPOINT";
                default:
                    return "";
            }
        }
    }
}
