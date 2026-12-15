using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// Measures the road's cross-section beside the player's car each Spacing m, to edges/: the surface at each meter out to
    /// both sides, where a wall or drop ends it, and the road node and lanes there. The road is the same for every lap, so one
    /// lap's measurements serve all of them.
    /// </summary>
    // Stop closes its file.
#pragma warning disable CA1001
    sealed class EdgeRecorder
#pragma warning restore CA1001
    {
        const float Spacing = 10f, MinSpeed = 5f;
        /// <summary>Measured this many meters out, one meter apart; walls are looked for at RayHeight over the ground, m.</summary>
        const int Out = 18;
        const float RayHeight = 0.6f;
        /// <summary>A step up or down by more than this, m, ends the road.</summary>
        const float MaxStep = 0.7f;
        /// <summary>The car must be this close to the ground, m.</summary>
        const float MaxHeight = 1.6f;

        readonly string dir;
        readonly Action<string> log;
        StreamWriter file;
        Vector3 last;
        int count;

        public EdgeRecorder(string dir, Action<string> log)
        {
            this.dir = Path.Combine(dir, "edges");
            this.log = log;
        }

        /// <summary>Paved road to the left and right of the car, m, for the overlay.</summary>
        public string State { get; private set; } = "";

        public void Start(string name)
        {
            Directory.CreateDirectory(dir);
            file = new StreamWriter(Path.Combine(dir, name), false, new UTF8Encoding(false)) { NewLine = "\n" };
            // left and right: the surface at 0, 1, 2... m out; end is wall, drop, or open, and where, m.
            file.WriteLine("time,x,y,z,way_x,way_y,left,left_end,left_at,right,right_end,right_at,node_x,node_y,node_z,node_way_x,node_way_y,flags,lanes,two_way,median");
            last = Vector3.Zero;
            count = 0;
            State = "";
        }

        public void Stop()
        {
            if (file == null)
            {
                return;
            }
            file.Dispose();
            file = null;
            log(I($"edges: {count} cross-sections measured"));
        }

        /// <summary>Call every frame while recording, with the recording's time.</summary>
        public void Update(double time, Vehicle car)
        {
            Vector3 at = car.Position;
            if (file == null || car.Speed < MinSpeed || at.DistanceTo(last) < Spacing)
            {
                return;
            }
            if (!Down(at, 0.5f, 4f, out float z, out int material) || at.Z - z > MaxHeight)
            {
                // In the air, or over a gap: tried again next frame.
                return;
            }
            last = at;
            Vector3 way = Flatland.Flat(car.Velocity), right = Flatland.Right(way);
            var start = new Vector3(at.X, at.Y, z);
            Side(start, material, -right, out string leftSurfaces, out string leftEnd, out float leftAt, out float leftPaved);
            Side(start, material, right, out string rightSurfaces, out string rightEnd, out float rightAt, out float rightPaved);
            string node = ",,,,,-1,,,";
            if (Roads.Nearest(at, way, out RoadNode here))
            {
                Lanes lanes = Roads.Next(here, false, out RoadNode next) ? Roads.LanesBetween(here, next, default) : default;
                node = I($"{here.Position.X:0.00},{here.Position.Y:0.00},{here.Position.Z:0.00},{here.Direction.X:0.0000},{here.Direction.Y:0.0000},{here.Flags},")
                    + (lanes.Count > 0 ? I($"{lanes.Count},{(lanes.TwoWay ? 1 : 0)},{lanes.Median:0.0}") : ",,");
            }
            file.WriteLine(I($"{time:0.000},{at.X:0.00},{at.Y:0.00},{z:0.00},{way.X:0.0000},{way.Y:0.0000},{leftSurfaces},{leftEnd},{leftAt:0.0},{rightSurfaces},{rightEnd},{rightAt:0.0},{node}"));
            count++;
            State = I($"road {leftPaved:0} m left, {rightPaved:0} m right");
        }

        /// <summary>Surfaces from start out to one side, until a wall or drop.</summary>
        static void Side(Vector3 start, int material, Vector3 way, out string surfaces, out string end, out float at, out float paved)
        {
            var found = new List<string> { Name(material) };
            Vector3 from = start;
            end = "open";
            at = Out;
            for (int i = 1; i <= Out; i++)
            {
                Vector3 to = start + way * i;
                to.Z = from.Z;
                bool ground = Down(to, 1.2f, 2.5f, out float z, out int under);
                Vector3 next = to;
                next.Z = ground && Math.Abs(z - from.Z) <= MaxStep ? z : from.Z;
                if (Wall(from, next, out float distance))
                {
                    end = "wall";
                    at = i - 1 + distance;
                    break;
                }
                if (!ground || Math.Abs(z - from.Z) > MaxStep)
                {
                    end = ground && z > from.Z ? "step" : "drop";
                    at = i - 0.5f;
                    break;
                }
                found.Add(Name(under));
                from = next;
            }
            surfaces = string.Join(" ", found);
            paved = 0f;
            while ((int)paved + 1 < found.Count && !IsRough(found[(int)paved + 1]))
            {
                paved++;
            }
        }

        static bool IsRough(string surface)
        {
            foreach (string rough in LapRecorder.RoughSurfaces)
            {
                if (surface.IndexOf(rough, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The material's name, or its hash when the script hook doesn't know it.</summary>
        static string Name(int material) => ((MaterialHash)unchecked((uint)material)).ToString();

        /// <summary>The ground under a point, looking from above it m to below it m.</summary>
        static bool Down(Vector3 at, float above, float below, out float z, out int material)
        {
            bool hit = Ray(at + Vector3.WorldUp * above, at - Vector3.WorldUp * below, out Vector3 end, out material);
            z = end.Z;
            return hit;
        }

        static bool Wall(Vector3 from, Vector3 to, out float distance)
        {
            Vector3 up = Vector3.WorldUp * RayHeight;
            bool hit = Ray(from + up, to + up, out Vector3 end, out _);
            distance = hit ? end.DistanceTo(from + up) : 0f;
            return hit;
        }

        static bool Ray(Vector3 from, Vector3 to, out Vector3 end, out int material)
        {
            const int MapCollision = 1;
            int ray = Function.Call<int>(Hash.START_EXPENSIVE_SYNCHRONOUS_SHAPE_TEST_LOS_PROBE, from.X, from.Y, from.Z, to.X, to.Y, to.Z, MapCollision, 0, 7);
            var hit = new OutputArgument();
            var at = new OutputArgument();
            var normal = new OutputArgument();
            var surface = new OutputArgument();
            var entity = new OutputArgument();
            bool found = Function.Call<int>(Hash.GET_SHAPE_TEST_RESULT_INCLUDING_MATERIAL, ray, hit, at, normal, surface, entity) == 2 && hit.GetResult<int>() != 0;
            end = found ? at.GetResult<Vector3>() : Vector3.Zero;
            material = found ? surface.GetResult<int>() : 0;
            return found;
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
