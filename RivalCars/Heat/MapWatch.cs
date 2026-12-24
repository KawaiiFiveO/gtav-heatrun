using System;
using System.Globalization;

namespace RivalCars.Heat
{
    /// <summary>Debug: finds frames in which the round map is missing after it was there, or the game's minimap is back. No game calls.</summary>
    sealed class MapWatch
    {
        const int SecondMs = 1000;

        bool there;
        int start = -1, second, frames, hidden, lost, minimap, rendered, most;
        float longest;
        string reason = "";

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            there = false;
            start = -1;
            Clear();
        }

        /// <summary>
        /// Call each frame of a run. loaded is whether the map can be drawn; hiddenBy what hides the HUD, null for nothing; inMemory
        /// whether the game still has the textures; minimapBack whether the game's minimap was on again, and minimapDrawn whether
        /// the game was drawing it; dt the frame, s; and drawn the HUD's textures and rectangles. Describes the load, and each
        /// second with something wrong in it; otherwise null.
        /// </summary>
        public string Update(int now, bool loaded, string hiddenBy, bool inMemory, bool minimapBack, bool minimapDrawn, float dt, int drawn)
        {
            start = start < 0 ? now : start;
            if (!there)
            {
                frames++;
                longest = Math.Max(longest, dt);
                if (!loaded)
                {
                    return null;
                }
                string load = I($"round map loaded after {now - start} ms, {frames} frames, longest {longest * 1000f:0} ms");
                there = true;
                Clear();
                second = now;
                return load;
            }
            string wrong = null;
            if (now - second >= SecondMs)
            {
                if (hidden + lost + minimap > 0)
                {
                    wrong = I($"round map: of {frames} frames, HUD hidden in {hidden}{(hidden > 0 ? " by " + reason : "")}, textures gone in {lost}, game's minimap back in {minimap}, drawn in {rendered}; longest frame {longest * 1000f:0} ms, up to {most} drawn");
                }
                Clear();
                second = now;
            }
            frames++;
            longest = Math.Max(longest, dt);
            most = Math.Max(most, drawn);
            if (hiddenBy != null)
            {
                hidden++;
                reason = hiddenBy;
            }
            lost += loaded && inMemory ? 0 : 1;
            minimap += minimapBack ? 1 : 0;
            rendered += minimapDrawn ? 1 : 0;
            return wrong;
        }

        void Clear()
        {
            frames = hidden = lost = minimap = rendered = most = 0;
            longest = 0f;
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
