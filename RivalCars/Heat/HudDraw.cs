using System;
using System.Collections.Generic;
using System.Drawing;
using GTA.Native;

namespace RivalCars.Heat
{
    enum Align { Left, Center, Right }

    /// <summary>
    /// Draws the HUD's parts from heatrun.ytd, in pixels of a screen 1080 high, from a place set by At. With no such file,
    /// from rectangles and the game's font.
    /// </summary>
    class HudDraw
    {
        public const float ScreenHeight = 1080f;
        const string Dictionary = "heatrun";
        /// <summary>Not loaded after this counts as not installed, ms.</summary>
        const int MissingAfterMs = 10000;
        /// <summary>Draw order layers: bands and bars, under icons and text; and the default.</summary>
        const int Behind = 0, Front = 1, DefaultLayer = 4;
        /// <summary>Capitals of the game's font at size 1, pixels.</summary>
        const float GameCapitals = 37.5f;

        float aspect = 16f / 9f, originX, originY, scale = 1f;
        Size screen = new Size(1920, 1080);
        bool gameFont;
        int requestedAt = -1;
        bool missing;

        /// <summary>Textures and rectangles drawn since Begin.</summary>
        public int Count { get; private set; }

        /// <summary>From heatrun.ytd; otherwise from rectangles.</summary>
        public bool Textured { get; private set; }

