using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GTA.Math;

namespace RivalCars.Heat
{
    /// <summary>
    /// The run on the HUD: at the top, the compass, Heat, points, the race, and the way to steer; at the bottom, the chase, with
    /// messages above it; and the car's health over the minimap. Sizes are in pixels of a screen 1080 high.
    /// </summary>
    static class HeatHud
    {
        static readonly Color Plain = Color.White, Soft = Color.FromArgb(205, 210, 222), Dark = Color.FromArgb(12, 12, 20), Unlit = Color.FromArgb(200, 90, 94, 110),
            Hot = Color.FromArgb(255, 30, 112), Safe = Color.FromArgb(60, 235, 205), Pink = Color.FromArgb(255, 110, 160), Money = Color.FromArgb(246, 236, 84), Bad = Color.FromArgb(255, 50, 50), Hurt = Color.FromArgb(255, 92, 92), Guide = Color.FromArgb(0, 138, 78), Own = Color.FromArgb(186, 104, 255), Warning = Color.FromArgb(255, 200, 0), Badge = Color.FromArgb(255, 70, 70), Calm = Color.FromArgb(70, 150, 255), Blue = Color.FromArgb(40, 110, 255);
        /// <summary>Of bands.</summary>
        static readonly Color Shade = Color.FromArgb(165, Dark), HotBand = Color.FromArgb(190, 8, 78), SafeBand = Color.FromArgb(0, 112, 100), PlainBand = Color.FromArgb(62, 48, 255), BadBand = Color.FromArgb(176, 10, 22), MoneyBand = Color.FromArgb(104, 88, 0);
        /// <summary>Health shows in red under this.</summary>
        public const float LowHealth = 0.3f;

        /// <summary>Set by tests.</summary>
        public static HudDraw Draw { get; set; } = new HudDraw();

        /// <summary>Middle of the row with Heat and points, from the compass; of the race, or an arrow with no race; and of the arrow in a race, and with neither.</summary>
        const float ScoreRow = 74f, RaceRow = 131f, ArrowRow = 164f, ArrowRaceRow = 202f, ArrowAloneRow = 96f;

        /// <summary>Heat between stake and payout, and the best while cashing out would beat it; or with no points, between wins and the best.</summary>
        public static void DrawScore(HeatConfig config, HeatBar heat, RunScore score)
        {
            const float Side = 146f, Apart = 120f, Name = -14f, Value = 12f, Small = 11.3f, Large = 19f, Wide = 720f;
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            Draw.Band(0f, ScoreRow, Wide + (score.CanBeatBest ? 2f * Apart : 0f), 62f, Shade);
            Draw.Text(I($"HEAT {heat.Level}"), 0f, ScoreRow - 13f, 21f, Plain, Align.Center);
            Draw.Bar(-120f, ScoreRow + 14f, 240f, 13f, heat.Share, Hot);
            if (!score.HasPoints)
            {
                Draw.Text("WINS", -Side, ScoreRow + Name, Small, Soft, Align.Right);
                Draw.Text(I($"{score.Wins}"), -Side, ScoreRow + Value, Large, Plain, Align.Right);
                if (score.Best > 0)
                {
                    Draw.Text("BEST", Side, ScoreRow + Name, Small, Soft);
                    Draw.Text(I($"{score.Best}"), Side, ScoreRow + Value, Large, score.IsBest ? Money : Soft);
                }
                return;
            }
            Draw.Text("STAKE", -Side, ScoreRow + Name, Small, Soft, Align.Right);
            Draw.Text(I($"{score.Stakes:N0}"), -Side, ScoreRow + Value, Large, Plain, Align.Right);
            float x = Side;
            if (score.Winnings > 0)
            {
                Draw.Text("PAYOUT", x, ScoreRow + Name, Small, Soft);
                Draw.Text(I($"{score.Winnings:N0}"), x, ScoreRow + Value, Large, Money);
                x += Apart;
            }
            if (score.CanBeatBest)
            {
                Draw.Text("BEST", x, ScoreRow + Name, Small, Soft);
                Draw.Text(I($"{score.Best:N0}"), x, ScoreRow + Value, Large, Soft);
            }
        }

        /// <summary>For a distance that's hidden.</summary>
        const string NoLead = "---m";

