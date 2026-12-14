using System;
using System.Text;

namespace RadarDetector
{
    /// <summary>Whether a car has a detector, from model and plate. No game calls.</summary>
    static class DetectorChoice
    {
        const ulong FnvOffset = 14695981039346656037, FnvPrime = 1099511628211;

        /// <summary>0 to below 1, the same for a model and plate; plate case and end spaces don't count.</summary>
        public static double Roll(int modelHash, string plate)
        {
            ulong h = FnvOffset;
            foreach (byte b in BitConverter.GetBytes(modelHash))
            {
                h = (h ^ b) * FnvPrime;
            }
            foreach (byte b in Encoding.UTF8.GetBytes((plate ?? "").Trim().ToUpperInvariant()))
            {
                h = (h ^ b) * FnvPrime;
            }
            // Spreads plates that differ only in their last character.
            h ^= h >> 33;
            h *= 0xff51afd7ed558ccd;
            h ^= h >> 33;
            return (h >> 11) / (double)(1UL << 53);
        }

        /// <summary>chance is 0 to 1.</summary>
        public static bool Has(int modelHash, string plate, float chance) => Roll(modelHash, plate) < chance;
    }
}
