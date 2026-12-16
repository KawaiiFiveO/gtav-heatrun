using System;
using GTA.Math;

namespace RivalCars
{
    /// <summary>A rival's name over its car, fading with distance, and out of sight behind terrain and buildings.</summary>
    sealed class NameTag
    {
        /// <summary>Full strength up to this share of the range.</summary>
        const float Near = 0.5f;
        /// <summary>Over the car's middle, m.</summary>
        const float Height = 1.5f;
        const float FadeTime = 0.25f;
        const int SightMs = 200;
        /// <summary>Text size next to the player, and at the end of the range.</summary>
        const float Largest = 0.5f, Smallest = 0.32f;

        bool seen;
        int nextSight;
        float shown;

        /// <summary>0 to 1.</summary>
        public static float Opacity(float distance, float range) =>
            range <= 0f ? 0f : Math.Max(0f, Math.Min(1f, (range - distance) / (range * (1f - Near))));

        /// <summary>range is how far it shows from the player, m; 0 for not at all.</summary>
        public void Draw(Rival rival, int now, float dt, Vector3 player, float range)
        {
            if (rival.Name.Length == 0 || rival.Wreck != null || !rival.Car.Exists())
            {
                return;
            }
            Vector3 at = rival.Car.Position + Vector3.WorldUp * Height;
            float distance = at.DistanceTo(player), opacity = Opacity(distance, range);
            if (opacity <= 0f)
            {
                shown = 0f;
                return;
            }
            if (now >= nextSight)
            {
                nextSight = now + SightMs;
                seen = PlayerView.Sees(rival.Car.Position);
            }
            shown = Math.Max(0f, Math.Min(1f, shown + (seen ? dt : -dt) / FadeTime));
            int alpha = (int)(255f * shown * opacity);
            if (alpha > 0 && PlayerView.OnScreen(at, out float x, out float y))
            {
                PlayerView.DrawTextOver(rival.Name, x, y, Largest + (Smallest - Largest) * distance / range, alpha);
            }
        }
    }
}