        /// <summary>
        /// Rivals from a place down, 0 to 1 across and down the screen: those of a race with their place, and others faint in a
        /// race, and outside one with SolidRivals off. The distance is teal with the player ahead, and pink behind; it's hidden
        /// with blind.
        /// </summary>
        public static void DrawRivals(HeatConfig config, float x, float y, IReadOnlyList<RivalRow> rows, bool inRace, bool blind = false)
        {
            const float Wide = 330f, High = 28f, Apart = 32f, Edge = 5f, Number = 20f, Names = 36f, Letters = 14.5f, Small = 10f, Space = 9f, End = 268f, Gap = 12f;
            Draw.At(x, y, config.HudScale);
            float middle = High / 2f;
            foreach (RivalRow row in rows)
            {
                bool racing = row.Place > 0, solid = racing || (config.SolidRivals && !inRace), ahead = row.Lead > -0.5f;
                int alpha = solid ? 255 : 150;
                Color Of(Color color) => Color.FromArgb(alpha, color);
                Color side = row.Done ? Money : ahead ? Safe : Pink;
                string lead = row.Done ? "GOAL" : blind ? NoLead : I($"{(ahead ? "+" : "-")}{Math.Abs(row.Lead):0} m"), name = (row.Name.Length > 0 ? row.Name : "Rival").ToUpperInvariant();
                Draw.Strip(0f, middle, Wide, High, Color.FromArgb(solid ? 185 : 110, Dark));
                Draw.Fill(0f, middle - High / 2f, Edge, High, Of(side));
                if (racing)
                {
                    Draw.Text(I($"{row.Place}"), Number, middle, Letters, Plain, Align.Center);
                }
                float at = racing ? Names : Edge + Space, room = End - Draw.WidthOf(lead, Letters) - Gap;
                Draw.Text(name, at, middle, Letters, Of(Plain));
                at += Draw.WidthOf(name, Letters) + Space;
                Draw.Text(Draw.Fit(row.Car.ToUpperInvariant(), Small, room - at), at, middle + 1.5f, Small, Color.FromArgb(alpha * 3 / 4, Soft));
                Draw.Text(lead, End, middle, Letters, Of(blind && !row.Done ? Soft : side), Align.Right);
                middle += Apart;
            }
        }

        /// <summary>A rival's name, centered over a place 0 to 1 across and down the screen; size is NameTag's, and shown is 0 to 1.</summary>
        public static void DrawName(HeatConfig config, string name, float x, float y, float size, float shown)
        {
            // Makes NameTag's sizes those of names on arrows.
            const float Capitals = 34f, Over = 8f;
            float high = Capitals * size;
            Draw.At(x, y, config.HudScale);
            Draw.Text(name.ToUpperInvariant(), 0f, -Over - high / 2f, high, Color.FromArgb((int)(255f * shown), Plain), Align.Center);
        }

        /// <summary>A rival's gauge under its name, as long as its composure: blue, yellow, then red, and flashing while it's rattled. Takes the same as DrawName.</summary>
        public static void DrawPressure(HeatConfig config, PressureGauge gauge, int now, float x, float y, float size, float shown)
        {
            // Colors change at these levels, over a short part of the gauge.
            const float ToYellow = 0.35f, ToRed = 0.7f, Change = 0.08f, Wide = 130f, High = 12f, Dim = 0.3f;
            const int FlashMs = 250;
            float Past(float level) => Math.Max(0f, Math.Min(1f, (gauge.Level - level) / Change));
            float wide = Wide * size * gauge.Composure;
            Color color = Mix(Mix(Calm, Warning, Past(ToYellow)), Bad, Past(ToRed));
            Draw.At(x, y, config.HudScale);
            Draw.Opacity = shown * (gauge.IsRattled && now / FlashMs % 2 == 1 ? Dim : 1f);
            Draw.SmallBar(-wide / 2f, 0f, wide, High * size, gauge.Level, color);
            Draw.Opacity = 1f;
        }

        static Color Mix(Color from, Color to, float share)
        {
            int Of(int a, int b) => (int)(a + (b - a) * share);
            return Color.FromArgb(Of(from.R, to.R), Of(from.G, to.G), Of(from.B, to.B));
        }

        /// <summary>Rivals out of view, along the bottom of the screen: colors as in the list, and the closest on top. Names stay off the map and the line of a chase.</summary>
        public static void DrawArrows(HeatConfig config, IEnumerable<EdgeArrow> arrows, bool chase)
        {
            // Sizes are of the largest arrow; Share, Tip, and Top are of the texture.
            const float Wide = 72f, Share = 0.84f, Tip = 0.24f, Top = 0.22f, Under = 7f, Letters = 17f, Least = 11f, Over = 6f, Apart = 8f, LineWide = 600f, LineHigh = 38f, MapWide = 280f;
            float size = config.RivalArrows, half = Draw.ScreenWidth / 2f / config.HudScale, reach = Math.Max(0f, half - Wide * size / 2f - Apart);
            float XOf(float share) => (share - 0.5f) * 2f * half;
            float YOf(float share) => (share - 1f) * HudDraw.ScreenHeight / config.HudScale;
            var taken = new List<(float Middle, float Wide, float Bottom)>();
            if (chase)
            {
                taken.Add((XOf(config.ChaseX), LineWide, YOf(config.ChaseY) + LineHigh / 2f));
            }
            if (config.ShowMap && Draw.HasMap)
            {
                taken.Add((XOf(MapHud.MiddleX(config)), MapWide, YOf(config.MapY) + MapHud.BottomAt(config)));
            }
            List<EdgeArrow> shown = arrows.Where(a => a.Shown > 0f).OrderBy(a => a.Size).ToList();
            Draw.At(0.5f, 1f, config.HudScale);
            foreach (EdgeArrow arrow in shown)
            {
                float side = Wide / Share * arrow.Size * size;
                Draw.Opacity = arrow.Shown;
                Draw.Texture("chevron", arrow.Across * reach, -Under - Tip * side, side, side, arrow.Leading ? Safe : Pink);
            }
            var names = new List<(float X, float Wide)>();
            // Closer rivals keep their names.
            foreach (EdgeArrow arrow in Enumerable.Reverse(shown))
            {
                string text = (arrow.Name.Length > 0 ? arrow.Name : "Rival").ToUpperInvariant();
                float high = Math.Max(Least, Letters * arrow.Size * size), wide = Draw.WidthOf(text, high), most = Math.Max(0f, half - wide / 2f - Apart);
                float x = Math.Max(-most, Math.Min(most, arrow.Across * reach)), y = -Under - (Tip + Top) * Wide / Share * arrow.Size * size - Over - high / 2f;
                if (taken.All(t => y - high / 2f > t.Bottom || Math.Abs(x - t.Middle) > (t.Wide + wide) / 2f) && names.All(n => Math.Abs(n.X - x) > (n.Wide + wide) / 2f + Apart))
                {
                    names.Add((x, wide));
                    Draw.Opacity = arrow.Shown;
                    Draw.Text(text, x, y, high, Plain, Align.Center);
                }
            }
            Draw.Opacity = 1f;
        }

