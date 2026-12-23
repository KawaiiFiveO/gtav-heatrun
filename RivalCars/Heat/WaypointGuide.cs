using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>The way over the freeways toward the player's own waypoint. No game calls.</summary>
    sealed class WaypointGuide
    {
        /// <summary>Between looks for the way; and it stays this long off the map's roads, ms.</summary>
        const int LookMs = 1000, KeepMs = 4000;
        const int MostPoints = 250;

        RaceRoute route;
        int nextLook, lastSeen;

        /// <summary>From the player on; empty off the freeways.</summary>
        public IReadOnlyList<Vector3> Line { get; private set; } = Array.Empty<Vector3>();

        /// <summary>Call each frame; way is the player's, and destination null for no waypoint.</summary>
        public void Update(int now, RoadMap map, Vector3 position, Vector3 way, Vector3? destination)
        {
            if (!(destination is Vector3 to))
            {
                Set(null);
                nextLook = 0;
                return;
            }
            if (now < nextLook && nextLook - now <= LookMs)
            {
                return;
            }
            nextLook = now + LookMs;
            bool onMap = map.Find(position, Flatland.Flat(way), RaceRoute.Join, out _, out _);
            if (onMap || now - lastSeen > KeepMs || now < lastSeen)
            {
                Set(onMap ? RaceRoute.Toward(map, position, way, to) : null);
                lastSeen = now;
            }
        }

        /// <summary>The next fork on the way; null for none.</summary>
        public Fork? NextFork(Vector3 position, Vector3 way) => route?.NextFork(position, way);

        void Set(RaceRoute next)
        {
            route = next;
            Line = next == null ? (IReadOnlyList<Vector3>)Array.Empty<Vector3>() : next.Line(MostPoints);
        }
    }
}
