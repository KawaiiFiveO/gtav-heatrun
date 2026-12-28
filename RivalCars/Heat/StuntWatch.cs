using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Measures the run car for Stunts, and the vehicles that pass it.</summary>
    sealed class StuntWatch
    {
        const float Range = 25f;
        const int ScanMs = 100;

        readonly HeatConfig config;
        readonly NearMisses passes;
        Vehicle[] near = Array.Empty<Vehicle>();
        int nextScan;

        public StuntWatch(HeatConfig config)
        {
            this.config = config;
            passes = new NearMisses(config);
        }

        public static bool Counts(Vehicle car) => car.Model.IsCar || car.Model.IsBike || car.Model.IsQuadBike;

        /// <summary>Call each frame.</summary>
        public StuntView Look(int now, Vehicle car)
        {
            Vector3 velocity = car.Velocity;
            return new StuntView
            {
                OnWheels = car.IsOnAllWheels,
                InAir = car.IsInAir,
                Forward = Vector3.Dot(velocity, car.ForwardVector),
                Side = Vector3.Dot(velocity, car.RightVector),
                Speed = velocity.Length(),
                NearMisses = config.NearMiss ? Passed(now, car, velocity) : 0,
            };
        }

        /// <summary>The run car isn't driven.</summary>
        public void Clear() => passes.Clear();

        int Passed(int now, Vehicle car, Vector3 velocity)
        {
            if (now >= nextScan || nextScan - now > ScanMs)
            {
                nextScan = now + ScanMs;
                near = World.GetNearbyVehicles(car.Position, Range);
            }
            CarBox own = BoxOf(car);
            var cars = new List<NearCar>();
            foreach (Vehicle other in near)
            {
                if (other == car || !other.Exists() || other.IsSeatFree(VehicleSeat.Driver))
                {
                    continue;
                }
                float gap = CarBox.Gap(own, BoxOf(other));
                cars.Add(new NearCar
                {
                    Id = other.Handle,
                    Gap = gap,
                    Speed = Vector3.Distance2D(other.Velocity, velocity),
                    Touching = gap < config.NearMissGap && Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, car.Handle, other.Handle),
                });
            }
            return passes.Update(cars);
        }

        static CarBox BoxOf(Vehicle car)
        {
            Vector3 half = Rival.SizeOf(car) / 2f;
            return new CarBox { Middle = car.Position, Way = Flatland.Flat(car.ForwardVector), HalfWidth = half.X, HalfLength = half.Y, HalfHeight = half.Z };
        }
    }
}