        /// <summary>
        /// The run car's health, with the repairs left where they're counted; and the player's, on foot. sway is the map's, for over
        /// it. hurt is HurtWatch's, for a car's health that isn't always there: repairs then have its place, and it's over them.
        /// car is null for the player's alone.
        /// </summary>
        public static void DrawCar(HeatConfig config, RunRules rules, float? car, float life, bool overMap = false, PointF sway = default, float hurt = 0f)
        {
            const float Inside = 32f, Wide = 218f, High = 13f, Row = 24f;
            if (overMap)
            {
                Draw.At(MapHud.MiddleX(config), config.MapY, config.HudScale, sway.X - (Inside + Wide) / 2f, sway.Y + MapHud.HealthAt(config));
            }
            else
            {
                Draw.At(config.CarX, config.CarY, config.HudScale);
            }
            bool always = config.CarHealth == CarHealthShown.Always;
            float shown = car == null ? 0f : always ? 1f : config.CarHealth == CarHealthShown.Hurt ? hurt : 0f, y = 0f;
            void Health()
            {
                const float Icon = 30f;
                if (shown <= 0f)
                {
                    return;
                }
                Color color = car < LowHealth ? Bad : Plain;
                float before = Draw.Opacity;
                Draw.Opacity *= shown;
                Draw.Icon("wrench", Icon / 2f - 3f, y, Icon, color);
                Draw.Bar(Inside, y, Wide, High, car.Value, color);
                Draw.Opacity = before;
                y -= Row;
            }
            void Repairs()
            {
                const float Icon = 23f, Space = 4.5f, Indent = 2.5f, PlainIndent = 6f, Letters = 13f;
                if (!rules.CountsRepairs)
                {
                    return;
                }
                Color color = rules.RepairsLeft > 0 ? Plain : Unlit;
                string text = Draw.Textured ? I($"x {rules.RepairsLeft}") : I($"{rules.RepairsLeft} REPAIRS");
                float icon = Draw.Textured ? Icon + Space : 0f;
                float x = always ? Inside + (Draw.Textured ? Indent : PlainIndent) : overMap ? (Inside + Wide - icon - Draw.WidthOf(text, Letters)) / 2f : 0f;
                Draw.Icon("wrench", x + Icon / 2f, y, Icon, color);
                Draw.Text(text, x + icon, y, Letters, color);
                y -= Row;
            }
            if (always)
            {
                Health();
                Repairs();
            }
            else
            {
                Repairs();
                Health();
            }
            if (life < 1f)
            {
                Draw.Text("YOU", Inside + 6f, y, 13f, Plain);
                Draw.Bar(Inside + 50f, y, Wide - 50f, High, life, life < LowHealth ? Bad : Plain);
            }
        }

        /// <summary>The chase, an escape, a search, or being busted; and the helicopter's time left.</summary>
        public static void DrawPursuit(HeatConfig config, PursuitState pursuit, int cops, HeliShift heli, float bust)
        {
            const float Wide = 760f, High = 38f, Letters = 17.5f, Bar = 500f;
            Draw.At(config.ChaseX, config.ChaseY, config.HudScale);
            if (bust > 0f || pursuit.State == Pursuit.Escaping)
            {
                bool caught = bust > 0f;
                Draw.Band(0f, 0f, Wide, High, Color.FromArgb(205, caught ? BadBand : SafeBand));
                Draw.Text(caught ? "BUSTED" : "ESCAPING", 0f, 3f, Letters, Plain, Align.Center);
                Draw.Bar(-Bar / 2f, -21f, Bar, 11f, caught ? bust : pursuit.Escape, caught ? Bad : Safe, true);
                return;
            }
            if (pursuit.State == Pursuit.Patrol)
            {
                return;
            }
            if (pursuit.State == Pursuit.Searching)
            {
                const float Small = 11f;
                Draw.Band(0f, 0f, 300f, 22f, Color.FromArgb(90, Dark));
                Draw.Text("POLICE SEARCHING", 0f, 0f, Small, Color.FromArgb(150, Soft), Align.Center);
                return;
            }
            const float Space = 10f, Icon = 34f, IconSpace = 26f;
            (string Text, float Size)[] words = { ("CHASED BY", 15.7f), (I($"{cops}"), 23.5f), ("POLICE", 15.7f) };
            string time = !heli.On ? "" : Draw.Textured ? I($"{heli.Left:0} s") : I($"HELICOPTER {heli.Left:0} s");
            float wide = words.Sum(w => Draw.WidthOf(w.Text, w.Size)) + Space * (words.Length - 1), icon = Draw.Textured ? Icon + Space : 0f, more = heli.On ? IconSpace + icon + Draw.WidthOf(time, 15.7f) : 0f;
            float x = -(wide + more) / 2f;
            Draw.Band(0f, 0f, Math.Max(Wide, wide + more + 300f), High, Color.FromArgb(205, HotBand));
            foreach ((string text, float size) in words)
            {
                Draw.Text(text, x, 0f, size, Plain);
                x += Draw.WidthOf(text, size) + Space;
            }
            if (heli.On)
            {
                x += IconSpace - Space;
                Draw.Icon("helicopter", x + Icon / 2f, 0f, Icon, Plain);
                Draw.Text(time, x + icon, 0f, 15.7f, Plain);
            }
        }

