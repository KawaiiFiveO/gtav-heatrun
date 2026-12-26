using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// A press of gamepad buttons set in the INI, by PadCombo. The game's actions on them are turned off while they're in
    /// use, as in DriftPhysicsV.
    /// </summary>
    sealed class PadButtons
    {
        static readonly Dictionary<Control, Control[]> GameActions = new Dictionary<Control, Control[]>
        {
            [Control.ScriptPadUp] = new[] { Control.Phone, Control.PhoneUp },
            [Control.ScriptPadDown] = new[] { Control.CharacterWheel, Control.HUDSpecial, Control.PhoneDown },
            [Control.ScriptPadLeft] = new[] { Control.VehicleRadioWheel, Control.PhoneLeft },
            [Control.ScriptPadRight] = new[] { Control.VehicleHeadlight, Control.PhoneRight },
            [Control.ScriptRRight] = new[] { Control.VehicleCinCam },
            [Control.ScriptRDown] = new[] { Control.VehicleDuck },
            [Control.ScriptLB] = new[] { Control.VehicleAim },
            [Control.ScriptRB] = new[] { Control.VehicleHandbrake },
            [Control.ScriptLS] = new[] { Control.VehicleHorn },
            [Control.ScriptRS] = new[] { Control.VehicleLookBehind },
        };

        readonly PadCombo combo = new PadCombo();
        bool counted;

        /// <summary>Names of GTA.Control joined with +; empty for none, and with a name that can't be read.</summary>
        public static Control[] Parse(string text)
        {
            string[] parts = text.Split('+');
            var buttons = new Control[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                // Enum.TryParse joins names separated by commas into another value.
                if (parts[i].Contains(",") || !Enum.TryParse(parts[i].Trim(), true, out buttons[i]) || !Enum.IsDefined(typeof(Control), buttons[i]))
                {
                    return Array.Empty<Control>();
                }
            }
            return buttons;
        }

        /// <summary>
        /// Call each frame. True once per press, with a gamepad as last input. Without active, buttons are followed only, so
        /// ones already held don't count as a press later.
        /// </summary>
        public bool Update(Control[] buttons, bool ordered, bool active)
        {
            bool[] held = buttons.Select(IsHeld).ToArray();
            bool pressed = combo.Update(held, ordered) && !counted;
            counted = combo.Counts;
            if (!active || Game.LastInputMethod != InputMethod.GamePad)
            {
                return false;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                if (GameActions.TryGetValue(buttons[i], out Control[] actions) && combo.Blocks(held, i, ordered))
                {
                    foreach (Control action in actions)
                    {
                        Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)action, true);
                    }
                }
            }
            return pressed;
        }

        /// <summary>Also while a script has the control disabled.</summary>
        static bool IsHeld(Control control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, (int)control);
    }
}
