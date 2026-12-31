using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    enum MapMarkKind { Waypoint, Station, Garage, Spot, Goal, Police, Rival, Helicopter, Roadblock, Car, Blip }

    /// <summary>A place on the round map; those with OnEdge show at its edge while they're farther. Heading is for those with an arrow, deg.</summary>
    struct MapMark
    {
        public MapMarkKind Kind;
        public Vector3 Place;
        public float Heading;
        public bool OnEdge, Faint;
        /// <summary>For Blip: a texture of heatrun.ytd, less icon_; a letter or number on a dot, in its place, null for none; and the color.</summary>
        public string Icon, Letter;
        public Color Color;
    }

    /// <summary>What's on the round map in a frame.</summary>
    sealed class MapScene
    {
        public Vector3 Player;
        /// <summary>The player's, and the camera's, deg.</summary>
        public float Heading, View;
        /// <summary>To each side, m.</summary>
        public float Range;
        /// <summary>The way to a race's goal, or to the player's own waypoint; empty for none.</summary>
        public IReadOnlyList<Vector3> Way = Array.Empty<Vector3>();
        public bool Own;
        public readonly List<MapMark> Marks = new List<MapMark>();
        /// <summary>Police search there, m; 0 for no search.</summary>
        public Vector3 SearchMiddle;
        public float SearchRadius;
        public Pursuit State;
        /// <summary>Changes twice a second.</summary>
        public bool Flash;
        public string Street = "", Area = "";
        /// <summary>To the right and down, in pixels of a screen 1080 high.</summary>
        public PointF Sway;
    }

    /// <summary>A round map in place of the game's, with the street and the area under it. Sizes are in pixels of a screen 1080 high.</summary>
    static class MapHud
    {
        static readonly Color Plain = Color.White, Ground = Color.FromArgb(232, 16, 22, 40), Roads = Color.FromArgb(190, 204, 228), Way = Color.FromArgb(255, 204, 0), Search = Color.FromArgb(95, 225, 25, 50),
            Money = Color.FromArgb(246, 236, 84), Red = Color.FromArgb(255, 70, 70), Blue = Color.FromArgb(80, 150, 255), Orange = Color.FromArgb(255, 128, 0), Own = Color.FromArgb(186, 104, 255), Teal = Color.FromArgb(60, 235, 205), Grey = Color.FromArgb(200, 202, 208), Soft = Color.FromArgb(205, 210, 222);
        /// <summary>The car's health stands this far over the map.</summary>
        const float HealthOver = 24f;
        /// <summary>Street and area, under the map, and the height of the area's letters.</summary>
        const float StreetRow = 22f, AreaRow = 41f, AreaLetters = 10.9f;

        /// <summary>Its middle, 0 to 1 across the screen; farther in where a narrow screen would cut it off.</summary>
        public static float MiddleX(HeatConfig config)
        {
            const float Margin = 4f;
            float edge = (config.MapRadius * MapTiles.RingSize + Margin) * config.HudScale / HeatHud.Draw.ScreenWidth;
            return Math.Max(edge, Math.Min(1f - edge, config.MapX));
        }

        /// <summary>From the map's middle to the car's health over it.</summary>
        public static float HealthAt(HeatConfig config) => -config.MapRadius * (1f + MapTiles.RingBand) - HealthOver;

        /// <summary>From the map's middle to the bottom of the text under it.</summary>
        public static float BottomAt(HeatConfig config) => config.MapRadius * (1f + MapTiles.RingBand) + AreaRow + AreaLetters / 2f;

        public static void Show(HeatConfig config, MapScene scene)
        {
            const float WayWide = 7f, PlayerSize = 34f, StreetLetters = 15.5f;
            HudDraw draw = HeatHud.Draw;
            float radius = config.MapRadius, size = radius * 2f;
            var view = new MapView(scene.Player, config.MapRotate ? scene.View : 0f, radius, scene.Range);
            draw.At(MiddleX(config), config.MapY, config.HudScale, scene.Sway.X, scene.Sway.Y);
            draw.MapPart("map_disc", 0f, 0f, size * 256f / 252f, size * 256f / 252f, 0f, Ground, false);
            Pieces(view.Tiles(), Roads);
            if (scene.SearchRadius > 0f)
            {
                Pieces(view.Circle("map_disc", scene.SearchMiddle, scene.SearchRadius), Search);
            }
            Pieces(view.Line(scene.Way, WayWide, "map_line", "map_dot"), scene.Own ? Own : Way);
            Color ring = scene.State != Pursuit.Chase && scene.State != Pursuit.Escaping ? Plain : scene.Flash ? Red : Blue;
            draw.MapPart("map_ring", 0f, 0f, size * MapTiles.RingSize, size * MapTiles.RingSize, 0f, ring, false);
            foreach (MapMark mark in scene.Marks.OrderBy(m => m.Kind == MapMarkKind.Waypoint || m.Kind == MapMarkKind.Car ? 3 : m.Kind == MapMarkKind.Police ? 2 : m.Kind == MapMarkKind.Blip ? 0 : 1))
            {
                Mark(draw, view, mark, scene);
            }
            draw.MapPart("map_player", 0f, 0f, PlayerSize, PlayerSize, view.TurnOf(scene.Heading), Plain, true);
            float under = radius * (1f + MapTiles.RingBand);
            draw.Text(scene.Street.ToUpperInvariant(), 0f, under + StreetRow, StreetLetters, Plain, Align.Center);
            draw.Text(scene.Area.ToUpperInvariant(), 0f, under + AreaRow, AreaLetters, Soft, Align.Center);
        }

        static void Pieces(List<MapPiece> pieces, Color color)
        {
            foreach (MapPiece p in pieces)
            {
                HeatHud.Draw.MapPart(p, color);
            }
        }

        static void Mark(HudDraw draw, MapView view, MapMark mark, MapScene scene)
        {
            const float Icon = 25f, Arrow = 25f, CopWide = 12f, CopHigh = 17f, BlockSize = 34f, DotSize = 15f, LetterDot = 26f, Letters = 11f;
            const int FaintAlpha = 110;
            (float x, float y) = view.OnMap(mark.Place, out bool inside);
            if (!inside && !mark.OnEdge)
            {
                return;
            }
            Color Of(Color color) => mark.Faint ? Color.FromArgb(FaintAlpha, color) : color;
            switch (mark.Kind)
            {
                case MapMarkKind.Waypoint:
                    HeatHud.DrawWaypoint(x, y, Icon * 1.1f);
                    break;
                case MapMarkKind.Station:
                    draw.Icon("pump", x, y, Icon, Of(Money));
                    break;
                case MapMarkKind.Garage:
                    draw.Icon("wrench", x, y, Icon, Of(Money));
                    break;
                case MapMarkKind.Spot:
                    draw.Icon("goal", x, y, Icon, Of(Money));
                    break;
                case MapMarkKind.Goal:
                    draw.Icon("goal", x, y, Icon * 1.25f, Plain);
                    break;
                case MapMarkKind.Police:
                    draw.Triangle(x, y, CopWide, CopHigh, view.TurnOf(mark.Heading), PoliceColor(scene.State));
                    break;
                case MapMarkKind.Helicopter:
                    draw.Icon("helicopter", x, y, Icon * 1.2f, PoliceColor(scene.State));
                    break;
                case MapMarkKind.Rival:
                    draw.MapPart("map_rival", x, y, Arrow, Arrow, view.TurnOf(mark.Heading), Grey, true);
                    break;
                case MapMarkKind.Roadblock:
                    draw.MapPart("map_block", x, y, BlockSize, BlockSize, 0f, Plain, true);
                    break;
                case MapMarkKind.Car:
                    draw.Icon("car", x, y, Icon * 1.2f, Teal);
                    break;
                case MapMarkKind.Blip when mark.Letter != null:
                    draw.Icon(BlipLook.Dot, x, y, LetterDot, mark.Color);
                    draw.Text(mark.Letter, x, y, Letters, Ground, Align.Center);
                    break;
                case MapMarkKind.Blip:
                    draw.Icon(mark.Icon, x, y, mark.Icon == BlipLook.Dot ? DotSize : Icon, mark.Color);
                    break;
            }
        }

        /// <summary>Orange once they lost sight of the player.</summary>
        static Color PoliceColor(Pursuit state) => state == Pursuit.Patrol ? Blue : state == Pursuit.Chase ? Red : Orange;
    }
}
