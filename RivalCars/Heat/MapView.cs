using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>A part of a texture on the round map: its middle, size, and turn to the right, deg, and the part, 0 to 1.</summary>
    struct MapPiece
    {
        public string Texture;
        public float X, Y, Width, Height, Turn, U1, V1, U2, V2;
    }

    /// <summary>
    /// Where things are on the round map, in pixels from its middle, x to the right and y down. No game calls.
    /// </summary>
    sealed class MapView
    {
        const double Rad = Math.PI / 180.0;

        readonly Vector3 middle;
        readonly float cos, sin;

        /// <summary>heading is the way that's up, deg, 0 for north, to the left; radius is the map's, in pixels, and range what it shows to each side, m.</summary>
        public MapView(Vector3 middle, float heading, float radius, float range)
        {
            this.middle = middle;
            Heading = heading;
            Radius = radius;
            Scale = radius / range;
            cos = (float)Math.Cos(heading * Rad);
            sin = (float)Math.Sin(heading * Rad);
        }

        public float Heading { get; }
        public float Radius { get; }
        /// <summary>Pixels per m.</summary>
        public float Scale { get; }

        public (float X, float Y) At(Vector3 place)
        {
            float x = place.X - middle.X, y = place.Y - middle.Y;
            return ((x * cos + y * sin) * Scale, (x * sin - y * cos) * Scale);
        }

        /// <summary>A place on the map, or on its edge where it's farther; inside is whether it's on it.</summary>
        public (float X, float Y) OnMap(Vector3 place, out bool inside)
        {
            (float x, float y) = At(place);
            float far = (float)Math.Sqrt(x * x + y * y);
            inside = far <= Radius;
            return inside ? (x, y) : (x * Radius / far, y * Radius / far);
        }

        /// <summary>Turn of an arrow for a heading in the game, deg, to the right.</summary>
        public float TurnOf(float heading) => (float)Math.IEEERemainder(Heading - heading, 360.0);

        /// <summary>
        /// Halves of columns that cover a circle: from and to, to the right of its middle, and half of the height. Their corners
        /// are up to band outside it.
        /// </summary>
        public static IEnumerable<(float From, float To, float High)> Columns(float radius, float band)
        {
            const float Least = 0.5f;
            for (float from = 0f; from < radius - Least;)
            {
                float to = Math.Min(radius, (float)Math.Sqrt(from * from + band * band + 2f * radius * band));
                yield return (from, to, (float)Math.Sqrt(radius * radius - from * from));
                from = to;
            }
        }

        /// <summary>The map's tiles, cut into columns that turn with it.</summary>
        public List<MapPiece> Tiles()
        {
            var pieces = new List<MapPiece>();
            foreach ((float from, float to, float high) in Columns(Radius, Radius * MapTiles.RingBand))
            {
                float top = middle.Y + high / Scale, bottom = middle.Y - high / Scale;
                if (from <= 0f)
                {
                    Cut(pieces, middle.X - to / Scale, middle.X + to / Scale, bottom, top);
                    continue;
                }
                Cut(pieces, middle.X - to / Scale, middle.X - from / Scale, bottom, top);
                Cut(pieces, middle.X + from / Scale, middle.X + to / Scale, bottom, top);
            }
            return pieces;
        }

        /// <summary>A rectangle of the world, m, by the tiles it's on.</summary>
        void Cut(List<MapPiece> pieces, float west, float east, float south, float north)
        {
            const float Side = MapTiles.Side;
            for (int column = Math.Max(0, (int)((west - MapTiles.West) / Side)); column < MapTiles.Columns; column++)
            {
                float left = MapTiles.West + column * Side, from = Math.Max(west, left), to = Math.Min(east, left + Side);
                for (int row = Math.Max(0, (int)((MapTiles.North - north) / Side)); row < MapTiles.Rows; row++)
                {
                    float top = MapTiles.North - row * Side, high = Math.Min(north, top), low = Math.Max(south, top - Side);
                    if (from >= to || low >= high)
                    {
                        continue;
                    }
                    (float x, float y) = At(new Vector3((from + to) / 2f, (low + high) / 2f, 0f));
                    pieces.Add(new MapPiece
                    {
                        Texture = MapTiles.NameOf(column, row),
                        X = x,
                        Y = y,
                        Width = (to - from) * Scale,
                        Height = (high - low) * Scale,
                        Turn = Heading,
                        U1 = (from - left) / Side,
                        U2 = (to - left) / Side,
                        V1 = (top - high) / Side,
                        V2 = (top - low) / Side,
                    });
                }
            }
        }

        /// <summary>The part of a round texture around a place, radius in m, that's on the map.</summary>
        public List<MapPiece> Circle(string texture, Vector3 place, float radius)
        {
            var pieces = new List<MapPiece>();
            (float x, float y) = At(place);
            float half = radius * Scale;
            foreach ((float from, float to, float high) in Columns(Radius, Radius * MapTiles.RingBand))
            {
                foreach ((float a, float b) in from <= 0f ? new[] { (-to, to) } : new[] { (-to, -from), (from, to) })
                {
                    float left = Math.Max(a, x - half), right = Math.Min(b, x + half), top = Math.Max(-high, y - half), bottom = Math.Min(high, y + half);
                    if (left < right && top < bottom)
                    {
                        pieces.Add(new MapPiece
                        {
                            Texture = texture,
                            X = (left + right) / 2f,
                            Y = (top + bottom) / 2f,
                            Width = right - left,
                            Height = bottom - top,
                            U1 = (left - x + half) / (2f * half),
                            U2 = (right - x + half) / (2f * half),
                            V1 = (top - y + half) / (2f * half),
                            V2 = (bottom - y + half) / (2f * half),
                        });
                    }
                }
            }
            return pieces;
        }

        /// <summary>
        /// A line over places, as far as it's on the map: straight parts of texture line, longer at bends to fill them, and dot at
        /// its ends and sharp corners. Few pieces, as the game leaves out what's drawn past its limit.
        /// </summary>
        public List<MapPiece> Line(IReadOnlyList<Vector3> places, float width, string line, string dot)
        {
            // Pixels, and rad.
            const float Off = 0.7f, Corner = 1.05f;
            var pieces = new List<MapPiece>();
            MapPiece Piece(string texture, float x, float y, float length, float turn) =>
                new MapPiece { Texture = texture, X = x, Y = y, Width = length, Height = width, Turn = turn, U2 = 1f, V2 = 1f };
            (float X, float Y)[] points = RouteLine.Thin(places, Off / Scale).Select(At).ToArray();
            float WayOf(int i) => (float)Math.Atan2(points[i + 1].Y - points[i].Y, points[i + 1].X - points[i].X);
            // What the parts on both sides of a point are longer by; below 0 for a dot there.
            float longer = -1f;
            for (int i = 0; i < points.Length; i++)
            {
                (float x, float y) = points[i];
                float before = longer, bend = i == 0 || i == points.Length - 1 ? float.MaxValue : (float)Math.Abs(Math.IEEERemainder(WayOf(i) - WayOf(i - 1), 2.0 * Math.PI));
                longer = bend < Corner ? width / 2f * (float)Math.Tan(bend / 2f) : -1f;
                if (longer < 0f && x * x + y * y < Radius * Radius)
                {
                    pieces.Add(Piece(dot, x, y, width, 0f));
                }
                if (i == 0)
                {
                    continue;
                }
                float way = WayOf(i - 1), along = (float)Math.Cos(way), down = (float)Math.Sin(way), start = Math.Max(0f, before), end = Math.Max(0f, longer);
                (float fromX, float fromY) = (points[i - 1].X - along * start, points[i - 1].Y - down * start);
                (x, y) = (x + along * end, y + down * end);
                if (!Clip(ref fromX, ref fromY, ref x, ref y))
                {
                    continue;
                }
                float wide = x - fromX, high = y - fromY;
                pieces.Add(Piece(line, (x + fromX) / 2f, (y + fromY) / 2f, (float)Math.Sqrt(wide * wide + high * high), (float)(way / Rad)));
            }
            return pieces;
        }

        /// <summary>Cuts a straight line to its part on the map; false for none.</summary>
        bool Clip(ref float x1, ref float y1, ref float x2, ref float y2)
        {
            float wide = x2 - x1, high = y2 - y1, a = wide * wide + high * high, b = x1 * wide + y1 * high, c = x1 * x1 + y1 * y1 - Radius * Radius, inside = b * b - a * c;
            if (a < 0.0001f || inside <= 0f)
            {
                return false;
            }
            float root = (float)Math.Sqrt(inside), from = Math.Max(0f, (-b - root) / a), to = Math.Min(1f, (-b + root) / a);
            if (from >= to)
            {
                return false;
            }
            (x1, y1, x2, y2) = (x1 + wide * from, y1 + high * from, x1 + wide * to, y1 + high * to);
            return true;
        }
    }

    /// <summary>How far the round map shows: farther at speed, changing slowly. No game calls.</summary>
    sealed class MapZoom
    {
        /// <summary>It's in full from this speed, m/s; and time for most of a change, s.</summary>
        const float Fast = 83f, Slow = 1.5f;
        float speed = -1f;

        /// <summary>To each side, m. near and far are at rest and at speed; playerSpeed is m/s.</summary>
        public float Update(float dt, float playerSpeed, float near, float far)
        {
            float wanted = Math.Min(1f, playerSpeed / Fast);
            speed = speed < 0f ? wanted : speed + (wanted - speed) * Math.Min(1f, dt / Slow);
            return near + (far - near) * speed;
        }

        /// <summary>For a new run.</summary>
        public void Reset() => speed = -1f;
    }
}
