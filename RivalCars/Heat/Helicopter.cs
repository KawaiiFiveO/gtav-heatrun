using System;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>The police helicopter: unarmed, can't be taken down, and follows the player or flies over the area police search.</summary>
    sealed class Helicopter
    {
        const string Model = "polmav", PilotModel = "s_m_y_pilot_01";
        /// <summary>Starts this far behind the camera, and this high over the highest ground there, m.</summary>
        const float StartBack = 400f, StartUp = 90f;
        /// <summary>Over the player, and over the area, m; and speed to it, m/s.</summary>
        const float ChaseUp = 45f, SearchUp = 60f, SearchSpeed = 35f, LeaveSpeed = 60f;
        /// <summary>Behind the player in a chase, and over the highest ground ahead at least, m; the game's task hovers over the area from this close, m.</summary>
        const float ChaseBack = 25f, GroundUp = 25f, SearchNear = 80f;
        /// <summary>For the log: caught up this close, m.</summary>
        const float Caught = 100f;
        const int LookMs = 200, OrderMs = 4000, LeaveMs = 30000, LogMs = 5000;
        /// <summary>Removed this far away, out of view, once it leaves, m.</summary>
        const float GoneRange = 450f;
        const int Sprite = 64, Red = 1, Blue = 3, FlashMs = 400;

        readonly Action<string> log;
        Vehicle heli;
        Ped pilot;
        Blip blip;
        Entity chased;
        int nextLook, nextOrder, nextLog, leftAt = -1;
        float fastest, time, seen, caughtAt;

        public Helicopter(Action<string> log)
        {
            this.log = log;
        }

        public bool Exists => heli != null;

        public bool Leaving => leftAt >= 0;

        /// <summary>Null with no helicopter, or one that leaves.</summary>
        public Vector3? Place => Exists && !Leaving && heli.Exists() ? heli.Position : (Vector3?)null;

        /// <summary>Null with no helicopter.</summary>
        public Ped Pilot => Exists && pilot.Exists() ? pilot : null;

        /// <summary>At the last look; from above, it sees all around.</summary>
        public bool Sees { get; private set; }

        /// <summary>Creates it, once its models are loaded; call each frame until it exists.</summary>
        public void Call(Entity player)
        {
            if (Exists || !GameApi.Load(new Model(Model)) || !GameApi.Load(new Model(PilotModel)))
            {
                return;
            }
            Vector3 back = -Flatland.Flat(GameplayCamera.Direction), at = player.Position + back * StartBack;
            at.Z = Math.Max(player.Position.Z, Function.Call<float>(Hash.GET_APPROX_HEIGHT_FOR_POINT, at.X, at.Y)) + StartUp;
            heli = GameApi.CreateVehicle(new Model(Model), at, Roads.HeadingOf(-back));
            pilot = heli == null ? null : GameApi.CreateCop(heli, new Model(PilotModel));
            if (pilot == null)
            {
                heli?.Delete();
                heli = null;
                return;
            }
            GameApi.Claim(heli);
            GameApi.Claim(pilot);
            heli.IsInvincible = pilot.IsInvincible = true;
            Function.Call(Hash.SET_PED_KEEP_TASK, pilot.Handle, true);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, heli.Handle, true, true, false);
            Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, heli.Handle);
            Function.Call(Hash.SET_VEHICLE_LIVERY, heli.Handle, 0);
            Function.Call(Hash.SET_VEHICLE_SEARCHLIGHT, heli.Handle, true, true);
            heli.Velocity = Flatland.Flatten(player.Velocity);
            leftAt = -1;
            nextOrder = nextLook = nextLog = 0;
            chased = null;
            fastest = time = seen = 0f;
            caughtAt = -1f;
            log(I($"helicopter came, {at.DistanceTo(player.Position):0} m away"));
        }

        /// <summary>One frame. area is the middle of the one police search.</summary>
        public void Update(int now, float dt, Entity player, Pursuit state, Vector3 area, HeatConfig config)
        {
            if (!Exists)
            {
                return;
            }
            if (!heli.Exists() || !pilot.Exists() || pilot.IsDead)
            {
                Remove("gone");
                return;
            }
            float distance = heli.Position.DistanceTo(player.Position);
            if (Leaving)
            {
                Sees = false;
                bool hidden = !PlayerView.Sees(heli.Position);
                if ((hidden && distance > GoneRange) || (hidden && now - leftAt > LeaveMs) || now - leftAt > 2 * LeaveMs)
                {
                    Remove("left");
                }
                return;
            }
            fastest = Math.Max(fastest, heli.Speed);
            time += dt;
            seen += Sees ? dt : 0f;
            caughtAt = caughtAt < 0f && Flatland.Flatten(player.Position - heli.Position).Length() < Caught ? time : caughtAt;
            if (now >= nextLook)
            {
                nextLook = now + LookMs;
                const int MapAndObjects = 17;
                Sees = Flatland.Flatten(player.Position - heli.Position).Length() <= config.HeliView
                    && Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, heli.Handle, player.Handle, MapAndObjects);
            }
            if (now >= nextLog)
            {
                nextLog = now + LogMs;
                log(I($"helicopter: {distance:0} m from the player, {heli.Position.Z - player.Position.Z:0} m over them, {heli.HeightAboveGround:0} m over the ground, {heli.Speed * 3.6f:0} km/h, player {player.Speed * 3.6f:0} km/h, {state}{(Sees ? ", sees" : "")}"));
            }
            Order(now, player, state, area);
            Steer(dt, player, state, area, config.HeliSpeed);
            ShowBlip(config.CopBlips, now);
        }

        /// <summary>Sets its velocity to keep up; the game's task turns and tilts it.</summary>
        void Steer(float dt, Entity player, Pursuit state, Vector3 area, float top)
        {
            bool chase = state == Pursuit.Chase;
            Vector3 moving = chase ? player.Velocity : Vector3.Zero, place = chase ? player.Position + Vector3.WorldUp * ChaseUp : area + Vector3.WorldUp * SearchUp;
            if (chase && player.Speed > 5f)
            {
                place -= Flatland.Flat(player.Velocity) * ChaseBack;
            }
            else if (!chase && heli.Position.DistanceTo2D(place) < SearchNear)
            {
                return;
            }
            place.Z = Math.Max(place.Z, HighestAhead() + GroundUp);
            if (dt > 0f)
            {
                heli.Velocity = HeliFlight.Next(heli.Velocity, place - heli.Position, moving, top, dt);
            }
        }

        /// <summary>Of the map under it and where it gets to within 3 s, m.</summary>
        float HighestAhead()
        {
            float highest = float.MinValue;
            for (int s = 0; s <= 3; s++)
            {
                Vector3 at = heli.Position + heli.Velocity * s;
                highest = Math.Max(highest, Function.Call<float>(Hash.GET_APPROX_HEIGHT_FOR_POINT, at.X, at.Y));
            }
            return highest;
        }

        void Order(int now, Entity player, Pursuit state, Vector3 area)
        {
            if (state == Pursuit.Chase)
            {
                if (chased != player)
                {
                    chased = player;
                    Function.Call(Hash.TASK_HELI_CHASE, pilot.Handle, player.Handle, 0f, 0f, ChaseUp);
                }
            }
            else if (chased != null || now >= nextOrder)
            {
                chased = null;
                nextOrder = now + OrderMs;
                Fly(new Vector3(area.X, area.Y, area.Z + SearchUp), SearchSpeed);
            }
        }

        void Fly(Vector3 to, float speed)
        {
            const int GoTo = 4;
            const float Radius = 20f, AnyHeading = -1f, SlowDown = 60f;
            const int MostUp = 80, LeastUp = 30;
            Function.Call(Hash.TASK_HELI_MISSION, pilot.Handle, heli.Handle, 0, 0, to.X, to.Y, to.Z, GoTo, speed, Radius, AnyHeading, MostUp, LeastUp, SlowDown, 0);
        }

        /// <summary>Its time is over: flies away, and is removed out of view.</summary>
        public void Leave(int now, Entity player)
        {
            if (!Exists || Leaving)
            {
                return;
            }
            leftAt = now;
            Sees = false;
            RemoveBlip();
            Function.Call(Hash.SET_VEHICLE_SEARCHLIGHT, heli.Handle, false, false);
            Vector3 away = Flatland.Flat(heli.Position - player.Position);
            Fly(heli.Position + away * 2000f + Vector3.WorldUp * 100f, LeaveSpeed);
            log(I($"helicopter leaves after {time:0} s: up to {fastest * 3.6f:0} km/h, saw the player for {seen:0} s, {(caughtAt < 0f ? "never caught up" : I($"caught up in {caughtAt:0} s"))}"));
        }

        /// <summary>Deletes it.</summary>
        public void Remove(string why)
        {
            if (!Exists)
            {
                return;
            }
            RemoveBlip();
            if (pilot.Exists())
            {
                pilot.Delete();
            }
            if (heli.Exists())
            {
                heli.Delete();
            }
            heli = null;
            pilot = null;
            chased = null;
            leftAt = -1;
            Sees = false;
            log("helicopter removed: " + why);
        }

        void ShowBlip(bool shown, int now)
        {
            if (!shown)
            {
                RemoveBlip();
                return;
            }
            if (blip == null || !blip.Exists())
            {
                blip = heli.AddBlip();
                if (blip == null)
                {
                    return;
                }
                Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, Sprite);
                Function.Call(Hash.SET_BLIP_SCALE, blip.Handle, 0.9f);
            }
            Function.Call(Hash.SET_BLIP_COLOUR, blip.Handle, Sees && now / FlashMs % 2 == 0 ? Red : Blue);
        }

        void RemoveBlip()
        {
            if (blip != null && blip.Exists())
            {
                blip.Delete();
            }
            blip = null;
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
