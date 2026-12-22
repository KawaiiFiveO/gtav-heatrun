using System;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>The run's car: the player's at the start, kept from being unloaded, and created again if it's gone.</summary>
    sealed class RunCar
    {
        readonly CarLook look;
        /// <summary>Kept by the mod, and not by the game or another mod before it.</summary>
        bool claimed;

        public RunCar(Vehicle car)
        {
            look = new CarLook(car);
            Take(car);
        }

        public Vehicle Car { get; private set; }

        public bool IsUsable => Car != null && Car.Exists() && !Car.IsDead;

        /// <summary>The lower of body and engine health, 0 to 1.</summary>
        public float Health => IsUsable ? Math.Max(0f, Math.Min(1f, Math.Min(Car.BodyHealth, Car.EngineHealth) / 1000f)) : 0f;

        /// <summary>
        /// The car repaired and moved, or a new one in its place if it's gone or destroyed. Call each frame until true: the
        /// model can need to load.
        /// </summary>
        public bool Restore(Vector3 position, float heading)
        {
            if (!IsUsable)
            {
                var model = new Model(look.Model);
                if (!GameApi.Load(model))
                {
                    return false;
                }
                Vehicle made = GameApi.CreateVehicle(model, position, heading);
                if (made == null)
                {
                    return false;
                }
                Release();
                look.Apply(made);
                Take(made);
            }
            Function.Call(Hash.SET_VEHICLE_FIXED, Car.Handle);
            Car.Velocity = Vector3.Zero;
            Car.Position = position;
            Car.Heading = heading;
            Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, Car.Handle, 5f);
            return true;
        }

        /// <summary>Gives the car back to the game.</summary>
        public void Release()
        {
            if (claimed)
            {
                GameApi.Release(Car);
            }
            claimed = false;
        }

        void Take(Vehicle car)
        {
            Car = car;
            claimed = !GameApi.IsMissionEntity(car);
            if (claimed)
            {
                GameApi.Claim(car);
            }
        }
    }
}