        /// <summary>Messages over the chase, the latest lowest.</summary>
        public static void DrawMessages(HeatConfig config, MessageBar bar, int now)
        {
            const float Lowest = -74f, Apart = 42f, High = 35f, Letters = 16.5f, Icon = 46f, Between = 10f, Middle = 22f, Least = 460f, Slide = 11f, Small = 12.5f, Apiece = 9f;
            List<(Message Message, float Shown)> rows = bar.Rows(now).ToList();
            Draw.At(config.ChaseX, config.ChaseY, config.HudScale);
            float y = Lowest - Apart * (rows.Count - 1);
            foreach ((Message message, float shown) in rows)
            {
                Color Faded(Color color) => Color.FromArgb((int)(color.A * shown), color);
                (string icon, Color band) = LookOf(message.Kind);
                // Units stay small letters, as elsewhere.
                string text = message.Text.ToUpperInvariant().Replace("KM/H", "km/h"), value = message.Value, extra = message.Extra;
                float left = Icon + Between + Draw.WidthOf(text, Letters), end = left + (value.Length > 0 ? Middle + Draw.WidthOf(value, Letters) : 0f), wide = end + (extra.Length > 0 ? Apiece + Draw.WidthOf(extra, Small) : 0f), x = -wide / 2f, middle = y + Slide * (1f - shown);
                Draw.Band(0f, middle, Math.Max(Least, wide + 210f), High, Faded(Color.FromArgb(215, band)));
                Draw.Texture("diamond", x + Icon / 2f, middle, Icon, Icon, Faded(Plain));
                Draw.Icon(icon, x + Icon / 2f, middle, 21f, Faded(Dark));
                Draw.Text(text, x + Icon + Between, middle, Letters, Faded(Plain));
                if (value.Length > 0)
                {
                    Draw.Text(value, x + left + Middle, middle, Letters, Faded(Money));
                }
                if (extra.Length > 0)
                {
                    Draw.Text(extra, x + end + Apiece, middle, Small, Faded(Soft));
                }
                y += Apart;
            }
        }

        static (string Icon, Color Band) LookOf(MessageKind kind)
        {
            switch (kind)
            {
                case MessageKind.Points: return ("points", PlainBand);
                case MessageKind.Heat: return ("flame", HotBand);
                case MessageKind.Money: return ("money", MoneyBand);
                case MessageKind.Police: return ("police", PlainBand);
                case MessageKind.Bad: return ("bad", BadBand);
                default: return ("info", PlainBand);
            }
        }

        /// <summary>A strip at the top with directions, the nearest gas stations and garages, and a race's goal, and the player's own waypoint, from the camera's view.</summary>
        public static void DrawCompass(HeatConfig config, StationList stations, int now, Vector3 player, float heading, Vector3? goal, Vector3? waypoint = null, Vector3? car = null)
        {
            const float Half = 215f, Icon = 27f, Below = 22f, Letters = 10.9f, LeastGap = 54f;
            const int Shown = 3;
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            Draw.Band(0f, 8f, Half * 2.5f, 48f, Color.FromArgb(185, Dark));
            foreach ((string name, float way) in new[] { ("N", 0f), ("W", 90f), ("S", 180f), ("E", 270f) })
            {
                float bearing = (float)Math.IEEERemainder(heading - way, 360.0);
                if (Math.Abs(bearing) < Compass.HalfField)
                {
                    Draw.Text(name, Compass.Across(bearing) * Half, 0f, 11.3f, Soft, Align.Center);
                }
            }
            Draw.Fill(-1f, -16f, 2f, 30f, Plain);
            var texts = new List<float>();
            void Mark(Vector3 place, string icon, Color color)
            {
                float across = Compass.Across(Compass.Bearing(player, heading, place)) * Half;
                if (icon == null)
                {
                    DrawWaypoint(across, 0f, Icon);
                }
                else if (Draw.Textured)
                {
                    Draw.Icon(icon, across, 0f, Icon, color);
                }
                else
                {
                    Draw.Fill(across - 4f, -8f, 8f, 16f, color);
                }
                // The nearest of marks close to each other has the text.
                if (!texts.Exists(t => Math.Abs(t - across) < LeastGap))
                {
                    texts.Add(across);
                    Draw.Text(Compass.Distance(Vector3.Distance2D(player, place)), across, Below, Letters, color, Align.Center);
                }
            }
            if (car.HasValue)
            {
                Mark(car.Value, "car", Safe);
            }
            if (waypoint.HasValue)
            {
                Mark(waypoint.Value, null, Own);
            }
            if (goal.HasValue)
            {
                Mark(goal.Value, "goal", Plain);
            }
            foreach (int station in stations.Nearby(player, Shown))
            {
                bool ready = stations.IsReady(station, now, config.StationCooldown);
                Mark(stations.Middle(station), stations.IsGarage(station) ? "wrench" : "pump", ready ? Money : Color.FromArgb(110, Money));
            }
        }

