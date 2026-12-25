using System;
using GTA;
using GTA.Math;

namespace RivalCars
{
    /// <summary>A place over a car to draw at, with a fade when terrain or buildings hide the car.</summary>
    sealed class CarTag
    {
        /// <summary>Over the car's middle, m.</summary>
        const float Height = 1.5f;
        const int SightMs = 200;

        readonly TagFade fade = new TagFade();
        bool seen;
        int nextSight;

        public void Hide() => fade.Hide();

        /// <summary>Call each frame. draw gets the place on the screen, size in steps, and strength, 0 to 1.</summary>
        public void Draw(Vehicle car, int now, float dt, bool inRange, float size, Action<float, float, float, float> draw)
        {
            Vector3 at = car.Position;
            if (!inRange)
            {
                seen = false;
                nextSight = now;
            }
            else if (now >= nextSight)
            {
                nextSight = now + SightMs;
                seen = PlayerView.Sees(at);
            }
            size = fade.Size(size);
            fade.Update(now, dt, seen);
            if (fade.Shown > 0f)
            {
                PlayerView.DrawAt(at + Vector3.WorldUp * Height, (x, y) => draw(x, y, size, fade.Shown));
            }
        }
    }
}
