using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RadarDetector
{
    /// <summary>
    /// Sets one key in an INI, keeping other lines, comments, line endings, and the encoding. A missing key is added at the end
    /// of its section, and a missing section at the end of the file. No game calls.
    /// </summary>
    static class IniEdit
    {
        public static void Save(string path, string section, string name, string value)
        {
            byte[] old = File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>();
            string text = Decode(old, out Encoding encoding, out int bom);
            SafeFile.Write(path, old.Take(bom).Concat(encoding.GetBytes(SetValue(text, section, name, value))).ToArray());
        }

        /// <summary>
        /// The file's text after its byte order mark, which is bom bytes long, and the encoding that gives the same bytes
        /// again. Same as in MergeIni.targets.
        /// </summary>
        static string Decode(byte[] bytes, out Encoding encoding, out int bom)
        {
            bom = 0;
            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            {
                bom = 2;
                encoding = bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode;
                return encoding.GetString(bytes, bom, bytes.Length - bom);
            }
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                bom = 3;
            }
            try
            {
                encoding = new UTF8Encoding(false, true);
                return encoding.GetString(bytes, bom, bytes.Length - bom);
            }
            catch (DecoderFallbackException)
            {
                // Saved in a Windows code page: Latin-1 reads each byte as one character, and writes it back.
                encoding = Encoding.GetEncoding(28591);
                return encoding.GetString(bytes, bom, bytes.Length - bom);
            }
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
                // As ScriptSettings reads it: a header can have a comment after it.
                if (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.Contains("]"))
                {
                    inSection = trimmed.Substring(1, trimmed.IndexOf(']') - 1).Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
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
