using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// Hides the game's minimap, names, and money while the round map shows. The weapon wheel, crosshair, subtitles, and help
    /// texts stay.
    /// </summary>
    static class GameHud
    {
        /// <summary>Wanted stars, cash, cash in GTA Online, vehicle, area, vehicle class, street, and changes of cash.</summary>
        static readonly int[] Parts = { 1, 3, 4, 6, 7, 8, 9, 13 };
        static bool hidden;

        /// <summary>At the last Hide, the minimap was on again.</summary>
        public static bool CameBack { get; private set; }

        /// <summary>At the last Hide, the game was drawing the minimap.</summary>
        public static bool Drawn { get; private set; }

        /// <summary>Call each frame.</summary>
        public static void Hide()
        {
            CameBack = hidden && !Function.Call<bool>(Hash.IS_RADAR_HIDDEN);
            Drawn = hidden && Function.Call<bool>(Hash.IS_MINIMAP_RENDERING);
            hidden = true;
            Function.Call(Hash.DISPLAY_RADAR, false);
            // For the rest of the frame, even when something else turns the minimap on again after this.
            Function.Call(Hash.HIDE_MINIMAP_EXTERIOR_MAP_THIS_FRAME);
            Function.Call(Hash.HIDE_MINIMAP_INTERIOR_MAP_THIS_FRAME);
            foreach (int part in Parts)
            {
                Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, part);
            }
        }

        public static void Show()
        {
            if (hidden)
            {
                hidden = CameBack = Drawn = false;
                Function.Call(Hash.DISPLAY_RADAR, true);
            }
        }
    }
}
