using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using GTA;
using GTA.Native;
using GTA.UI;
using T = RadarDetector.DisplayTextures;

namespace RadarDetector
{
    /// <summary>In pixels of a screen 720 high.</summary>
    sealed class DisplayDraw
    {
        const float ScreenHeight = 720f;
        /// <summary>Not loaded after this counts as not installed.</summary>
        const int MissingAfterMs = 5000;
        // Draw order layers: before the HUD, so help text draws over the display, and the default.
        const int DrawOrderBeforeHud = 1, DrawOrderDefault = 4;

        enum State { Unknown, Installed, Missing }

        /// <summary>Wanted stars, like the game's: in a row, the first at the right; and the time each way of a blink, ms.</summary>
        const int Stars = 5, BlinkMs = 400;
        /// <summary>From the safe zone's top right to the middle of the first star, and from one star to the next, pixels, as the game has them.</summary>
        const float StarX = 9.2f, StarY = 10.45f, StarStep = 19f;

        readonly List<string> lit = new List<string>();
        bool? hasStar;
        State state;
        bool requested;
        int requestTime;
        float width = 1280f;

        public bool Missing => state == State.Missing;

        /// <summary>Requests the dictionary; a missing one never loads.</summary>
        public void Probe(int now)
        {
            if (state != State.Unknown)
            {
                return;
            }
            if (!requested)
            {
                requested = true;
                requestTime = now;
                Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, T.Dict, false);
            }
            if (Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, T.Dict))
            {
                state = State.Installed;
            }
            else if (now - requestTime > MissingAfterMs)
            {
                state = State.Missing;
            }
        }

        public static void Release()
        {
            Function.Call(Hash.SET_STREAMED_TEXTURE_DICT_AS_NO_LONGER_NEEDED, T.Dict);
        }

        /// <summary>Frame's lights, the power light, and the readout below the display while it has a value.</summary>
        public void Draw(DisplayFrame frame, SpeedReadout readout, Config config)
        {
            if (state != State.Installed || !Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, T.Dict))
            {
                return;
            }
            width = ScreenHeight * Screen.AspectRatio;
            float k = config.Scale;
            PointF origin = Origin(config, T.Width * k, T.Height * k);
            AppDomain.CurrentDomain.SetData(SharedData.HudPanels, Panels(origin, k, width, readout.Value >= 0));
            AppDomain.CurrentDomain.SetData(SharedData.HudPanelsFrame, Game.FrameCount);

            lit.Clear();
            lit.Add("power");
            if (frame.Digit is char digit && T.Glyphs.TryGetValue(digit, out string segments))
            {
                foreach (char s in segments)
                {
                    lit.Add("seg_" + s);
                }
            }
            if (frame.DecimalPoint)
            {
                lit.Add("seg_dp");
            }
            for (int i = 1; i <= frame.Strength; i++)
            {
                lit.Add("strength_" + i);
            }
            if (frame.Front)
            {
                lit.Add("arrow_front");
            }
            if (frame.Side)
            {
                lit.Add("arrow_side");
            }
            if (frame.Rear)
            {
                lit.Add("arrow_rear");
            }
            if (frame.Laser)
            {
                lit.Add("band_laser");
            }
            if (frame.Ka)
            {
                lit.Add("band_ka");
            }
            if (frame.K)
            {
                lit.Add("band_k");
            }

            // Every SHVDN script shares the draw order.
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderBeforeHud);
            Sprite(T.Body, origin.X + T.Width * k / 2f, origin.Y + T.Height * k / 2f, T.Width * k, T.Height * k, 0f, 0f, 1f, T.DisplayV);
            foreach (string name in lit)
            {
                if (T.Lights.TryGetValue(name, out float[] l))
                {
                    Sprite(T.Lit, origin.X + (l[4] + l[6] / 2f) * k, origin.Y + (l[5] + l[7] / 2f) * k, l[6] * k, l[7] * k, l[0], l[1], l[2], l[3]);
                }
            }
            if (readout.Value >= 0)
            {
                DrawReadout(readout.Value, readout.DigitsLit, origin, k);
            }
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderDefault);
        }

        /// <summary>SharedData.HudPanels: the display's case, then the readout's while it shows.</summary>
        public static float[] Panels(PointF origin, float k, float screenWidth, bool readout)
        {
            float x = origin.X / screenWidth, y = origin.Y / ScreenHeight, w = k / screenWidth, h = k / ScreenHeight;
            float[] r = T.Readout;
            // Display's see-through border, the same on every side, is as wide as the space left of the readout.
            float b = r[0], left = x + b * w, top = y + b * h, caseWidth = (T.Width - 2f * b) * w, caseHeight = (T.Height - 2f * b) * h;
            return readout
                ? new[] { left, top, caseWidth, caseHeight, left, y + r[1] * h, r[2] * w, r[3] * h }
                : new[] { left, top, caseWidth, caseHeight };
        }

        /// <summary>
        /// In place of the game's wanted stars for this frame: half a star, blinking while police search, as the game's do.
        /// False, with the game's left as they are, while the texture isn't loaded, or with a radardetector.ytd from before it.
        /// </summary>
        public bool DrawHalfStar(int now, bool searching, Config config)
        {
            const int WantedStars = 1;
            if (state != State.Installed || !Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, T.Dict))
            {
                return false;
            }
            // A texture that's not in the dictionary has another size.
            hasStar = hasStar ?? (int)Function.Call<GTA.Math.Vector3>(Hash.GET_TEXTURE_RESOLUTION, T.Dict, T.Star).X == T.StarTexels;
            if (hasStar == false)
            {
                return false;
            }
            Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, WantedStars);
            width = ScreenHeight * Screen.AspectRatio;
            float k = config.HalfStarScale, margin = (1f - GameApi.SafeZone()) / 2f, cell = T.StarCell * k;
            float right = width - margin * width - config.HalfStarX, top = margin * ScreenHeight + config.HalfStarY;
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderBeforeHud);
            for (int i = 0; i < Stars; i++)
            {
                bool half = i == 0 && StarLit(now, searching);
                Sprite(T.Star, right - (StarX + i * StarStep) * k, top + StarY * k, cell, cell, half ? 0f : 0.5f, 0f, half ? 0.5f : 1f, 1f);
            }
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderDefault);
            return true;
        }

        public static bool StarLit(int now, bool searching) => !searching || now / BlinkMs % 2 == 0;

        /// <summary>The installed radardetector.ytd has no star texture.</summary>
        public bool StarMissing => Missing || hasStar == false;

        /// <summary>The readout's case from body, below the display, and value's digits, right-aligned, when lit.</summary>
        void DrawReadout(int value, bool lit, PointF origin, float k)
        {
            float[] r = T.Readout;
            Sprite(T.Body, origin.X + (r[0] + r[2] / 2f) * k, origin.Y + (r[1] + r[3] / 2f) * k, r[2] * k, r[3] * k,
                r[0] / T.Width, r[1] / T.BodyHeight, (r[0] + r[2]) / T.Width, (r[1] + r[3]) / T.BodyHeight);
            if (!lit)
            {
                return;
            }
            string text = Math.Min(999, value).ToString(CultureInfo.InvariantCulture).PadLeft(3);
            for (int d = 0; d < 3; d++)
            {
                if (text[d] == ' ' || !T.Glyphs.TryGetValue(text[d], out string segments))
                {
                    continue;
                }
                foreach (char seg in segments)
                {
                    if (T.Lights.TryGetValue("speed" + (d + 1) + "_" + seg, out float[] l))
                    {
                        Sprite(T.Lit, origin.X + (l[4] + l[6] / 2f) * k, origin.Y + (l[5] + l[7] / 2f) * k, l[6] * k, l[7] * k, l[0], l[1], l[2], l[3]);
                    }
                }
            }
        }

        /// <summary>Top left: X and Y in from the anchor.</summary>
        PointF Origin(Config config, float w, float h)
        {
            float margin = (1f - GameApi.SafeZone()) / 2f;
            float left = margin * width + config.X, top = margin * ScreenHeight + config.Y;
            float right = width - margin * width - config.X - w, bottom = ScreenHeight - margin * ScreenHeight - config.Y - h;
            switch (config.Anchor)
            {
                case Anchor.TopRight: return new PointF(right, top);
                case Anchor.BottomLeft: return new PointF(left, bottom);
                case Anchor.BottomRight: return new PointF(right, bottom);
                default: return new PointF(left, top);
            }
        }

        void Sprite(string texture, float x, float y, float w, float h, float u1, float v1, float u2, float v2)
        {
            Function.Call(Hash.DRAW_SPRITE_ARX_WITH_UV, T.Dict, texture, x / width, y / ScreenHeight, w / width, h / ScreenHeight,
                u1, v1, u2, v2, 0f, 255, 255, 255, 255, 0);
        }
    }
}
