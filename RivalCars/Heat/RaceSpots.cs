using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// Places on the freeways, from race_spots.csv, where a race starts when the player drives past. A few are active at once;
    /// they move to other places after a race, and one of them once in a while. No game calls.
    /// </summary>
    sealed class RaceSpots
    {
        /// <summary>Freeways above or below a place, by this height, m, aren't at it.</summary>
        const float MostRise = 15f;
        /// <summary>Least share of the way to a place that's straight ahead.</summary>
        const float Toward = 0.7f;
        /// <summary>One this close to the player stays, and none comes closer than Appear, m.</summary>
        const float Stay = 1500f, Appear = 1000f;
        /// <summary>Between those active, where there are any this far apart, m.</summary>
        const float Apart = 2500f;

        readonly List<Vector3> places = new List<Vector3>();
        /// <summary>Those active, the longest one first.</summary>
        readonly List<int> active = new List<int>();
        /// <summary>By place, when it was active last, counted in places that became active.</summary>
        readonly Dictionary<int, int> turns = new Dictionary<int, int>();
        float sinceMove;
        /// <summary>The place left last; not taken again at once.</summary>
        int last = -1;
        int turn;

        /// <summary>Empty when the file can't be read.</summary>
        public static RaceSpots Load(string path)
        {
            var spots = new RaceSpots();
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return spots;
            }
            foreach (string line in lines)
            {
                var v = new float[3];
                string[] parts = line.Split(',');
                if (parts.Length == v.Length && Enumerable.Range(0, v.Length).All(i => float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])))
                {
                    spots.places.Add(new Vector3(v[0], v[1], v[2]));
                }
            }
            return spots;
        }

        public int Count => places.Count;

        public IReadOnlyList<int> Active => active;

        public Vector3 Place(int spot) => places[spot];

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            active.Clear();
            sinceMove = 0f;
            last = -1;
        }

        /// <summary>A race started there: it's not active anymore, and another takes its place at the next Update.</summary>
        public void Use(int spot)
        {
            active.Remove(spot);
            last = spot;
        }

        /// <summary>
        /// Call each frame. Keeps count of them active, and moves the longest one after every, s, 0 for never; not the one the
        /// player is at, busy, -1 for none. True when they changed.
        /// </summary>
        public bool Update(float dt, Vector3 player, int count, float every, int busy, Random random)
        {
            bool changed = false;
            sinceMove += dt;
            if (every > 0f && sinceMove >= every)
            {
                sinceMove = 0f;
                int old = active.FindIndex(a => a != busy && Vector3.Distance2D(places[a], player) > Stay);
                if (old >= 0 && places.Count > active.Count)
                {
                    last = active[old];
                    active.RemoveAt(old);
                    changed = true;
                }
            }
            // At a run's start, one can be close.
            float least = active.Count == 0 ? 0f : Appear;
            while (active.Count < count && Pick(player, least, random) is int next)
            {
                active.Add(next);
                turns[next] = ++turn;
                changed = true;
            }
            return changed;
        }

        /// <summary>Of those far from the active ones, one at random of the half that hasn't been active for longest; the farthest where none is far.</summary>
        int? Pick(Vector3 player, float least, Random random)
        {
            float Gap(int i) => active.Select(a => Vector3.Distance2D(places[a], places[i])).DefaultIfEmpty(float.MaxValue).Min();
            int Turn(int i) => turns.TryGetValue(i, out int at) ? at : 0;
            List<int> free = Enumerable.Range(0, Count).Where(i => i != last && !active.Contains(i) && Vector3.Distance2D(places[i], player) >= least).ToList(),
                far = free.Where(i => Gap(i) >= Apart).OrderBy(Turn).ThenBy(i => random.Next()).ToList();
            return far.Count > 0 ? far[random.Next((far.Count + 1) / 2)] : free.Count > 0 ? free.OrderByDescending(Gap).First() : (int?)null;
        }

        /// <summary>The nearest active one; -1 for none.</summary>
        public int Nearest(Vector3 at) => active.OrderBy(i => Vector3.DistanceSquared2D(places[i], at)).DefaultIfEmpty(-1).First();

        /// <summary>An active one within range, m, and in front of the player, who goes way; -1 for none.</summary>
        public int Ahead(Vector3 at, Vector3 way, float range)
        {
            int spot = Nearest(at);
            if (spot < 0 || Vector3.Distance2D(places[spot], at) > range || Math.Abs(places[spot].Z - at.Z) > Math.Max(MostRise, range * 0.1f))
            {
                return -1;
            }
            Vector3 gap = Flatland.Flatten(places[spot] - at);
            return Vector3.Dot(gap, Flatland.Flat(way)) >= Toward * gap.Length() ? spot : -1;
        }

        /// <summary>The player, who goes way, has it behind them.</summary>
        public bool IsPassed(int spot, Vector3 at, Vector3 way) => Vector3.Dot(Flatland.Flatten(places[spot] - at), Flatland.Flat(way)) < 0f;
    }
}
