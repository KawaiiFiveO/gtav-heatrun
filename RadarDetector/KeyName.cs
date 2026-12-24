using System;
using System.Globalization;
using System.Windows.Forms;

namespace RadarDetector
{
    static class KeyName
    {
        /// <summary>"F11", "Ctrl+F11", "Alt+Shift+K", or "5" for D5, as in KeyEventArgs.KeyData. Mouse buttons aren't keys.</summary>
        public static bool TryParse(string text, out Keys key)
        {
            key = Keys.None;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }
            foreach (string raw in text.Split('+'))
            {
                string part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl":
                    case "control":
                        key |= Keys.Control;
                        continue;
                    case "shift":
                        key |= Keys.Shift;
                        continue;
                    case "alt":
                        key |= Keys.Alt;
                        continue;
                }
                if (part.Length == 1 && char.IsDigit(part[0]))
                {
                    part = "D" + part;
                }
                // Enum.TryParse takes a number as a key code.
                if (!Enum.TryParse(part, true, out Keys code) || int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) || IsMouseButton(code))
                {
                    return false;
                }
                key |= code;
            }
            return (key & Keys.KeyCode) != Keys.None;
        }

        static bool IsMouseButton(Keys code) => code is Keys.LButton or Keys.RButton or Keys.MButton or Keys.XButton1 or Keys.XButton2;
    }
}
