using System;
using System.Drawing;
using System.Globalization;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The run on the HUD: Heat level and meter, points, combo, and the run car's health.</summary>
    static class HeatHud
    {
        static readonly Color Plain = Color.White, Quiet = Color.FromArgb(190, 190, 190), Hot = Color.FromArgb(255, 120, 60), Good = Color.FromArgb(150, 205, 255);
        /// <summary>Shares of the screen's width and height at size 1.</summary>
        const float BarWidth = 0.16f, BarHeight = 0.012f, BarSpace = 0.024f;
        /// <summary>The car's health shows in red under this.</summary>
        const float LowHealth = 0.3f;

        public static void Draw(HeatConfig config, HeatMeter heat, RunScore score, float health, int now)
        {
            float x = config.HudX, y = config.HudY, size = config.HudSize;
            y += PlayerView.DrawText(I($"HEAT {heat.Level}"), x, y, size * 1.4f, heat.Level > 0 ? Hot : Plain, false);
            y = Bar(x, y, size, heat.Meter / 100f, Hot);
            y += PlayerView.DrawText(I($"At risk {score.AtRisk:N0}"), x, y, size, Plain, false);
            y += PlayerView.DrawText(I($"Banked {score.Banked:N0}   Best {score.Best:N0}"), x, y, size, Quiet, false);
            y += PlayerView.DrawText("Car", x, y, size, Quiet, false);
            y = Bar(x, y, size, health, health < LowHealth ? Color.Red : Good);
            if (score.Combo > 1 && score.InCombo(now))
            {
                PlayerView.DrawText(I($"Combo x{score.Combo}"), x, y, size, Hot, false);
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
