using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Native;

namespace RivalCars
{
    /// <summary>A color number of the game, which sets the finish too, or an RGB color with the finish of number 0, metallic.</summary>
    struct Paint
    {
        /// <summary>Highest number in VehicleColor.</summary>
        const int Last = 160;

        public int Number;
        public Color? Custom;

        /// <summary>Reads 111 or #F2F2F2.</summary>
        public static bool TryRead(string text, out Paint paint)
        {
            paint = new Paint();
            text = text.Trim();
            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                bool read = int.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb) && text.Length == 7;
                paint.Custom = Color.FromArgb(255, Color.FromArgb(rgb));
                return read;
            }
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out paint.Number) && paint.Number <= Last;
        }
    }

    /// <summary>Paint and livery of a rival's car, set in names.txt.</summary>
    sealed class CarLook
    {
        const string LiveryKey = "livery";
        const int LiveryMod = 48;

        /// <summary>Null for the game's choice.</summary>
        public Paint? Primary { get; private set; }
        public Paint? Secondary { get; private set; }
        /// <summary>From 1; 0 for none, null for the game's choice.</summary>
        public int? Livery { get; private set; }
        /// <summary>Values that are neither paint nor livery.</summary>
        public List<string> Unread { get; } = new List<string>();

        /// <summary>Reads values in any order: #F2F2F2 or 111 for all paint, 111/0 for primary and secondary, and livery 2, or livery 0 for none.</summary>
        public static CarLook Parse(IEnumerable<string> values)
        {
            var look = new CarLook();
            foreach (string value in values.Select(v => v.Trim()).Where(v => v.Length > 0))
            {
                if (!look.ReadLivery(value) && !look.ReadPaint(value))
                {
                    look.Unread.Add(value);
                }
            }
            return look;
        }

        bool ReadLivery(string value)
        {
            if (!value.StartsWith(LiveryKey, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(value.Substring(LiveryKey.Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                return false;
            }
            Livery = number;
            return true;
        }

        bool ReadPaint(string value)
        {
            string[] parts = value.Split('/');
            if (parts.Length > 2 || !Paint.TryRead(parts[0], out Paint primary) || !Paint.TryRead(parts[parts.Length - 1], out Paint secondary))
            {
                return false;
            }
            Primary = primary;
            Secondary = secondary;
            return true;
        }

        /// <summary>Livery numbers differ between cars, so a livery is only for the one set with it; livery 0 is for any. Returns problems, for the log.</summary>
        public List<string> Apply(Vehicle car, bool isSetCar)
        {
            List<string> problems = Unread.Select(v => "not paint or a livery: " + v).ToList();
            if (Primary is Paint primary && Secondary is Paint secondary)
            {
                SetPaint(car, primary, secondary);
            }
            if (Livery == 0)
            {
                RemoveLivery(car);
            }
            else if (Livery is int livery)
            {
                if (!isSetCar)
                {
                    problems.Add("livery needs the car it's for");
                }
                else if (!SetLivery(car, livery))
                {
                    problems.Add("no livery " + livery.ToString(CultureInfo.InvariantCulture) + " on " + car.DisplayName);
                }
            }
            return problems;
        }

        static void SetPaint(Vehicle car, Paint primary, Paint secondary)
        {
            // The game's random pearlescent color would tint the paint.
            const int NoPearl = 0;
            var pearl = new OutputArgument();
            var wheels = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_EXTRA_COLOURS, car.Handle, pearl, wheels);
            Function.Call(Hash.SET_VEHICLE_COLOURS, car.Handle, primary.Number, secondary.Number);
            Function.Call(Hash.SET_VEHICLE_EXTRA_COLOURS, car.Handle, NoPearl, wheels.GetResult<int>());
            if (primary.Custom is Color first)
            {
                Function.Call(Hash.SET_VEHICLE_CUSTOM_PRIMARY_COLOUR, car.Handle, (int)first.R, (int)first.G, (int)first.B);
            }
            if (secondary.Custom is Color second)
            {
                Function.Call(Hash.SET_VEHICLE_CUSTOM_SECONDARY_COLOUR, car.Handle, (int)second.R, (int)second.G, (int)second.B);
            }
        }

        /// <summary>Sets a mod kit's livery, or one of the model's own; false with neither.</summary>
        static bool SetLivery(Vehicle car, int number)
        {
            if (Function.Call<int>(Hash.GET_NUM_MOD_KITS, car.Handle) > 0)
            {
                // Mods can be counted and set only with a kit chosen.
                Function.Call(Hash.SET_VEHICLE_MOD_KIT, car.Handle, 0);
                if (number <= Function.Call<int>(Hash.GET_NUM_VEHICLE_MODS, car.Handle, LiveryMod))
                {
                    Function.Call(Hash.SET_VEHICLE_MOD, car.Handle, LiveryMod, number - 1, false);
                    return true;
                }
            }
            if (number <= Function.Call<int>(Hash.GET_VEHICLE_LIVERY_COUNT, car.Handle))
            {
                Function.Call(Hash.SET_VEHICLE_LIVERY, car.Handle, number - 1);
                return true;
            }
            return false;
        }

        /// <summary>Removes a mod kit's livery and the model's own.</summary>
        static void RemoveLivery(Vehicle car)
        {
            const int NoLivery = -1;
            if (Function.Call<int>(Hash.GET_NUM_MOD_KITS, car.Handle) > 0)
            {
                Function.Call(Hash.SET_VEHICLE_MOD_KIT, car.Handle, 0);
                Function.Call(Hash.REMOVE_VEHICLE_MOD, car.Handle, LiveryMod);
            }
            if (Function.Call<int>(Hash.GET_VEHICLE_LIVERY_COUNT, car.Handle) > 0)
            {
                Function.Call(Hash.SET_VEHICLE_LIVERY, car.Handle, NoLivery);
            }
        }
    }
}
