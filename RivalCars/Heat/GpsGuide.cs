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
        /// <summary>Between looks for a road near the player; and off them all this long before it counts, ms.</summary>
        const int NearMs = 250, OffRoadMs = 1000;
        /// <summary>Off the route from here, m; for this long, s, before another is looked for, and before the player is told; and the route goes after more, s.</summary>
        const float OffRoute = 40f, LostAfter = 0.7f, ToldAfter = 1.5f, GoneAfter = 8f;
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
        int nextSearch, lastSearch, nextNear;
        /// <summary>Last time a road was near the player; null for not yet.</summary>
        int? nearAt;
        /// <summary>The player is off all roads.</summary>
        bool offRoad;
        /// <summary>The route starts with turning around, and the player hasn't yet.</summary>
        bool turning;
        float at, lost;

        public GpsGuide(bool background = true)
        {
            this.background = background;
        }

        /// <summary>Null for none.</summary>
        public StreetRoute Route { get; private set; }

        /// <summary>The player left the route, and another isn't there yet.</summary>
        public bool Lost => Route != null && lost > ToldAfter;

        /// <summary>Where a player off all roads gets to the route; null on a road.</summary>
        public Vector3? Join => Route != null && Route.Joins ? Route.PointAt(Route.Start) : (Vector3?)null;

        /// <summary>To the goal, m.</summary>
        public float Left => Route?.Left(at) ?? 0f;

        public List<GpsTurn> Turns(int most) => Route?.Turns(at, most, !turning) ?? new List<GpsTurn>();

        public IReadOnlyList<Vector3> Line(float reach) => Route?.Line(at, reach) ?? (IReadOnlyList<Vector3>)Array.Empty<Vector3>();

        public void Clear()
        {
            Route = null;
            goals = Array.Empty<GpsGoal>();
            stale = search != null;
            nextSearch = nextNear = 0;
            nearAt = null;
            offRoad = turning = false;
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
            LookForRoad(now, map, position);
            Follow(dt, position, way, speed);
            bool changed = Take(position, way);
            if (search == null && (now >= nextSearch || nextSearch - now > EveryMs))
            {
                lastSearch = now;
                nextSearch = now + (Route == null || lost > 0f || offRoad || turning ? LostMs : EveryMs);
                IReadOnlyList<GpsGoal> to = goals;
                int keep = Route?.Goal.Id ?? -1;
                float extra = Route == null || Left < Closer ? 0f : Route.TimeLeft(at) * OtherShare + OtherTime;
                stale = false;
                search = background ? Task.Run(() => StreetSearch.Best(map, position, way, to, keep, extra)) : Task.FromResult(StreetSearch.Best(map, position, way, to, keep, extra));
                changed |= !background && Take(position, way);
            }
            else if (lost > LostAfter || turning)
            {
                nextSearch = Math.Min(nextSearch, lastSearch + LostMs);
            }
            return changed;
        }

        void LookForRoad(int now, StreetMap map, Vector3 position)
        {
            if (now < nextNear && nextNear - now <= NearMs)
            {
                return;
            }
            nextNear = now + NearMs;
            nearAt = StreetSearch.IsOnRoad(map, position) ? now : nearAt;
            bool off = nearAt == null || now - nearAt > OffRoadMs;
            if (off != offRoad)
            {
                offRoad = off;
                nextSearch = 0;
            }
        }

        void Follow(float dt, Vector3 position, Vector3 way, float speed)
        {
            // Smaller steps back than Slack, m, don't count: a turn just passed would show again.
            const float Against = -0.3f, With = 0.3f, Slack = 5f;
            if (Route == null)
            {
                return;
            }
            if (Route.Joins)
            {
                lost = 0f;
                return;
            }
            float place = Route.Follow(position, at, turning ? Vector3.Zero : way, out float off, out Vector3 along);
            bool on = off < Math.Max(OffRoute, Route.StartOff + OffRoute / 2f);
            float with = Vector3.Dot(way, along);
            turning &= !on || with < With;
            at = on && (place > at || place < at - Slack) ? place : at;
            lost = on && (turning || speed < Moving || with > Against) ? 0f : lost + dt;
            if (lost > GoneAfter)
            {
                Route = null;
                lost = 0f;
            }
        }

        /// <summary>Takes what a search found, when it's done and better than the route there is.</summary>
        bool Take(Vector3 position, Vector3 way)
        {
            if (search == null || !search.IsCompleted)
            {
                return false;
            }
            // Throws what the search threw.
            StreetRoute found = search.GetAwaiter().GetResult();
            search = null;
            // Off the roads for a moment only, the route stays.
            if (stale || found == null || (found.Joins && !offRoad && Route != null))
            {
                nextSearch = stale ? 0 : nextSearch;
                stale = false;
                return false;
            }
            bool other = Route == null || lost > 0f || turning || found.Joins || Route.Joins || found.Goal.Id != Route.Goal.Id || found.TimeLeft(found.Start) < Route.TimeLeft(at) * BetterWay;
            if (!other)
            {
                return false;
            }
            Route = found;
            turning = found.Around;
            at = found.Joins || turning ? found.Start : found.Follow(position, found.Start, way, out _, out _);
            lost = 0f;
            return true;
        }
    }
}
