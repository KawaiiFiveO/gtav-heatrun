using System;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>No game calls.</summary>
    static class Terrain
    {
        /// <summary>Ground, floor(x, y) plus margin, above the line every step m, skip m in from each end.</summary>
        public static bool Blocks(Vector3 a, Vector3 b, Func<float, float, float> floor, float step, float margin, float skip)
        {
            Vector3 d = b - a;
            float length = d.Length();
            for (float s = skip; s <= length - skip; s += step)
            {
                Vector3 p = a + d * (s / length);
                if (floor(p.X, p.Y) + margin > p.Z)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Line of sight to the player's car: rays within RayRange, where collision is loaded, and the heightmap beyond.
    /// Three rays: to the roof, to the hood, and one HighRay above both ends; blocked only when all three are, so low
    /// dividers, fences, and crests don't block. Block fades from 0, clear, to 1, blocked.
    /// </summary>
    sealed class Sight
    {
        public const float RayRange = 200f;
        public const float HighRay = 3f;
        const int CheckMs = 200;
        const float FadeTime = 0.3f;
        /// <summary>Sample spacing, m. The heightmap floor reads at or below the ground, so flat ground never blocks.</summary>
        public const float HeightStep = 25f, HeightSkip = 50f;

        readonly int[] rays = new int[3];
        readonly bool[] pending = new bool[3], hits = new bool[3];
        int next;
        bool blocked;

        public float Block { get; private set; }

        /// <summary>From the last finished check.</summary>
        public bool Blocked => blocked;

        /// <summary>Debug: last check's hits, roof, hood, and high, and the heightmap.</summary>
        public bool RoofHit => hits[0];
        public bool HoodHit => hits[1];
        public bool HighHit => hits[2];
        public bool HeightBlocked { get; private set; }

        /// <summary>firstCheck, game time in ms, spreads sources' checks over frames.</summary>
        public Sight(int firstCheck)
        {
            next = firstCheck;
        }

        public void Update(int now, float dt, Vector3 source, Vector3 roof, Vector3 hood)
        {
            Poll();
            if (now >= next && !pending[0] && !pending[1] && !pending[2])
            {
                next = now + CheckMs;
                Vector3 toSource = source - roof;
                float distance = toSource.Length();
                Vector3 near = distance <= RayRange ? source : roof + toSource * (RayRange / distance);
                Vector3 up = Vector3.WorldUp * HighRay;
                Start(0, near, roof);
                Start(1, near, hood);
                Start(2, near + up, roof + up);
                HeightBlocked = distance > RayRange
                    && Terrain.Blocks(source, near, GameApi.HeightmapFloor, HeightStep, 0f, HeightSkip);
                Poll();
            }
            float target = blocked ? 1f : 0f;
            float step = dt / FadeTime;
            Block = Block < target ? Math.Min(target, Block + step) : Math.Max(target, Block - step);
        }

        void Start(int i, Vector3 from, Vector3 to)
        {
            rays[i] = GameApi.StartRay(from, to);
            pending[i] = rays[i] != 0;
            hits[i] = false;
        }

        void Poll()
        {
            for (int i = 0; i < 3; i++)
            {
                if (!pending[i])
                {
                    continue;
                }
                int status = GameApi.RayResult(rays[i], out bool hit);
                if (status != 1)
                {
                    pending[i] = false;
                    hits[i] = status == 2 && hit;
                }
            }
            if (!pending[0] && !pending[1] && !pending[2])
            {
                blocked = HeightBlocked || (hits[0] && hits[1] && hits[2]);
            }
        }
    }
}
