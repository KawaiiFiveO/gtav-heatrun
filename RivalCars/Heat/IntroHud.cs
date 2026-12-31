using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>
    /// The start animation of a duel on the screen: place, direction, weather, and time at the top; the rival's nameplate at the
    /// lower right or top left; fades; and the countdown. Sizes are in pixels of a screen 1080 high.
    /// </summary>
    static class IntroHud
    {
        /// <summary>The plate's panel, and its texture with the room around it, as in build_hud_textures.py; and where the panel starts.</summary>
        const float Wide = 600f, High = 92f, Step = 34f, RoomLeft = 24f, RoomRight = 32f, RoomOver = 3f, Left = 142f;
        /// <summary>The band with the name.</summary>
        const float Band = 62f;
        /// <summary>Times from the nameplate's start, s: V and S meet, the panel is there, and its flash is over; from the title's, it's there; and of the fade at the end.</summary>
        const float Meet = 0.28f, PlateFrom = 0.3f, PlateIn = 0.6f, FlashOut = 1.05f, TitleIn = 0.5f, Out = 0.4f;
        static readonly Color Plain = Color.White, Soft = Color.FromArgb(205, 210, 222), Dark = Color.FromArgb(12, 12, 20), Hot = Color.FromArgb(255, 30, 112),
            HotBand = Color.FromArgb(190, 8, 78), Pink = Color.FromArgb(255, 110, 160), Safe = Color.FromArgb(60, 235, 205), Shift = Color.FromArgb(255, 200, 0);

        static HudDraw Draw => HeatHud.Draw;

        /// <summary>time is from the animation's start, s.</summary>
        public static void Show(HeatConfig config, IntroText text, IntroCamera film, float time)
        {
            Shade(film.ShadeAt(time));
            if (time >= film.TitleFrom && time < film.TitleUntil)
            {
                DrawTitle(config, text, Part(film.TitleUntil - time, 0f, Out) * Part(time - film.TitleFrom, 0f, TitleIn));
            }
            if (time >= film.CardFrom && time < film.CardUntil)
            {
                DrawPlate(config, text, time - film.CardFrom, Part(film.CardUntil - time, 0f, Out), film.CardAtTop);
            }
            Draw.Opacity = 1f;
        }

        /// <summary>A color over the whole screen, behind the text.</summary>
        static void Shade(Color color)
        {
            const float Over = 4f;
            if (color.A > 0)
            {
                Draw.At(0f, 0f, 1f);
                Draw.Block(-Over, -Over, Draw.ScreenWidth + 2f * Over, HudDraw.ScreenHeight + 2f * Over, color);
            }
        }

        static void DrawTitle(HeatConfig config, IntroText text, float shown)
        {
            const float Down = 58f, Place = 27f, Small = 14f, Gap = 17.5f, Mark = 13f;
            Draw.At(0.5f, 0f, config.HudScale, 0f, Down);
            Draw.Opacity = shown;
            Draw.Band(0f, 30f, 900f, 86f, Color.FromArgb(190, Dark));
            Draw.Text(text.Place.ToUpperInvariant(), 0f, 16f, Place, Plain, Align.Center);
            string[] rest = new[] { text.Direction, text.Weather, text.Time }.Where(w => w.Length > 0).Select(w => w.ToUpperInvariant()).ToArray();
            float x = -(rest.Sum(w => Draw.WidthOf(w, Small)) + 2f * Gap * (rest.Length - 1)) / 2f;
            for (int i = 0; i < rest.Length; i++)
            {
                if (i > 0)
                {
                    Draw.Texture("diamond", x + Gap, 52f, Mark, Mark, Hot);
                    x += 2f * Gap;
                }
                Draw.Text(rest[i], x, 52f, Small, Soft);
                x += Draw.WidthOf(rest[i], Small);
            }
        }

        static void DrawPlate(HeatConfig config, IntroText text, float time, float shown, bool atTop)
        {
            // Of the plate's corner, from the screen's; V and S by their middles; and how far off all start.
            const float Right = 828f, Up = 208f, TopLeft = 33f, TopDown = 68f, V = 55f, S = 99f, Letters = 87f, Apart = 420f, Far = 760f;
            float apart = Apart * (1f - Eased(Part(time, 0f, Meet)));
            void At(float off)
            {
                if (atTop)
                {
                    Draw.At(0f, 0f, config.HudScale, TopLeft - off, TopDown);
                }
                else
                {
                    Draw.At(1f, 1f, config.HudScale, off - Right, -Up);
                }
            }
            At(0f);
            Draw.Opacity = shown * Part(time, 0f, Meet / 2f);
            Draw.Texture("vs_v", V - apart, High / 2f, Letters, Letters, Plain);
            Draw.Texture("vs_s", S + apart, High / 2f, Letters, Letters, Plain);
            if (time < PlateFrom)
            {
                return;
            }
            At(Far * (1f - Eased(Part(time, PlateFrom, PlateIn))));
            Draw.Opacity = shown;
            Panel(0f, Band, Color.FromArgb(225, HotBand));
            Panel(Band, High + Step, Color.FromArgb(215, Dark));
            const float Name = 31f, Car = 16.5f, Line = 13f, Smaller = 9f, NameAt = 46f, LineAt = 36f, End = 26f, Base = 83.5f;
            Draw.Text(Draw.Fit((text.Name.Length > 0 ? text.Name : "Rival").ToUpperInvariant(), Name, Wide - 2f * NameAt), Left + NameAt, 32f, Name, Plain);
            Draw.Text(Draw.Fit(text.Car.ToUpperInvariant(), Car, 205f), Left + Wide - End, 96f, Car, Plain, Align.Right);
            float x = Left + LineAt;
            foreach ((string part, Color color, float high) in RecordOf(text, Line, Smaller))
            {
                Draw.Text(part, x, Base - high / 2f, high, color);
                x += Draw.WidthOf(part, high) + 5f;
            }
            Draw.Opacity = shown * (1f - Part(time, PlateIn, FlashOut));
            Panel(0f, High + Step, Plain);
        }

        /// <summary>"RIVAL  3 WINS - 4", with WINS smaller; "NEW RIVAL" for the first duel.</summary>
        static IEnumerable<(string Text, Color Color, float High)> RecordOf(IntroText text, float high, float small)
        {
            if (text.Won + text.Lost == 0)
            {
                yield return ("NEW RIVAL", Pink, high);
                yield break;
            }
            yield return ("RIVAL  ", Pink, high);
            yield return (I($"{text.Won}"), Safe, high);
            yield return (text.Won == 1 ? "WIN" : "WINS", Soft, small);
            yield return ("-", Soft, high);
            yield return (I($"{text.Lost}"), Pink, high);
        }

        /// <summary>The panel from top to bottom, from its own top.</summary>
        static void Panel(float top, float bottom, Color color)
        {
            const float All = High + Step + 2f * RoomOver;
            // The rest of the texture is clear.
            float from = top <= 0f ? -RoomOver : top, to = bottom >= High + Step ? High + Step + RoomOver : bottom;
            Draw.Cut("plate", Left + (Wide + RoomRight - RoomLeft) / 2f, (from + to) / 2f, Wide + RoomLeft + RoomRight, to - from, (from + RoomOver) / All, (to + RoomOver) / All, color);
        }

        /// <summary>left is until the start, s; below 0 after it, with "GO". shift is what the player should do with the gears; null for nothing.</summary>
        public static void DrawCount(HeatConfig config, float left, string shift)
        {
            const float Across = 0.5f, Down = 0.33f, Size = 170f, Pop = 0.14f, Larger = 0.7f, Fade = 0.3f, GoTime = 0.9f, Under = 112f, Letters = 21f;
            bool go = left <= 0f;
            int second = (int)Math.Ceiling(left);
            float age = go ? -left : second - left, last = go ? GoTime : 1f;
            if (age > last || second > 3)
            {
                return;
            }
            float size = Size * (1f + Larger * (1f - Part(age, 0f, Pop)));
            Draw.At(Across, Down, config.HudScale);
            Draw.Opacity = Part(age, 0f, Pop) * Part(last - age, 0f, Fade);
            if (Draw.Textured)
            {
                Draw.Texture(go ? "count_go" : I($"count_{second}"), 0f, 0f, go ? size * 2f : size, size, go ? Safe : Plain);
            }
            else
            {
                Draw.Text(go ? "GO" : I($"{second}"), 0f, 0f, size * 0.62f, go ? Safe : Plain, Align.Center);
            }
            Draw.Opacity = 1f;
            if (shift != null && !go)
            {
                string text = shift.ToUpperInvariant();
                Draw.Band(0f, Under, Draw.WidthOf(text, Letters) + 200f, 40f, Color.FromArgb(175, Dark));
                Draw.Text(text, 0f, Under, Letters, Shift, Align.Center);
            }
        }

        /// <summary>0 to 1 between two times.</summary>
        static float Part(float time, float from, float to) => Math.Max(0f, Math.Min(1f, (time - from) / (to - from)));

        /// <summary>Fast first, then slower.</summary>
        static float Eased(float part) => 1f - (1f - part) * (1f - part) * (1f - part);

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
