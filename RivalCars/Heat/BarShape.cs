using System;
using System.Collections.Generic;

namespace RivalCars.Heat
{
    /// <summary>
    /// Bars with diagonal ends, from the textures bar and bar_track: the ends keep their proportions at any length, and the
    /// middle is stretched. No game calls.
    /// </summary>
    static class BarShape
    {
        /// <summary>Of the texture, width by height; shift of its ends by height; and an end drawn at its own proportions, by height.</summary>
        const float Texture = 16f, Lean = 0.6f, End = 2f;
        /// <summary>Of the shortest filled part, by height: it's still slanted.</summary>
        const float Least = Lean * 1.5f;

        /// <summary>Length of the filled part of a bar.</summary>
        public static float Filled(float width, float height, float share)
        {
            float part = Math.Max(0f, Math.Min(1f, share));
            return part <= 0f ? 0f : Math.Min(width, height * Least + (width - height * Least) * part);
        }

        /// <summary>From left to right, whole pixels: each slice's sides, and its part of the texture across.</summary>
        public static IEnumerable<(int Left, int Right, float U1, float U2)> Slices(int left, int right, int height)
        {
            int end = Math.Min((right - left) / 2, (int)(height * End));
            float part = end / (float)height / Texture;
            if (end <= 0)
            {
                yield break;
            }
            yield return (left, left + end, 0f, part);
            if (right - left > 2 * end)
            {
                yield return (left + end, right - end, 0.45f, 0.55f);
            }
            yield return (right - end, right, 1f - part, 1f);
        }
    }
}
