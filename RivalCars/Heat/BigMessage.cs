using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The game's own title with a slanted band behind it, as after a death or an arrest.</summary>
    sealed class BigMessage
    {
        /// <summary>Text codes of the game's HUD colors.</summary>
        public const string Red = "~r~", Blue = "~b~";
        const string Movie = "MP_BIG_MESSAGE_FREEMODE", Method = "SHOW_SHARD_WASTED_MP_MESSAGE";
        int handle;

        public bool Ready => handle != 0 && Function.Call<bool>(Hash.HAS_SCALEFORM_MOVIE_LOADED, handle);

        /// <summary>Loads within some frames.</summary>
        public void Load()
        {
            if (handle == 0)
            {
                handle = Function.Call<int>(Hash.REQUEST_SCALEFORM_MOVIE, Movie);
            }
        }

        /// <summary>text comes under the title; color is Red or Blue.</summary>
        /// <remarks>
        /// The method's third parameter, a HUD color, is left out. With it, and HUD blue replaced, the title starts navy and
        /// takes about 1.7 s of game time to reach its color, longer than slow motion leaves.
        /// </remarks>
        public void Show(string title, string text, string color)
        {
            Function.Call<bool>(Hash.BEGIN_SCALEFORM_MOVIE_METHOD, handle, Method);
            AddText(color + title);
            AddText(text);
            Function.Call(Hash.END_SCALEFORM_MOVIE_METHOD);
        }

        /// <summary>Call each frame.</summary>
        public void Draw() => Function.Call(Hash.DRAW_SCALEFORM_MOVIE_FULLSCREEN, handle, 255, 255, 255, 255, 0);

        public void Release()
        {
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
