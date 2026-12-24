namespace RadarDetector
{
    /// <summary>Power of the mod: each run of HeatRun starts with it on, and after the run it's as the player last set it. No game calls.</summary>
    sealed class PowerSwitch
    {
        /// <summary>As the player last set it.</summary>
        bool own;

        public PowerSwitch(bool on)
        {
            own = On = on;
        }

        public bool On { get; private set; }

        /// <summary>The Power key; during a run, too.</summary>
        public void Toggle() => own = On = !On;

        /// <summary>A run started, or ended.</summary>
        public void SetRun(bool started) => On = started || own;
    }
}
