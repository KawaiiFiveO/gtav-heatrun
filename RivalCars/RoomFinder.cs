using System;
using System.Collections.Generic;
using GTA.Math;
using GTA.Native;

namespace RivalCars
{
    /// <summary>Measures the room between walls and drops on both sides of a road with rays, and keeps it by place.</summary>
    sealed class RoomFinder
    {
        /// <summary>Distance between the places kept, m.</summary>
        const float Grid = 6f;
        /// <summary>Measured again closer than Near, m, if first measured farther than Far, where map collision can be missing.</summary>
        const float Near = 60f, Far = 80f;
        const int PerPlan = 12;
        /// <summary>Rays go out in steps of this, m, at RayHeight over the ground; a step up or down by more than MaxStep is an edge.</summary>
        const float StepOut = 2.5f, RayHeight = 0.6f, MaxStep = 0.8f;
        /// <summary>Room used beyond the paved lanes, m.</summary>
        const float Shoulder = 1.8f;

        struct Measured
        {
            public Room Room;
            public float Distance;
        }

        readonly Dictionary<(int, int, int), Measured> places = new Dictionary<(int, int, int), Measured>();
        int left;

        public int Count => places.Count;

        /// <summary>Call before each plan.</summary>
        public void Begin()
        {
            left = PerPlan;
            if (places.Count > 3000)
            {
                places.Clear();
            }
        }

        public Room Measure(Vector3 point, Vector3 direction, Lanes lanes, float distance)
        {
            var key = ((int)Math.Round(point.X / Grid), (int)Math.Round(point.Y / Grid), (int)Math.Round(point.Z / 4f));
            bool known = places.TryGetValue(key, out Measured m);
            if (known && !(m.Distance > Far && distance < Near))
            {
                return m.Room;
            }
            float paved = lanes.Last + Lanes.Width / 2f;
            var guess = new Room(lanes.TwoWay ? lanes.Middle : lanes.First - Lanes.Width / 2f, paved);
            if (left <= 0)
            {
                return known ? m.Room : guess;
            }
            left--;
            Vector3 right = Flatland.Right(direction);
            // From the middle of the car's nearest lane, as a median can have a barrier.
            Vector3 start = point + right * lanes.First;
            if (!Ground(start, 3f, out float z))
            {
                return known ? m.Room : guess;
            }
            start.Z = z;
            float farRight = paved + Shoulder, farLeft = lanes.TwoWay ? 2f * lanes.Center - paved : lanes.First - Lanes.Width / 2f - Shoulder;
            float toRight = lanes.First + Reach(start, right, farRight - lanes.First);
            float toLeft = lanes.First - Reach(start, -right, lanes.First - farLeft);
            // Signs and poles on the shoulder, up to the next place.
            if (toRight > paved && !ClearAhead(point, direction, right * (toRight - 0.9f)))
            {
                toRight = paved;
            }
            if (!lanes.TwoWay && toLeft < farLeft + Shoulder && !ClearAhead(point, direction, right * (toLeft + 0.9f)))
            {
                toLeft = farLeft + Shoulder;
            }
            m = new Measured { Room = new Room(toLeft, toRight), Distance = distance };
            places[key] = m;
            return m.Room;
        }

        /// <summary>Distance out from start until a wall or drop, m, at most most.</summary>
        static float Reach(Vector3 start, Vector3 way, float most)
        {
            Vector3 at = start;
            float gone = 0f;
            while (gone < most)
            {
                float step = Math.Min(StepOut, most - gone);
                Vector3 next = at + way * step;
                if (!Ground(next, 1.5f, out float z) || Math.Abs(z - at.Z) > MaxStep)
                {
                    // Looks for a wall within the step first.
                    next.Z = at.Z;
                    return gone + Math.Min(step, Hit(at, next, out float wall) ? wall : step * 0.5f);
                }
                next.Z = z;
                if (Hit(at, next, out float distance))
                {
                    return gone + distance;
                }
                at = next;
                gone += step;
            }
            return most;
        }

        static bool ClearAhead(Vector3 point, Vector3 direction, Vector3 offset)
        {
            Vector3 a = point + offset, b = a + direction * 11f;
            if (!Ground(a, 2f, out float za) || !Ground(b, 2f, out float zb))
            {
                return false;
            }
            a.Z = za;
            b.Z = zb;
            return !Hit(a, b, out _);
        }

        static bool Ground(Vector3 at, float above, out float z)
        {
            var result = new OutputArgument();
            bool found = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, at.X, at.Y, at.Z + above, result, false, false);
            z = found ? result.GetResult<float>() : 0f;
            return found;
        }

        /// <summary>A ray between two ground points, RayHeight above them, hits map collision.</summary>
        static bool Hit(Vector3 a, Vector3 b, out float distance)
        {
            const int MapCollision = 1;
            Vector3 from = a + Vector3.WorldUp * RayHeight, to = b + Vector3.WorldUp * RayHeight;
            int ray = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapCollision, 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var entity = new OutputArgument();
            bool found = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, ray, hit, end, normal, entity) == 2 && hit.GetResult<int>() != 0;
            distance = found ? end.GetResult<Vector3>().DistanceTo(from) : 0f;
            return found;
        }
    }
}