        /// <summary>Over the run car while the player is out of it, with the distance to it, m; x and y are 0 to 1 across and down the screen.</summary>
        public static void DrawRunCar(HeatConfig config, float x, float y, float distance)
        {
            const float Diamond = 46f, Icon = 24f, Above = 50f, TextAbove = 14f, Letters = 13f;
            Draw.At(x, y, config.HudScale);
            Draw.Texture("diamond", 0f, -Above, Diamond, Diamond, Safe);
            Draw.Icon("car", 0f, -Above, Icon, Dark);
            Draw.Text(Draw.Textured ? Compass.Distance(distance) : "RUN CAR " + Compass.Distance(distance), 0f, -TextAbove, Letters, Safe, Align.Center);
        }

        /// <summary>A purple diamond with a white middle.</summary>
        public static void DrawWaypoint(float x, float y, float size)
        {
            const float Inner = 0.4f, Plainer = 0.6f;
            if (!Draw.Textured)
            {
                Draw.Fill(x - size * Plainer / 2f, y - size * Plainer / 2f, size * Plainer, size * Plainer, Own);
                return;
            }
            Draw.Texture("diamond", x, y, size, size, Own);
            Draw.Texture("diamond", x, y, size * Inner, size * Inner, Plain);
        }

        /// <summary>Place and distance to the goal, under Heat and points; in red with the time until the race ends for the player, s, null for none.</summary>
        public static void DrawRace(HeatConfig config, int place, int field, float left, float? forfeitIn = null, float? lastIn = null, float? behindIn = null)
        {
            const float Letters = 17.4f, Least = 420f, Around = 190f;
            string ends = forfeitIn.HasValue ? I($"   WRONG WAY, ENDS IN {Math.Ceiling(forfeitIn.Value):0} s") : behindIn.HasValue ? I($"   TOO FAR BEHIND, ENDS IN {Math.Ceiling(behindIn.Value):0} s") : lastIn.HasValue ? I($"   ENDS IN {Math.Ceiling(lastIn.Value):0} s") : "";
            string text = I($"{Race.Ordinal(place).ToUpperInvariant()} / {field}   {Compass.Distance(left)}{ends}");
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            Draw.Band(0f, RaceRow, Math.Max(Least, Draw.WidthOf(text, Letters) + Around), 34f, Color.FromArgb(190, ends.Length > 0 ? BadBand : PlainBand));
            Draw.Text(text, 0f, RaceRow, Letters, Plain, Align.Center);
        }

        /// <summary>
        /// A duel: the lead, over a bar that's full to the right as the player wins, and to the left as the rival does, and
        /// the time left; in red with the time until it's forfeited, s, null for none. With blind, the lead is hidden.
        /// </summary>
        public static void DrawDuel(HeatConfig config, Duel duel, float? forfeitIn = null, bool blind = false)
        {
            const float Letters = 17.4f, Wide = 240f, High = 11f, Side = 16f, Band = 560f;
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            if (forfeitIn.HasValue)
            {
                Draw.Band(0f, RaceRow, Band, 34f, Color.FromArgb(190, BadBand));
                Draw.Text(I($"WRONG WAY, ENDS IN {Math.Ceiling(forfeitIn.Value):0} s"), 0f, RaceRow, Letters, Plain, Align.Center);
                return;
            }
            bool ahead = duel.Lead > -0.5f;
            Color side = ahead ? Safe : Pink;
            int left = (int)Math.Ceiling(duel.TimeLeft);
            Draw.Band(0f, RaceRow, Band, 34f, Shade);
            Draw.Text(blind ? NoLead : I($"{(ahead ? "+" : "-")}{Math.Abs(duel.Lead):0} m"), -Wide / 2f - Side, RaceRow, Letters, blind ? Soft : side, Align.Right);
            Draw.SideBar(-Wide / 2f, RaceRow, Wide, High, duel.Lead / duel.Win, side);
            Draw.Text(I($"{left / 60}:{left % 60:00}"), Wide / 2f + Side, RaceRow, Letters, Plain);
        }

