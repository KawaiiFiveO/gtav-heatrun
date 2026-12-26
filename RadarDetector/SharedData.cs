namespace RadarDetector
{
    /// <summary>
    /// Data shared with Rival Cars and DriftPhysicsV through the script AppDomain, in .NET types only. Each mod can be an
    /// older release than the others: keep names and types the same.
    /// </summary>
    static class SharedData
    {
        /// <summary>From Rival Cars: Dictionary of int to bool, each rival's vehicle handle, and whether it has a detector.</summary>
        public const string RivalDetectors = "RivalCars.Detectors";
        /// <summary>From Radar Detector: Dictionary of int to int[], a rival's vehicle handle, and its strongest alert's Band and segments.</summary>
        public const string RivalAlerts = "RadarDetector.RivalAlerts";
        /// <summary>From Radar Detector: int[] of the player's strongest alert's Band and segments, 0 for none, and ClockSpeed, km/h; null with no detector.</summary>
        public const string PlayerAlert = "RadarDetector.PlayerAlert";
        /// <summary>From Radar Detector: bool, police are kept off the minimap.</summary>
        public const string PoliceHidden = "RadarDetector.PoliceHidden";
        /// <summary>For DriftPhysicsV: float[] of each solid panel's left, top, width, and height, as shares of the screen, 0 to 1.</summary>
        public const string HudPanels = "RadarDetector.HudPanels";
        /// <summary>For DriftPhysicsV: int, Game.FrameCount when HudPanels were drawn.</summary>
        public const string HudPanelsFrame = "RadarDetector.HudPanelsFrame";
    }
}
