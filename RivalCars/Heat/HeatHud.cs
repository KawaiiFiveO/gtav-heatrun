using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// The run on the HUD: a panel on the left with Heat, points, and the car; race, chase, and the way to steer at the top;
    /// messages at the bottom; and the compass.
    /// </summary>
    static class HeatHud
    {
        static readonly Color Plain = Color.White, Quiet = Color.FromArgb(190, 190, 190), Hot = Color.FromArgb(255, 120, 60), Good = Color.FromArgb(150, 205, 255), Police = Color.FromArgb(90, 150, 255),
            Money = Color.FromArgb(120, 220, 120), Bad = Color.FromArgb(230, 50, 50), Back = Color.FromArgb(120, 0, 0, 0);
        /// <summary>Health shows in red under this.</summary>
        const float LowHealth = 0.3f;
        /// <summary>Size setting the layout is made for; text sizes; and height of a bar, and space beside the panel's lines, shares of the screen.</summary>
        const float UsualSize = 0.5f, Title = 0.7f, Text = 0.45f, BarHeight = 0.007f, Pad = 0.006f;

        /// <summary>The panel: always the same lines, aside from winnings, best, and the player's health on foot.</summary>
        public static void DrawPanel(HeatConfig config, HeatMeter heat, RunScore score, RunRules rules, float car, float life)
        {
            const float Wide = 0.105f, Edge = 0.002f;
            float size = config.HudSize / UsualSize, x = config.HudX, width = Wide * size, y = config.HudY;
            var lines = new List<(string Name, string Value, Color Color)> { ("Stakes", I($"{score.Stakes:N0}"), Plain) };
            if (score.Winnings > 0)
            {
                lines.Add(("Winnings", I($"{score.Winnings:N0}"), Money));
            }
            if (score.CanBeatBest)
            {
                lines.Add(("Best", I($"{score.Best:N0}"), Good));
            }
            // By the height of the letters: a line with the space under it, and space around bars.
            const float Spaced = 1.75f, Around = 0.6f;
            bool onFoot = life < 1f;
            float letters = PlayerView.HeightOf(Text * size), line = letters * Spaced, space = letters * Around, bar = BarHeight * size + space * 1.5f, title = PlayerView.HeightOf(Title * size) + space;
            float height = title + bar + line * (lines.Count + 1) + bar + (onFoot ? line + bar : 0f);
            Rect(x - Pad, y - space, width + Pad * 2f, height + space, Back);
            Rect(x - Pad, y - space, Edge, height + space, heat.Level > 0 ? Hot : Quiet);
            PlayerView.DrawText(I($"HEAT {heat.Level}"), x, y - space * 0.4f, Title * size, heat.Level > 0 ? Hot : Plain, false);
            y += title;
            Bar(x, y, width, BarHeight * size, heat.Meter / 100f, Hot);
            y += bar;
            foreach ((string name, string value, Color color) in lines)
            {
                Pair(name, value, x, y, width, Text * size, color);
                y += line;
            }
            Pair("Car", rules.CountsRepairs ? I($"{rules.RepairsLeft} {(rules.RepairsLeft == 1 ? "repair" : "repairs")}") : "", x, y, width, Text * size, Plain);
            y += line;
            Bar(x, y, width, BarHeight * size, car, car < LowHealth ? Bad : Good);
            y += bar;
            if (onFoot)
            {
                Pair("You", "", x, y, width, Text * size, Plain);
                Bar(x, y + line, width, BarHeight * size, life, life < LowHealth ? Bad : Good);
            }
        }

        /// <summary>A name on the left, and its value on the right.</summary>
        static void Pair(string name, string value, float x, float y, float width, float size, Color color)
        {
            PlayerView.DrawText(name, x, y, size, Quiet, false);
            if (value.Length > 0)
            {
                PlayerView.DrawText(value, x + width - PlayerView.WidthOf(value, size), y, size, color, false);
            }
        }

        /// <summary>The chase, an escape, or being busted, under the race's text; and the helicopter's time left.</summary>
        public static void DrawPursuit(HeatConfig config, PursuitState pursuit, int cops, HeliShift heli, float bust)
        {
            const float Under = 0.075f, Height = 0.03f, Least = 0.13f, Size = 0.5f, Small = 0.38f;
            string text = bust > 0f ? "BUSTED" : pursuit.State == Pursuit.Chase ? I($"CHASE   {cops} police") : pursuit.State == Pursuit.Escaping ? "ESCAPING" : pursuit.State == Pursuit.Searching ? "Police searching" : null;
            if (text == null)
            {
                return;
            }
            Color color = bust > 0f ? Bad : Police;
            float x = config.CompassX, y = config.CompassY + Under, width = Math.Max(Least, PlayerView.WidthOf(text, Size) + 0.02f);
            Rect(x - width / 2f, y, width, Height, Back);
            PlayerView.DrawText(text, x, y + (Height - PlayerView.HeightOf(Size)) / 2f - 0.003f, Size, color, true);
            y += Height;
            if (bust > 0f || pursuit.State == Pursuit.Escaping)
            {
                Bar(x - width / 2f, y, width, 0.006f, bust > 0f ? bust : pursuit.Escape, color);
            }
            else if (heli.On)
            {
                PlayerView.DrawText(I($"Helicopter {heli.Left:0} s"), x, y + 0.002f, Small, Police, true);
            }
        }

        /// <summary>Messages at the bottom, the latest lowest.</summary>
        public static void DrawMessages(HeatConfig config, MessageBar bar, int now)
        {
            const float Height = 0.032f, Apart = 0.036f, Least = 0.17f, Size = 0.5f, Edge = 0.003f, Side = 0.009f, Middle = 0.02f, Slide = 0.01f;
            List<(Message Message, float Shown)> rows = bar.Rows(now).ToList();
            float y = config.MessagesY - Apart * (rows.Count - 1);
            foreach ((Message message, float shown) in rows)
            {
                Color color = ColorOf(message.Kind), text = Color.FromArgb((int)(255 * shown), Plain);
                bool pair = message.Value.Length > 0;
                float value = pair ? PlayerView.WidthOf(message.Value, Size) : 0f, width = Math.Max(Least, PlayerView.WidthOf(message.Text, Size) + value + (pair ? Middle : 0f) + 2f * Side + Edge);
                float x = config.MessagesX - width / 2f, top = y + Slide * (1f - shown), line = top + (Height - PlayerView.HeightOf(Size)) / 2f - 0.003f;
                Rect(x, top, width, Height, Color.FromArgb((int)(165 * shown), Color.Black));
                Rect(x, top, Edge, Height, Color.FromArgb((int)(255 * shown), color));
                PlayerView.DrawText(message.Text, pair ? x + Edge + Side : config.MessagesX, line, Size, text, !pair);
                if (pair)
                {
                    PlayerView.DrawText(message.Value, x + width - Side - value, line, Size, Color.FromArgb((int)(255 * shown), color), false);
                }
                y += Apart;
            }
        }

        static Color ColorOf(MessageKind kind)
        {
            switch (kind)
            {
                case MessageKind.Points: return Flag;
                case MessageKind.Heat: return Hot;
                case MessageKind.Money: return Money;
                case MessageKind.Police: return Police;
                case MessageKind.Bad: return Bad;
                default: return Quiet;
            }
        }

        /// <summary>From build_hud_textures.py: for each design, arrow1_side and arrow1_up.</summary>
        const string Textures = "heatrun";
        public const int Arrows = 5;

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

        /// <summary>An arrow to the road to take at a fork, or with gap, text, to the gap in a roadblock; and the distance to it.</summary>
        public static void DrawWay(HeatConfig config, Fork fork, string gap)
        {
            const float Height = 0.075f, Under = 0.175f, Size = 0.45f;
            float x = config.CompassX, y = config.CompassY + Under, wide = Height / Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            if (Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, Textures))
            {
                // Its picture has room around it for the shadow.
                const float Larger = 1.15f;
                PlayerView.DrawTexture(Textures, I($"arrow{config.Arrow}_{(fork.Side == 0 ? "up" : "side")}"), x, y, wide * Larger, Height * Larger, fork.Side < 0, Flag);
            }
            else
            {
                DrawPlainArrow(x, y, wide, Height, fork.Side);
            }
            string way = gap != null ? gap + (fork.Side < 0 ? "left" : fork.Side > 0 ? "right" : "in the middle") : fork.Side < 0 ? "Keep left" : fork.Side > 0 ? "Keep right" : "Straight on";
            PlayerView.DrawText(way + "   " + Compass.Distance(fork.Distance), x, y + Height * 0.56f, Size, Plain, true);
        }

        /// <summary>With no heatrun.ytd installed.</summary>
        static void DrawPlainArrow(float x, float y, float wide, float height, int side)
        {
            const float Outline = 0.055f;
            foreach ((float edge, Color color) in new[] { (Outline, Color.FromArgb(12, 16, 24)), (0f, Flag) })
            {
                float row = ArrowShape.RowHeight(edge) * height;
                foreach ((float left, float top, float width) in ArrowShape.Of(side, edge))
                {
                    Rect(x + left * wide, y + top * height, width * wide, row, color);
                }
            }
        }

        /// <summary>Loads the arrows, where they're installed.</summary>
        public static void Load() => Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, Textures, false);

        public static void Release() => Function.Call(Hash.SET_STREAMED_TEXTURE_DICT_AS_NO_LONGER_NEEDED, Textures);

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

        static void Bar(float x, float y, float width, float height, float share, Color color)
        {
            Rect(x, y, width, height, Color.FromArgb(150, 0, 0, 0));
            Rect(x, y, width * Math.Max(0f, Math.Min(1f, share)), height, color);
        }

        static void Rect(float x, float y, float width, float height, Color color) => PlayerView.DrawRect(x, y, width, height, color);

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
