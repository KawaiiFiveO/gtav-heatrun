using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>
    /// Radar units checking the player every CheckMs, while not wanted: by eye within VisualRange, by radar, with the
    /// strongest target, cover by a taller vehicle in the way, and the measured speed, and by a laser gun's reading on
    /// the player's car in its range, with nothing in the way. A unit clocks once: it reports
    /// speeding, turns on its siren, lets its officer chase, and can lock the speed on the readout. With LiveSpeed, the
    /// readout shows the highest speed a unit reads before then.
    /// </summary>
    sealed class Clocker
    {
        const int CheckMs = 200;
        /// <summary>The vehicle ray stops this far short of the player's car, m, so it can't hit it.</summary>
        const float RayShort = 3f;
        const float MsToKmh = 3.6f;
        /// <summary>Line of sight: the high ray's height, m, and heightmap samples' spacing and skip at the ends, m.</summary>
        const float HighRay = 3f, HeightStep = 25f, HeightSkip = 50f;

        int nextCheck;

        public SpeedReadout Readout { get; } = new SpeedReadout();

        /// <summary>units are radar units with their car; transmitting, those that can clock by radar now.</summary>
        public void Update(int now, float dt, Vehicle car, bool wanted, bool arcade, IEnumerable<Source> units,
            ICollection<Source> transmitting, Func<Source, Ped> copOf, Config config)
        {
            Readout.Update(dt);
            if (wanted || now < nextCheck)
            {
                return;
            }
            nextCheck = now + CheckMs;
            bool showLive = config.LiveSpeed && ShowReadout(config, arcade);
            float live = -1f;
            Vector3 up = car.UpVector;
            Vector3 roof = car.Position + up * 1.2f;
            var player = new Target(car.Position, car.Velocity, Clocking.Rcs(GameApi.VehicleClass(car)));
            float speed = car.Velocity.Length() * MsToKmh;
            List<Target> others = null;
            GameApi.Weather(out int weatherFrom, out int weatherTo, out float blend);

            foreach (Source s in units.ToList())
            {
                if (s.Clocked || s.Vehicle == null || !s.Vehicle.Exists())
                {
                    continue;
                }
                Vector3 radar = s.Kind == SourceKind.Trap ? s.Position : s.Vehicle.Position + s.Vehicle.UpVector * Sources.RadarHeight;
                float distance = radar.DistanceTo(player.Position);
                if (distance <= config.VisualRange && speed > config.VisualSpeed && GameApi.MapClear(radar, roof))
                {
                    Clock(s, copOf(s), -1f, arcade, config);
                    return;
                }
                if (s.Band == Band.Laser)
                {
                    float laserWeather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, Band.Laser);
                    bool read = s.LaserRead && s.LaserTarget == car && Signal.LaserMargin(s.ClockRange, distance, laserWeather) >= 0f
                        && LineOfSight(radar, roof) && LaserClear(radar, car, s.Vehicle);
                    s.LaserRead = false;
                    if (!read)
                    {
                        continue;
                    }
                    float reading = Clocking.MeasuredSpeed(false, radar, player);
                    if (reading * MsToKmh > config.ClockSpeed)
                    {
                        Clock(s, copOf(s), reading, arcade, config);
                        return;
                    }
                    live = Math.Max(live, reading);
                    continue;
                }
                if (!transmitting.Contains(s) || s.Beams == null || distance > s.ClockRange * 1.5f || !LineOfSight(radar, roof))
                {
                    continue;
                }
                others = others ?? World.GetNearbyVehicles(player.Position, Clocking.CoverDistance)
                    .Where(v => v != car && v.Exists())
                    .Select(v => new Target(v.Position, v.Velocity, Clocking.Rcs(GameApi.VehicleClass(v))))
                    .ToList();
                Vector3 radarVelocity = s.Kind == SourceKind.Moving ? s.Vehicle.Velocity : Vector3.Zero;
                float weather = WeatherLoss.DbPerKm(weatherFrom, weatherTo, blend, s.Band);
                var nearOthers = others.Where(o => o.Position.DistanceTo(s.Vehicle.Position) > 1f);
                if (!Clocking.Clocks(radar, radarVelocity, s.Beams, s.Mode, s.Band, s.ClockRange, weather, player, nearOthers)
                    || Covered(radar, roof, car, s.Vehicle))
                {
                    continue;
                }
                float measured = Clocking.MeasuredSpeed(s.Kind == SourceKind.Moving, radar, player);
                if (measured * MsToKmh > config.ClockSpeed)
                {
                    Clock(s, copOf(s), measured, arcade, config);
                    return;
                }
                live = Math.Max(live, measured);
            }
            if (showLive && live >= 0f)
            {
                Readout.Live(SpeedReadout.InUnit(live, config.Unit));
            }
        }

        static bool ShowReadout(Config config, bool arcade) =>
            config.Readout == ReadoutMode.Always || (config.Readout == ReadoutMode.Arcade && arcade);

        /// <summary>
        /// The radar sees the player, by the detector's rule with no detector needed: a direct ray or one HighRay above
        /// both ends is clear of map collision, and beyond Sight.RayRange, the heightmap doesn't rise above the line.
        /// </summary>
        static bool LineOfSight(Vector3 radar, Vector3 roof)
        {
            if (radar.DistanceTo(roof) > Sight.RayRange
                && Terrain.Blocks(radar, roof, GameApi.HeightmapFloor, HeightStep, 0f, HeightSkip))
            {
                return false;
            }
            Vector3 high = Vector3.WorldUp * HighRay;
            return GameApi.MapClear(radar, roof) || GameApi.MapClear(radar + high, roof + high);
        }

        /// <summary>A vehicle taller than the player's car is in the way.</summary>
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

        /// <summary>The first vehicle on the ray from the gun is the player's car.</summary>
        static bool LaserClear(Vector3 radar, Vehicle car, Vehicle unit)
        {
            Vehicle hit = GameApi.VehicleOnRay(radar, car.Position, unit);
            return hit == null || hit == car;
        }

        /// <summary>measured is m/s, or below 0 when clocked by eye, with no readout.</summary>
        void Clock(Source s, Ped cop, float measured, bool arcade, Config config)
        {
            s.Clocked = true;
            GameApi.ReportSpeeding();
            GameApi.SetSiren(s.Vehicle, true);
            GameApi.LetGo(cop ?? s.Vehicle.Driver);
            if (measured >= 0f && ShowReadout(config, arcade))
            {
                Readout.Lock(SpeedReadout.InUnit(measured, config.Unit));
            }
        }
    }
}
