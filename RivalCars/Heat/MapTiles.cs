namespace RivalCars.Heat
{
    /// <summary>Places of the map's tiles in heatmap.ytd. Written by build_map_textures.py.</summary>
    static class MapTiles
    {
        /// <summary>Northwest corner of the first tile, and side of a tile, m.</summary>
        public const float West = -3700f, North = 8100f, Side = 4096f;
        public const int Columns = 2, Rows = 3;
        /// <summary>Dark band around the round map in map_ring, and half of that texture, as shares of the map's radius.</summary>
        public const float RingBand = 0.1f, RingSize = 1.25f;

        public static string NameOf(int column, int row) => "map_" + column + "_" + row;
    }
}
