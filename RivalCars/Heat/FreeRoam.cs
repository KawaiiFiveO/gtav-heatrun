using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Runs are for free roam: the game's missions need its police, and can move or change the player.</summary>
    static class FreeRoam
    {
        /// <summary>What the game is busy with; null in free roam.</summary>
        public static string Interruption()
        {
            if (Function.Call<bool>(Hash.GET_IS_LOADING_SCREEN_ACTIVE))
            {
                return "loading";
            }
            if (Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS))
            {
                return "character switch";
            }
            if (Function.Call<bool>(Hash.GET_MISSION_FLAG))
            {
                return "mission";
            }
            // Playing, not active: a mission's trigger loads its cutscene while the player is near.
            return Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING) ? "cutscene" : null;
        }
    }
}
