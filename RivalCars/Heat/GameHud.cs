using System;
using System.Collections.Generic;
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
        const int WeaponIcon = 2, Crosshair = 14, WeaponWheel = 19;

        /// <summary>Wanted stars, cash, cash in GTA Online, vehicle, area, vehicle class, street, and changes of cash.</summary>
        static readonly int[] Parts = { 1, 3, 4, 6, 7, 8, 9, 13 };
        /// <summary>Help texts, subtitles, radio stations, saving, and notifications.</summary>
        static readonly int[] Kept = { 10, 11, 12, 15, 16, 17, 18 };
        /// <summary>Of Parts, what stays outside a run: wanted stars and money.</summary>
        static readonly int[] KeptRoaming = { 1, 3, 4, 13 }, Money = { 3, 4, 13 };
        const int WantedStars = 1;
        const string Lingering = "hidden a frame later";

        /// <summary>Aside from SelectWeapon, which is held. WeaponWheelNext and WeaponWheelPrev count as pressed at rest.</summary>
        static readonly Control[] WeaponKeys =
        {
            Control.SelectNextWeapon, Control.SelectPrevWeapon,
            Control.VehicleSelectNextWeapon, Control.VehicleSelectPrevWeapon, Control.PrevWeapon, Control.NextWeapon,
            Control.SelectWeaponUnarmed, Control.SelectWeaponMelee, Control.SelectWeaponHandgun, Control.SelectWeaponShotgun, Control.SelectWeaponSmg,
            Control.SelectWeaponAutoRifle, Control.SelectWeaponSniper, Control.SelectWeaponHeavy, Control.SelectWeaponSpecial,
        };
        static readonly Control[] AimKeys = { Control.Aim, Control.Attack, Control.VehicleAim, Control.VehicleAttack, Control.VehicleAttack2 };

        static bool hidden, wanted, tried, check, lingers, roaming;
        static int weaponUntil, pausedAt, frames;
        static string pausedBy;
        /// <summary>For logs: frames in which HideAll was paused, by what paused it.</summary>
        static readonly Dictionary<string, int> pauses = new Dictionary<string, int>();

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
            frames++;
            string reason = PauseReason();
            if (reason != null)
            {
                weaponUntil = now + WeaponMs;
                pausedAt = now;
                pausedBy = reason;
            }
            if (lingers || now < weaponUntil)
            {
                string by = lingers ? Lingering : pausedBy;
                pauses[by] = (pauses.TryGetValue(by, out int count) ? count : 0) + 1;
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
                if (roaming)
                {
                    // With the ammo.
                    Function.Call(Hash.SHOW_HUD_COMPONENT_THIS_FRAME, WeaponIcon);
                }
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

        /// <summary>What HideAll would block; null for nothing.</summary>
        static string PauseReason()
        {
            if (Pressed(Control.SelectWeapon))
            {
                return nameof(Control.SelectWeapon);
            }
            foreach (Control key in WeaponKeys)
            {
                if (JustPressed(key))
                {
                    return key.ToString();
                }
            }
            return IsActive(WeaponWheel) ? "weapon wheel" : !roaming ? null : Pressed(Control.CharacterWheel) ? "character wheel" : Money.Any(IsActive) ? "money" : null;
        }

        /// <summary>For logs: what paused the last HideAll.</summary>
        public static string DescribePause(int now) => lingers ? Lingering : pausedBy == null ? "nothing" : FormattableString.Invariant($"{pausedBy} {now - pausedAt} ms ago");

        /// <summary>For logs: share of frames in which HideAll was paused since ClearPauses, by what paused it.</summary>
        public static string DescribePauses() =>
            FormattableString.Invariant($"game's HUD hidden whole in {frames - pauses.Values.Sum()} of {frames} frames; paused by: {(pauses.Count == 0 ? "nothing" : string.Join(", ", pauses.OrderByDescending(p => p.Value).Select(p => FormattableString.Invariant($"{p.Key} {100f * p.Value / frames:0.0}%"))))}");

        public static void ClearPauses()
        {
            frames = 0;
            pauses.Clear();
        }

        static bool IsActive(int part) => Function.Call<bool>(Hash.IS_HUD_COMPONENT_ACTIVE, part);

        static bool JustPressed(Control control) => Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, (int)control) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)control);

        static bool Pressed(Control control) => Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, (int)control) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, (int)control);
    }
}
