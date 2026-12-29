using System.Collections.Generic;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The line on the map over a race's roads, in place of the game's own way to a waypoint.</summary>
    static class RouteGuide
    {
        /// <summary>The game's limit isn't documented.</summary>
        public const int MostPoints = 60;
        /// <summary>The HUD's color.</summary>
        const int Yellow = 12;

        /// <summary>line has up to MostPoints.</summary>
        public static void Show(IReadOnlyList<Vector3> line, int width)
        {
            Function.Call(Hash.CLEAR_GPS_CUSTOM_ROUTE);
            Function.Call(Hash.START_GPS_CUSTOM_ROUTE, Yellow, true, true);
            foreach (Vector3 point in line)
            {
                Function.Call(Hash.ADD_POINT_TO_GPS_CUSTOM_ROUTE, point.X, point.Y, point.Z);
            }
            Function.Call(Hash.SET_GPS_CUSTOM_ROUTE_RENDER, true, width, width);
        }

        public static void Clear() => Function.Call(Hash.CLEAR_GPS_CUSTOM_ROUTE);
    }
}
