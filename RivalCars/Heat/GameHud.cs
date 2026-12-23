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

        /// <summary>Call each frame.</summary>
        public static void Hide()
        {
            hidden = true;
            Function.Call(Hash.DISPLAY_RADAR, false);
            foreach (int part in Parts)
            {
                Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, part);
            }
        }

        public static void Show()
        {
            if (hidden)
            {
                hidden = false;
                Function.Call(Hash.DISPLAY_RADAR, true);
            }
        }
    }
}
