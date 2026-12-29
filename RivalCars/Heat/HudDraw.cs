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
        const string Parts = "heatrun", Map = "heatmap";
        /// <summary>Not loaded after this counts as not installed, ms.</summary>
        const int MissingAfterMs = 10000;
        /// <summary>What belongs to the round map waits this long for it, ms.</summary>
        const int AwaitMs = 2000;
        /// <summary>Draw order layers: bands and bars, under icons and text; and the default.</summary>
        const int Behind = 1, Front = 2, DefaultLayer = 4;
        /// <summary>Capitals of the game's font at size 1, pixels.</summary>
        const float GameCapitals = 37.5f;

        float aspect = 16f / 9f, originX, originY, scale = 1f;
        Size screen = new Size(1920, 1080);
        bool gameFont;
        readonly TextureFile parts = new TextureFile(Parts), map = new TextureFile(Map);

        /// <summary>Textures and rectangles drawn since Begin.</summary>
        public int Count { get; private set; }

        /// <summary>From heatrun.ytd; otherwise from rectangles.</summary>
        public bool Textured { get; private set; }

        /// <summary>heatmap.ytd, with the round map, is there.</summary>
        public bool HasMap { get; private set; }

        /// <summary>heatmap.ytd may be there soon.</summary>
        public bool AwaitsMap { get; private set; }

        /// <summary>The game still has heatmap.ytd.</summary>
        public bool MapInMemory => map.InMemory;

        /// <summary>0 to 1, for what's drawn next; back to 1 at Begin.</summary>
        public float Opacity { get; set; } = 1f;

        /// <summary>Of the round map, 0 to 1: it rises over fadeIn, s, from its load on.</summary>
        public float MapOpacity(int now, float fadeIn) => Faded(now - map.LoadedAt, fadeIn);

        /// <summary>sinceMs is the time since the load.</summary>
        public static float Faded(int sinceMs, float fadeIn) => fadeIn <= 0f ? 1f : Math.Max(0f, Math.Min(1f, sinceMs / 1000f / fadeIn));

        /// <summary>Loads heatrun.ytd, and with withMap heatmap.ytd, where they're installed. Call each frame.</summary>
        public void Load(int now, bool withMap)
        {
            Textured = parts.Load(now);
            HasMap = withMap && map.Load(now);
            AwaitsMap = withMap && map.AskedFor(now) < AwaitMs && !HasMap;
            if (!withMap)
            {
                map.Release();
            }
        }

        /// <summary>Looks for files that weren't there again.</summary>
        public void Retry()
        {
            parts.Retry();
            map.Retry();
        }

        public void Release()
        {
            parts.Release();
            map.Release();
        }

        /// <summary>A file with textures, which may not be installed.</summary>
        sealed class TextureFile
        {
            readonly string name;
            int requestedAt = -1;
            bool loaded, missing;

            public TextureFile(string name)
            {
                this.name = name;
            }

            /// <summary>Game time, ms.</summary>
            public int LoadedAt { get; private set; }

            public bool InMemory => Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, name);

            /// <summary>Time since the first request, ms.</summary>
            public int AskedFor(int now) => requestedAt < 0 ? 0 : now - requestedAt;

            /// <summary>True once it's there.</summary>
            public bool Load(int now)
            {
                if (loaded || missing)
                {
                    return loaded;
                }
                requestedAt = requestedAt < 0 ? now : requestedAt;
                Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, name, false);
                loaded = InMemory;
                LoadedAt = now;
                missing = !loaded && now - requestedAt > MissingAfterMs;
                return loaded;
            }

            public void Retry()
            {
                if (!loaded)
                {
                    missing = false;
                    requestedAt = -1;
                }
            }

            public void Release()
            {
                if (requestedAt >= 0)
                {
                    Function.Call(Hash.SET_STREAMED_TEXTURE_DICT_AS_NO_LONGER_NEEDED, name);
                }
                loaded = false;
                Retry();
            }
        }

        /// <summary>Call at the start of a frame's HUD.</summary>
        public void Begin(HeatConfig config)
        {
            Count = 0;
            Opacity = 1f;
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
            Textured = HasMap = textured;
        }

        /// <summary>Of the screen, in the same pixels.</summary>
        public float ScreenWidth => ScreenHeight * aspect;

        /// <summary>Places that follow are from here, 0 to 1 across and down the screen, and right and down from it in pixels, and scaled.</summary>
        public void At(float x, float y, float size, float right = 0f, float down = 0f)
        {
            originX = x * ScreenHeight * aspect + right * size;
            originY = y * ScreenHeight + down * size;
            scale = size;
        }

        /// <summary>A texture around its middle, turned to the right by turn, deg.</summary>
        public void Texture(string name, float x, float y, float width, float height, Color color, float turn = 0f)
        {
            if (Textured)
            {
                Put(name, originX + x * scale, originY + y * scale, width * scale, height * scale, 0f, 0f, 1f, 1f, color, Front, Parts, turn);
            }
        }

        /// <summary>A part of a texture from one height to another, 0 to 1, around its middle, behind text.</summary>
        public void Cut(string name, float x, float y, float width, float height, float from, float to, Color color)
        {
            if (Textured)
            {
                Put(name, originX + x * scale, originY + y * scale, width * scale, height * scale, 0f, from, 1f, to, color, Behind);
            }
            else
            {
                Fill(x - width / 2f, y - height / 2f, width, height, color);
            }
        }

        /// <summary>A texture of the round map around its middle, turned to the right by turn, deg.</summary>
        public void MapPart(string name, float x, float y, float width, float height, float turn, Color color, bool front) =>
            Put(name, originX + x * scale, originY + y * scale, width * scale, height * scale, 0f, 0f, 1f, 1f, color, front ? Front : Behind, Map, turn);

        public void MapPart(MapPiece p, Color color) =>
            Put(p.Texture, originX + p.X * scale, originY + p.Y * scale, p.Width * scale, p.Height * scale, p.U1, p.V1, p.U2, p.V2, color, Behind, Map, p.Turn);

        /// <summary>A triangle that points up, with a dark border, around its middle, turned to the right by turn, deg.</summary>
        public void Triangle(float x, float y, float width, float height, float turn, Color color)
        {
            // Shares of the texture.
            const float Wide = 0.6f, High = 0.8f;
            if (Textured)
            {
                Put("marker", originX + x * scale, originY + y * scale, width / Wide * scale, height / High * scale, 0f, 0f, 1f, 1f, color, Front, Parts, turn);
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

        /// <summary>A rectangle from its top left corner, behind text.</summary>
        public void Block(float x, float y, float width, float height, Color color)
        {
            // The band's middle, which doesn't fade.
            const float From = 0.49f, To = 0.51f;
            if (Textured)
            {
                Put("band", originX + (x + width / 2f) * scale, originY + (y + height / 2f) * scale, width * scale, height * scale, From, 0f, To, 1f, color, Behind);
            }
            else
            {
                Fill(x, y, width, height, color);
            }
        }

        /// <summary>A strip that fades out to the right, from its left end, middle down; or with toLeft, to the left, from its right end.</summary>
        public void Strip(float x, float y, float width, float height, Color color, bool toLeft = false)
        {
            float left = toLeft ? x - width : x;
            if (Textured)
            {
                Put("band", originX + (left + width / 2f) * scale, originY + y * scale, width * scale, height * scale, toLeft ? 0f : 0.5f, 0f, toLeft ? 0.5f : 1f, 1f, color, Behind);
            }
            else
            {
                Fill(left, y - height / 2f, width, height, color);
            }
        }

        /// <summary>From its top left corner.</summary>
        public void Fill(float x, float y, float width, float height, Color color)
        {
            if (width > 0f)
            {
                Count++;
                PutRect((originX + x * scale) / ScreenHeight / aspect, (originY + y * scale) / ScreenHeight, width * scale / ScreenHeight / aspect, height * scale / ScreenHeight, Shown(color));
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

        /// <summary>A bar that fills from its middle to the right, or with share below 0 to the left; share is -1 to 1.</summary>
        public void SideBar(float x, float y, float width, float height, float share, Color color)
        {
            Bar(x, y, width, height, 0f, color);
            float half = width / 2f, full = BarShape.Filled(half, height, Math.Abs(share)), at = share < 0f ? x + half - full : x + half;
            if (Textured)
            {
                Slab("bar", at, y, full, height, color);
            }
            else
            {
                Fill(at, y - height / 2f, full, height, color);
            }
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
                PutText(text, left / ScreenHeight / aspect, middle / ScreenHeight, high / GameCapitals, Shown(color));
                return;
            }
            foreach (HudPiece piece in HudText.Pieces(text))
            {
                Put(HudFont.Texture, left + (piece.X + piece.Width / 2f) * high, middle + piece.Tail / 2f * high, piece.Width * high, (HudFont.Row + piece.Tail) * high, piece.Cell[0], piece.Cell[1], piece.Cell[2], piece.Bottom, color, Front);
            }
        }

        /// <summary>The text, or as many of its letters as there's room for.</summary>
        public string Fit(string text, float height, float room)
        {
            while (text.Length > 0 && WidthOf(text, height) > room)
            {
                text = text.Substring(0, text.Length - 1).TrimEnd();
            }
            return text;
        }

        public float WidthOf(string text, float height) =>
            FontHas(text) ? HudText.WidthOf(text) * height : GameWidth(text, height * scale / GameCapitals) * ScreenHeight * aspect / scale;

        Color Shown(Color color) => Opacity >= 1f ? color : Color.FromArgb((int)(color.A * Opacity), color);

        bool FontHas(string text) => Textured && !gameFont && HudText.Pieces(text) != null;

        void Put(string name, float x, float y, float width, float height, float u1, float v1, float u2, float v2, Color color, int layer, string file = Parts, float turn = 0f)
        {
            if (width > 0f)
            {
                Count++;
                PutTexture(name, x / ScreenHeight / aspect, y / ScreenHeight, width / ScreenHeight / aspect, height / ScreenHeight, u1, v1, u2, v2, Shown(color), layer, file, turn);
            }
        }

        // The game's; places are 0 to 1 across and down the screen.

        /// <summary>Every SHVDN script shares the draw order, so it's set back.</summary>
        protected virtual void PutTexture(string name, float x, float y, float width, float height, float u1, float v1, float u2, float v2, Color color, int layer, string file, float turn)
        {
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, layer);
            Function.Call(Hash.DRAW_SPRITE_ARX_WITH_UV, file, name, x, y, width, height, u1, v1, u2, v2, turn, (int)color.R, (int)color.G, (int)color.B, (int)color.A, 0);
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
