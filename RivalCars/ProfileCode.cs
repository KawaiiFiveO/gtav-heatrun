using System;
using System.Linq;
using System.Text;

namespace RivalCars
{
    /// <summary>A profile as a 16-character code. Format is fixed after release; new values need a new Version.</summary>
    static class ProfileCode
    {
        /// <summary>5 bits each; no I, L, O, or U.</summary>
        const string Characters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        const int Length = 16, VersionBits = 3, Group = 4;
        /// <summary>Not 0, or all zeros would be valid.</summary>
        const int Version = 1;

        /// <summary>A value in steps from low to high; squared is finer near 0.</summary>
        sealed class Field
        {
            public readonly int Bits;
            readonly int steps;
            readonly float low, high;
            readonly bool squared;
            readonly Func<Style, float> get;
            readonly Action<Style, float> set;

            public Field(int bits, int steps, float low, float high, Func<Style, float> get, Action<Style, float> set, bool squared = false)
            {
                Bits = bits;
                this.steps = steps;
                this.low = low;
                this.high = high;
                this.get = get;
                this.set = set;
                this.squared = squared;
            }

            public int Read(Style style)
            {
                double part = Math.Max(0.0, Math.Min(1.0, (get(style) - low) / (high - low)));
                return (int)Math.Round((squared ? Math.Sqrt(part) : part) * (steps - 1));
            }

            public void Write(Style style, int step)
            {
                float part = Math.Min(1f, step / (float)(steps - 1));
                set(style, low + (high - low) * (squared ? part * part : part));
            }
        }

        // In code order. Odd steps keep a middle value, such as 0 for Lane.
        static readonly Field[] Fields =
        {
            new Field(5, 32, 0.7f, 1.1f, s => s.Pace, (s, v) => s.Pace = v),
            new Field(5, 32, 0.5f, 1.43f, s => s.Cornering, (s, v) => s.Cornering = v),
            new Field(4, 16, 0.3f, 1.2f, s => s.Braking, (s, v) => s.Braking = v),
            new Field(4, 16, 0.1f, 2.35f, s => s.Clearance, (s, v) => s.Clearance = v),
            new Field(4, 16, 0f, 1f, s => s.Radar, (s, v) => s.Radar = v),
            new Field(4, 16, 0f, 1f, s => s.Oncoming, (s, v) => s.Oncoming = v),
            new Field(4, 16, 0f, 1f, s => s.Drift, (s, v) => s.Drift = v),
            new Field(4, 16, 0f, 20f, s => s.CarHits, (s, v) => s.CarHits = v, true),
            new Field(4, 16, 0f, 20f, s => s.WallHits, (s, v) => s.WallHits = v, true),
            new Field(4, 15, -1f, 1f, s => s.Lane, (s, v) => s.Lane = v),
            new Field(4, 16, 0.2f, 1f, s => s.Throttle, (s, v) => s.Throttle = v),
            new Field(4, 15, -1f, 1f, s => s.TurnIn, (s, v) => s.TurnIn = v),
            new Field(4, 16, 0f, 1f, s => s.Consistency, (s, v) => s.Consistency = v),
            new Field(4, 15, -1f, 1f, s => s.Pressure, (s, v) => s.Pressure = v),
            new Field(4, 15, 0.5f, 1.5f, s => s.FastCurves, (s, v) => s.FastCurves = v),
            new Field(4, 15, -0.42f, 0.42f, s => s.LeftCurves - s.RightCurves, (s, v) =>
            {
                s.LeftCurves = 1f + v / 2f;
                s.RightCurves = 1f - v / 2f;
            }),
            new Field(3, 7, 0f, 2f, s => s.Wander, (s, v) => s.Wander = v),
            new Field(3, 8, 0f, 1f, s => s.RacingLine, (s, v) => s.RacingLine = v),
        };

        public static string Of(Style style)
        {
            var bits = new StringBuilder();
            Append(bits, Version, VersionBits);
            foreach (Field field in Fields)
            {
                Append(bits, field.Read(style), field.Bits);
            }
            int[] values = Enumerable.Range(0, Length - 1).Select(i => Convert.ToInt32(bits.ToString(i * 5, 5), 2)).ToArray();
            var code = new StringBuilder();
            foreach (int value in values.Concat(new[] { Sum(values) }))
            {
                code.Append(code.Length % (Group + 1) == Group ? "-" : "").Append(Characters[value]);
            }
            return code.ToString();
        }

        static void Append(StringBuilder bits, int value, int count) => bits.Append(Convert.ToString(value, 2).PadLeft(count, '0'));

        /// <summary>False for a typo, another version, or no code. Case, dashes, and spaces don't matter.</summary>
        public static bool TryRead(string text, out Style style)
        {
            style = null;
            int[] values = text.ToUpperInvariant().Where(c => c != '-' && c != ' ').Select(c => Characters.IndexOf(c == 'O' ? '0' : c == 'I' || c == 'L' ? '1' : c)).ToArray();
            if (values.Length != Length || values.Contains(-1) || Sum(values) != 0)
            {
                return false;
            }
            string bits = string.Concat(values.Take(Length - 1).Select(v => Convert.ToString(v, 2).PadLeft(5, '0')));
            if (Convert.ToInt32(bits.Substring(0, VersionBits), 2) != Version)
            {
                return false;
            }
            style = new Style { Name = "code", Random = 0f, Detector = 1f, Composure = Style.PlayerComposure };
            int at = VersionBits;
            foreach (Field field in Fields)
            {
                field.Write(style, Convert.ToInt32(bits.Substring(at, field.Bits), 2));
                at += field.Bits;
            }
            return true;
        }

        public static Style Rounded(Style style)
        {
            TryRead(Of(style), out Style rounded);
            return rounded;
        }

        /// <summary>Check sum: each place has its own weight in GF(32), so any wrong character, or two swapped, shows.</summary>
        static int Sum(int[] values)
        {
            int sum = 0, weight = 1;
            for (int i = Length - 1; i >= 0; i--)
            {
                sum ^= i < values.Length ? Times(values[i], weight) : 0;
                weight = Times(weight, 2);
            }
            return sum;
        }

        /// <summary>In GF(32), modulo x^5 + x^2 + 1.</summary>
        static int Times(int a, int b)
        {
            int product = 0;
            for (; b > 0; b >>= 1)
            {
                product ^= (b & 1) != 0 ? a : 0;
                a = (a & 16) != 0 ? (a << 1) ^ 37 : a << 1;
            }
            return product;
        }
    }
}
