using System;
using System.Collections.Generic;
using System.Globalization;
using GTA.Math;
using GTA.Native;

namespace RivalCars
{
    /// <summary>Finds walls across a rival's planned path, such as a barrier's end, with rays along it. RoomFinder only measures to the sides.</summary>
    sealed class WallEnds
    {
        /// <summary>Parts of the path looked at, and the rays' height over the ground, m.</summary>
        const int Parts = 8;
        const float RayHeight = 0.6f;
        /// <summary>A surface counts when it faces the car and is upright: by the cosine to the path, and its normal's height.</summary>
        const float Facing = 0.5f, Upright = 0.5f;
        /// <summary>Hits this close, m, are the same end; one this far away, m, is forgotten.</summary>
        const float Same = 2.5f, Gone = 200f;
        const float HalfWidth = 0.5f, HalfLength = 1f;

        readonly List<Obstacle> found = new List<Obstacle>();
        readonly Action<string> log;
        int last;

        public WallEnds(Action<string> log)
        {
            this.log = log;
        }

        public IReadOnlyList<Obstacle> Found => found;

        /// <summary>Looks along the path's points; halfCar is half the car's width, m.</summary>
        public void Look(Vector3 position, List<Vector3> path, float halfCar)
        {
            found.RemoveAll(o => o.Position.DistanceTo(position) > Gone);
            for (int i = 0; i + 1 < path.Count && i < Parts; i++)
            {
                Vector3 a = path[i], b = path[i + 1];
                if (Flatland.Flatten(b - a).Length() < 1f || !Ground(ref a) || !Ground(ref b))
                {
                    continue;
                }
                Vector3 way = Vector3.Normalize(b - a), right = Flatland.Right(Flatland.Flat(way));
                foreach (float side in new[] { -0.8f * halfCar, 0.8f * halfCar })
                {
                    if (Hit(a + right * side, b + right * side, way, out Vector3 at) && !found.Exists(o => o.Position.DistanceTo(at) < Same))
                    {
                        found.Add(new Obstacle(--last, at + way * HalfLength, Vector3.Zero, HalfWidth, HalfLength, false));
                        log(string.Format(CultureInfo.InvariantCulture, "wall across the path at {0:0}, {1:0}, {2:0}, {3:0} m ahead", at.X, at.Y, at.Z, at.DistanceTo(position)));
                    }
                }
            }
        }

        static bool Ground(ref Vector3 at)
        {
            var z = new OutputArgument();
            if (!Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, at.X, at.Y, at.Z + 1.5f, z, false, false))
            {
                return false;
            }
            float ground = z.GetResult<float>();
            bool near = Math.Abs(ground - at.Z) < 3f;
            at.Z = ground;
            return near;
        }

        static bool Hit(Vector3 a, Vector3 b, Vector3 way, out Vector3 at)
        {
            const int MapCollision = 1;
            Vector3 from = a + Vector3.WorldUp * RayHeight, to = b + Vector3.WorldUp * RayHeight;
            int ray = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapCollision, 0, 7);
            var hit = new OutputArgument();
            var end = new OutputArgument();
            var normal = new OutputArgument();
            var entity = new OutputArgument();
            bool any = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT, ray, hit, end, normal, entity) == 2 && hit.GetResult<int>() != 0;
            at = any ? end.GetResult<Vector3>() : Vector3.Zero;
            if (!any)
            {
                return false;
            }
            Vector3 face = normal.GetResult<Vector3>();
            return Math.Abs(face.Z) < Upright && Vector3.Dot(face, way) < -Facing;
        }
    }
}
