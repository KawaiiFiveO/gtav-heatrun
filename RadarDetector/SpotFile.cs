using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA.Math;

namespace RadarDetector
{
    /// <summary>Where a speed trap's car parks; heading in degrees.</summary>
    readonly struct Spot
    {
        public readonly Vector3 Position;
        public readonly float Heading;

        public Spot(Vector3 position, float heading)
        {
            Position = position;
            Heading = heading;
        }
    }

    /// <summary>A spot per line, "x, y, z, heading", with an optional comment after #. No game calls.</summary>
    static class SpotFile
    {
        /// <summary>None when the file is missing.</summary>
        public static List<Spot> Load(string path)
        {
            var spots = new List<Spot>();
            if (!File.Exists(path))
            {
                return spots;
            }
            foreach (string line in File.ReadAllLines(path))
            {
                if (TryParse(line, out Spot spot))
                {
                    spots.Add(spot);
                }
            }
            return spots;
        }

        /// <summary>False for anything other than four finite numbers.</summary>
        public static bool TryParse(string line, out Spot spot)
        {
            spot = default;
            int hash = line.IndexOf('#');
            string[] parts = (hash >= 0 ? line.Substring(0, hash) : line).Split(',');
            if (parts.Length != 4)
            {
                return false;
            }
            var v = new float[4];
            for (int i = 0; i < 4; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])
                    || float.IsNaN(v[i]) || float.IsInfinity(v[i]))
                {
                    return false;
                }
            }
            spot = new Spot(new Vector3(v[0], v[1], v[2]), v[3]);
            return true;
        }
    }
}
