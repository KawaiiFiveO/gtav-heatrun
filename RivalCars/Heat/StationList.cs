using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>Gas stations from stations.csv: middle and nearest road node. No game calls.</summary>
    sealed class StationList
    {
        readonly List<(Vector3 Middle, Vector3 Node)> stations = new List<(Vector3, Vector3)>();

        public int Count => stations.Count;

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
                bool read = parts.Length == v.Length;
                for (int i = 0; read && i < v.Length; i++)
                {
                    read = float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]);
                }
                if (read)
                {
                    list.stations.Add((new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5])));
                }
            }
            return list;
        }

        /// <summary>Road node of the station nearest to a place; null with no stations.</summary>
        public Vector3? Nearest(Vector3 place)
        {
            Vector3? nearest = null;
            float least = float.MaxValue;
            foreach ((Vector3 middle, Vector3 node) in stations)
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