        /// <summary>
        /// A road sign with an arrow and the distance: green for the road to take at a fork, and yellow with gap, text, for the gap
        /// in a roadblock.
        /// </summary>
        public static void DrawWay(HeatConfig config, Fork fork, string gap, bool racing, bool alone = false)
        {
            const float Size = 104f, Plainer = 73f, Below = 63f, Letters = 14.8f;
            float y = ArrowAt(racing, alone);
            Color back = gap != null ? Warning : Guide, face = gap != null ? Dark : Plain;
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            if (Draw.Textured)
            {
                Draw.Texture("sign", 0f, y, Size, Size, back);
                Draw.Texture(fork.Side < 0 ? "sign_left" : fork.Side > 0 ? "sign_right" : "sign_up", 0f, y, Size, Size, face);
            }
            else
            {
                DrawPlainArrow(y, Plainer, fork.Side, back);
            }
            string way = gap != null ? gap + (fork.Side < 0 ? "LEFT" : fork.Side > 0 ? "RIGHT" : "IN THE MIDDLE") : fork.Side < 0 ? "KEEP LEFT" : fork.Side > 0 ? "KEEP RIGHT" : "STRAIGHT ON";
            string text = way + "   " + Compass.Distance(fork.Distance);
            Draw.Band(0f, y + Below, Draw.WidthOf(text, Letters) + 170f, 30f, Shade);
            Draw.Text(text, 0f, y + Below, Letters, Plain, Align.Center);
        }

        /// <summary>
        /// At a fork of a duel or free race, a sign for each road, pink for left and blue for right, with the one on the player's
        /// side lit while they choose; then only the one that's picked.
        /// </summary>
        public static void DrawFork(HeatConfig config, ForkSign sign)
        {
            const float Row = 180f, Wide = 300f, Apart = 14f, Below = 46f, Letters = 14.8f;
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            foreach (int side in new[] { -1, 1 }.Where(s => !sign.Picked || s == sign.Side))
            {
                float left = sign.Picked ? -Wide / 2f : side < 0 ? -Apart / 2f - Wide : Apart / 2f;
                DrawRoad(left, Row, Wide, side, side < 0 ? sign.Left : sign.Right, side == sign.Side);
            }
            string way = !sign.Picked ? sign.Chooser.Length > 0 ? sign.Chooser.ToUpperInvariant() + " CHOOSES" : "CHOOSE ROUTE" : sign.Side < 0 ? "KEEP LEFT" : "KEEP RIGHT";
            string text = way + "   " + Compass.Distance(sign.Distance);
            Draw.Band(0f, Row + Below, Draw.WidthOf(text, Letters) + 170f, 30f, Shade);
            Draw.Text(text, 0f, Row + Below, Letters, Plain, Align.Center);
        }

        /// <summary>One of a fork's signs, from its left end, middle down; side is -1 for left and 1 for right.</summary>
        static void DrawRoad(float x, float y, float wide, int side, string name, bool lit)
        {
            const float High = 46f, Edge = 2f, Arrow = 36f, Inside = 32f, Most = 16.5f, Least = 11f, Room = 14f;
            Color color = side < 0 ? Hot : Blue;
            float top = y - High / 2f;
            if (lit)
            {
                foreach ((float around, int alpha) in new[] { (12f, 26), (8f, 40), (4f, 62) })
                {
                    Draw.Block(x - around, top - around, wide + 2f * around, High + 2f * around, Color.FromArgb(alpha, color));
                }
            }
            Draw.Block(x, top, wide, High, Color.FromArgb(lit ? 235 : 105, color));
            Color edge = Color.FromArgb(lit ? 245 : 110, Plain), letters = Color.FromArgb(lit ? 255 : 170, Plain);
            Draw.Block(x, top, wide, Edge, edge);
            Draw.Block(x, top + High - Edge, wide, Edge, edge);
            Draw.Block(x, top + Edge, Edge, High - 2f * Edge, edge);
            Draw.Block(x + wide - Edge, top + Edge, Edge, High - 2f * Edge, edge);
            Draw.Texture(side < 0 ? "turn_keep_left" : "turn_keep_right", side < 0 ? x + Inside : x + wide - Inside, y, Arrow, Arrow, letters);
            // Long names are smaller.
            float free = wide - Inside - Arrow / 2f - 2f * Room, height = Most;
            name = name.ToUpperInvariant();
            while (height > Least && Draw.WidthOf(name, height) > free)
            {
                height -= 0.5f;
            }
            float shift = (Inside + Arrow / 2f) / 2f;
            Draw.Text(Draw.Fit(name, height, free), x + wide / 2f - side * shift, y, height, letters, Align.Center);
        }

        /// <summary>The GPS's next turn, as a fork's sign or an arrow. alone is with no Heat, points, or race under the compass.</summary>
        public static void DrawNext(HeatConfig config, GpsRow turn, bool racing, bool alone = false)
        {
            if (turn.Kind <= TurnKind.KeepRight && !config.ForkGpsArrows)
            {
                DrawWay(config, new Fork { Distance = turn.Distance, Side = turn.Kind == TurnKind.KeepLeft ? -1 : turn.Kind == TurnKind.KeepRight ? 1 : 0 }, null, racing, alone);
                return;
            }
            DrawTurn(config, turn, racing, alone);
        }

        static float ArrowAt(bool racing, bool alone) => alone ? ArrowAloneRow : racing ? ArrowRaceRow : ArrowRow;

