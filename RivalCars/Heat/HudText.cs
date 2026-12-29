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
        /// <summary>Drawn this much farther down than HudFont.Row, by the height of capitals, for letters with a tail; and the cell's bottom then.</summary>
        public float Tail, Bottom;
    }

    /// <summary>Texts in the font of heatrun.ytd, from the fewest pieces it has for them. No game calls.</summary>
    static class HudText
    {
        const int MostKept = 300, Top = 1, Under = 3, Advance = 4;
        /// <summary>Letters that reach under the cells of HudFont, which leave out rows where accents of others can be; and how far.</summary>
        const string Tailed = "gjpqy";
        const float TailRoom = 7f / 44f;

        sealed class Placed
        {
            public List<HudPiece> Pieces;
            public float Width;
        }

        static readonly Dictionary<string, Placed> kept = new Dictionary<string, Placed>();
        static readonly int Longest = HudFont.Pieces.Keys.Max(p => p.Length);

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
                List<string> parts = Split(word);
                if (parts == null)
                {
                    return kept[text] = new Placed();
                }
                foreach (string part in parts)
                {
                    float[] cell = HudFont.Pieces[part];
                    float tail = part.Any(c => Tailed.IndexOf(c) >= 0) ? TailRoom : 0f;
                    placed.Pieces.Add(new HudPiece { X = placed.Width - HudFont.Room, Width = cell[Advance] + 2f * HudFont.Room, Cell = cell, Tail = tail, Bottom = cell[Under] + (cell[Under] - cell[Top]) * tail / HudFont.Row });
                    placed.Width += cell[Advance];
                }
                placed.Width += HudFont.Space;
            }
            placed.Width = Math.Max(0f, placed.Width - HudFont.Space);
            return kept[text] = placed;
        }

        /// <summary>The fewest pieces that make a word; null where the font lacks a letter.</summary>
        static List<string> Split(string word)
        {
            // By letters done: how many pieces they take, and the length of the last one; 0 for no way.
            int[] count = new int[word.Length + 1], last = new int[word.Length + 1];
            for (int end = 1; end <= word.Length; end++)
            {
                for (int length = 1; length <= Math.Min(end, Longest); length++)
                {
                    int start = end - length;
                    if ((start == 0 || last[start] > 0) && (last[end] == 0 || count[start] + 1 < count[end]) && HudFont.Pieces.ContainsKey(word.Substring(start, length)))
                    {
                        count[end] = count[start] + 1;
                        last[end] = length;
                    }
                }
            }
            var parts = new List<string>();
            for (int end = word.Length; end > 0; end -= last[end])
            {
                if (last[end] == 0)
                {
                    return null;
                }
                parts.Insert(0, word.Substring(end - last[end], last[end]));
            }
            return parts;
        }
    }
}
