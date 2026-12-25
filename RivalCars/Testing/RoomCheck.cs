using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RivalCars
{
    /// <summary>
    /// Logs rooms that cut into the paved lanes: what ends them, the ground across the road, and where the player is; and places
    /// where the road isn't loaded, once each. Those are read again from up close, where they were first read and on the road's
    /// line there; the rival keeps the room it has.
    /// </summary>
    sealed class RoomCheck
    {
        /// <summary>Distance for the second reading, m.</summary>
        const float CloseRange = 30f;
        /// <summary>Ground heights: to each side of the road's line, between them, and looked for above and below it, m.</summary>
        const float Side = 7.5f, Apart = 1.5f, Above = 3f, Below = 12f;

        struct Place
        {
            public Vector3 Point, Direction;
            public Lanes Lanes;
        }

        readonly Dictionary<(int, int, int), Place> cuts = new Dictionary<(int, int, int), Place>();
        readonly Vehicle car;
        readonly Action<string> log;

        public RoomCheck(Vehicle car, Action<string> log)
        {
            this.car = car;
            this.log = log;
        }

        public void Clear() => cuts.Clear();

        /// <summary>For each new reading; key is RoomFinder's.</summary>
        public void Measured((int, int, int) key, Vector3 point, Vector3 direction, Lanes lanes, float distance, RoomReading reading)
        {
            if (RoomFinder.Cuts(reading.Room, RoomFinder.Paved(lanes)))
            {
                var place = new Place { Point = point, Direction = direction, Lanes = lanes };
                cuts[key] = place;
                log("room cut" + Describe(place, distance, reading));
            }
        }

        /// <summary>For each reading with the road not loaded.</summary>
        public void Ignored((int, int, int) key, Vector3 point, Vector3 direction, Lanes lanes, float distance)
        {
            if (!cuts.ContainsKey(key))
            {
                var place = new Place { Point = point, Direction = direction, Lanes = lanes };
                cuts[key] = place;
                log("room ignored" + Where(place, distance) + "; ground" + Across(place));
            }
        }

        /// <summary>For each place already measured; used is the room the rival has there.</summary>
        public void Close((int, int, int) key, Vector3 point, Vector3 direction, Lanes lanes, float distance, Room used)
        {
            if (distance < 0f || distance > CloseRange || !cuts.TryGetValue(key, out Place first))
            {
                return;
            }
            cuts.Remove(key);
            log(I($"room used {used.Left:0.0} to {used.Right:0.0}, read again") + Again(first, distance));
            log("room on the line now" + Again(new Place { Point = point, Direction = direction, Lanes = lanes }, distance));
        }

        string Again(Place place, float distance) =>
            RoomFinder.Read(place.Point, place.Direction, place.Lanes, out RoomReading reading) ? Describe(place, distance, reading) : Where(place, distance) + ": not loaded; ground" + Across(place);

        string Where(Place place, float distance)
        {
            Vector3 p = place.Point, d = place.Direction, player = Game.Player.Character.Position - p;
            return I($" at {p.X:0.0}, {p.Y:0.0}, {p.Z:0.0}, way {d.X:0.00} {d.Y:0.00}, {distance:0} m ahead, player {player.Length():0} m from it, {Vector3.Dot(player, d):0} m past it, ")
                + I($"collision loaded {Fleet.CollisionLoaded(car)}");
        }

        string Describe(Place place, float distance, RoomReading reading)
        {
            Room paved = RoomFinder.Paved(place.Lanes);
            return Where(place, distance) + I($": {reading.Room.Left:0.0} to {reading.Room.Right:0.0} of {paved.Left:0.0} to {paved.Right:0.0}, from {place.Lanes.First:0.0}; ")
                + "left " + End(reading.Left) + ", right " + End(reading.Right) + "; ground" + Across(place);
        }

        static string End(RoomEnd end)
        {
            string rise = end.Rise != 0f ? I($", {end.Rise:+0.00;-0.00} m") : "";
            string normal = end.What == RoomEnd.Wall ? I($", normal {end.Normal.X:0.00} {end.Normal.Y:0.00} {end.Normal.Z:0.00}") : "";
            return I($"{end.What} after {end.Distance:0.0} m") + rise + normal;
        }

        /// <summary>Height and material of the ground from left to right; the material only where it changes.</summary>
        static string Across(Place place)
        {
            var text = new StringBuilder();
            Vector3 right = Flatland.Right(place.Direction);
            string last = "";
            for (float side = -Side; side <= Side; side += Apart)
            {
                string material = "none", height = "";
                if (Down(place.Point + right * side, out float z, out int surface))
                {
                    material = ((MaterialHash)unchecked((uint)surface)).ToString();
                    height = I($"{z:0.00}");
                }
                text.Append(I($" {side:0.0}:{height}")).Append(material == last ? "" : " " + material);
                last = material;
            }
            return text.ToString();
        }

        static bool Down(Vector3 at, out float z, out int material)
        {
            const int MapCollision = 1;
            int ray = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, at.X, at.Y, at.Z + Above, at.X, at.Y, at.Z - Below, MapCollision, 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var surface = new OutputArgument();
            var entity = new OutputArgument();
            bool found = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT_INCLUDING_MATERIAL, ray, hit, end, normal, surface, entity) == 2 && hit.GetResult<int>() != 0;
            z = found ? end.GetResult<Vector3>().Z : 0f;
            material = found ? surface.GetResult<int>() : 0;
            return found;
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