        /// <summary>An arrow and the distance to a turn, in the place of a fork's sign.</summary>
        public static void DrawTurn(HeatConfig config, GpsRow turn, bool racing, bool alone = false)
        {
            const float Size = 88f, Plainer = 73f, Below = 63f, Letters = 14.8f;
            float y = ArrowAt(racing, alone);
            Draw.At(config.CompassX, config.CompassY, config.HudScale);
            if (Draw.Textured)
            {
                Draw.Texture(ArrowOf(turn.Kind), 0f, y, Size, Size, Plain);
            }
            else
            {
                DrawPlainArrow(y, Plainer, SideOf(turn.Kind), Guide);
            }
            string text = WordsOf(turn.Kind) + "   " + Until(turn.Distance);
            Draw.Band(0f, y + Below, Draw.WidthOf(text, Letters) + 170f, 30f, Shade);
            Draw.Text(text, 0f, y + Below, Letters, Plain, Align.Center);
        }

        /// <summary>
        /// The GPS's list, from its right end: the next turn, large, with the road to take, the ones after it, and the destination.
        /// The first distance is from the player, and each of the others from the place in the row before. Off all roads, only the
        /// way to the nearest one, seen from the camera's heading, view. down moves it, as a share of the screen's height.
        /// </summary>
        public static void DrawGps(HeatConfig config, GpsView gps, Vector3 player = default, float view = 0f, float down = 0f)
        {
            const float Wide = 376f, High = 68f, RowHigh = 26f, Apart = 29f, Edge = 5f, Inside = -306f, Icons = 28f, Distances = 70f, Streets = 136f, End = -14f,
                Arrow = 62f, SmallArrow = 25f, GoalIcon = 21f, Large = 21f, Name = 12.5f, Small = 12.5f, SmallName = 10.5f, Gap = 4f;
            if (gps.Aim == GpsAim.None || (gps.Aim == GpsAim.Forks && gps.Turns.Count == 0))
            {
                return;
            }
            Draw.At(config.GpsX, config.GpsY + down, config.HudScale);
            Color accent = gps.Aim == GpsAim.Waypoint ? Own : gps.Aim == GpsAim.Goal || gps.Aim == GpsAim.Race || gps.Aim == GpsAim.Forks ? Warning : Money;
            string icon = gps.Aim == GpsAim.Goal || gps.Aim == GpsAim.Race ? "goal" : gps.Aim == GpsAim.Waypoint ? null : "pump", goal = GpsChoice.NameOf(gps.Aim);
            void Destination(float at, float size)
            {
                if (icon == null)
                {
                    DrawWaypoint(Inside + Icons, at, size);
                }
                else
                {
                    Draw.Icon(icon, Inside + Icons, at, size, accent);
                }
            }
            void TurnArrow(TurnKind kind, float at, float size, Color color)
            {
                if (Draw.Textured)
                {
                    Draw.Texture(ArrowOf(kind), Inside + Icons, at, size, size, color);
                }
            }
            // With no textures, the arrow's meaning is in words.
            string Of(GpsRow turn) => Draw.Textured ? turn.Street : turn.Street.Length > 0 ? WordsOf(turn.Kind) + ", " + turn.Street : WordsOf(turn.Kind);
            void Street(string text, float left, float at, float height, Color color) => Draw.Text(Draw.Fit(text.ToUpperInvariant(), height, End - Inside - left), Inside + left, at, height, color);

            float y = High / 2f;
            Draw.Strip(0f, y, Wide, High, Color.FromArgb(204, Dark), true);
            Draw.Fill(-Edge, y - High / 2f, Edge, High, accent);
            if (gps.Join is Vector3 join)
            {
                Draw.Texture(ArrowOf(TurnKind.Straight), Inside + Icons, y, Arrow, Arrow, Plain, Compass.Bearing(player, view, join));
                Draw.Text(Compass.Distance(Vector3.Distance2D(player, join)), Inside + Distances, y - 13f, Large, Plain);
                Street("Proceed to route", Distances, y + 16f, Name, accent);
                return;
            }
            if (gps.Lost)
            {
                Destination(y, Arrow * 0.6f);
                Draw.Text("REROUTING", Inside + Distances, y, Large * 0.8f, Plain);
                return;
            }
            if (gps.Turns.Count == 0)
            {
                Destination(y, Arrow * 0.7f);
                Draw.Text(Until(gps.Left), Inside + Distances, y - 13f, Large, Plain);
                Street(goal, Distances, y + 16f, Name, accent);
                return;
            }
            TurnArrow(gps.Turns[0].Kind, y, Arrow, Plain);
            Draw.Text(Until(gps.Turns[0].Distance), Inside + Distances, y - 13f, Large, Plain);
            Street(Of(gps.Turns[0]), Distances, y + 16f, Name, Soft);
            y += High / 2f + Gap + RowHigh / 2f;
            float before = gps.Turns[0].Left;
            foreach (GpsRow turn in gps.Turns.Skip(1))
            {
                Draw.Strip(0f, y, Wide, RowHigh, Color.FromArgb(140, Dark), true);
                TurnArrow(turn.Kind, y, SmallArrow, Color.FromArgb(215, Plain));
                Draw.Text(Compass.Distance(before - turn.Left), Inside + Distances, y, Small, Plain);
                before = turn.Left;
                Street(Of(turn), Streets, y, SmallName, Soft);
                y += Apart;
            }
            if (gps.Aim == GpsAim.Forks)
            {
                return;
            }
            Draw.Strip(0f, y, Wide, RowHigh, Color.FromArgb(190, Dark), true);
            Destination(y, GoalIcon);
            Draw.Text(Compass.Distance(before), Inside + Distances, y, Small, accent);
            Street(goal, Streets, y, SmallName, accent);
        }

