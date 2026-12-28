using System;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RivalCars
{
    /// <summary>Moves a car as a driver wants, by its velocity and spin. Call every frame.</summary>
    static class CarMotion
    {
        /// <summary>Turns the body to the road, with the lean wanted, at this share of the gap per s, with this much of it per s
        /// on all wheels, where the suspension does the rest, and off them.</summary>
        const float UprightRate = 6f, OnWheels = 2f, OffWheels = 12f;
        /// <summary>How fast the climb gets to the road's, 1/s.</summary>
        const float ClimbRate = 8f;
        /// <summary>Added to the game's gravity in the air, m/s².</summary>
        const float AirGravity = 10f;

        public static void Apply(Vehicle car, Motion m, float dt)
        {
            car.Velocity = new Vector3(m.Velocity.X, m.Velocity.Y, ClimbOf(car.Velocity.Z, m, car.IsOnAllWheels, dt));
            Turn(car, m, dt, out _);
            car.SteeringAngle = m.Steering;
            car.ThrottlePower = 0.4f;
            car.BrakePower = 0f;
        }

        /// <summary>m/s: with every wheel down, the road's slope; otherwise extra gravity, to come down sooner.</summary>
        public static float ClimbOf(float climb, Motion m, bool down, float dt) => down ? climb + (m.Climb - climb) * Math.Min(1f, ClimbRate * dt) : climb - AirGravity * dt;

        /// <summary>Spins the car by the motion's yaw, and upright. tilt is from the road, deg.</summary>
        public static void Turn(Vehicle car, Motion m, float dt, out float tilt)
        {
            float share = Math.Min(1f, (car.IsOnAllWheels ? OnWheels : OffWheels) * dt);
            Vector3 right = car.RightVector, forward = car.ForwardVector, up = car.UpVector, local = car.LocalRotationVelocity;
            Vector3 spin = right * local.X + forward * local.Y + up * local.Z;
            spin.Z = m.YawRate;
            spin += Upright(car.Position, up, forward, m.Lean, spin, out tilt) * share;
            car.LocalRotationVelocity = new Vector3(Vector3.Dot(spin, right), Vector3.Dot(spin, forward), Vector3.Dot(spin, up));
        }

        /// <summary>The change of spin, rad/s, that turns the body to the road under it, leaning by lean, rad to the right; none about the up axis.</summary>
        static Vector3 Upright(Vector3 position, Vector3 up, Vector3 forward, float lean, Vector3 spin, out float tilt)
        {
            var z = new OutputArgument();
            var normal = new OutputArgument();
            Vector3 road = Function.Call<bool>(Hash.GET_GROUND_Z_AND_NORMAL_FOR_3D_COORD, position.X, position.Y, position.Z + 0.5f, z, normal)
                ? normal.GetResult<Vector3>() : Vector3.WorldUp;
            // A wall or a curb isn't the road.
            road = road.Z > 0.8f ? road : Vector3.WorldUp;
            Vector3 target = Vector3.Normalize(road + Vector3.Cross(forward, road) * lean);
            Vector3 turn = Vector3.Cross(up, target);
            tilt = (float)(Math.Asin(Math.Min(1f, Vector3.Cross(up, road).Length())) * 180.0 / Math.PI);
            Vector3 change = turn * UprightRate - spin;
            return change - up * Vector3.Dot(change, up);
        }
    }
}
