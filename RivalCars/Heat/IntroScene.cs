using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// The start animation of a duel: the camera goes back along the car in front with the other behind it, then both cars are held
    /// at the same speed and distance. Both are driven along the road until it ends.
    /// </summary>
    sealed class IntroScene
    {
        /// <summary>Camera and hold, s; and the farthest from one car to the other, m.</summary>
        public const float MoveTime = 3.5f, HoldTime = 3f;
        const float Gap = IntroCamera.FirstGap;
        /// <summary>Speed of both cars, m/s, and how fast the player's gets there, m/s².</summary>
        const float Slowest = 100f / 3.6f, Fastest = 180f / 3.6f, Accel = 12f;
        /// <summary>Road needed after the end, and cleared of vehicles, m; and half the width cleared, beside the way and with the camera's side, m.</summary>
        const float After = 200f, Cleared = 150f, HalfWidth = 2.7f, CameraWidth = 5.5f;
        const int LoadMs = 10000, ClearMs = 150;
        /// <summary>By GET_RENDERING_CAM.</summary>
        const int GameCamera = -1;
        /// <summary>Of the camera's way that's checked for walls ahead of it, s.</summary>
        const float WallAhead = 0.4f;

        /// <summary>Both cars are on their way by then, s.</summary>
        const float Settled = 2.5f;

        enum Stage { None, Load, Move, Hold }

        readonly Fleet fleet;
        readonly Action<string> log;
        Stage stage;
        Vehicle own;
        Rival rival;
        IntroPath path;
        Model model;
        RivalName name;
        /// <summary>height is the front car's middle over the road, m.</summary>
        float time, speed, height, wanted, ownAlong, rivalAlong, ownOff, rivalOff, most, ownFrom;
        int side, cam, loadUntil, nextClear, taken, removed;
        IntroWatch watch;
        /// <summary>Cars that take no damage until the end, and did before.</summary>
        List<Vehicle> guarded = new List<Vehicle>();
        /// <summary>The player is in front.</summary>
        bool ahead;

        public IntroScene(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            this.log = log;
        }

        public bool On => stage != Stage.None;

        /// <summary>The camera isn't the game's.</summary>
        public bool Shows => stage == Stage.Move;

        /// <summary>From the start, s.</summary>
        public float Time => time;

        /// <summary>To the end while both cars are held, s; null before.</summary>
        public float? Left => stage == Stage.Hold ? MoveTime + HoldTime - time : (float?)null;

        /// <summary>m/s.</summary>
        public float Speed => speed;

        public Rival Rival => rival;

        /// <summary>From the player to the road 1.5 km ahead or so.</summary>
        public Vector3 Way { get; private set; }

        /// <summary>Of the car in front, m.</summary>
        float FrontAlong => Math.Max(ownAlong, rivalAlong);

        Vehicle Front => ahead ? own : rival.Car;

        /// <summary>Debug: starts with the closest rival, or a new one; the fleet's DuelRival where it's set. Gives why it can't, null when it does.</summary>
        public string Call(int now, Vehicle player)
        {
            const float Near = 300f;
            own = player;
            bool set = fleet.DuelRival.Length > 0;
            Rival near = set ? fleet.Rivals.FirstOrDefault(r => fleet.IsForDuels(r) && r.Wreck == null) : fleet.Nearest(player.Position);
            if (near != null && near.Wreck == null && near.Car.Exists() && (set || near.Car.Position.DistanceTo(player.Position) < Near))
            {
                return Start(player, near, RouteFrom(player), IsAhead(player, near.Car));
            }
            name = fleet.DuelName ?? fleet.PickName(Array.Empty<RivalName>());
            model = fleet.SetCar(name) is PoolCar car ? new Model(car.Hash) : fleet.RideModel();
            loadUntil = now + LoadMs;
            stage = Stage.Load;
            return null;
        }

        RaceRoute RouteFrom(Vehicle player) => RaceRoute.Make(fleet.Map, player.Position, CopDriver.WayOf(player), 3000f, fleet.Random);

        public static bool IsAhead(Vehicle player, Vehicle other) => Vector3.Dot(player.Position - other.Position, CopDriver.WayOf(player)) > 0f;

        /// <summary>Why it can't start here, null when it can, for a player in front of the rival or behind; changes nothing in the game.</summary>
        public string Check(Vehicle player, Rival other, RaceRoute route, bool inFront)
        {
            ahead = inFront;
            Vector3 at = player.Position, way = CopDriver.WayOf(player);
            if (route == null || !fleet.Map.Find(at, way, RaceRoute.Join, out MapRoad road, out float along))
            {
                return "Not on a freeway";
            }
            Func<float, RoadNode?> nodes = route.Ahead(at, way);
            path = nodes == null ? null : IntroPath.Make(d => d < 0f ? fleet.Map.NodeBehind(road, along, -d) : nodes(d), at, Gap + (MoveTime + HoldTime) * Fastest + After);
            if (path == null)
            {
                return "No road ahead";
            }
            if (ahead && path.Start < Gap)
            {
                return "No road behind";
            }
            const float Farther = 1500f;
            Way = ((nodes(Farther) ?? nodes(Farther / 3f))?.Position ?? at + way) - at;
            ownAlong = path.Start;
            rivalAlong = RivalAlong(0f, ownAlong);
            wanted = path.SpeedFor(Math.Max(Slowest, Math.Min(Fastest, player.Speed)), MoveTime + HoldTime, Gap);
            Vector3 size = Rival.SizeOf(ahead ? player : other.Car);
            int first = fleet.Random.Next(2) * 2 - 1;
            side = new[] { first, -first }.FirstOrDefault(s => WallAt(s, size) == null);
            if (side == 0)
            {
                return "No room for the camera: " + WallAt(first, size);
            }
            if (CarWall() is float wall)
            {
                return I($"No room for the cars after {wall:0} m");
            }
            return null;
        }

        /// <summary>
        /// The first frame. inFront is for the player in front of the rival, and safe for no damage to both cars until the end.
        /// Gives why it can't start, null when it does.
        /// </summary>
        public string Start(Vehicle player, Rival other, RaceRoute route, bool inFront, bool safe = false)
        {
            stage = Stage.None;
            if (Check(player, other, route, inFront) is string why)
            {
                return why;
            }
            own = player;
            rival = other;
            time = most = 0f;
            taken = removed = nextClear = 0;
            speed = player.Speed;
            height = Math.Max(0.2f, Math.Min(1.2f, Front.HeightAboveGround));
            ownFrom = path.Start;
            Clear(true);
            PlaceRival();
            // With the debug key, its challenge would go on, and start a duel right after.
            rival.Challenger?.Cancel();
            rival.Led = true;
            guarded = (safe ? new[] { own, rival.Car } : Array.Empty<Vehicle>()).Where(c => !c.IsInvincible).ToList();
            guarded.ForEach(c => c.IsInvincible = true);
            Vector3 at = player.Position;
            cam = Function.Call<int>(Hash.CREATE_CAM_WITH_PARAMS, "DEFAULT_SCRIPTED_CAMERA", at.X, at.Y, at.Z, 0f, 0f, 0f, IntroCamera.Fov, false, 2);
            Function.Call(Hash.DISPLAY_HUD, false);
            watch = new IntroWatch("animation", cam);
            stage = Stage.Move;
            Aim(0f);
            Show();
            taken = 0;
            log(I($"intro: with {rival.Label}, {wanted * Rival.ToKmh:0} km/h, player {speed * Rival.ToKmh:0} km/h, {path.Locate(at).Side:0.0} m beside the lane, {(ahead ? "player" : "rival")} in front, camera on the {(side > 0 ? "right" : "left")}, {removed} vehicles removed, camera {cam}"));
            return null;
        }

        /// <summary>Puts the rival's car in its place; the camera cuts in this frame.</summary>
        void PlaceRival()
        {
            Vehicle car = rival.Car;
            Vector3 place = path.At(rivalAlong), way = path.WayAt(rivalAlong);
            float up = Math.Max(0.3f, car.HeightAboveGround);
            var ground = new OutputArgument();
            float z = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, place.X, place.Y, place.Z + 3f, ground, false, false) ? ground.GetResult<float>() : place.Z;
            car.PositionNoOffset = new Vector3(place.X, place.Y, z + Math.Min(up, 1.2f));
            car.Heading = Roads.HeadingOf(way);
            car.LocalRotationVelocity = Vector3.Zero;
            car.Velocity = way * speed;
        }

        /// <summary>Call each frame. True in the frame it ends; failed is then why it didn't start, null for no failure.</summary>
        public bool Update(int now, float dt, out string failed)
        {
            failed = null;
            if (stage == Stage.Load)
            {
                return Load(now, out failed);
            }
            if (!own.Exists() || !rival.Car.Exists() || rival.Wreck != null || Game.Player.Character.CurrentVehicle != own)
            {
                End("a car is gone");
                return true;
            }
            // Before this frame's changes, for those of other scripts.
            Watch();
            dt = Math.Max(dt, 0.001f);
            time += dt;
            TakeControls();
            speed += Math.Max(-Accel * dt, Math.Min(Accel * dt, wanted - speed));
            ownOff = Drive(own, ownAlong, speed, dt);
            ownAlong += speed * dt;
            // The rival makes the distance between both; the player's speed is even.
            float next = RivalAlong(time + dt, ownAlong);
            rivalOff = Drive(rival.Car, rivalAlong, (next - rivalAlong) / dt, dt);
            rivalAlong = next;
            if (time > Settled)
            {
                most = Math.Max(most, Math.Max(ownOff, rivalOff));
            }
            if (now >= nextClear)
            {
                nextClear = now + ClearMs;
                Clear(false);
            }
            Ghost();
            if (stage == Stage.Move)
            {
                Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
                bool skipped = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)Control.VehicleHandbrake), wall = !Clear(time);
                Aim(time);
                Show();
                if (time >= MoveTime || skipped || wall)
                {
                    log(I($"intro: camera back after {time:0.0} s{(skipped ? ", skipped" : wall ? ", wall ahead" : "")}, {taken} times turned off by another script"));
                    // Seen from behind now, so what's ahead goes before.
                    Clear(true);
                    HideCamera();
                    time = MoveTime;
                    stage = Stage.Hold;
                    log(watch.Describe());
                    watch = new IntroWatch("countdown", GameCamera);
                }
                return false;
            }
            if (time < MoveTime + HoldTime)
            {
                return false;
            }
            End("done");
            return true;
        }

        bool Load(int now, out string failed)
        {
            failed = null;
            if (!own.Exists() || Game.Player.Character.CurrentVehicle != own || now > loadUntil)
            {
                failed = "No rival's car loaded";
                stage = Stage.None;
                return true;
            }
            if (!GameApi.Load(model))
            {
                return false;
            }
            RaceRoute route = RouteFrom(own);
            RoadNode? node = route?.Ahead(own.Position, CopDriver.WayOf(own))?.Invoke(Gap * 2f);
            Vehicle car = node.HasValue ? Fleet.CreateAt(model, node.Value, node.Value.Lanes.Offset(0)) : null;
            Ped driver = car == null ? null : Fleet.CreateDriver(car);
            if (driver == null)
            {
                car?.Delete();
                failed = node.HasValue ? "No room for a rival" : "Not on a freeway";
                stage = Stage.None;
                return true;
            }
            failed = Start(own, fleet.Add(car, driver, fleet.Fast, name), route, false);
            return failed != null;
        }

        /// <summary>The rival's place with the player's at along, m.</summary>
        float RivalAlong(float at, float along) => along + (ahead ? -1f : 1f) * IntroCamera.GapAt(at, HoldTime);

        /// <summary>One frame of a car whose place is along, m, at a speed, m/s. Gives how far off it was, m.</summary>
        float Drive(Vehicle car, float along, float at, float dt)
        {
            Vector3 position = car.Position;
            CarMotion.Apply(car, path.Step(along, at, dt, position, car.ForwardVector, time > Settled), dt);
            return Vector3.Distance2D(position, path.At(along));
        }

        /// <summary>The pause menu stays, and buttons that DriftPhysicsV can have for shifts.</summary>
        static void TakeControls()
        {
            Function.Call(Hash.DISABLE_ALL_CONTROL_ACTIONS, 0);
            foreach (Control control in new[] { Control.FrontendPause, Control.FrontendPauseAlternate, Control.ScriptPadUp, Control.ScriptPadDown })
            {
                Function.Call(Hash.ENABLE_CONTROL_ACTION, 0, (int)control, true);
            }
        }

        /// <summary>
        /// Removes traffic in both cars' way, and beside it where the camera goes; all of it at a cut, and otherwise only what isn't
        /// on the screen. No new traffic comes.
        /// </summary>
        void Clear(bool all)
        {
            float end = path.Start + Gap + (MoveTime + HoldTime) * wanted + Cleared;
            foreach (Vehicle v in World.GetNearbyVehicles(own.Position, end - ownAlong + 50f))
            {
                if (v == own || v == rival.Car || !v.Exists() || GameApi.IsMissionEntity(v) || !InWay(v, end) || (!all && v.IsOnScreen))
                {
                    continue;
                }
                foreach (Ped ped in v.Occupants)
                {
                    ped.Delete();
                }
                v.Delete();
                removed++;
            }
        }

        bool InWay(Vehicle v, float end)
        {
            Spot at = path.Locate(v.Position);
            float right = side > 0 && stage != Stage.Hold ? CameraWidth : HalfWidth, left = side < 0 && stage != Stage.Hold ? CameraWidth : HalfWidth;
            return at.Along > Math.Min(ownAlong, rivalAlong) - 12f && at.Along < end && at.Side < right && at.Side > -left && Math.Abs(v.Position.Z - path.At(at.Along).Z) < 5f;
        }

        /// <summary>What can't be removed, such as police and other rivals, or is on the screen, doesn't hit the cars.</summary>
        void Ghost()
        {
            foreach (Hash density in new[] { Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME })
            {
                Function.Call(density, 0f);
            }
            const float Around = 40f;
            foreach (Vehicle car in new[] { own, rival.Car })
            {
                foreach (Vehicle v in World.GetNearbyVehicles(car.Position, Around))
                {
                    if (v != car && v.Exists())
                    {
                        Function.Call(Hash.SET_ENTITY_NO_COLLISION_ENTITY, car.Handle, v.Handle, true);
                        Function.Call(Hash.SET_ENTITY_NO_COLLISION_ENTITY, v.Handle, car.Handle, true);
                    }
                }
            }
        }

        /// <summary>Attached to the car, for no lag at speed.</summary>
        void Aim(float at)
        {
            Vector3 size = Rival.SizeOf(Front), middle = Vector3.WorldUp * height, place = IntroCamera.PlaceAt(at, side, size) - middle, aim = IntroCamera.AimAt(at, side, size) - middle;
            Function.Call(Hash.ATTACH_CAM_TO_ENTITY, cam, Front.Handle, place.X, place.Y, place.Z, true);
            Function.Call(Hash.POINT_CAM_AT_ENTITY, cam, Front.Handle, aim.X, aim.Y, aim.Z, true);
        }

        /// <summary>
        /// Call each frame, even with the camera on the screen: DriftPhysicsV turns off every script camera as its own gives way,
        /// which GET_RENDERING_CAM shows only a frame later. With its StayOn, its camera would start again in that frame.
        /// </summary>
        void Show()
        {
            if (Function.Call<int>(Hash.GET_RENDERING_CAM) != cam)
            {
                taken++;
            }
            Function.Call(Hash.SET_CAM_ACTIVE, cam, true);
            Function.Call(Hash.RENDER_SCRIPT_CAMS, true, false, 0, true, false, 0);
        }

        void Watch()
        {
            watch.Update(new IntroFrame
            {
                HudHidden = Function.Call<bool>(Hash.IS_HUD_HIDDEN),
                MinimapDrawn = Function.Call<bool>(Hash.IS_MINIMAP_RENDERING),
                Camera = Function.Call<int>(Hash.GET_RENDERING_CAM),
                Gear = own.CurrentGear,
                Revs = own.CurrentRPM,
                Length = Game.LastFrameTime,
            }, DescribeCamera);
        }

        string DescribeCamera(int camera)
        {
            if (camera == GameCamera || !Function.Call<bool>(Hash.DOES_CAM_EXIST, camera))
            {
                return camera == GameCamera ? "the game's" : I($"{camera}, gone");
            }
            Vector3 at = Function.Call<Vector3>(Hash.GET_CAM_COORD, camera);
            return I($"{camera}, {at.DistanceTo(own.Position):0.0} m from the player's car, field of view {Function.Call<float>(Hash.GET_CAM_FOV, camera):0}");
        }

        void HideCamera()
        {
            if (cam != 0)
            {
                Function.Call(Hash.SET_CAM_ACTIVE, cam, false);
                Function.Call(Hash.DESTROY_CAM, cam, false);
                cam = 0;
                Function.Call(Hash.RENDER_SCRIPT_CAMS, false, false, 0, true, false, 0);
                Function.Call(Hash.SET_GAMEPLAY_CAM_RELATIVE_HEADING, 0f);
                Function.Call(Hash.SET_GAMEPLAY_CAM_RELATIVE_PITCH, 0f, 1f);
            }
            Function.Call(Hash.DISPLAY_HUD, true);
        }

        /// <summary>No wall soon on the camera's way.</summary>
        bool Clear(float at)
        {
            Vector3 size = Rival.SizeOf(Front);
            float next = Math.Min(MoveTime, at + WallAhead);
            return GameApi.MapClear(PlaceAt(at, FrontAlong, size, side), PlaceAt(next, FrontAlong + (next - at) * speed, size, side));
        }

        /// <summary>How far ahead of the player the cars' way meets a wall, m, as where a ramp joins; null for nowhere.</summary>
        float? CarWall()
        {
            const float Step = 10f, Half = 1f, High = 0.9f;
            for (float d = Math.Min(0f, rivalAlong - ownAlong); d < Gap + (MoveTime + HoldTime) * wanted; d += Step)
            {
                foreach (float beside in new[] { -Half, Half })
                {
                    Vector3 From(float at) => path.At(path.Start + at) + Flatland.Right(path.WayAt(path.Start + at)) * beside + Vector3.WorldUp * High;
                    if (!GameApi.MapClear(From(d), From(d + Step)))
                    {
                        return d;
                    }
                }
            }
            return null;
        }

        /// <summary>Where the camera's whole way meets a wall on a side, as text; null for nowhere.</summary>
        string WallAt(int on, Vector3 size)
        {
            const float Step = 0.25f;
            Vector3? before = null;
            for (float t = 0f; t <= MoveTime; t += Step)
            {
                float along = path.Start + t * wanted + (ahead ? 0f : IntroCamera.GapAt(t, HoldTime));
                Vector3 place = PlaceAt(t, along, size, on), car = path.At(along) + Vector3.WorldUp;
                if (!GameApi.MapClear(car, place) || (before is Vector3 last && !GameApi.MapClear(last, place)))
                {
                    return I($"wall after {t:0.0} s");
                }
                before = place;
            }
            return null;
        }

        /// <summary>The camera's place in the world after t, s, with the car in front at along, m.</summary>
        Vector3 PlaceAt(float t, float along, Vector3 size, int on)
        {
            Vector3 way = path.WayAt(along), place = IntroCamera.PlaceAt(t, on, size);
            return path.At(along + place.Y) + Flatland.Right(way) * place.X + Vector3.WorldUp * place.Z;
        }

        /// <summary>Gives both cars back, and the game's camera and HUD.</summary>
        public void End(string why)
        {
            if (stage == Stage.None)
            {
                return;
            }
            bool drove = stage != Stage.Load;
            stage = Stage.None;
            if (!drove)
            {
                return;
            }
            HideCamera();
            guarded.Where(c => c.Exists()).ToList().ForEach(c => c.IsInvincible = false);
            guarded.Clear();
            if (rival.Car.Exists())
            {
                rival.Led = false;
            }
            float apart = own.Exists() && rival.Car.Exists() ? own.Position.DistanceTo(rival.Car.Position) : 0f;
            log(I($"intro: over, {why}, {time:0.0} s, {ownAlong - ownFrom:0} m, {speed * Rival.ToKmh:0} km/h, {apart:0.0} m apart, wanted {IntroCamera.LastGap:0}; most off the way after {Settled} s {most:0.00} m, last {ownOff:0.00} and {rivalOff:0.00} m; {removed} vehicles removed"));
            log(watch.Describe());
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
