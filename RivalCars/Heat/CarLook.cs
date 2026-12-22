using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>A car's model and look: colors, mods, wheels, extras, livery, plate, and window tint.</summary>
    sealed class CarLook
    {
        /// <summary>Mod types with an index are 0 to 49, aside from the toggles, 17 to 22, such as turbo.</summary>
        const int ModTypes = 50, FirstToggle = 17, LastToggle = 22, FrontWheels = 23, RearWheels = 24, Extras = 14;

        readonly int primary, secondary, pearl, wheelColor, wheelType, livery, plateStyle, tint;
        readonly string plate;
        readonly bool customPrimary, customSecondary;
        readonly int[] primaryRgb, secondaryRgb, smokeRgb;
        readonly int[] mods = new int[ModTypes];
        readonly bool[] customTires = new bool[ModTypes], toggles = new bool[ModTypes];
        /// <summary>Extras 1 to 14.</summary>
        readonly bool[] extraExists = new bool[Extras + 1], extraOn = new bool[Extras + 1];

        public CarLook(Vehicle v)
        {
            int car = v.Handle;
            Model = v.Model.Hash;
            GetPair(Hash.GET_VEHICLE_COLOURS, car, out primary, out secondary);
            GetPair(Hash.GET_VEHICLE_EXTRA_COLOURS, car, out pearl, out wheelColor);
            customPrimary = Function.Call<bool>(Hash.GET_IS_VEHICLE_PRIMARY_COLOUR_CUSTOM, car);
            customSecondary = Function.Call<bool>(Hash.GET_IS_VEHICLE_SECONDARY_COLOUR_CUSTOM, car);
            primaryRgb = GetRgb(Hash.GET_VEHICLE_CUSTOM_PRIMARY_COLOUR, car);
            secondaryRgb = GetRgb(Hash.GET_VEHICLE_CUSTOM_SECONDARY_COLOUR, car);
            smokeRgb = GetRgb(Hash.GET_VEHICLE_TYRE_SMOKE_COLOR, car);
            wheelType = Function.Call<int>(Hash.GET_VEHICLE_WHEEL_TYPE, car);
            for (int i = 0; i < ModTypes; i++)
            {
                if (IsToggle(i))
                {
                    toggles[i] = Function.Call<bool>(Hash.IS_TOGGLE_MOD_ON, car, i);
                    continue;
                }
                mods[i] = Function.Call<int>(Hash.GET_VEHICLE_MOD, car, i);
                customTires[i] = (i == FrontWheels || i == RearWheels) && Function.Call<bool>(Hash.GET_VEHICLE_MOD_VARIATION, car, i);
            }
            for (int i = 1; i <= Extras; i++)
            {
                extraExists[i] = Function.Call<bool>(Hash.DOES_EXTRA_EXIST, car, i);
                extraOn[i] = extraExists[i] && Function.Call<bool>(Hash.IS_VEHICLE_EXTRA_TURNED_ON, car, i);
            }
            livery = Function.Call<int>(Hash.GET_VEHICLE_LIVERY, car);
            plate = Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, car) ?? "";
            plateStyle = Function.Call<int>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, car);
            tint = Function.Call<int>(Hash.GET_VEHICLE_WINDOW_TINT, car);
        }

        /// <summary>Hash.</summary>
        public int Model { get; }

        public void Apply(Vehicle v)
        {
            int car = v.Handle;
            Function.Call(Hash.SET_VEHICLE_MOD_KIT, car, 0);
            Function.Call(Hash.SET_VEHICLE_WHEEL_TYPE, car, wheelType);
            for (int i = 0; i < ModTypes; i++)
            {
                if (IsToggle(i))
                {
                    Function.Call(Hash.TOGGLE_VEHICLE_MOD, car, i, toggles[i]);
                }
                else if (mods[i] >= 0)
                {
                    Function.Call(Hash.SET_VEHICLE_MOD, car, i, mods[i], customTires[i]);
                }
            }
            for (int i = 1; i <= Extras; i++)
            {
                if (extraExists[i])
                {
                    // The last argument turns the extra off.
                    Function.Call(Hash.SET_VEHICLE_EXTRA, car, i, !extraOn[i]);
                }
            }
            Function.Call(Hash.SET_VEHICLE_COLOURS, car, primary, secondary);
            Function.Call(Hash.SET_VEHICLE_EXTRA_COLOURS, car, pearl, wheelColor);
            if (customPrimary)
            {
                Function.Call(Hash.SET_VEHICLE_CUSTOM_PRIMARY_COLOUR, car, primaryRgb[0], primaryRgb[1], primaryRgb[2]);
            }
            if (customSecondary)
            {
                Function.Call(Hash.SET_VEHICLE_CUSTOM_SECONDARY_COLOUR, car, secondaryRgb[0], secondaryRgb[1], secondaryRgb[2]);
            }
            Function.Call(Hash.SET_VEHICLE_TYRE_SMOKE_COLOR, car, smokeRgb[0], smokeRgb[1], smokeRgb[2]);
            if (livery >= 0)
            {
                Function.Call(Hash.SET_VEHICLE_LIVERY, car, livery);
            }
            Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, car, plate);
            Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, car, plateStyle);
            Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, car, tint);
        }

        static bool IsToggle(int mod) => mod >= FirstToggle && mod <= LastToggle;

        static void GetPair(Hash hash, int car, out int a, out int b)
        {
            var x = new OutputArgument();
            var y = new OutputArgument();
            Function.Call(hash, car, x, y);
            a = x.GetResult<int>();
            b = y.GetResult<int>();
        }

        static int[] GetRgb(Hash hash, int car)
        {
            var r = new OutputArgument();
            var g = new OutputArgument();
            var b = new OutputArgument();
            Function.Call(hash, car, r, g, b);
            return new[] { r.GetResult<int>(), g.GetResult<int>(), b.GetResult<int>() };
        }
    }
}
