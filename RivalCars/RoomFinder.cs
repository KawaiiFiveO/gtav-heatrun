using System;
using System.Collections.Generic;
using GTA.Math;
using GTA.Native;

namespace RivalCars
{
    /// <summary>What ends the room to one side.</summary>
    struct RoomEnd
    {
        public const string Open = "open", Wall = "wall", Step = "step", NoGround = "no ground";
        public string What;
        /// <summary>From the middle of the nearest lane, m.</summary>
        public float Distance;
        /// <summary>Change of the ground's height at a step, m.</summary>
        public float Rise;
        /// <summary>Of a wall.</summary>
        public Vector3 Normal;
    }

    struct RoomReading
    {
        public Room Room;
        public RoomEnd Left, Right;
    }

    /// <summary>Measures the room between walls and drops on both sides of a road with rays, and keeps it by place.</summary>
    sealed class RoomFinder
    {
        /// <summary>Distance between the places kept, m.</summary>
        const float Grid = 6f;
        /// <summary>Measured again closer than Near, m, if first measured farther than Far, where map collision can be missing.</summary>
        const float Near = 60f, Far = 80f;
        /// <summary>
        /// A room that cuts into the lanes by Cut, m, is measured again each time it's Closer times as far as before, until
        /// measured within Settled, m.
        /// </summary>
        const float Cut = 1f, Closer = 0.7f, Settled = 30f;
        /// <summary>Ground farther than this above or below the road's line is under a bridge that isn't loaded yet, m.</summary>
        const float MostOff = 3f;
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
        /// <summary>Debug: logs rooms that cut into the lanes; null for none.</summary>
        public RoomCheck Check;

        /// <summary>Call before each plan.</summary>
        public void Begin()
        {
            left = PerPlan;
            if (places.Count > 3000)
            {
                places.Clear();
                Check?.Clear();
            }
        }

        public Room Measure(Vector3 point, Vector3 direction, Lanes lanes, float distance)
        {
            var key = ((int)Math.Round(point.X / Grid), (int)Math.Round(point.Y / Grid), (int)Math.Round(point.Z / 4f));
            bool known = places.TryGetValue(key, out Measured m);
            if (known)
            {
                Check?.Close(key, point, direction, lanes, distance, m.Room);
            }
            Room paved = Paved(lanes);
            bool cuts = known && Cuts(m.Room, paved);
            if (known && !IsDue(cuts, m.Distance, distance))
            {
                return m.Room;
            }
            if (left <= 0)
            {
                return known ? m.Room : paved;
            }
            left--;
            if (!Read(point, direction, lanes, out RoomReading reading))
            {
                Check?.Ignored(key, point, direction, lanes, distance);
                if (known && !cuts)
                {
                    return m.Room;
                }
                places.Remove(key);
                return paved;
            }
            Check?.Measured(key, point, direction, lanes, distance, reading);
            m = new Measured { Room = reading.Room, Distance = distance };
            places[key] = m;
            return m.Room;
        }

        /// <summary>The driver's side by lane data.</summary>
        public static Room Paved(Lanes lanes) => new Room(lanes.TwoWay ? lanes.Middle : lanes.First - Lanes.Width / 2f, lanes.Last + Lanes.Width / 2f);

        public static bool Cuts(Room room, Room paved) => room.Left > paved.Left + Cut || room.Right < paved.Right - Cut;

        /// <summary>Whether a place measured from a distance, m, is measured again at another.</summary>
        public static bool IsDue(bool cuts, float from, float distance) =>
            (from > Far && distance < Near) || (cuts && from > Settled && distance < from * Closer);

        /// <summary>No ground at all within the lanes, as in a road that's partly loaded.</summary>
        public static bool HasHole(RoomEnd left, RoomEnd right, Lanes lanes)
        {
            Room paved = Paved(lanes);
            return (left.What == RoomEnd.NoGround && lanes.First - left.Distance > paved.Left)
                || (right.What == RoomEnd.NoGround && lanes.First + right.Distance < paved.Right);
        }

