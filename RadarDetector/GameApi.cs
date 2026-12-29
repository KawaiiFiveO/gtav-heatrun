using System;
using System.Collections.Generic;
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

        /// <summary>Highest wanted level the player can get, 0 to 5.</summary>
        public static int MaxWantedLevel
        {
            get => Function.Call<int>(Hash.GET_MAX_WANTED_LEVEL);
            set => Function.Call(Hash.SET_MAX_WANTED_LEVEL, value);
        }

        public static void SetWantedLevel(int level)
        {
            Function.Call(Hash.SET_PLAYER_WANTED_LEVEL, Game.Player.Handle, level, false);
            Function.Call(Hash.SET_PLAYER_WANTED_LEVEL_NOW, Game.Player.Handle, false);
        }

        public static void ClearWantedLevel() => Function.Call(Hash.CLEAR_PLAYER_WANTED_LEVEL, Game.Player.Handle);

        public static bool IsShooting(Ped ped) => Function.Call<bool>(Hash.IS_PED_SHOOTING, ped.Handle);

        /// <summary>Time since the player hit someone on foot with a car, ms; below 0 for never.</summary>
        public static int SinceHitPed() => Function.Call<int>(Hash.GET_TIME_SINCE_PLAYER_HIT_PED, Game.Player.Handle);

        /// <summary>Time since the player hit another vehicle, ms; below 0 for never.</summary>
        public static int SinceHitVehicle() => Function.Call<int>(Hash.GET_TIME_SINCE_PLAYER_HIT_VEHICLE, Game.Player.Handle);

        /// <summary>While wanted, police are searching: the stars flash grey.</summary>
        public static bool PoliceSearching() => Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player.Handle);

        /// <summary>HeatRun's round map goes by it, too.</summary>
        public static void SetPoliceOnMinimap(bool shown)
        {
            Function.Call(Hash.SET_POLICE_RADAR_BLIPS, shown);
            AppDomain.CurrentDomain.SetData(SharedData.PoliceHidden, !shown);
        }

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

        public static bool IsHudHidden() => HudHiddenBy() != null;

        /// <summary>For logs; null for nothing.</summary>
        public static string HudHiddenBy() =>
            Function.Call<bool>(Hash.IS_HUD_HIDDEN) ? "the game"
            : Function.Call<bool>(Hash.IS_PAUSE_MENU_ACTIVE) ? "the pause menu"
            : Function.Call<bool>(Hash.IS_CUTSCENE_PLAYING) ? "a cutscene"
            : Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) ? "a player switch"
            : Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT) ? "a fade" : null;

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

        /// <summary>The nearest road nodes, up to count, nearest first, and traffic's heading at each.</summary>
        public static List<(Vector3 Position, float Heading)> NearestNodes(Vector3 pos, int count)
        {
            var nodes = new List<(Vector3, float)>();
            for (int n = 1; n <= count; n++)
            {
                var node = new OutputArgument();
                var heading = new OutputArgument();
                var lanes = new OutputArgument();
                if (!Function.Call<bool>(Hash.GET_NTH_CLOSEST_VEHICLE_NODE_WITH_HEADING, pos.X, pos.Y, pos.Z, n, node, heading, lanes, 1, 3f, 0f))
                {
                    break;
                }
                nodes.Add((node.GetResult<Vector3>(), heading.GetResult<float>()));
            }
            return nodes;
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
            => ClosestRoad(pos, out lanesForward, out lanesBack, out median, out _);

        /// <summary>Also the link's direction, from one end to the other; zero with none.</summary>
        public static bool ClosestRoad(Vector3 pos, out int lanesForward, out int lanesBack, out float median, out Vector3 link)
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
            link = found ? to.GetResult<Vector3>() - from.GetResult<Vector3>() : Vector3.Zero;
            return found;
        }

        /// <summary>Debug: a 3D line, this frame.</summary>
        public static void DrawLine(Vector3 a, Vector3 b, System.Drawing.Color color)
        {
            Function.Call(Hash.DRAW_LINE, a.X, a.Y, a.Z, b.X, b.Y, b.Z, (int)color.R, (int)color.G, (int)color.B, (int)color.A);
        }

        /// <summary>An upright cylinder standing on bottom, this frame.</summary>
        public static void DrawCylinder(Vector3 bottom, float radius, float height, System.Drawing.Color color) =>
            DrawMarker(1, bottom, new Vector3(radius * 2f, radius * 2f, height), color, false);

        /// <summary>A checkered flag that faces the camera, this frame.</summary>
        public static void DrawFlag(Vector3 middle, float size, System.Drawing.Color color) => DrawMarker(4, middle, new Vector3(size, size, size), color, true);

        static void DrawMarker(int type, Vector3 at, Vector3 size, System.Drawing.Color color, bool faceCamera) =>
            Function.Call(Hash.DRAW_MARKER, type, at.X, at.Y, at.Z, 0f, 0f, 0f, 0f, 0f, 0f,
                size.X, size.Y, size.Z, (int)color.R, (int)color.G, (int)color.B, (int)color.A, false, faceCamera, 2, false, 0, 0, false);

        /// <summary>The area's name, in the game's language.</summary>
        public static string AreaName(Vector3 pos) => World.GetZoneLocalizedName(pos) ?? "";

        public static string StreetName(Vector3 pos)
        {
            var street = new OutputArgument();
            var crossing = new OutputArgument();
            Function.Call(Hash.GET_STREET_NAME_AT_COORD, pos.X, pos.Y, pos.Z, street, crossing);
            return NameOfStreet(street.GetResult<int>());
        }

        /// <summary>By the name's hash; empty for none.</summary>
        public static string NameOfStreet(int hash) => Function.Call<string>(Hash.GET_STREET_NAME_FROM_HASH_KEY, hash) ?? "";

        /// <summary>In a road node's flags.</summary>
        public const int HighwayFlag = 64;

        /// <summary>The nearest road node's flags; -1 with none.</summary>
        public static int NodeFlags(Vector3 pos)
        {
            var density = new OutputArgument();
            var flags = new OutputArgument();
            return Function.Call<bool>(Hash.GET_VEHICLE_NODE_PROPERTIES, pos.X, pos.Y, pos.Z, density, flags) ? flags.GetResult<int>() : -1;
        }

        /// <summary>Lowest ground in the heightmap's cell; always loaded, and coarse.</summary>
        public static float HeightmapFloor(float x, float y) => Function.Call<float>(Hash.GET_APPROX_FLOOR_FOR_POINT, x, y);

        /// <summary>
        /// Requests a model, and is true once it's loaded. Call each frame until then; Model.Request with a timeout yields
        /// frames inside the tick, which skips the display's drawing.
        /// </summary>
        public static bool Load(Model model)
        {
            if (model.IsLoaded)
            {
                return true;
            }
            model.Request();
            return false;
        }

        /// <summary>Creates a vehicle from a loaded model; null when the game has no room for it.</summary>
        public static Vehicle CreateVehicle(Model model, Vector3 position, float heading)
        {
            if (World.VehicleCount >= World.VehicleCapacity || !model.IsVehicle || !model.IsLoaded)
            {
                return null;
            }
            int handle = Function.Call<int>(Hash.CREATE_VEHICLE, model.Hash, position.X, position.Y, position.Z, heading, false, false, false);
            model.MarkAsNoLongerNeeded();
            var vehicle = Entity.FromHandle(handle) as Vehicle;
            if (vehicle != null)
            {
                Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, vehicle.Handle, 5f);
            }
            return vehicle;
        }

        /// <summary>Creates a prop that can move from a loaded model, not on the ground yet; null when the game has no room for it.</summary>
        public static Prop CreateProp(Model model, Vector3 position, float heading)
        {
            if (!model.IsLoaded)
            {
                return null;
            }
            var prop = Entity.FromHandle(Function.Call<int>(Hash.CREATE_OBJECT_NO_OFFSET, model.Hash, position.X, position.Y, position.Z, false, false, true)) as Prop;
            if (prop != null)
            {
                prop.Heading = heading;
            }
            return prop;
        }

        /// <summary>Creates a cop from a loaded model, driving vehicle, who stays put until let go.</summary>
        public static Ped CreateCop(Vehicle vehicle, Model model)
        {
            if (!model.IsLoaded)
            {
                return null;
            }
            const int Cop = 6, Driver = -1;
            int handle = Function.Call<int>(Hash.CREATE_PED_INSIDE_VEHICLE, vehicle.Handle, Cop, model.Hash, Driver, false, false);
            model.MarkAsNoLongerNeeded();
            var ped = Entity.FromHandle(handle) as Ped;
            if (ped != null)
            {
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, ped.Handle, true);
            }
            return ped;
        }

        /// <summary>Lets a cop created by CreateCop react to the world again, such as to chase.</summary>
        public static void LetGo(Ped ped)
        {
            if (ped != null && ped.Exists())
            {
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, ped.Handle, false);
            }
        }

        public static bool IsMissionEntity(Entity e) => Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, e.Handle);

        public static bool Exists(int handle) => Function.Call<bool>(Hash.DOES_ENTITY_EXIST, handle);

        /// <summary>World.CreateBlip; Blip.Create, its replacement on Legacy, is missing on Enhanced.</summary>
        public static Blip CreateBlip(Vector3 position)
        {
#pragma warning disable CS0618
            return World.CreateBlip(position);
#pragma warning restore CS0618
        }

        /// <summary>Keeps an ambient entity from being unloaded, until Release.</summary>
        public static void Claim(Entity e) => Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, e.Handle, true, true);

        /// <summary>Gives a claimed or created entity back to the game, which unloads it when it likes.</summary>
        public static void Release(Entity e)
        {
            if (e != null && e.Exists())
            {
                e.MarkAsNoLongerNeeded();
            }
        }

        public static void SetSiren(Vehicle v, bool on)
        {
            if (v != null && v.Exists())
            {
                Function.Call(Hash.SET_VEHICLE_SIREN, v.Handle, on);
            }
        }

        /// <summary>Reports crime type 4, speeding vehicle, to the game's police.</summary>
        public static void ReportSpeeding()
        {
            const int Speeding = 4;
            int threshold = Function.Call<int>(Hash.GET_WANTED_LEVEL_THRESHOLD, 1);
            Function.Call(Hash.REPORT_CRIME, Game.Player.Handle, Speeding, threshold);
        }

        /// <summary>The headlights and high beams are switched on, also when broken.</summary>
        public static void Headlights(Vehicle car, out bool on, out bool high)
        {
            OutputArgument low = new OutputArgument(), beams = new OutputArgument();
            Function.Call<bool>(Hash.GET_VEHICLE_LIGHTS_STATE, car.Handle, low, beams);
            // As numbers: BOOL is 4 bytes.
            on = low.GetResult<int>() != 0;
            high = beams.GetResult<int>() != 0;
        }

        /// <summary>How far the player presses the brake in a vehicle, 0 to 1, also while other mods turn that control off.</summary>
        public static float BrakePedal() =>
            Math.Max(Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, (int)Control.VehicleBrake), Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, (int)Control.VehicleBrake));

        /// <summary>Game date and time: month 0 to 11.</summary>
        public static void Clock(out int year, out int month, out int day, out int minuteOfDay)
        {
            year = Function.Call<int>(Hash.GET_CLOCK_YEAR);
            month = Function.Call<int>(Hash.GET_CLOCK_MONTH);
            day = Function.Call<int>(Hash.GET_CLOCK_DAY_OF_MONTH);
            minuteOfDay = Function.Call<int>(Hash.GET_CLOCK_HOURS) * 60 + Function.Call<int>(Hash.GET_CLOCK_MINUTES);
        }

        /// <summary>Height of a model's bounding box, m.</summary>
        public static float ModelHeight(Model model)
        {
            var min = new OutputArgument();
            var max = new OutputArgument();
            Function.Call(Hash.GET_MODEL_DIMENSIONS, model.Hash, min, max);
            return max.GetResult<Vector3>().Z - min.GetResult<Vector3>().Z;
        }

        /// <summary>First vehicle a ray hits now, ignoring ignore; null for none.</summary>
        public static Vehicle VehicleOnRay(Vector3 from, Vector3 to, Entity ignore)
        {
            const int Vehicles = 2;
            int handle = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z,
                Vehicles, ignore?.Handle ?? 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var entity = new OutputArgument();
            int status = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, handle, hit, end, normal, entity);
            return status == 2 && hit.GetResult<int>() != 0 ? Entity.FromHandle(entity.GetResult<int>()) as Vehicle : null;
        }

        /// <summary>A ray against map collision is clear now.</summary>
        public static bool MapClear(Vector3 from, Vector3 to)
        {
            int handle = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z,
                MapCollision, 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var entity = new OutputArgument();
            return Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, handle, hit, end, normal, entity) == 2 && hit.GetResult<int>() == 0;
        }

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
