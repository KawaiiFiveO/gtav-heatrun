using System;
using GTA.Math;

namespace RadarDetector
{
    enum Band { K, Ka, Laser }

    enum Arrow { Front, Side, Rear }

    /// <summary>Margins over the detector's and the radar's thresholds, dB; angles in degrees. No game calls.</summary>
    static class Signal
    {
        public const int Segments = 8;
        /// <summary>Margin for each strength segment after the first, dB.</summary>
        public const float SegmentDb = 3f;
        /// <summary>Arrows by angle off the nose: front up to FrontSector, rear from 180 − FrontSector, side between; deg.</summary>
        public const float FrontSector = 55f, ArrowHysteresis = 5f;
        /// <summary>Loss with line of sight blocked; reflections still get through, dB.</summary>
        public const float BlockDb = 20f;
        /// <summary>Most beam loss at a detector, from scatter, dB.</summary>
        public const float BeamFloorDb = 18f;
        public const float AntennaWidth = 70f, AntennaFloorDb = 20f;
        /// <summary>Radar cross section of a car, m².</summary>
        public const float CarRcs = 100f;
        /// <summary>Closer counts as this, m.</summary>
        const float MinDistance = 1f;
        /// <summary>Beep interval at 1 segment, and gap after a beep at 8, s.</summary>
        public const float SlowestBeep = 2f, FullGap = 0.02f;

        /// <summary>Width at 3 dB down.</summary>
        public static float BeamWidth(Band band) => band == Band.Ka ? 20f : 25f;

        /// <summary>
        /// Vertical width at 3 dB down. Beams and widths are wider than real ones, for the game's shorter ranges, so a car
        /// close in, off to the side or up a hill, still reads strong.
        /// </summary>
        public const float VerticalBeamWidth = 40f;

        /// <summary>12·(angle/width)² dB, at most floorDb.</summary>
        public static float PatternLoss(float angle, float width, float floorDb)
        {
            float x = angle / width;
            return Math.Min(12f * x * x, floorDb);
        }

        /// <summary>Loss at a detector: MainLobeLoss, at most BeamFloorDb.</summary>
        public static float BeamLoss(Vector3 beam, Vector3 toCar, Band band) => Math.Min(MainLobeLoss(beam, toCar, band), BeamFloorDb);

        /// <summary>
        /// Loss off a level beam with no scatter, for clocking: 12·((h/width)² + (v/VerticalBeamWidth)²) dB for h, the
        /// angle off the beam on the ground, and v, the angle above or below it.
        /// </summary>
        public static float MainLobeLoss(Vector3 beam, Vector3 toCar, Band band)
        {
            float h = Angle(Flat(beam), Flat(toCar)) / BeamWidth(band);
            float ground = new Vector2(toCar.X, toCar.Y).Length();
            float v = (float)(Math.Atan2(Math.Abs(toCar.Z), ground) * 180.0 / Math.PI) / VerticalBeamWidth;
            return 12f * (h * h + v * v);
        }

        public static float AntennaLoss(float angle) => PatternLoss(angle, AntennaWidth, AntennaFloorDb);

        /// <summary>One-way: range is on the beam's axis in the clear; block is 0 to 1; weather in dB per km.</summary>
        public static float DetectorMargin(float range, float distance, float beamLoss, float antennaLoss, float block, float weatherDbPerKm)
        {
            float d = Math.Max(distance, MinDistance);
            return 20f * (float)Math.Log10(range / d) - beamLoss - antennaLoss - BlockDb * block - weatherDbPerKm * d / 1000f;
        }

        /// <summary>Two-way, for clocking: clockRange is for a car on the beam's axis in the clear; rcs in m².</summary>
        public static float RadarMargin(float clockRange, float distance, float beamLoss, float weatherDbPerKm, float rcs)
        {
            float d = Math.Max(distance, MinDistance);
            return 40f * (float)Math.Log10(clockRange / d) - 2f * beamLoss - 2f * weatherDbPerKm * d / 1000f
                + 10f * (float)Math.Log10(rcs / CarRcs);
        }

        /// <summary>
        /// Two-way, for a laser gun's reading: clockRange is in the clear. The beam lands whole on the car, so the return
        /// falls as distance squared.
        /// </summary>
        public static float LaserMargin(float clockRange, float distance, float weatherDbPerKm)
        {
            float d = Math.Max(distance, MinDistance);
            return 20f * (float)Math.Log10(clockRange / d) - 2f * weatherDbPerKm * d / 1000f;
        }

        /// <summary>None below 0 dB, 1 at 0 dB, and one more each SegmentDb.</summary>
        public static int SegmentsFor(float marginDb)
        {
            if (!(marginDb >= 0f))
            {
                return 0;
            }
            return Math.Min(Segments, 1 + (int)(marginDb / SegmentDb));
        }

        /// <summary>angle is the source's off the car's nose, 0 to 180; previous moves the edges by ArrowHysteresis toward it.</summary>
        public static Arrow ArrowFor(float angle, Arrow? previous)
        {
            float front = FrontSector, rear = 180f - FrontSector;
            if (previous == Arrow.Front)
            {
                front += ArrowHysteresis;
            }
            else if (previous == Arrow.Rear)
            {
                rear -= ArrowHysteresis;
            }
            else if (previous == Arrow.Side)
            {
                front -= ArrowHysteresis;
                rear += ArrowHysteresis;
            }
            return angle < front ? Arrow.Front : angle > rear ? Arrow.Rear : Arrow.Side;
        }

