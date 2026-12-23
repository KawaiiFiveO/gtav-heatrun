using System.Drawing;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The game's own title with a slanted band behind it, as after a death or an arrest.</summary>
    sealed class BigMessage
    {
        /// <summary>The game's HUD colors.</summary>
        public const int Red = 6, Blue = 9;
        /// <summary>Of "BUSTED", in place of the game's blue.</summary>
        public static readonly Color Cyan = Color.FromArgb(84, 144, 174);
        const string Movie = "MP_BIG_MESSAGE_FREEMODE", Method = "SHOW_SHARD_WASTED_MP_MESSAGE";
        int handle;
        /// <summary>The game's blue while Cyan is in its place; null otherwise.</summary>
        Color? blue;

        /// <summary>The game's blue at the last title in Cyan, for the log.</summary>
        public Color GameBlue { get; private set; }

        public bool Ready => handle != 0 && Function.Call<bool>(Hash.HAS_SCALEFORM_MOVIE_LOADED, handle);

        /// <summary>Loads within some frames.</summary>
        public void Load()
        {
            if (handle == 0)
            {
                handle = Function.Call<int>(Hash.REQUEST_SCALEFORM_MOVIE, Movie);
            }
        }

        /// <summary>text comes under the title; color is a HUD color, and tints the title. Blue is Cyan until Restore.</summary>
        public void Show(string title, string text, int color)
        {
            if (color == Blue && !blue.HasValue)
            {
                OutputArgument r = new OutputArgument(), g = new OutputArgument(), b = new OutputArgument(), a = new OutputArgument();
                Function.Call(Hash.GET_HUD_COLOUR, Blue, r, g, b, a);
                blue = GameBlue = Color.FromArgb(a.GetResult<int>(), r.GetResult<int>(), g.GetResult<int>(), b.GetResult<int>());
                Replace(Cyan);
            }
            Function.Call<bool>(Hash.BEGIN_SCALEFORM_MOVIE_METHOD, handle, Method);
            AddText((color == Red ? "~r~" : "~b~") + title);
            AddText(text);
            Function.Call(Hash.SCALEFORM_MOVIE_METHOD_ADD_PARAM_INT, color);
            Function.Call(Hash.END_SCALEFORM_MOVIE_METHOD);
        }

        /// <summary>Call each frame.</summary>
        public void Draw() => Function.Call(Hash.DRAW_SCALEFORM_MOVIE_FULLSCREEN, handle, 255, 255, 255, 255, 0);

        /// <summary>Puts the game's blue back.</summary>
        public void Restore()
        {
            if (blue.HasValue)
            {
                Replace(blue.Value);
                blue = null;
            }
        }

        static void Replace(Color color) => Function.Call(Hash.REPLACE_HUD_COLOUR_WITH_RGBA, Blue, (int)color.R, (int)color.G, (int)color.B, (int)color.A);

        public void Release()
        {
            Restore();
            if (handle != 0)
            {
                var movie = OutputArgument.Init(handle);
                Function.Call(Hash.SET_SCALEFORM_MOVIE_AS_NO_LONGER_NEEDED, movie);
                handle = 0;
            }
        }

        static void AddText(string text)
        {
            Function.Call(Hash.BEGIN_TEXT_COMMAND_SCALEFORM_STRING, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.END_TEXT_COMMAND_SCALEFORM_STRING);
        }
    }
}
