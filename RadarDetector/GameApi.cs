using GTA;
using GTA.Math;
using GTA.Native;

namespace RadarDetector
{
    /// <summary>
    /// Natives, the same in both script hooks. BOOL outputs are read as int; as bool, they read garbage upper bytes.
    /// </summary>
    static class GameApi
    {
        /// <summary>Shape test flag for map collision: terrain and buildings.</summary>
        const int MapCollision = 1;
        /// <summary>Personal vehicle blips: car and motorcycle.</summary>
        const int PersonalCarBlip = 225, PersonalBikeBlip = 226;

        public static void Notify(string message)
        {
            Function.Call(Hash.BEGIN_TEXT_COMMAND_THEFEED_POST, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, message);
            Function.Call<int>(Hash.END_TEXT_COMMAND_THEFEED_POST_TICKER, false, true);
        }

        public static int WantedLevel() => Function.Call<int>(Hash.GET_PLAYER_WANTED_LEVEL, Game.Player.Handle);

        /// <summary>While wanted, police are searching: the stars flash grey.</summary>
        public static bool PoliceSearching() => Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player.Handle);

        public static void SetPoliceOnMinimap(bool shown) => Function.Call(Hash.SET_POLICE_RADAR_BLIPS, shown);

        public static string Plate(Vehicle v) => Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, v.Handle) ?? "";

        public static int VehicleClass(Vehicle v) => Function.Call<int>(Hash.GET_VEHICLE_CLASS, v.Handle);

        /// <summary>Player character's own car: it has the personal vehicle blip.</summary>
        public static bool IsPersonalVehicle(Vehicle v)
        {
            int blip = Function.Call<int>(Hash.GET_BLIP_FROM_ENTITY, v.Handle);
            if (blip == 0 || !Function.Call<bool>(Hash.DOES_BLIP_EXIST, blip))
            {
                return false;
            }
            int sprite = Function.Call<int>(Hash.GET_BLIP_SPRITE, blip);
            return sprite == PersonalCarBlip || sprite == PersonalBikeBlip;
        }

        /// <summary>Ped types cop and SWAT.</summary>
        public static bool IsCop(Ped ped)
        {
            int type = Function.Call<int>(Hash.GET_PED_TYPE, ped.Handle);
            return type == 6 || type == 27;
        }

        public static bool IsHudHidden()
        {
            return Function.Call<bool>(Hash.IS_HUD_HIDDEN) || Function.Call<bool>(Hash.IS_PAUSE_MENU_ACTIVE)
                || Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING) || Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS)
                || Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT);
        }

        /// <summary>0.9 to 1 of the screen.</summary>
        public static float SafeZone() => Function.Call<float>(Hash.GET_SAFE_ZONE_SIZE);

        /// <summary>Weather name hashes the game blends between, and how far, 0 to 1.</summary>
        public static void Weather(out int from, out int to, out float blend)
        {
            var a = new OutputArgument();
            var b = new OutputArgument();
            var t = new OutputArgument();
            Function.Call(Hash.GET_CURR_WEATHER_STATE, a, b, t);
            from = a.GetResult<int>();
            to = b.GetResult<int>();
            blend = t.GetResult<float>();
        }

        /// <summary>Traffic's heading at the nearest road node, and the node; false with none.</summary>
        public static bool TrafficHeading(Vector3 pos, out float heading, out Vector3 nodePosition)
        {
            var node = new OutputArgument();
            var h = new OutputArgument();
            bool found = Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, pos.X, pos.Y, pos.Z, node, h, 1, 3f, 0f);
            heading = found ? h.GetResult<float>() : 0f;
            nodePosition = found ? node.GetResult<Vector3>() : Vector3.Zero;
            return found;
        }

        /// <summary>
        /// Requests the road nodes within half m of center, which the game loads only around the player; true once
        /// they're loaded. Call each frame until then.
        /// </summary>
        public static bool RequestNodes(Vector3 center, float half)
        {
            float x1 = center.X - half, y1 = center.Y - half, x2 = center.X + half, y2 = center.Y + half;
            Function.Call<bool>(Hash.REQUEST_PATH_NODES_IN_AREA_THIS_FRAME, x1, y1, x2, y2);
            return Function.Call<bool>(Hash.ARE_NODES_LOADED_FOR_AREA, x1, y1, x2, y2);
        }

        /// <summary>The nearest road link's lanes each way and median width; false with none.</summary>
        public static bool ClosestRoad(Vector3 pos, out int lanesForward, out int lanesBack, out float median)
        {
            var from = new OutputArgument();
            var to = new OutputArgument();
            var forward = new OutputArgument();
            var back = new OutputArgument();
            var width = new OutputArgument();
            bool found = Function.Call<bool>(Hash.GET_CLOSEST_ROAD, pos.X, pos.Y, pos.Z, 1f, 1, from, to, forward, back, width, false);
            lanesForward = found ? forward.GetResult<int>() : 0;
            lanesBack = found ? back.GetResult<int>() : 0;
            median = found ? width.GetResult<float>() : 0f;
            return found;
        }

        /// <summary>The nearest road node's flags; -1 with none. Bit 64 marks a highway.</summary>
        public static int NodeFlags(Vector3 pos)
        {
            var density = new OutputArgument();
            var flags = new OutputArgument();
            return Function.Call<bool>(Hash.GET_VEHICLE_NODE_PROPERTIES, pos.X, pos.Y, pos.Z, density, flags) ? flags.GetResult<int>() : -1;
        }

        /// <summary>Lowest ground in the heightmap's cell; always loaded, and coarse.</summary>
        public static float HeightmapFloor(float x, float y) => Function.Call<float>(Hash.GET_APPROX_FLOOR_FOR_POINT, x, y);

        /// <summary>Ray against map collision, read with RayResult on a later frame.</summary>
        public static int StartRay(Vector3 from, Vector3 to)
        {
            return Function.Call<int>(Hash.START_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapCollision, 0, 7);
        }

        /// <summary>0 for no such ray, 1 while pending, 2 when done.</summary>
        public static int RayResult(int handle, out bool hit)
        {
            var h = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var entity = new OutputArgument();
            int status = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, handle, h, end, normal, entity);
            hit = status == 2 && h.GetResult<int>() != 0;
            return status;
        }
    }
}
