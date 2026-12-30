using System;

namespace RivalCars.Heat
{
    /// <summary>Where the GPS leads by itself, from HeatRun.ini: anywhere; anywhere but stations; to a race's goal only; to that and the waypoint; or nowhere.</summary>
    enum GpsUse { Auto, Races, InRace, InRaceWaypoint, Off }

    /// <summary>What the player set the GPS to with its key; Auto goes by GpsUse.</summary>
    enum GpsMode { Auto, Race, Gas, Waypoint, Off }

    /// <summary>Where the GPS leads. Repair and CashOut are both a station; Forks is for a race with no goal.</summary>
    enum GpsAim { None, Goal, Race, Repair, CashOut, Station, Waypoint, Forks }

    /// <summary>What the best destination depends on.</summary>
    struct GpsNeeds
    {
        /// <summary>A race is on; and a waypoint, a race spot, and a station that's ready are there.</summary>
        public bool Racing, HasWaypoint, HasSpot, HasStation;
        /// <summary>It's a duel, or a free race with its goal not known.</summary>
        public bool NoGoal;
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

        /// <summary>Between Auto and Off, for outside a run.</summary>
        public GpsMode Toggle() => Mode = Mode == GpsMode.Off ? GpsMode.Auto : GpsMode.Off;

        public GpsAim Update(GpsNeeds needs, HeatConfig config)
        {
            Mode = Mode == GpsMode.Waypoint && !needs.HasWaypoint && !needs.Racing ? GpsMode.Auto : Mode;
            Aim = Pick(needs, config);
            return Aim;
        }

        GpsAim Pick(GpsNeeds needs, HeatConfig config)
        {
            GpsAim race = needs.HasSpot ? GpsAim.Race : GpsAim.None;
            if (Mode == GpsMode.Off || config.Gps == GpsUse.Off)
            {
                return GpsAim.None;
            }
            if (needs.Racing)
            {
                return needs.NoGoal ? GpsAim.Forks : GpsAim.Goal;
            }
            bool repair = needs.CanRepair && needs.Health < Math.Min(config.RepairUnder, config.GasHealth + (Aim == GpsAim.Repair ? Margin : 0f)), cash = needs.CanCashOut && config.GasStake > 0 && needs.Stake >= config.GasStake;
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
                    return config.Gps == GpsUse.InRace ? GpsAim.None : needs.HasWaypoint ? GpsAim.Waypoint : config.Gps == GpsUse.InRaceWaypoint ? GpsAim.None : station != GpsAim.None && config.Gps == GpsUse.Auto ? station : race;
            }
        }

        /// <summary>For the player to read.</summary>
        public static string NameOf(GpsMode mode, GpsUse use)
        {
            switch (mode)
            {
                case GpsMode.Auto:
                    return use == GpsUse.Races ? "Races only" : use == GpsUse.InRace ? "In races only" : use == GpsUse.InRaceWaypoint ? "Goal and waypoint" : "Auto";
                case GpsMode.Race:
                    return "Nearest race";
                case GpsMode.Gas:
                    return "Gas station";
                default:
                    return mode.ToString();
            }
        }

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
