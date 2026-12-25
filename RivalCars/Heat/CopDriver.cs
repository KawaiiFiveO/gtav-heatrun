using System;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Drives a police car on the road map after the player, as a rival drives, by CopTactics.</summary>
    sealed class CopDriver
    {
        /// <summary>Road of the map this close to a car, m.</summary>
        const float Reach = 14f;
        /// <summary>Within this, m, places are compared along the road; farther, by distance.</summary>
        const float Near = 150f;
        /// <summary>A car that spins out is left to the game's physics this long, s.</summary>
        const float SpinTime = 2.2f;

        readonly Rival driver;
        readonly Action<string> log;
        readonly CopTactics tactics;
        readonly SpinOuts spins;
        /// <summary>Yaw a PIT adds to the player's car, rad/s.</summary>
        readonly float pitSpin;
        bool touching, pushed;

        /// <summary>profile, tactics, and spins are the officer's, kept from one road driver to the next.</summary>
        public CopDriver(Fleet fleet, int id, Vehicle car, Ped officer, CarLimits limits, HeatConfig config, int heat, Style profile, CopTactics tactics, SpinOuts spins, Action<string> log)
        {
            Style style = CopStyle.From(profile, heat, config);
            string name = string.Format(CultureInfo.InvariantCulture, "police {0}", id);
            driver = new Rival(id, name, car, officer, style, fleet.Human, fleet.Map, 1f, fleet.Random.Next(), limits, log) { FollowChance = 1f, Police = true };
            if (config.Log)
            {
                driver.CheckRooms();
            }
            this.tactics = tactics;
            this.log = log;
            this.spins = spins;
            pitSpin = config.PitSpin;
            // Rivals' cars are made stronger; police cars take damage as before.
            Function.Call(Hash.SET_VEHICLE_STRONG, car.Handle, false);
            driver.Start(car.Speed);
            log(string.Format(CultureInfo.InvariantCulture, "cop {0} on the road map: {1}, up to {2:0} km/h", id, style.Name, limits.Top * Rival.ToKmh));
        }

        public CopMove Move => tactics.Move;
        public bool Attacking => tactics.Attacking;

        /// <summary>Crashed hard enough to be out.</summary>
        public bool Wrecked => driver.Wreck == "crashed out";

        /// <summary>Can't go on: no road of the map or the game's nodes here, or stuck.</summary>
        public bool Lost => driver.NoRoad || driver.Wreck != null;

        /// <summary>slot is the place in line by distance, 0 for the closest.</summary>
        public void Update(int now, float dt, Vehicle player, bool attacker, int slot, float weather)
        {
            tactics.Update(dt, View(player, attacker, slot));
            driver.Weather = weather;
            driver.SlowTo = tactics.Speed * Rival.ToKmh;
            driver.Boost = tactics.Boost;
            driver.Followed = player;
            driver.RamTarget = tactics.Hitting ? player : null;
            driver.InLineWith = tactics.Aim is float aim ? player.Position + Flatland.Right(WayOf(player)) * aim : (Vector3?)null;
            driver.Update(now, dt);
            Push(player);
            if (spins.Update(driver.Car.Speed * dt, Math.Abs(driver.YawRate) * driver.Car.Speed / driver.Limits.Grip))
            {
                driver.SpinOut(SpinTime);
            }
        }

        /// <summary>A PIT's first contact pushes the rear away, and turns the player's car toward the police car's side.</summary>
        void Push(Vehicle player)
        {
            if (tactics.Move != CopMove.Pit)
            {
                pushed = false;
            }
            else if (touching && !pushed)
            {
                pushed = true;
                Vector3 spin = player.LocalRotationVelocity;
                player.LocalRotationVelocity = new Vector3(spin.X, spin.Y, spin.Z - tactics.Side * pitSpin);
                log(string.Format(CultureInfo.InvariantCulture, "{0}: PIT at {1:0} km/h", driver.Label, player.Speed * Rival.ToKmh));
            }
        }

        /// <summary>Leaves the car to the game's physics for a time, s, after the player's hit.</summary>
        public void Knock(float seconds) => driver.Knock(seconds);

        /// <summary>On a road of the map, with its direction.</summary>
        public static bool OnMap(Fleet fleet, Vehicle car) => fleet.Map.Find(car.Position, WayOf(car), Reach, out _, out _);

        /// <summary>Direction of travel, or the car's when slow.</summary>
        public static Vector3 WayOf(Vehicle car)
        {
            const float Moving = 8f;
            return Flatland.Flat(car.Speed > Moving ? car.Velocity : car.ForwardVector);
        }

        CopView View(Vehicle player, bool attacker, int slot)
        {
            Vector3 gap = driver.Car.Position - player.Position, way = WayOf(player);
            float distance = gap.Length(), wide = 100f;
            var view = new CopView
            {
                // Farther, by who has the other in front.
                Ahead = distance < Near ? Vector3.Dot(gap, way) : Vector3.Dot(gap, way) > 0.7f * distance ? distance : -distance,
                Side = Vector3.Dot(gap, Flatland.Right(way)),
                PlayerSpeed = player.Speed,
                LeftRoom = wide,
                RightRoom = wide,
                Attacker = attacker,
                Slot = slot,
                Touching = touching = Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, driver.Car.Handle, player.Handle),
            };
            Line road = driver.Road?.Road;
            if (road != null && distance < Near)
            {
                Spot own = road.Locate(driver.Car.Position), other = road.Locate(player.Position);
                Room room = driver.Road.RoomAt(player.Position);
                view.Ahead = own.Along - other.Along;
                view.Side = own.Side - other.Side;
                view.LeftRoom = other.Side - room.Left;
                view.RightRoom = room.Right - other.Side;
            }
            return view;
        }

        /// <summary>One of the settings' profiles; fast with none of those names.</summary>
        public static Style Pick(Fleet fleet, HeatConfig config)
        {
            Style[] named = fleet.Styles.Where(s => config.CopProfiles.Contains(s.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
            return named.Length == 0 ? fleet.Fast : named[fleet.Random.Next(named.Length)];
        }
    }
}
