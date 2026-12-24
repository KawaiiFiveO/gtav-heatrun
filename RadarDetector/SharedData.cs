namespace RadarDetector
{
    /// <summary>
    /// Data the two mods share through the script AppDomain, in .NET types only. Each mod can be an older release than the
    /// other: keep names and types the same.
    /// </summary>
    static class SharedData
    {
        /// <summary>From Rival Cars: Dictionary of int to bool, each rival's vehicle handle, and whether it has a detector.</summary>
        public const string RivalDetectors = "RivalCars.Detectors";
        /// <summary>From Radar Detector: Dictionary of int to int[], a rival's vehicle handle, and its strongest alert's Band and segments.</summary>
        public const string RivalAlerts = "RadarDetector.RivalAlerts";
        /// <summary>From Radar Detector: int[] of the player's strongest alert's Band and segments, 0 for none, and ClockSpeed, km/h; null with no detector.</summary>
        public const string PlayerAlert = "RadarDetector.PlayerAlert";
    }
}
