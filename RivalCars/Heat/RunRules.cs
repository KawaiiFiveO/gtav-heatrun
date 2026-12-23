using System;

namespace RivalCars.Heat
{
    /// <summary>In Yolo, a run ends when the player is busted or wasted, and the car can be repaired a few times only.</summary>
    enum RunMode { Endless, Yolo }

    /// <summary>What a run's mode allows. No game calls.</summary>
    sealed class RunRules
    {
        public RunRules(RunMode mode, int repairs)
        {
            Mode = mode;
            RepairsLeft = repairs;
        }

        public RunMode Mode { get; }

        /// <summary>In Yolo.</summary>
        public int RepairsLeft { get; private set; }

        public bool CountsRepairs => Mode == RunMode.Yolo;

        public bool CanRepair => !CountsRepairs || RepairsLeft > 0;

        /// <summary>Busted or wasted ends the run.</summary>
        public bool EndsWhenLost => Mode == RunMode.Yolo;

        public void Repair() => RepairsLeft = Math.Max(0, RepairsLeft - (CountsRepairs ? 1 : 0));

        /// <summary>For the player to read.</summary>
        public static string NameOf(RunMode mode) => mode == RunMode.Yolo ? "YOLO" : "Endless";
    }
}
