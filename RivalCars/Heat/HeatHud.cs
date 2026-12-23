using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The run on the HUD: Heat level and meter, points, health, the chase, and combo.</summary>
    static class HeatHud
    {
        static readonly Color Plain = Color.White, Quiet = Color.FromArgb(190, 190, 190), Hot = Color.FromArgb(255, 120, 60), Good = Color.FromArgb(150, 205, 255), Police = Color.FromArgb(90, 150, 255);
        /// <summary>Shares of the screen's width and height at size 1.</summary>
        const float BarWidth = 0.16f, BarHeight = 0.012f, BarSpace = 0.024f;
        /// <summary>Health shows in red under this.</summary>
        const float LowHealth = 0.3f;

        public static void Draw(HeatConfig config, int now, HeatMeter heat, RunScore score, RunRules rules, float car, float life, PursuitState pursuit, int cops, HeliShift heli, float bust)
        {
            float x = config.HudX, y = config.HudY, size = config.HudSize;
            y += PlayerView.DrawText(I($"HEAT {heat.Level}"), x, y, size * 1.4f, heat.Level > 0 ? Hot : Plain, false);
            y = Bar(x, y, size, heat.Meter / 100f, Hot);
            y += PlayerView.DrawText(I($"Stakes {score.Stakes:N0}"), x, y, size, Plain, false);
            if (score.Winnings > 0)
            {
                y += PlayerView.DrawText(I($"Winnings {score.Winnings:N0}"), x, y, size, Quiet, false);
            }
            if (score.CanBeatBest)
            {
                y += PlayerView.DrawText(I($"Best {score.Best:N0}"), x, y, size, Good, false);
            }
            y += PlayerView.DrawText(rules.CountsRepairs ? I($"Car   {rules.RepairsLeft} {(rules.RepairsLeft == 1 ? "repair" : "repairs")}") : "Car", x, y, size, Quiet, false);
            y = Bar(x, y, size, car, car < LowHealth ? Color.Red : Good);
            if (life < 1f)
            {
                y += PlayerView.DrawText("You", x, y, size, Quiet, false);
                y = Bar(x, y, size, life, life < LowHealth ? Color.Red : Good);
            }
            if (pursuit.State == Pursuit.Chase)
            {
                y += PlayerView.DrawText(I($"CHASE   {cops} police"), x, y, size, Police, false);
            }
            else if (pursuit.State == Pursuit.Escaping)
            {
                y += PlayerView.DrawText(I($"ESCAPING   {cops} police"), x, y, size, Police, false);
                y = Bar(x, y, size, pursuit.Escape, Police);
            }
            else if (pursuit.State == Pursuit.Searching)
            {
                y += PlayerView.DrawText("Police searching", x, y, size, Police, false);
            }
            if (heli.On)
            {
                y += PlayerView.DrawText(I($"Helicopter   {heli.Left:0} s"), x, y, size, Police, false);
            }
            if (bust > 0f)
            {
                y += PlayerView.DrawText("BUSTED", x, y, size, Color.Red, false);
                y = Bar(x, y, size, bust, Color.Red);
            }
            if (score.Combo > 1 && score.InCombo(now))
            {
                PlayerView.DrawText(I($"Combo x{score.Combo}"), x, y, size, Hot, false);
            }
        }

        static readonly Color Pump = Color.FromArgb(255, 212, 0), Flag = Color.FromArgb(90, 170, 255);

        /// <summary>A strip at the top with directions, the nearest gas stations, and a race's goal, from the camera's view.</summary>
        public static void DrawCompass(HeatConfig config, StationList stations, int now, Vector3 player, float heading, Vector3? goal)
        {
            const float Half = 0.11f, Height = 0.004f, Letters = 0.28f, Texts = 0.3f, LeastGap = 0.028f;
            const int Shown = 3;
            float x = config.CompassX, y = config.CompassY;
            Rect(x - Half, y, Half * 2f, Height, Color.FromArgb(130, 0, 0, 0));
            Rect(x - 0.0005f, y - 0.004f, 0.001f, Height + 0.008f, Plain);
            foreach ((string name, float way) in new[] { ("N", 0f), ("W", 90f), ("S", 180f), ("E", 270f) })
            {
                float bearing = (float)Math.IEEERemainder(heading - way, 360.0);
                if (Math.Abs(bearing) < Compass.HalfField)
                {
                    PlayerView.DrawText(name, x + Compass.Across(bearing) * Half, y - 0.028f, Letters, Quiet, true);
                }
            }
            var texts = new List<float>();
            void Mark(Vector3 place, Color color, float width)
            {
                float across = x + Compass.Across(Compass.Bearing(player, heading, place)) * Half;
                Rect(across - width / 2f, y - 0.005f, width, Height + 0.01f, color);
                // The nearest of marks close to each other has the text.
                if (!texts.Exists(t => Math.Abs(t - across) < LeastGap))
                {
                    texts.Add(across);
                    PlayerView.DrawText(Compass.Distance(Vector3.Distance2D(player, place)), across, y + 0.01f, Texts, color, true);
                }
            }
            if (goal.HasValue)
            {
                Mark(goal.Value, Flag, 0.006f);
            }
            foreach (int station in stations.Nearby(player, Shown))
            {
                bool ready = stations.IsReady(station, now, config.StationCooldown);
                Mark(stations.Middle(station), ready ? Pump : Color.FromArgb(110, Pump), 0.004f);
            }
        }

        /// <summary>Place and distance to the goal, under the compass.</summary>
        public static void DrawRace(HeatConfig config, int place, int field, float left)
        {
            PlayerView.DrawText(I($"{Race.Ordinal(place)} of {field}   {Compass.Distance(left)}"), config.CompassX, config.CompassY + 0.04f, 0.6f, place == 1 ? Good : Plain, true);
        }

        const string ArrowSet = "commonmenu", Arrow = "arrowright";

        /// <summary>An arrow under the race's text to the road to take at a fork, and the distance to it.</summary>
        public static void DrawFork(HeatConfig config, Fork fork)
        {
            const float Height = 0.07f, Under = 0.115f, Turn = 45f, Up = -90f;
            float y = config.CompassY + Under;
            // Draws nothing until it's loaded.
            Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, ArrowSet, false);
            Function.Call(Hash.DRAW_SPRITE, ArrowSet, Arrow, config.CompassX, y, Height / Function.Call<float>(Hash.GET_ASPECT_RATIO, false), Height, Up + Turn * fork.Side,
                (int)Flag.R, (int)Flag.G, (int)Flag.B, 255, false, 0);
            string way = fork.Side < 0 ? "Keep left" : fork.Side > 0 ? "Keep right" : "Straight on";
            PlayerView.DrawText(way + "   " + Compass.Distance(fork.Distance), config.CompassX, y + Height / 2f, 0.4f, Plain, true);
        }

        /// <summary>A bar over each police car in view and close; empty when it's disabled.</summary>
        public static void DrawHealth(HeatConfig config, IEnumerable<Cop> police, Vector3 player)
        {
            const float Width = 0.045f, Height = 0.0028f, Edge = 0.001f, Over = 1.5f, SmallAt = 60f, Smallest = 0.4f;
            foreach (Cop cop in police)
            {
                Vector3 at = cop.Car.Position;
                float distance = at.DistanceTo(player);
                if (distance > config.CopHealth || !cop.InTheOpen || !PlayerView.OnScreen(at + Vector3.WorldUp * Over, out float x, out float y))
                {
                    continue;
                }
                float left = Math.Max(0f, Math.Min(1f, (cop.Car.BodyHealth - config.WreckHealth) / (1000f - config.WreckHealth)));
                float size = Math.Max(Smallest, 1f - distance / SmallAt * (1f - Smallest)), width = Width * size;
                x -= width / 2f;
                Rect(x - Edge / 2f, y - Edge, width + Edge, Height + Edge * 2f, Color.FromArgb(170, 0, 0, 0));
                Rect(x, y, width * left, Height, left < LowHealth ? Color.Red : left < 0.6f ? Color.Orange : Color.LimeGreen);
            }
        }

        /// <summary>Debug: a line per police car, at the top right.</summary>
        public static void DrawPolice(IEnumerable<Cop> police, Vector3 player)
        {
            const float X = 0.68f, Size = 0.35f;
            float y = 0.12f;
            foreach (Cop cop in police)
            {
                if (cop.Exists)
                {
                    y += PlayerView.DrawText(I($"{cop.Id} {cop.Car.DisplayName} {(cop.Condition.Disabled ? "Disabled" : cop.Doing)} {cop.Body.Position.DistanceTo(player):0} m {cop.Car.Speed * 3.6f:0} km/h body {cop.Car.BodyHealth:0}{(cop.Sees ? " sees" : "")}"),
                        X, y, Size, cop.Sees ? Hot : Plain, false);
                }
            }
        }

        /// <summary>Returns the top of what comes under it.</summary>
        static float Bar(float x, float y, float size, float share, Color color)
        {
            float width = BarWidth * size, height = BarHeight * size;
            Rect(x, y, width, height, Color.FromArgb(150, 0, 0, 0));
            Rect(x, y, width * Math.Max(0f, Math.Min(1f, share)), height, color);
            return y + BarSpace * size;
        }

        /// <summary>From its top left corner.</summary>
        static void Rect(float x, float y, float width, float height, Color color)
        {
            if (width > 0f)
            {
                Function.Call(Hash.DRAW_RECT, x + width / 2f, y + height / 2f, width, height, (int)color.R, (int)color.G, (int)color.B, (int)color.A, false);
            }
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
