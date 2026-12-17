using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.UI;
using RadarDetector;

namespace RivalCars
{
    /// <summary>Text on screen, and rivals' paths on the road: green, planned path; white, the line followed; red, edges of the room.</summary>
    sealed class DebugView
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const float Top = 200f, LineHeight = 22f;

        readonly List<TextElement> lines = new List<TextElement>();

        public void Draw(List<string> text)
        {
            for (int i = 0; i < text.Count; i++)
            {
                if (i >= lines.Count)
                {
                    lines.Add(new TextElement("", new PointF(20f, Top + i * LineHeight), 0.35f, Color.White) { Outline = true });
                }
                lines[i].Caption = text[i];
                lines[i].Draw();
            }
        }

        /// <summary>Adds a rival's lines of text.</summary>
        public static void Describe(Rival rival, Ped player, List<string> text)
        {
            if (!rival.Car.Exists())
            {
                return;
            }
            text.Add(I($"{rival.Label}: {rival.Car.DisplayName}, {rival.Setup}, {rival.Car.Position.DistanceTo(player.Position):0} m away"));
            text.Add(I($"{rival.Kmh:0} km/h, target {rival.Target:0}{(rival.Weather < 0.995f ? I($" in rain, {(1f - rival.Weather) * 100f:0}% slower in curves") : "")}{(rival.Held ? ", HELD BY THE GAME" : "")}"));
            text.Add(I($"{rival.Hits} hits, {rival.Crashes} crashes, {rival.Holds} holds, {rival.Resets} resets, route {rival.RouteLength:0} m{(rival.OnMap ? " on the map" : "")}"));
            if (!string.IsNullOrEmpty(rival.Challenger?.State))
            {
                text.Add(rival.Challenger.State);
            }
            if (rival.Brake != null)
            {
                int[] alert = RadarLink.AlertFor(rival.Car.Handle);
                text.Add("detector" + (alert != null ? I($": {new[] { "K", "Ka", "Laser" }[alert[0]]} {alert[1]}") : "") + (rival.Brake.Braking ? ", BRAKING" : ""));
            }
            RoadDriver road = rival.Road;
            if (road?.Road == null)
            {
                return;
            }
            string line = road.Following.Length > 0 ? I($"line: {road.Following}, {Math.Abs(road.OffLine(road.Road.Locate(rival.Car.Position).Along)):0.0} m off") : "no recorded line";
            text.Add(line + (road.WrongSide ? ", WRONG SIDE" : "") + (Math.Abs(road.Sliding) > 5f ? I($", drifting {Math.Abs(road.Sliding):0}°") : ""));
            text.Add(rival.Limiter() + (road.Nudges.Count > 0 ? I($", nudging {road.Nudges.Count}") : ""));
        }

        public static void DrawLines(Rival rival)
        {
            RoadDriver road = rival.Road;
            if (road?.Road == null || !rival.Car.Exists())
            {
                return;
            }
            float along = road.Road.Locate(rival.Car.Position).Along;
            List<Vector3> left = new List<Vector3>(), right = new List<Vector3>(), racing = new List<Vector3>();
            road.Edges(along, left, right, racing);
            DrawPath(left, Color.FromArgb(200, 255, 60, 60));
            DrawPath(right, Color.FromArgb(200, 255, 60, 60));
            DrawPath(racing, Color.FromArgb(150, 255, 255, 255));
            DrawPath(road.Trail(along), Color.FromArgb(255, 40, 255, 80));
        }

        static void DrawPath(List<Vector3> points, Color color)
        {
            for (int i = 0; i + 1 < points.Count; i++)
            {
                GameApi.DrawLine(points[i] + Vector3.WorldUp * 0.4f, points[i + 1] + Vector3.WorldUp * 0.4f, color);
            }
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
