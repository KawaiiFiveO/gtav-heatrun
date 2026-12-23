using System;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// Where police that join a chase on the freeway come from: a road near a place ahead of the player, with a way there short
    /// enough to be in front of them. No game calls.
    /// </summary>
    static class BackupPlan
    {
        /// <summary>The place is this far ahead by the player's speed, s, and at least and at most, m.</summary>
        const float MeetTime = 14f, LeastMeet = 450f, MostMeet = 900f;
        /// <summary>Usual speed of police over side roads, m/s; they can also be a little late, as a factor.</summary>
        const float SideSpeed = 24f, Late = 1.35f;
        const float LeastWay = 250f, MostWay = 700f;
        /// <summary>Off the line of the player's way, m, a place is on another road.</summary>
        const float Beside = 60f;

        /// <summary>Distance ahead of the player to get to, m; speed is theirs, m/s, and pick, 0 to 1, varies it, as not every place has a road nearby.</summary>
        public static float MeetAhead(float speed, double pick) => Math.Max(LeastMeet, Math.Min(MostMeet, speed * MeetTime)) * (0.7f + 0.5f * (float)pick);

        /// <summary>Longest way to a place that far ahead, m.</summary>
        public static float MostTravel(float ahead, float speed) => Math.Max(LeastWay, Math.Min(MostWay, ahead / Math.Max(1f, speed) * SideSpeed * Late));

        /// <summary>way is the player's, flat and of unit length.</summary>
        public static bool IsBeside(Vector3 place, Vector3 player, Vector3 way) => Math.Abs(Vector3.Dot(place - player, Flatland.Right(way))) >= Beside;

        /// <summary>The player still has a place in front of them, by at least margin, m.</summary>
        public static bool IsAhead(Vector3 place, Vector3 player, Vector3 way, float margin) => Vector3.Dot(place - player, way) > margin;
    }
}
