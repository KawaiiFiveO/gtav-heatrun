using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Keeps a route to the goal that's reached soonest, and finds another when the player leaves it. No game calls.</summary>
    sealed class GpsGuide
    {
        /// <summary>Between searches, on the route and off it, ms.</summary>
        const int EveryMs = 3000, LostMs = 1000;
        /// <summary>Off the route from here, m; for this long, s, before it counts; and the route goes after more, s.</summary>
        const float OffRoute = 40f, LostAfter = 0.7f, GoneAfter = 8f;
        /// <summary>Slower than this, the player's direction doesn't count, m/s.</summary>
        const float Moving = 5f;
        /// <summary>Another goal has to be closer by this share of the time left, and s; and another way to the same one by a share.</summary>
        const float OtherShare = 0.25f, OtherTime = 6f, BetterWay = 0.85f;

        /// <summary>Searches run on another thread; not for tests.</summary>
        readonly bool background;
        Task<StreetRoute> search;
        /// <summary>The goals changed since the search began.</summary>
        bool stale;
        IReadOnlyList<GpsGoal> goals = Array.Empty<GpsGoal>();
        int nextSearch;
        float at, lost;

        public GpsGuide(bool background = true)
        {
            this.background = background;
        }

        /// <summary>Null for none.</summary>
        public StreetRoute Route { get; private set; }

        /// <summary>The player left the route, and another isn't there yet.</summary>
        public bool Lost => Route != null && lost > LostAfter;

        /// <summary>To the goal, m.</summary>
        public float Left => Route?.Left(at) ?? 0f;

        public List<GpsTurn> Turns(int most) => Route?.Turns(at, most) ?? new List<GpsTurn>();

        public IReadOnlyList<Vector3> Line(float reach) => Route?.Line(at, reach) ?? (IReadOnlyList<Vector3>)Array.Empty<Vector3>();

        public void Clear()
        {
            Route = null;
            goals = Array.Empty<GpsGoal>();
            stale = search != null;
            nextSearch = 0;
            lost = 0f;
        }

        /// <summary>Call each frame. way is the player's direction, flat and of unit length. True when the route is another one.</summary>
        public bool Update(int now, float dt, StreetMap map, Vector3 position, Vector3 way, float speed, IReadOnlyList<GpsGoal> wanted)
        {
            const float Closer = 1f;
            if (goals.Count != wanted.Count || goals.Where((g, i) => !g.IsSame(wanted[i])).Any())
            {
                goals = wanted.ToList();
                stale = search != null;
                nextSearch = 0;
                if (Route != null && !goals.Any(Route.Goal.IsSame))
                {
                    Route = null;
                }
            }
            if (goals.Count == 0)
            {
                Route = null;
                return false;
            }
            Follow(dt, position, way, speed);
            bool changed = Take(position);
            if (search == null && (now >= nextSearch || nextSearch - now > EveryMs))
            {
                nextSearch = now + (Route == null || lost > 0f ? LostMs : EveryMs);
                IReadOnlyList<GpsGoal> to = goals;
                int keep = Route?.Goal.Id ?? -1;
                float extra = Route == null || Left < Closer ? 0f : Route.TimeLeft(at) * OtherShare + OtherTime;
                stale = false;
                search = background ? Task.Run(() => StreetSearch.Find(map, position, way, to, keep, extra)) : Task.FromResult(StreetSearch.Find(map, position, way, to, keep, extra));
                changed |= !background && Take(position);
            }
            else if (lost > LostAfter)
            {
                nextSearch = Math.Min(nextSearch, now + LostMs);
            }
            return changed;
        }

        void Follow(float dt, Vector3 position, Vector3 way, float speed)
        {
            const float Against = -0.3f;
            if (Route == null)
            {
                return;
            }
            float place = Route.Follow(position, at, out float off, out Vector3 along);
            bool on = off < Math.Max(OffRoute, Route.StartOff + OffRoute / 2f);
            at = on ? place : at;
            lost = on && (speed < Moving || Vector3.Dot(way, along) > Against) ? 0f : lost + dt;
            if (lost > GoneAfter)
            {
                Route = null;
                lost = 0f;
            }
        }

        /// <summary>Takes what a search found, when it's done and better than the route there is.</summary>
        bool Take(Vector3 position)
        {
            if (search == null || !search.IsCompleted)
            {
                return false;
            }
            // Throws what the search threw.
            StreetRoute found = search.GetAwaiter().GetResult();
            search = null;
            if (stale || found == null)
            {
                nextSearch = stale ? 0 : nextSearch;
                stale = false;
                return false;
            }
            bool other = Route == null || lost > 0f || found.Goal.Id != Route.Goal.Id || found.TimeLeft(found.Start) < Route.TimeLeft(at) * BetterWay;
            if (!other)
            {
                return false;
            }
            Route = found;
            at = found.Follow(position, found.Start, out _, out _);
            lost = 0f;
            return true;
        }
    }
}
