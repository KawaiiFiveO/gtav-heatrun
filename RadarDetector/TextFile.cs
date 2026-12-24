using System;
using System.IO;
using System.Text;

namespace RadarDetector
{
    /// <summary>Text files in the encodings INIs are saved in, replaced whole when written. No game calls.</summary>
    static class TextFile
    {
        /// <summary>The text after its byte order mark, which is bom bytes long, and the encoding that gives the same bytes again.</summary>
        public static string Decode(byte[] bytes, out Encoding encoding, out int bom)
        {
            bom = 0;
            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            {
                encoding = bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode;
                bom = 2;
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
                // Saved in a Windows code page: each byte as one character, and back.
                const int Latin1 = 28591;
                bom = 0;
                encoding = Encoding.GetEncoding(Latin1);
                return encoding.GetString(bytes);
            }
        }

        /// <summary>In UTF-8.</summary>
        public static void Write(string path, string text) => Write(path, new UTF8Encoding(false).GetBytes(text));

        /// <summary>Writes a new file next to the old one, then swaps them: a crash midway leaves the old one.</summary>
        public static void Write(string path, byte[] bytes)
        {
            string temp = path + ".tmp";
            bool done = false;
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null, true);
                }
                else
                {
                    File.Move(temp, path);
                }
                done = true;
            }
            finally
            {
                if (!done)
                {
                    File.Delete(temp);
                }
            }
        }
    }
}
