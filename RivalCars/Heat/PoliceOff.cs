using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Turns the game's police off: dispatch, random cops, and wanted levels.</summary>
    static class PoliceOff
    {
        /// <summary>Dispatch services: police cars, helicopters, SWAT cars, riders, vehicle requests, roadblocks, waiting cars, SWAT helicopters, boats, and army.</summary>
        static readonly int[] Services = { 1, 2, 4, 6, 7, 8, 9, 10, 12, 13, 14 };
        const int UsualMost = 5;

        static int most = UsualMost;

        public static void Start()
        {
            int now = GameApi.MaxWantedLevel;
            // 1 can be Radar Detector's, for a level it holds.
            most = now > 1 ? now : UsualMost;
            Allow(false);
            Keep();
        }

        /// <summary>Call each frame: crimes can raise the wanted level again.</summary>
        public static void Keep()
        {
            if (GameApi.MaxWantedLevel != 0)
            {
                GameApi.MaxWantedLevel = 0;
            }
            if (GameApi.WantedLevel() > 0)
            {
                GameApi.ClearWantedLevel();
            }
        }

        public static void End()
        {
            Allow(true);
            GameApi.MaxWantedLevel = most;
        }

        static void Allow(bool police)
        {
            foreach (int service in Services)
            {
                Function.Call(Hash.ENABLE_DISPATCH_SERVICE, service, police);
            }
            Function.Call(Hash.SET_CREATE_RANDOM_COPS, police);
            Function.Call(Hash.SET_CREATE_RANDOM_COPS_NOT_ON_SCENARIOS, police);
            Function.Call(Hash.SET_CREATE_RANDOM_COPS_ON_SCENARIOS, police);
        }
    }
}
