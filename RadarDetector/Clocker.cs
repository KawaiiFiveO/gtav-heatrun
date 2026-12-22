using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Radar units checking the player, then other vehicles, every CheckMs, while the player isn't wanted: by radar, with
    /// the strongest target, cover by a taller vehicle in the way, and the measured speed; by a laser gun's reading on a
    /// car in its range, with nothing in the way; and for the player only, by eye within VisualRange. A unit clocks once.
    /// Clocking the player, it reports speeding, turns on its siren, lets its officer chase, and can lock the speed on the
    /// readout. With LiveSpeed, the readout shows the highest speed a unit reads before then.
    /// </summary>
    sealed class Clocker
    {
        const int CheckMs = 200;
        /// <summary>The vehicle ray stops this far short of the car, m, so it can't hit it.</summary>
        const float RayShort = 3f;
        const float MsToKmh = 3.6f;
        /// <summary>Line of sight: the high ray's height, m, and heightmap samples' spacing and skip at the ends, m.</summary>
        const float HighRay = 3f, HeightStep = 25f, HeightSkip = 50f;
        const int EmergencyClass = 18;

        /// <summary>A vehicle as units see it.</summary>
        sealed class Suspect
        {
            public readonly Vehicle Car;
            public readonly Target Target;
            public readonly Vector3 Roof;
            List<(Vehicle Car, Target Target)> cover;

            public Suspect(Vehicle car)
            {
                Car = car;
                Target = TargetOf(car);
                Roof = car.Position + car.UpVector * 1.2f;
            }

            /// <summary>Other vehicles near it, which can have the stronger return.</summary>
            public List<(Vehicle Car, Target Target)> Cover => cover = cover ?? World.GetNearbyVehicles(Target.Position, Clocking.CoverDistance)
                .Where(v => v != Car && v.Exists()).Select(v => (v, TargetOf(v))).ToList();

            static Target TargetOf(Vehicle v) => new Target(v.Position, v.Velocity, Clocking.Rcs(GameApi.VehicleClass(v)));
        }

        int nextCheck, weatherFrom, weatherTo;
        float weatherBlend;

        public SpeedReadout Readout { get; } = new SpeedReadout();

        /// <summary>The unit that last clocked the player, and the speed, km/h.</summary>
        public Source LastUnit { get; private set; }
        public float LastKmh { get; private set; }

        /// <summary>
        /// units are radar units with their car; transmitting, those that can clock by radar now. True when a unit clocked
        /// the player; other is another vehicle clocked, with its unit and speed, m/s. With report off, the game's police
        /// aren't told.
        /// </summary>
        public bool Update(int now, float dt, Vehicle car, bool wanted, bool arcade, bool report, IEnumerable<Source> units, ICollection<Source> transmitting,
            Func<Source, Ped> copOf, Func<Vehicle, bool> chased, Config config, out (Source Unit, Vehicle Car, float Speed)? other)
        {
            other = null;
            Readout.Update(dt);
            if (wanted || now < nextCheck)
            {
                return false;
            }
            nextCheck = now + CheckMs;
            List<Source> ready = units.Where(s => !s.Clocked && s.Vehicle != null && s.Vehicle.Exists()).ToList();
            if (ready.Count == 0)
            {
                return false;
            }
            GameApi.Weather(out weatherFrom, out weatherTo, out weatherBlend);
            bool clocked = ClockPlayer(car, arcade, report, ready, transmitting, copOf, config);
            if (!clocked && config.ClockTraffic)
            {
                other = ClockOthers(car, ready, transmitting, chased, config);
            }
            ready.ForEach(s => s.LaserRead = false);
            return clocked;
        }

        bool ClockPlayer(Vehicle car, bool arcade, bool report, List<Source> units, ICollection<Source> transmitting, Func<Source, Ped> copOf, Config config)
        {
            var player = new Suspect(car);
            float speed = car.Velocity.Length() * MsToKmh, live = -1f;
            foreach (Source s in units)
            {
                Vector3 radar = RadarOf(s);
                if (radar.DistanceTo(player.Target.Position) <= config.VisualRange && speed > config.VisualSpeed && GameApi.MapClear(radar, player.Roof))
                {
                    LastKmh = speed;
                    Clock(s, copOf(s), -1f, arcade, report, config);
                    return true;
                }
                float reading = Reading(s, player, transmitting);
                if (reading * MsToKmh > config.ClockSpeed)
                {
                    LastKmh = reading * MsToKmh;
                    Clock(s, copOf(s), reading, arcade, report, config);
                    return true;
                }
                live = Math.Max(live, reading);
            }
            if (config.LiveSpeed && ShowReadout(config, arcade) && live >= 0f)
            {
                Readout.Live(SpeedReadout.InUnit(live, config.Unit));
            }
            return false;
        }

        /// <summary>The first other vehicle a unit clocks: driven, not an emergency vehicle, and not chased already.</summary>
        (Source, Vehicle, float)? ClockOthers(Vehicle own, List<Source> units, ICollection<Source> transmitting, Func<Vehicle, bool> chased, Config config)
        {
            List<Suspect> fast = World.GetAllVehicles()
                .Where(v => v != own && v.Exists() && v.Speed * MsToKmh > config.ClockSpeed && !chased(v) && GameApi.VehicleClass(v) != EmergencyClass
                    && v.Driver is Ped driver && driver.Exists() && !driver.IsDead && !Sources.IsPolice(v))
                .Select(v => new Suspect(v)).ToList();
            foreach (Source s in units)
            {
                foreach (Suspect suspect in fast)
                {
                    float reading = Reading(s, suspect, transmitting);
                    if (reading * MsToKmh > config.ClockSpeed)
                    {
                        s.Clocked = true;
                        return (s, suspect.Car, reading);
                    }
                }
            }
            return null;
        }

        static Vector3 RadarOf(Source s) => s.Kind == SourceKind.Trap ? s.Position : s.Vehicle.Position + s.Vehicle.UpVector * Sources.RadarHeight;

        /// <summary>Speed the unit reads on a vehicle by radar or laser, m/s; below 0 for none.</summary>
        float Reading(Source s, Suspect suspect, ICollection<Source> transmitting)
        {
            Vector3 radar = RadarOf(s);
            float distance = radar.DistanceTo(suspect.Target.Position);
            float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, weatherBlend, s.Band);
            if (s.Band == Band.Laser)
            {
                return s.LaserRead && s.LaserTarget == suspect.Car && Signal.LaserMargin(s.ClockRange, distance, weather) >= 0f
                    && LineOfSight(radar, suspect.Roof) && LaserClear(radar, suspect.Car, s.Vehicle)
                    ? Clocking.MeasuredSpeed(false, radar, suspect.Target) : -1f;
            }
            if (!transmitting.Contains(s) || s.Beams == null || distance > s.ClockRange * 1.5f || !LineOfSight(radar, suspect.Roof))
            {
                return -1f;
            }
            Vector3 radarVelocity = s.Kind == SourceKind.Moving ? s.Vehicle.Velocity : Vector3.Zero;
            IEnumerable<Target> others = suspect.Cover.Where(o => o.Car != s.Vehicle).Select(o => o.Target);
            return Clocking.Clocks(radar, radarVelocity, s.Beams, s.Mode, s.Band, s.ClockRange, weather, suspect.Target, others)
                && !Covered(radar, suspect.Roof, suspect.Car, s.Vehicle)
                ? Clocking.MeasuredSpeed(s.Kind == SourceKind.Moving, radar, suspect.Target) : -1f;
        }

        static bool ShowReadout(Config config, bool arcade) =>
            config.Readout == ReadoutMode.Always || (config.Readout == ReadoutMode.Arcade && arcade);

        /// <summary>
        /// The radar sees a car, by the detector's rule with no detector needed: a direct ray or one HighRay above
        /// both ends is clear of map collision, and beyond Sight.RayRange, the heightmap doesn't rise above the line.
        /// </summary>
        public static bool LineOfSight(Vector3 radar, Vector3 roof)
        {
            if (radar.DistanceTo(roof) > Sight.RayRange
                && Terrain.Blocks(radar, roof, GameApi.HeightmapFloor, HeightStep, 0f, HeightSkip))
            {
                return false;
            }
            Vector3 high = Vector3.WorldUp * HighRay;
            return GameApi.MapClear(radar, roof) || GameApi.MapClear(radar + high, roof + high);
        }

        /// <summary>A vehicle taller than the car is in the way.</summary>
        static bool Covered(Vector3 radar, Vector3 roof, Vehicle car, Vehicle unit)
        {
            Vector3 to = roof - radar;
            float length = to.Length();
            if (length <= RayShort)
            {
                return false;
            }
            Vehicle hit = GameApi.VehicleOnRay(radar, radar + to * ((length - RayShort) / length), unit);
            return hit != null && hit != car && GameApi.ModelHeight(hit.Model) > GameApi.ModelHeight(car.Model);
        }

        /// <summary>The first vehicle on the ray from the gun is the car.</summary>
        static bool LaserClear(Vector3 radar, Vehicle car, Vehicle unit)
        {
            Vehicle hit = GameApi.VehicleOnRay(radar, car.Position, unit);
            return hit == null || hit == car;
        }

        /// <summary>Clocks the player. measured is m/s, or below 0 when clocked by eye, with no readout.</summary>
        void Clock(Source s, Ped cop, float measured, bool arcade, bool report, Config config)
        {
            s.Clocked = true;
            LastUnit = s;
            if (report)
            {
                GameApi.ReportSpeeding();
                GameApi.SetSiren(s.Vehicle, true);
                GameApi.LetGo(cop ?? s.Vehicle.Driver);
            }
            if (measured >= 0f && ShowReadout(config, arcade))
            {
                Readout.Lock(SpeedReadout.InUnit(measured, config.Unit));
            }
        }
    }
}
