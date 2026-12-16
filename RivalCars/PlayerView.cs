using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    static class PlayerView
    {
        /// <summary>A car there is on screen, with no terrain or building in the way.</summary>
        public static bool Sees(Vector3 position)
        {
            Vector3 roof = position + Vector3.WorldUp;
            var x = new OutputArgument();
            var y = new OutputArgument();
            return Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, roof.X, roof.Y, roof.Z, x, y)
                && GameApi.MapClear(GameplayCamera.Position, roof);
        }
    }
}
