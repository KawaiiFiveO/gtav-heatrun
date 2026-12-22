using System;
using System.Globalization;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// Debug: with the aim or fire button held in a car, logs whether the player aims or shoots, and what could stop them. A
    /// drive-by that works is logged only after one that didn't.
    /// </summary>
    sealed class DriveByWatch
    {
        const int VehicleAim = 68, VehicleAttack = 69, VehicleAttack2 = 70;
        /// <summary>Button held this long before a look, ms.</summary>
        const int HeldMs = 500;

        readonly Action<string> log;
        int pressedAt = -1, resetAt = -1;
        bool looked, failed, leftHeld;
        /// <summary>The right trigger when LB was pressed, for a mod that has both as a combination.</summary>
        string atPress = "LB not pressed";

        public DriveByWatch(Action<string> log)
        {
            this.log = log;
        }

        /// <summary>At a reset's start and end.</summary>
        public void Reset(string when, int now)
        {
            resetAt = now;
            log("drive-by, " + when + ": " + State(Game.Player.Character));
        }

        public void Update(int now, Ped player)
        {
            bool left = Pressed((int)Control.ScriptLB);
            if (left && !leftHeld)
            {
                atPress = "LB pressed with trigger " + Trigger();
            }
            leftHeld = left;
            bool pressed = player.IsInVehicle() && (Pressed(VehicleAim) || Pressed(VehicleAttack) || Pressed(VehicleAttack2));
            if (!pressed)
            {
                pressedAt = -1;
                looked = false;
                return;
            }
            pressedAt = pressedAt < 0 ? now : pressedAt;
            if (looked || now - pressedAt < HeldMs)
            {
                return;
            }
            looked = true;
            bool works = Function.Call<bool>(Hash.IS_PED_DOING_DRIVEBY, player.Handle) || player.IsShooting;
            if (!works || failed)
            {
                string since = resetAt < 0 ? "no reset yet" : ((now - resetAt) / 1000).ToString(CultureInfo.InvariantCulture) + " s after a reset";
                log("drive-by " + (works ? "works again" : "doesn't work") + ", " + since + ": " + atPress + ", now " + Trigger() + ", LB " + (left ? "held" : "not held") + ", gamepad " + (Game.LastInputMethod == InputMethod.GamePad) + "; " + State(player));
            }
            failed = !works;
        }

        static string Trigger() => string.Format(CultureInfo.InvariantCulture, "at {0:0.00}, {1}",
            Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, (int)Control.ScriptRT), Pressed((int)Control.ScriptRT) ? "held" : "not held");

        static bool Pressed(int control) => Function.Call<bool>(Hash.IS_CONTROL_PRESSED, 0, control) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, control);

        static string State(Ped player)
        {
            const int AnyWeapon = 7;
            int ped = player.Handle, selected = Function.Call<int>(Hash.GET_SELECTED_PED_WEAPON, ped);
            var held = new OutputArgument();
            bool inHand = Function.Call<bool>(Hash.GET_CURRENT_PED_WEAPON, ped, held, true);
            var mounted = new OutputArgument();
            bool hasMounted = Function.Call<bool>(Hash.GET_CURRENT_PED_VEHICLE_WEAPON, ped, mounted);
            string Enabled(int control) => Function.Call<bool>(Hash.IS_CONTROL_ENABLED, 0, control) ? "on" : "off";
            return string.Format(CultureInfo.InvariantCulture,
                "selected {0}, in hand {1} {2}, armed {3}, ammo {4}, car's weapon {5}, controls {6}, aim {7}, fire {8} {9}, in a car {10}, seat {11}, {12}",
                (WeaponHash)unchecked((uint)selected), (WeaponHash)unchecked((uint)held.GetResult<int>()), inHand, Function.Call<bool>(Hash.IS_PED_ARMED, ped, AnyWeapon),
                Function.Call<int>(Hash.GET_AMMO_IN_PED_WEAPON, ped, selected), hasMounted ? mounted.GetResult<int>().ToString("X8", CultureInfo.InvariantCulture) : "none",
                Function.Call<bool>(Hash.IS_PLAYER_CONTROL_ON, Game.Player.Handle) ? "on" : "off", Enabled(VehicleAim), Enabled(VehicleAttack), Enabled(VehicleAttack2),
                player.IsInVehicle(), player.SeatIndex, player.CurrentVehicle?.DisplayName ?? "on foot");
        }
    }
}
