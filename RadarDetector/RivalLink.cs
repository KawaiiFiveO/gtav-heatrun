namespace RadarDetector
{
    /// <summary>
    /// Names of the data Radar Detector and Rival Cars share through the script AppDomain, in .NET types only. RivalAlerts and
    /// RadarLink use them.
    /// </summary>
    static class RivalLink
    {
        /// <summary>From Rival Cars: Dictionary of int to bool, each rival's vehicle handle, and whether it has a detector.</summary>
        public const string DetectorsKey = "RivalCars.Detectors";
        /// <summary>From Radar Detector: Dictionary of int to int[], vehicle handle, and its strongest alert's Band and segments.</summary>
        public const string AlertsKey = "RadarDetector.RivalAlerts";
        /// <summary>From Radar Detector: int[] of the player's strongest alert's Band and segments, 0 for none, and ClockSpeed, km/h; null with no detector.</summary>
        public const string PlayerKey = "RadarDetector.PlayerAlert";
    }
}
