using System;
using GTA.Math;

namespace RivalCars
{
    /// <summary>A rival's name over its car, fading with distance, and out of sight behind terrain and buildings.</summary>
    sealed class NameTag
    {
        /// <summary>Full strength up to this share of the range.</summary>
        const float Near = 0.5f;
        /// <summary>Text size next to the player, and at the end of the range.</summary>
        const float Largest = 0.5f, Smallest = 0.32f;

        readonly CarTag tag = new CarTag();

        /// <summary>0 to 1.</summary>
        public static float Opacity(float distance, float range) =>
            range <= 0f ? 0f : Math.Max(0f, Math.Min(1f, (range - distance) / (range * (1f - Near))));

        /// <summary>range is how far it shows from the player, m; 0 for not at all. draw gets the name, its place on the screen, size, and strength, 0 to 1.</summary>
        public void Draw(Rival rival, int now, float dt, Vector3 player, float range, Action<string, float, float, float, float> draw)
        {
            if (rival.Name.Length == 0 || rival.Wreck != null || !rival.Car.Exists())
            {
                return;
            }
            float distance = rival.Car.Position.DistanceTo(player), opacity = Opacity(distance, range);
            if (opacity <= 0f)
            {
                tag.Hide();
                return;
            }
            tag.Draw(rival.Car, now, dt, true, Largest + (Smallest - Largest) * distance / range,
                (x, y, size, shown) => draw(rival.Name, x, y, size, shown * opacity));
        }
    }
}