        /// <summary>False where the road isn't loaded, or only in part.</summary>
        public static bool Read(Vector3 point, Vector3 direction, Lanes lanes, out RoomReading reading)
        {
            reading = default;
            float paved = Paved(lanes).Right;
            Vector3 right = Flatland.Right(direction);
            // From the middle of the car's nearest lane, as a median can have a barrier.
            Vector3 start = point + right * lanes.First;
            if (!Ground(start, MostOff, out float z) || z < point.Z - MostOff)
            {
                return false;
            }
            start.Z = z;
            float farRight = paved + Shoulder, farLeft = lanes.TwoWay ? 2f * lanes.Center - paved : lanes.First - Lanes.Width / 2f - Shoulder;
            reading.Right = Reach(start, right, farRight - lanes.First);
            reading.Left = Reach(start, -right, lanes.First - farLeft);
            if (HasHole(reading.Left, reading.Right, lanes))
            {
                return false;
            }
            float toRight = lanes.First + reading.Right.Distance, toLeft = lanes.First - reading.Left.Distance;
            // Signs and poles on the shoulder, up to the next place.
            if (toRight > paved && !ClearAhead(point, direction, right * (toRight - 0.9f)))
            {
                toRight = paved;
            }
            if (!lanes.TwoWay && toLeft < farLeft + Shoulder && !ClearAhead(point, direction, right * (toLeft + 0.9f)))
            {
                toLeft = farLeft + Shoulder;
            }
            reading.Room = new Room(toLeft, toRight);
            return true;
        }

        /// <summary>Goes out from start until a wall or drop, at most most m.</summary>
        static RoomEnd Reach(Vector3 start, Vector3 way, float most)
        {
            Vector3 at = start;
            float gone = 0f;
            while (gone < most)
            {
                float step = Math.Min(StepOut, most - gone);
                Vector3 next = at + way * step;
                bool ground = Ground(next, 1.5f, out float z);
                if (!ground || Math.Abs(z - at.Z) > MaxStep)
                {
                    // Looks for a wall within the step first.
                    next.Z = at.Z;
                    bool hit = Hit(at, next, out float wall, out Vector3 face);
                    return new RoomEnd
                    {
                        What = hit ? RoomEnd.Wall : ground ? RoomEnd.Step : RoomEnd.NoGround,
                        Distance = gone + Math.Min(step, hit ? wall : step * 0.5f),
                        Rise = ground ? z - at.Z : 0f,
                        Normal = face,
                    };
                }
                next.Z = z;
                if (Hit(at, next, out float distance, out Vector3 normal))
                {
                    return new RoomEnd { What = RoomEnd.Wall, Distance = gone + distance, Normal = normal };
                }
                at = next;
                gone += step;
            }
            return new RoomEnd { What = RoomEnd.Open, Distance = most };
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
            return !Hit(a, b, out _, out _);
        }

        static bool Ground(Vector3 at, float above, out float z)
        {
            var result = new OutputArgument();
            bool found = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, at.X, at.Y, at.Z + above, result, false, false);
            z = found ? result.GetResult<float>() : 0f;
            return found;
        }

        /// <summary>A ray between two ground points, RayHeight above them, hits map collision.</summary>
        static bool Hit(Vector3 a, Vector3 b, out float distance, out Vector3 normal)
        {
            const int MapCollision = 1;
            Vector3 from = a + Vector3.WorldUp * RayHeight, to = b + Vector3.WorldUp * RayHeight;
            int ray = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapCollision, 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var face = new OutputArgument();
            var entity = new OutputArgument();
            bool found = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, ray, hit, end, face, entity) == 2 && hit.GetResult<int>() != 0;
            distance = found ? end.GetResult<Vector3>().DistanceTo(from) : 0f;
            normal = found ? face.GetResult<Vector3>() : Vector3.Zero;
            return found;
        }
    }
}
