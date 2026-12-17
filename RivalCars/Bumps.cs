using GTA.Math;

namespace RivalCars
{
    /// <summary>Places on the map with an edge that stops low cars at speed, from crashes logged there. No game calls.</summary>
    static class Bumps
    {
        readonly struct Bump
        {
            /// <summary>Where the car has to be up, on the way that rivals go.</summary>
            public readonly Vector3 Position;
            /// <summary>How far the edge reaches to each side, and along the road, m.</summary>
            public readonly float Reach, Length;

            public Bump(float x, float y, float z, float reach, float length)
            {
                Position = new Vector3(x, y, z);
                Reach = reach;
                Length = length;
            }
        }

        static readonly Bump[] All =
        {
            // Concrete slab in Great Ocean Hwy in Paleto Bay, westbound; its edge is at an angle to the road.
            new Bump(194.6f, 6550.6f, 31f, 7f, 16f),
            // Elysian Fields Fwy at Miriam Turner Overpass, northwest.
            new Bump(-57.8f, -2563.7f, 34.5f, 9f, 12f),
        };

        /// <summary>The car rises by Height, m, over Before, m.</summary>
        const float Height = 0.3f, Before = 14f, SameLevel = 4f;

        /// <summary>How much steeper than the road the car climbs here, m per m; null away from bumps.</summary>
        public static float? Lift(Vector3 position, Vector3 direction)
        {
            foreach (Bump b in All)
            {
                Vector3 gap = b.Position - position;
                float ahead = Vector3.Dot(gap, direction), side = Vector3.Dot(gap, Flatland.Right(direction));
                if (ahead < Before && ahead > -b.Length && side < b.Reach && side > -b.Reach && gap.Z < SameLevel && gap.Z > -SameLevel)
                {
                    return ahead > 0f ? Height / Before : 0f;
                }
            }
            return null;
        }
    }
}