        static string Until(float distance)
        {
            const float Here = 15f;
            return distance < Here ? "NOW" : Compass.Distance(distance);
        }

        static string ArrowOf(TurnKind kind)
        {
            switch (kind)
            {
                case TurnKind.KeepLeft:
                    return "turn_keep_left";
                case TurnKind.KeepRight:
                    return "turn_keep_right";
                case TurnKind.Left:
                    return "turn_left";
                case TurnKind.Right:
                    return "turn_right";
                case TurnKind.SharpLeft:
                    return "turn_sharp_left";
                case TurnKind.SharpRight:
                    return "turn_sharp_right";
                case TurnKind.UTurn:
                    return "turn_around";
                default:
                    return "turn_straight";
            }
        }

        /// <summary>-1 for left, 1 for right, and 0 for neither.</summary>
        static int SideOf(TurnKind kind)
        {
            switch (kind)
            {
                case TurnKind.KeepLeft:
                case TurnKind.Left:
                case TurnKind.SharpLeft:
                    return -1;
                case TurnKind.KeepRight:
                case TurnKind.Right:
                case TurnKind.SharpRight:
                    return 1;
                default:
                    return 0;
            }
        }

        static string WordsOf(TurnKind kind)
        {
            switch (kind)
            {
                case TurnKind.KeepLeft:
                    return "KEEP LEFT";
                case TurnKind.KeepRight:
                    return "KEEP RIGHT";
                case TurnKind.Left:
                    return "TURN LEFT";
                case TurnKind.Right:
                    return "TURN RIGHT";
                case TurnKind.SharpLeft:
                    return "SHARP LEFT";
                case TurnKind.SharpRight:
                    return "SHARP RIGHT";
                case TurnKind.UTurn:
                    return "TURN AROUND";
                default:
                    return "STRAIGHT ON";
            }
        }

        /// <summary>With no heatrun.ytd installed.</summary>
        static void DrawPlainArrow(float y, float size, int side, Color fill)
        {
            const float Outline = 0.055f;
            foreach ((float edge, Color color) in new[] { (Outline, Dark), (0f, fill) })
            {
                float row = ArrowShape.RowHeight(edge) * size;
                foreach ((float left, float top, float width) in ArrowShape.Of(side, edge))
                {
                    Draw.Fill(left * size, y + top * size, width * size, row, color);
                }
            }
        }

        /// <summary>Police marks over the police cars in view and close, with their health; empty when they're disabled.</summary>
        public static void DrawHealth(HeatConfig config, IEnumerable<Cop> police, int now, float dt, Vector3 player)
        {
            const float SmallAt = 60f, Smallest = 0.4f;
            foreach (Cop cop in police)
            {
                float distance = cop.Car.Position.DistanceTo(player), health = (cop.Car.BodyHealth - config.WreckHealth) / (1000f - config.WreckHealth);
                cop.Tag.Draw(cop.Car, now, dt, distance <= config.CopHealth, Math.Max(Smallest, 1f - distance / SmallAt * (1f - Smallest)), (x, y, size, shown) =>
                {
                    Draw.Opacity = shown;
                    DrawMark(config, x, y, health, size);
                });
            }
            Draw.Opacity = 1f;
        }

        /// <summary>health is 0 to 1; x and y are 0 to 1 across and down the screen.</summary>
        public static void DrawMark(HeatConfig config, float x, float y, float health, float size)
        {
            const float Icon = 34f, Above = 25f, Wide = 60f, High = 7f, SomeHealth = 0.6f;
            Draw.At(x, y, config.HudScale * size);
            Draw.Icon("police", 0f, -Above, Icon, Badge);
            Draw.SmallBar(-Wide / 2f, 0f, Wide, High, health, health < LowHealth ? Bad : health < SomeHealth ? Hurt : Plain);
        }

        /// <summary>Debug: a line per police car, at the top right.</summary>
        public static void DrawPolice(IEnumerable<Cop> police, Vector3 player)
        {
            const float X = 0.68f, Size = 0.35f;
            float y = 0.12f;
            y += PlayerView.DrawText(I($"HUD: {Draw.Count} textures and rectangles"), X, y, Size, Plain, false);
            foreach (Cop cop in police)
            {
                if (cop.Exists)
                {
                    y += PlayerView.DrawText(I($"{cop.Id} {cop.Car.DisplayName} {(cop.Condition.Disabled ? "Disabled" : cop.Doing)} {cop.Body.Position.DistanceTo(player):0} m {cop.Car.Speed * 3.6f:0} km/h body {cop.Car.BodyHealth:0}{(cop.Sees ? " sees" : "")}"),
                        X, y, Size, cop.Sees ? Hot : Plain, false);
                }
            }
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
