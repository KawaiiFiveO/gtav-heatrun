using System;
using System.IO;

namespace RadarDetector
{
    /// <summary>No game calls.</summary>
    static class SafeFile
    {
        /// <summary>Writes a file next to path, then swaps it in, so a crash while writing can't damage the old one.</summary>
        public static void Write(string path, byte[] bytes)
        {
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            try
            {
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (File.Exists(path))
                {
                    File.Delete(temp);
                    throw;
                }
                // File.Replace can fail with the old file already gone.
                File.Move(temp, path);
            }
        }
    }
}
