using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>A letter or whole word of a text: its place from the text's start, by the height of capitals, and its cell in HudFont.</summary>
    struct HudPiece
    {
        public float X, Width;
        public float[] Cell;
    }

    /// <summary>Texts in the font of heatrun.ytd, whole words where it has them. No game calls.</summary>
    static class HudText
    {
        const int MostKept = 300, Advance = 4;

        sealed class Placed
        {
            public List<HudPiece> Pieces;
            public float Width;
        }

        static readonly Dictionary<string, Placed> kept = new Dictionary<string, Placed>();

        /// <summary>Null for a text with letters that the font lacks.</summary>
        public static List<HudPiece> Pieces(string text) => Place(text).Pieces;

        /// <summary>By the height of capitals.</summary>
        public static float WidthOf(string text) => Place(text).Width;

        static Placed Place(string text)
        {
            if (kept.TryGetValue(text, out Placed placed))
            {
                return placed;
            }
            if (kept.Count >= MostKept)
            {
                kept.Clear();
            }
            placed = new Placed { Pieces = new List<HudPiece>() };
            foreach (string word in text.Split(' '))
            {
                IEnumerable<string> parts = HudFont.Pieces.ContainsKey(word) ? new[] { word } : word.Select(c => c.ToString());
                foreach (string part in parts)
                {
                    if (!HudFont.Pieces.TryGetValue(part, out float[] cell))
                    {
                        return kept[text] = new Placed();
                    }
                    placed.Pieces.Add(new HudPiece { X = placed.Width - HudFont.Room, Width = cell[Advance] + 2f * HudFont.Room, Cell = cell });
                    placed.Width += cell[Advance];
                }
                placed.Width += HudFont.Space;
            }
            placed.Width = Math.Max(0f, placed.Width - HudFont.Space);
            return kept[text] = placed;
        }
    }
}
