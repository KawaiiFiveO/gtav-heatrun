using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Gas stations and Los Santos Customs garages from stations.csv: middle, or door, and nearest road node. No game calls.</summary>
    sealed class StationList
    {
        const string Garage = "customs";
        readonly List<(Vector3 Middle, Vector3 Node, bool Garage)> stations = new List<(Vector3, Vector3, bool)>();
        /// <summary>By station, game time it was last used, ms.</summary>
        readonly Dictionary<int, int> used = new Dictionary<int, int>();

        /// <summary>Can be used, and show; false in a run with none. Nearest works with both.</summary>
        public bool Open { get; set; } = true;

        public int Count => Open ? stations.Count : 0;

        /// <summary>Empty when the file can't be read.</summary>
        public static StationList Load(string path)
        {
            var list = new StationList();
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return list;
            }
            foreach (string line in lines)
            {
                string[] parts = line.Split(',');
                var v = new float[6];
                bool read = parts.Length == v.Length + 1;
                for (int i = 0; read && i < v.Length; i++)
                {
                    read = float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]);
                }
                if (read)
                {
                    list.stations.Add((new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]), parts[v.Length].Trim() == Garage));
                }
            }
            return list;
        }

        public Vector3 Middle(int station) => stations[station].Middle;

        /// <summary>The road node nearest to it.</summary>
        public Vector3 Node(int station) => stations[station].Node;

        public bool IsGarage(int station) => stations[station].Garage;

        /// <summary>The station within reach of a place, m; -1 for none.</summary>
        public int At(Vector3 place, float reach) => !Open ? -1 : stations.FindIndex(s => s.Middle.DistanceTo2D(place) <= reach && Math.Abs(s.Middle.Z - place.Z) < 6f);

        /// <summary>The nearest stations, up to count, nearest first.</summary>
        public List<int> Nearby(Vector3 place, int count) =>
            Enumerable.Range(0, Count).OrderBy(i => Vector3.DistanceSquared2D(stations[i].Middle, place)).Take(count).ToList();

        public void Use(int station, int now) => used[station] = now;

        /// <summary>cooldown is s.</summary>
        public bool IsReady(int station, int now, float cooldown) => !used.TryGetValue(station, out int at) || now - at >= cooldown * 1000f;

        /// <summary>Every station is ready again, for a new run.</summary>
        public void Reset() => used.Clear();

        /// <summary>Road node of the gas station nearest to a place, to put a car on; null with none. A garage's is at its door, where the game's shop starts.</summary>
        public Vector3? Nearest(Vector3 place)
        {
            Vector3? nearest = null;
            float least = float.MaxValue;
            foreach ((Vector3 middle, Vector3 node, _) in stations.Where(s => !s.Garage))
            {
                float distance = Vector3.DistanceSquared2D(middle, place);
                if (distance < least)
                {
                    least = distance;
                    nearest = node;
                }
            }
            return nearest;
        }
    }
}
