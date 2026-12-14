using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RadarDetector
{
    /// <summary>
    /// Sets one key in an INI, keeping other lines, comments, and line endings. A missing key is added at the end of its
    /// section, and a missing section at the end of the file. No game calls.
    /// </summary>
    static class IniEdit
    {
        public static void Save(string path, string section, string name, string value)
        {
            byte[] bytes = File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>();
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            File.WriteAllText(path, SetValue(text, section, name, value), new UTF8Encoding(bom));
        }

        public static string SetValue(string text, string section, string name, string value)
        {
            string newLine = text.Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            bool endsWithNewLine = text.Length == 0 || text.EndsWith("\n", StringComparison.Ordinal);
            if (endsWithNewLine)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            bool inSection = false;
            int lastInSection = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))
                {
                    inSection = trimmed.Substring(1, trimmed.Length - 2).Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
                    if (inSection)
                    {
                        lastInSection = i;
                    }
                    continue;
                }
                if (!inSection)
                {
                    continue;
                }
                if (trimmed.Length > 0)
                {
                    lastInSection = i;
                }
                int eq = lines[i].IndexOf('=');
                if (eq > 0 && !trimmed.StartsWith(";", StringComparison.Ordinal) && !trimmed.StartsWith("#", StringComparison.Ordinal)
                    && lines[i].Substring(0, eq).Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = lines[i].Substring(0, eq).TrimEnd() + " = " + value;
                    return Join(lines, newLine, endsWithNewLine);
                }
            }

            if (lastInSection >= 0)
            {
                lines.Insert(lastInSection + 1, name + " = " + value);
            }
            else
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0)
                {
                    lines.Add("");
                }
                lines.Add("[" + section + "]");
                lines.Add(name + " = " + value);
            }
            return Join(lines, newLine, endsWithNewLine);
        }

        static string Join(List<string> lines, string newLine, bool endsWithNewLine) =>
            string.Join(newLine, lines) + (endsWithNewLine ? newLine : "");
    }
}
