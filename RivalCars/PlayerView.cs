using System;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    static class PlayerView
    {
        /// <summary>The game's font for names.</summary>
        const int Condensed = 4;
        /// <summary>The font of the game's logo and titles.</summary>
        public const int Pricedown = 7;
        /// <summary>Before the HUD, under other scripts' menus; every SHVDN script shares the draw order, so it's set back.</summary>
        const int DrawOrderBeforeHud = 2, DrawOrderDefault = 4, DrawOrderBehindText = 1;

        /// <summary>A car there is on screen, with no terrain or building in the way.</summary>
        public static bool Sees(Vector3 position)
        {
            Vector3 roof = position + Vector3.WorldUp;
            return OnScreen(roof, out _, out _) && GameApi.MapClear(GameplayCamera.Position, roof);
        }

        /// <summary>The camera on the screen, another script's too.</summary>
        public static Heat.CameraView Camera()
        {
            const int Order = 2;
            Vector3 turn = Function.Call<Vector3>(Hash.GET_FINAL_RENDERED_CAM_ROT, Order);
            return new Heat.CameraView
            {
                Position = Function.Call<Vector3>(Hash.GET_FINAL_RENDERED_CAM_COORD),
                Pitch = turn.X,
                Heading = turn.Z,
                Fov = Function.Call<float>(Hash.GET_FINAL_RENDERED_CAM_FOV),
                Aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false),
            };
        }

        /// <summary>Where a point is on the screen, 0 to 1 across and down; false when it's off it.</summary>
        public static bool OnScreen(Vector3 point, out float x, out float y)
        {
            var across = new OutputArgument();
            var down = new OutputArgument();
            bool on = Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, point.X, point.Y, point.Z, across, down);
            x = across.GetResult<float>();
            y = down.GetResult<float>();
            return on;
        }

        /// <summary>
        /// Draws over a point of the world, this frame, when it's on screen. draw gets where to draw: 0, 0, with the game
        /// putting the point's place there as it renders.
        /// </summary>
        public static void DrawAt(Vector3 point, Action<float, float> draw)
        {
            if (!OnScreen(point, out _, out _))
            {
                return;
            }
            Function.Call(Hash.SET_DRAW_ORIGIN, point.X, point.Y, point.Z, false);
            try
            {
                draw(0f, 0f);
            }
            finally
            {
                Function.Call(Hash.CLEAR_DRAW_ORIGIN);
            }
        }

        /// <summary>White text with an outline, centered on x and ending over y, this frame; shown is 0 to 1.</summary>
        public static void DrawTextOver(string text, float x, float y, float size, float shown)
        {
            const float Gap = 0.008f;
            DrawText(text, x, y - Gap - Function.Call<float>(Hash.GET_RENDERED_CHARACTER_HEIGHT, size, Condensed), size, Color.FromArgb((int)(255f * shown), Color.White), true);
        }

        /// <summary>Text with an outline, centered on x or starting there, with its top at y, this frame. Returns the height of a line.</summary>
        public static float DrawText(string text, float x, float y, float size, Color color, bool centered, int font = Condensed)
        {
            const float LineSpacing = 1.35f;
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderBeforeHud);
            Function.Call(Hash.SET_TEXT_FONT, font);
            Function.Call(Hash.SET_TEXT_SCALE, 1f, size);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)color.R, (int)color.G, (int)color.B, (int)color.A);
            Function.Call(Hash.SET_TEXT_CENTRE, centered);
            Function.Call(Hash.SET_TEXT_OUTLINE);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderDefault);
            return Function.Call<float>(Hash.GET_RENDERED_CHARACTER_HEIGHT, size, font) * LineSpacing;
        }

        /// <summary>A rectangle from its top left corner, this frame, behind text and textures.</summary>
        public static void DrawRect(float x, float y, float width, float height, Color color)
        {
            if (width <= 0f)
            {
                return;
            }
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderBehindText);
            Function.Call(Hash.DRAW_RECT, x + width / 2f, y + height / 2f, width, height, (int)color.R, (int)color.G, (int)color.B, (int)color.A, false);
            Function.Call(Hash.SET_SCRIPT_GFX_DRAW_ORDER, DrawOrderDefault);
        }

        /// <summary>Share of the screen's height of a line's letters.</summary>
        public static float HeightOf(float size) => Function.Call<float>(Hash.GET_RENDERED_CHARACTER_HEIGHT, size, Condensed);

        /// <summary>Share of the screen's width that a text takes up.</summary>
        public static float WidthOf(string text, float size)
        {
            Function.Call(Hash.BEGIN_TEXT_COMMAND_GET_SCREEN_WIDTH_OF_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.SET_TEXT_FONT, Condensed);
            Function.Call(Hash.SET_TEXT_SCALE, 1f, size);
            return Function.Call<float>(Hash.END_TEXT_COMMAND_GET_SCREEN_WIDTH_OF_DISPLAY_TEXT, true);
        }
    }
}
