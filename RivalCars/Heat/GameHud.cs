using System.Linq;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// Hides the game's minimap, names, and money while the round map shows. The weapon wheel, crosshair, subtitles, and help
    /// texts stay.
    /// </summary>
    static class GameHud
    {
        /// <summary>The weapon wheel works this long after a weapon key.</summary>
        const int WeaponMs = 1000;
        const int Crosshair = 14, WeaponWheel = 19;

        /// <summary>Wanted stars, cash, cash in GTA Online, vehicle, area, vehicle class, street, and changes of cash.</summary>
        static readonly int[] Parts = { 1, 3, 4, 6, 7, 8, 9, 13 };
        /// <summary>Help texts, subtitles, radio stations, saving, and notifications.</summary>
        static readonly int[] Kept = { 10, 11, 12, 15, 16, 17, 18 };
        /// <summary>Of Parts, what stays outside a run: wanted stars and money.</summary>
        static readonly int[] KeptRoaming = { 1, 3, 4, 13 }, Money = { 3, 4, 13 };
        const int WantedStars = 1;

        static readonly Control[] WeaponKeys =
        {
            Control.WeaponWheelNext, Control.WeaponWheelPrev, Control.SelectNextWeapon, Control.SelectPrevWeapon, Control.SelectWeapon,
            Control.VehicleSelectNextWeapon, Control.VehicleSelectPrevWeapon, Control.PrevWeapon, Control.NextWeapon,
            Control.SelectWeaponUnarmed, Control.SelectWeaponMelee, Control.SelectWeaponHandgun, Control.SelectWeaponShotgun, Control.SelectWeaponSmg,
            Control.SelectWeaponAutoRifle, Control.SelectWeaponSniper, Control.SelectWeaponHeavy, Control.SelectWeaponSpecial,
        };
        static readonly Control[] AimKeys = { Control.Aim, Control.Attack, Control.VehicleAim, Control.VehicleAttack, Control.VehicleAttack2 };

        static bool hidden, wanted, tried, check, lingers, roaming;
        static int weaponUntil;

        /// <summary>At the last Hide, the minimap was on again.</summary>
        public static bool CameBack { get; private set; }

        /// <summary>At the last Hide, the game was drawing the minimap.</summary>
        public static bool Drawn { get; private set; }

        /// <summary>The last HideAll hid the whole HUD.</summary>
        public static bool AllHidden { get; private set; }

        /// <summary>Call each frame. free is outside a run.</summary>
        public static void Hide(bool free = false)
        {
            roaming = free;
            CameBack = hidden && !Function.Call<bool>(Hash.IS_RADAR_HIDDEN);
            Drawn = hidden && Function.Call<bool>(Hash.IS_MINIMAP_RENDERING);
            hidden = wanted = true;
            Function.Call(Hash.DISPLAY_RADAR, false);
            // Without HideAll, these hide the map when a script turns the minimap on later in the frame.
            Function.Call(Hash.HIDE_MINIMAP_EXTERIOR_MAP_THIS_FRAME);
            Function.Call(Hash.HIDE_MINIMAP_INTERIOR_MAP_THIS_FRAME);
            foreach (int part in roaming ? Parts.Except(KeptRoaming) : Parts)
            {
                Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, part);
            }
        }

        /// <summary>
        /// Call at the end of each frame, after everything that draws only with the HUD on. After Hide, hides the whole HUD but
        /// what stays, for a minimap that a script turns on later in the frame. It blocks the weapon wheel, so not around weapon keys;
        /// nor outside a run while the game shows money, or around the key that switches characters.
        /// </summary>
        public static void HideAll(int now)
        {
            AllHidden = false;
            if (!wanted)
            {
                return;
            }
            wanted = false;
            if (WeaponKeys.Any(Pressed) || IsActive(WeaponWheel) || (roaming && (Pressed(Control.CharacterWheel) || Money.Any(IsActive))))
            {
                weaponUntil = now + WeaponMs;
            }
            if (lingers || now < weaponUntil)
            {
                return;
            }
            AllHidden = true;
            check = !tried;
            tried = true;
            Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
            foreach (int part in Kept)
            {
                Function.Call(Hash.SHOW_HUD_COMPONENT_THIS_FRAME, part);
            }
            if (roaming && RadarDetector.GameApi.WantedLevel() > 0)
            {
                Function.Call(Hash.SHOW_HUD_COMPONENT_THIS_FRAME, WantedStars);
            }
            if (AimKeys.Any(Pressed))
            {
                Function.Call(Hash.SHOW_HUD_COMPONENT_THIS_FRAME, Crosshair);
            }
        }

        /// <summary>
        /// Call at the start of each frame. True once, if the HUD still counts as hidden in the frame after the first HideAll, which
        /// would hide the HUD of the mods; HideAll does nothing for the rest of the run then.
        /// </summary>
        public static bool Lingers()
        {
            if (!check)
            {
                return false;
            }
            check = false;
            lingers = Function.Call<bool>(Hash.IS_HUD_HIDDEN);
            return lingers;
        }

        public static void Show()
        {
            wanted = tried = check = lingers = AllHidden = false;
            weaponUntil = 0;
            if (hidden)
            {
                hidden = CameBack = Drawn = false;
                Function.Call(Hash.DISPLAY_RADAR, true);
            }
        }

        static bool IsActive(int part) => Function.Call<bool>(Hash.IS_HUD_COMPONENT_ACTIVE, part);

        static bool Pressed(Control control) => Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, (int)control) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, (int)control);
    }
}
