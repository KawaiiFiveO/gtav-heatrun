using System;
using System.Windows.Forms;

namespace RadarDetector
{
    static class KeyName
    {
        /// <summary>"F11", "Ctrl+F11", or "Alt+Shift+K", as in KeyEventArgs.KeyData.</summary>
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
                if (!Enum.TryParse(part, true, out Keys code))
                {
                    return false;
                }
                key |= code;
            }
            return (key & Keys.KeyCode) != Keys.None;
        }
    }
}