        /// <summary>Loads heatrun.ytd, where it's installed. Call each frame.</summary>
        public void Load(int now)
        {
            if (missing || Textured)
            {
                return;
            }
            if (requestedAt < 0)
            {
                requestedAt = now;
            }
            Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, Dictionary, false);
            Textured = Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, Dictionary);
            missing = !Textured && now - requestedAt > MissingAfterMs;
        }

        /// <summary>Looks for heatrun.ytd again.</summary>
        public void Retry()
        {
            missing = false;
            requestedAt = -1;
        }

        public static void Release() => Function.Call(Hash.SET_STREAMED_TEXTURE_DICT_AS_NO_LONGER_NEEDED, Dictionary);

        /// <summary>Call at the start of a frame's HUD.</summary>
        public void Begin(HeatConfig config)
        {
            Count = 0;
            gameFont = config.GameFont;
            aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            screen = GTA.UI.Screen.Resolution;
        }

        /// <summary>For tests: a screen and textures without the game.</summary>
        protected void Begin(HeatConfig config, Size size, bool textured)
        {
            Count = 0;
            gameFont = config.GameFont;
            screen = size;
            aspect = size.Width / (float)size.Height;
            Textured = textured;
        }

        /// <summary>Places that follow are from here, 0 to 1 across and down the screen, and scaled.</summary>
        public void At(float x, float y, float size)
        {
            originX = x * ScreenHeight * aspect;
            originY = y * ScreenHeight;
            scale = size;
        }

        /// <summary>A texture around its middle.</summary>
        public void Texture(string name, float x, float y, float width, float height, Color color)
        {
            if (Textured)
            {
                Put(name, originX + x * scale, originY + y * scale, width * scale, height * scale, 0f, 0f, 1f, 1f, color, Front);
            }
        }

        public void Icon(string name, float x, float y, float size, Color color) => Texture("icon_" + name, x, y, size, size, color);

        /// <summary>A strip that fades out at its ends, around its middle.</summary>
        public void Band(float x, float y, float width, float height, Color color)
        {
            const float PlainShare = 0.7f;
            if (Textured)
            {
                Put("band", originX + x * scale, originY + y * scale, width * scale, height * scale, 0f, 0f, 1f, 1f, color, Behind);
            }
            else
            {
                Fill(x - width * PlainShare / 2f, y - height / 2f, width * PlainShare, height, color);
            }
        }

        /// <summary>A strip that fades out to the right, from its left end, middle down.</summary>
        public void Strip(float x, float y, float width, float height, Color color)
        {
            if (Textured)
            {
                Put("band", originX + (x + width / 2f) * scale, originY + y * scale, width * scale, height * scale, 0.5f, 0f, 1f, 1f, color, Behind);
            }
            else
            {
                Fill(x, y - height / 2f, width, height, color);
            }
        }

        /// <summary>From its top left corner.</summary>
        public void Fill(float x, float y, float width, float height, Color color)
        {
            if (width > 0f)
            {
                Count++;
                PutRect((originX + x * scale) / ScreenHeight / aspect, (originY + y * scale) / ScreenHeight, width * scale / ScreenHeight / aspect, height * scale / ScreenHeight, color);
            }
        }

        /// <summary>A bar with diagonal ends from its left end, middle down; it fills from the left, or from its middle.</summary>
        public void Bar(float x, float y, float width, float height, float share, Color color, bool fromMiddle = false)
        {
            float full = BarShape.Filled(width, height, share), at = fromMiddle ? x + (width - full) / 2f : x;
            if (!Textured)
            {
                Fill(x, y - height / 2f, width, height, Color.FromArgb(color.A * 150 / 255, 0, 0, 0));
                Fill(at, y - height / 2f, full, height, color);
                return;
            }
            Slab("bar_track", x, y, width, height, Color.FromArgb(color.A, Color.White));
            Slab("bar", at, y, full, height, color);
        }

        /// <summary>On whole pixels, for no gaps between the slices.</summary>
        void Slab(string name, float x, float y, float width, float height, Color color)
        {
            float pixel = ScreenHeight / screen.Height;
            int left = (int)Math.Round((originX + x * scale) / pixel), right = (int)Math.Round((originX + (x + width) * scale) / pixel), high = Math.Max(2, (int)Math.Round(height * scale / pixel));
            float middle = (float)Math.Round((originY + y * scale) / pixel - high / 2f) + high / 2f;
            foreach ((int from, int to, float u1, float u2) in BarShape.Slices(left, right, high))
            {
                Put(name, (from + to) / 2f * pixel, middle * pixel, (to - from) * pixel, high * pixel, u1, 0f, u2, 1f, color, Behind);
            }
        }

        /// <summary>A small bar, whose ends are less slanted: 2 textures.</summary>
        public void SmallBar(float x, float y, float width, float height, float share, Color color)
        {
            if (!Textured)
            {
                Bar(x, y, width, height, share, color);
                return;
            }
            float full = BarShape.Filled(width, height, share);
            Put("bar_track", originX + (x + width / 2f) * scale, originY + y * scale, width * scale, height * scale, 0f, 0f, 1f, 1f, Color.White, Behind);
            Put("bar", originX + (x + full / 2f) * scale, originY + y * scale, full * scale, height * scale, 0f, 0f, 1f, 1f, color, Behind);
        }

        /// <summary>Text with capitals of a height, middle down.</summary>
        public void Text(string text, float x, float y, float height, Color color, Align align = Align.Left)
        {
            float width = align == Align.Left ? 0f : WidthOf(text, height);
            x -= align == Align.Center ? width / 2f : width;
            float left = originX + x * scale, middle = originY + y * scale, high = height * scale;
            if (!FontHas(text))
            {
                PutText(text, left / ScreenHeight / aspect, middle / ScreenHeight, high / GameCapitals, color);
                return;
            }
            foreach (HudPiece piece in HudText.Pieces(text))
            {
                Put(HudFont.Texture, left + (piece.X + piece.Width / 2f) * high, middle, piece.Width * high, HudFont.Row * high, piece.Cell[0], piece.Cell[1], piece.Cell[2], piece.Cell[3], color, Front);
            }
        }

        public float WidthOf(string text, float height) =>
            FontHas(text) ? HudText.WidthOf(text) * height : GameWidth(text, height * scale / GameCapitals) * ScreenHeight * aspect / scale;

        bool FontHas(string text) => Textured && !gameFont && HudText.Pieces(text) != null;

        void Put(string name, float x, float y, float width, float height, float u1, float v1, float u2, float v2, Color color, int layer)
        {
            if (width > 0f)
            {
                Count++;
                PutTexture(name, x / ScreenHeight / aspect, y / ScreenHeight, width / ScreenHeight / aspect, height / ScreenHeight, u1, v1, u2, v2, color, layer);
            }
        }

        // The game's; places are 0 to 1 across and down the screen.

        /// <summary>Every SHVDN script shares the draw order, so it's set back.</summary>
        protected virtual void PutTexture(string name, float x, float y, float width, float height, float u1, float v1, float u2, float v2, Color color, int layer)
        {
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, layer);
            Function.Call(Hash.DRAW_SPRITE_ARX_WITH_UV, Dictionary, name, x, y, width, height, u1, v1, u2, v2, 0f, (int)color.R, (int)color.G, (int)color.B, (int)color.A, 0);
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DefaultLayer);
        }

        protected virtual void PutRect(float x, float y, float width, float height, Color color) => PlayerView.DrawRect(x, y, width, height, color);

        /// <summary>From its left end, and the middle of its capitals.</summary>
        protected virtual void PutText(string text, float x, float y, float size, Color color)
        {
            const float Above = 0.003f;
            PlayerView.DrawText(text, x, y - PlayerView.HeightOf(size) / 2f - Above, size, color, false);
        }

        /// <summary>Share of the screen's width.</summary>
        protected virtual float GameWidth(string text, float size) => PlayerView.WidthOf(text, size);
    }
}
