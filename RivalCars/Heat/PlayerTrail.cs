using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Where the player has been, for police to come from behind. No game calls.</summary>
    sealed class PlayerTrail
    {
        /// <summary>Between places, m; a longer jump than Jump starts over.</summary>
        const float Step = 10f, Jump = 80f;
        const int Most = 80;

        readonly List<(Vector3 Position, float Heading)> places = new List<(Vector3, float)>();

        public void Add(Vector3 position, float heading)
        {
            float gone = places.Count == 0 ? Step : places[places.Count - 1].Position.DistanceTo(position);
            if (gone > Jump)
            {
                places.Clear();
            }
            if (gone >= Step)
            {
                places.Add((position, heading));
            }
            if (places.Count > Most)
            {
                places.RemoveAt(0);
            }
        }

        /// <summary>
        /// Places from least to most m away in a straight line, latest first; none ahead of the player, whose way is
        /// forward, as on a road that turns back.
        /// </summary>
        public IEnumerable<(Vector3 Position, float Heading)> Behind(Vector3 player, Vector3 forward, float least, float most)
        {
            for (int i = places.Count - 1; i >= 0; i--)
            {
                float distance = places[i].Position.DistanceTo(player);
                if (distance >= least && distance <= most && Vector3.Dot(places[i].Position - player, forward) < 0f)
                {
                    yield return places[i];
                }
            }
        }

        public void Clear() => places.Clear();
    }
}