        /// <summary>Laser's arrow, front or rear only: front below 90 deg, with ArrowHysteresis toward previous.</summary>
        public static Arrow LaserArrowFor(float angle, Arrow? previous)
        {
            float edge = 90f + (previous == Arrow.Front ? ArrowHysteresis : previous == Arrow.Rear ? -ArrowHysteresis : 0f);
            return angle < edge ? Arrow.Front : Arrow.Rear;
        }

        /// <summary>
        /// Laser on a car at toTarget from the detector is picked up within range, in the front or rear arrow's sector;
        /// arrow is that sector's.
        /// </summary>
        public static bool Backscatter(Vector3 toTarget, Vector3 forward, float range, out Arrow arrow)
        {
            arrow = Arrow.Front;
            if (toTarget.Length() > range)
            {
                return false;
            }
            float angle = Angle(Flat(forward), Flat(toTarget));
            if (angle < FrontSector)
            {
                return true;
            }
            arrow = Arrow.Rear;
            return angle > 180f - FrontSector;
        }

        /// <summary>SlowestBeep at 1 segment to beepLength plus FullGap at 8, nearly steady, in even steps of log time.</summary>
        public static float BeepInterval(int segments, float beepLength)
        {
            int s = Math.Max(1, Math.Min(Segments, segments));
            float fastest = Math.Min(SlowestBeep, Math.Max(0f, beepLength) + FullGap);
            return SlowestBeep * (float)Math.Pow(fastest / SlowestBeep, (s - 1) / (float)(Segments - 1));
        }

        /// <summary>Speed along the line from the radar, v·cos θ, as radar measures it.</summary>
        public static float MeasuredSpeed(Vector3 velocity, Vector3 radarToCar)
        {
            float length = radarToCar.Length();
            return length <= 0f ? 0f : Math.Abs(Vector3.Dot(velocity, radarToCar) / length);
        }

        /// <summary>0 to 180; 0 when either is zero.</summary>
        public static float Angle(Vector3 a, Vector3 b)
        {
            float la = a.Length(), lb = b.Length();
            if (la <= 0f || lb <= 0f)
            {
                return 0f;
            }
            double c = Math.Max(-1.0, Math.Min(1.0, Vector3.Dot(a, b) / (la * lb)));
            return (float)(Math.Acos(c) * 180.0 / Math.PI);
        }

        /// <summary>Direction of a heading, degrees counterclockwise from north.</summary>
        public static Vector3 HeadingVector(float heading)
        {
            double a = heading * Math.PI / 180.0;
            return new Vector3((float)-Math.Sin(a), (float)Math.Cos(a), 0f);
        }

        /// <summary>On the ground, unit length; zero when straight up or down.</summary>
        public static Vector3 Flat(Vector3 v)
        {
            var f = new Vector3(v.X, v.Y, 0f);
            float length = f.Length();
            return length <= 0f ? Vector3.Zero : f / length;
        }

        /// <summary>
        /// Beam turned onto the road's axis, whichever way is nearer; unchanged when more than maxTurn deg off it. Both
        /// unit length.
        /// </summary>
        public static Vector3 AimAlongRoad(Vector3 beam, Vector3 road, float maxTurn)
        {
            Vector3 axis = Vector3.Dot(beam, road) >= 0f ? road : -road;
            return Angle(beam, axis) <= maxTurn ? axis : beam;
        }
    }

    /// <summary>Loss in rain, snow, and for Laser, fog and smog, dB per km one way, by weather name hash. No game calls.</summary>
    static class WeatherLoss
    {
        // Ka, K, then Laser. Clearing is light rain; Halloween is foggy.
        static readonly (int Hash, float Ka, float K, float Laser)[] Table =
        {
            (Hashes.Joaat("RAIN"), 5f, 3f, 6f),
            (Hashes.Joaat("THUNDER"), 7f, 4f, 10f),
            (Hashes.Joaat("CLEARING"), 2f, 1.2f, 3f),
            (Hashes.Joaat("SNOW"), 1.5f, 1f, 20f),
            (Hashes.Joaat("BLIZZARD"), 2.5f, 1.5f, 40f),
            (Hashes.Joaat("SNOWLIGHT"), 0.8f, 0.5f, 8f),
            (Hashes.Joaat("XMAS"), 0.8f, 0.5f, 8f),
            (Hashes.Joaat("FOGGY"), 0f, 0f, 60f),
            (Hashes.Joaat("HALLOWEEN"), 0f, 0f, 60f),
            (Hashes.Joaat("SMOG"), 0f, 0f, 8f),
        };

        public static float DbPerKm(int weatherHash, Band band)
        {
            foreach ((int hash, float ka, float k, float laser) in Table)
            {
                if (hash == weatherHash)
                {
                    return band == Band.Laser ? laser : band == Band.Ka ? ka : k;
                }
            }
            return 0f;
        }

        /// <summary>blend is 0 to 1.</summary>
        public static float DbPerKm(int fromHash, int toHash, float blend, Band band)
        {
            float t = Math.Max(0f, Math.Min(1f, blend));
            return DbPerKm(fromHash, band) * (1f - t) + DbPerKm(toHash, band) * t;
        }
    }

    static class Hashes
    {
        /// <summary>The game's name hash: Jenkins one-at-a-time of the lowercase text.</summary>
        public static int Joaat(string text)
        {
            uint h = 0;
            foreach (char c in text.ToLowerInvariant())
            {
                h += c;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            h += h << 15;
            return unchecked((int)h);
        }
    }
}
