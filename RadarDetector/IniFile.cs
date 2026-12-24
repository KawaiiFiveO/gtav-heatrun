using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA;

namespace RadarDetector
{
    /// <summary>
    /// The INI, read through ScriptSettings, with decimals parsed in the invariant culture. ScriptSettings parses them in
    /// Windows' regional format, where "1.0" can read as 10. Values can be given in place of the INI's, by name.
    /// </summary>
    sealed class IniFile
    {
        readonly ScriptSettings settings;
        readonly IReadOnlyDictionary<string, string> given;

        IniFile(ScriptSettings settings, IReadOnlyDictionary<string, string> given)
        {
            this.settings = settings;
            this.given = given;
        }

        /// <summary>given are names and values used in place of the INI's, in any section; null for none.</summary>
        public static IniFile Load(string path, IReadOnlyDictionary<string, string> given = null) => new IniFile(ScriptSettings.Load(path), given);

        /// <summary>Throws for a file that's there but can't be opened; Load gives defaults for one.</summary>
        public static void Check(string path)
        {
            if (File.Exists(path))
            {
                using (File.OpenRead(path))
                {
                }
            }
        }

        /// <summary>The value of name in section; fallback when it's missing or can't be read.</summary>
        public T GetValue<T>(string section, string name, T fallback)
        {
            if (given != null && given.TryGetValue(name, out string text) && TryRead(text, out T value))
            {
                return value;
            }
            if (typeof(T) == typeof(float) || typeof(T) == typeof(double))
            {
                return TryRead(settings.GetValue(section, name, "").Trim(), out value) ? value : fallback;
            }
            return settings.GetValue(section, name, fallback);
        }

        static bool TryRead<T>(string text, out T value)
        {
            object read = null;
            if (typeof(T) == typeof(string))
            {
                read = text;
            }
            else if (typeof(T) == typeof(float))
            {
                read = float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : (object)null;
            }
            else if (typeof(T) == typeof(double))
            {
                read = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : (object)null;
            }
            else if (typeof(T) == typeof(int))
            {
                read = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : (object)null;
            }
            else if (typeof(T) == typeof(bool))
            {
                read = bool.TryParse(text, out bool b) ? b : (object)null;
            }
            else if (typeof(T).IsEnum)
            {
                string name = Array.Find(Enum.GetNames(typeof(T)), n => n.Equals(text, StringComparison.OrdinalIgnoreCase));
                read = name == null ? null : Enum.Parse(typeof(T), name);
            }
            value = read == null ? default : (T)read;
            return read != null;
        }
    }
}
