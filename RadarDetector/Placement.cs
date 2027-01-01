using System;
using System.Collections.Generic;
using GTA.Math;

namespace RadarDetector
{
    enum Placement { Shifts, Adversarial, None }

    /// <summary>Seeded xorshift random numbers, the same sequence on every .NET version. No game calls.</summary>
    sealed class SeededRandom
    {
        ulong state;

        public SeededRandom(ulong seed)
        {
            state = seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;
            state = state == 0 ? 1 : state;
        }

        public ulong Next()
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return state;
        }

        /// <summary>0 to below max.</summary>
        public int Next(int max) => max <= 0 ? 0 : (int)(Next() % (ulong)max);
    }

    /// <summary>
    /// Speed traps on duty by police shift: day from 06:00, evening from 14:00, and night from 22:00, 8 game hours each.
    /// At each shift's start, counts of spots are drawn; each arrives up to LatestArrival into the shift and stays
    /// ShortestStay to LongestStay. Seeded by day and shift, so the same game day gives the same traps. No game calls.
    /// </summary>
    static class ShiftSchedule
    {
        /// <summary>Shift starts, minutes into the day: day, evening, and night.</summary>
        public static readonly int[] Starts = { 360, 840, 1320 };
        /// <summary>Game minutes.</summary>
        public const int LatestArrival = 120, ShortestStay = 240, LongestStay = 480;

        /// <summary>Spots on duty at minute of day, on day, any running day number; counts are day, evening, and night.</summary>
        public static HashSet<int> OnDuty(int day, int minute, int spotCount, int[] counts)
        {
            var result = new HashSet<int>();
            long now = day * 1440L + minute;
            for (int d = day - 1; d <= day; d++)
            {
                for (int shift = 0; shift < Starts.Length; shift++)
                {
                    long start = d * 1440L + Starts[shift];
                    if (start > now || now - start >= LatestArrival + LongestStay)
                    {
                        continue;
                    }
                    var rng = new SeededRandom((ulong)(d * 3L + shift) + 1);
                    foreach (int spot in Draw(rng, spotCount, Math.Min(counts[shift], spotCount)))
                    {
                        long arrive = start + rng.Next(LatestArrival + 1);
                        long leave = arrive + ShortestStay + rng.Next(LongestStay - ShortestStay + 1);
                        if (now >= arrive && now < leave)
                        {
                            result.Add(spot);
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>count different spots, from a partial shuffle.</summary>
        static IEnumerable<int> Draw(SeededRandom rng, int spotCount, int count)
        {
            var order = new int[spotCount];
            for (int i = 0; i < spotCount; i++)
            {
                order[i] = i;
            }
            for (int i = 0; i < count; i++)
            {
                int j = i + rng.Next(spotCount - i);
                (order[i], order[j]) = (order[j], order[i]);
                yield return order[i];
            }
        }

        /// <summary>Running day number of a game date; month is 0 to 11, as the game gives it.</summary>
        public static int DayNumber(int year, int month, int day)
        {
            int y = Math.Max(1, Math.Min(9999, year)), m = Math.Max(1, Math.Min(12, month + 1));
            int d = Math.Max(1, Math.Min(DateTime.DaysInMonth(y, m), day));
            return (int)(new DateTime(y, m, d) - new DateTime(1, 1, 1)).TotalDays;
        }
    }

    /// <summary>
    /// Adversarial placement: while the player drives highways with no encounter, a spot ahead is activated with a chance
    /// that grows with the time since the last one. No game calls.
    /// </summary>
    sealed class Adversary
    {
        public const float CheckInterval = 10f, Cooldown = 60f;
        /// <summary>Spot to activate: distance ahead, m, and angle off the direction of travel, deg.</summary>
        public const float MinAhead = 1500f, MaxAhead = 3000f, MaxAngle = 30f;
        /// <summary>
        /// Spots activated this way go inactive this far behind the player, m: the trap detection range, so a player who
        /// turns back finds the trap still there.
        /// </summary>
        public const float BehindDistance = 1500f;

        float sinceCheck, cooldown;

        /// <summary>Driving time on highways since the last encounter, s.</summary>
        public float SinceEncounter { get; private set; }

        public static float Chance(float sinceEncounter, float tau) => tau <= 0f ? 1f : 1f - (float)Math.Exp(-sinceEncounter / tau);

        public void Encounter()
        {
            SinceEncounter = 0f;
            cooldown = Cooldown;
        }

        /// <summary>True when a spot should be activated now; roll is 0 to 1.</summary>
        public bool Update(float dt, bool onHighway, float tau, double roll)
        {
            if (onHighway)
            {
                SinceEncounter += dt;
            }
            cooldown = Math.Max(0f, cooldown - dt);
            sinceCheck += dt;
            if (sinceCheck < CheckInterval)
            {
                return false;
            }
            sinceCheck = 0f;
            return cooldown <= 0f && roll < Chance(SinceEncounter, tau);
        }

        /// <summary>
        /// An inactive spot MinAhead to MaxAhead ahead, within MaxAngle of travel, on a road running the same way, judged
        /// by the parked car's axis; pick, 0 to 1, chooses among them. -1 for none.
        /// </summary>
        public static int PickAhead(IReadOnlyList<Spot> spots, ICollection<int> active, Vector3 position, Vector3 travel, double pick)
        {
            Vector3 dir = Signal.Flat(travel);
            if (dir == Vector3.Zero)
            {
                return -1;
            }
            var candidates = new List<int>();
            double cosMax = Math.Cos(MaxAngle * Math.PI / 180.0);
            for (int i = 0; i < spots.Count; i++)
            {
                if (active.Contains(i))
                {
                    continue;
                }
                Vector3 to = spots[i].Position - position;
                to.Z = 0f;
                float distance = to.Length();
                if (distance < MinAhead || distance > MaxAhead || Vector3.Dot(to / distance, dir) < cosMax)
                {
                    continue;
                }
                if (Math.Abs(Vector3.Dot(Signal.HeadingVector(spots[i].Heading), dir)) < cosMax)
                {
                    continue;
                }
                candidates.Add(i);
            }
            return candidates.Count == 0 ? -1 : candidates[Math.Min(candidates.Count - 1, (int)(pick * candidates.Count))];
        }

        /// <summary>The spot is behind the player and farther than BehindDistance.</summary>
        public static bool IsBehind(Spot spot, Vector3 position, Vector3 travel)
        {
            Vector3 to = spot.Position - position;
            return Vector3.Dot(to, Signal.Flat(travel)) < 0f && to.Length() > BehindDistance;
        }
    }
}
