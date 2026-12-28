using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace RivalCars
{
    /// <summary>What a car can do along the road: m/s and m/s².</summary>
    sealed class CarLimits
    {
        public float Top = 89f, Accel = 8.9f, Brake = 19f, Grip = 20f;

        /// <summary>Full throttle at a speed; falls evenly to 0 at top speed, as it does in recorded laps.</summary>
        public float AccelAt(float speed) => Accel * Math.Max(0f, 1f - speed / Top);

        /// <summary>
        /// A car's limits from its handling alone: drive force, top speed, m/s, brake force, and traction, with the game's
        /// estimate of its top speed, m/s. Fitted to 12 cars' real top speeds, within 9%, and to recorded laps in five.
        /// </summary>
        public static CarLimits FromHandling(float force, float flatTop, float brakeForce, float traction, float estimate)
        {
            float Within(float v, float low, float high) => Math.Max(low, Math.Min(high, v));
            // Cars pass the top gear's nominal limit, 1.2 times the handling's speed, by a little, when they have the power.
            float top = Math.Min(1.07f * 1.2f * flatTop, 1.25f * estimate), grip = Within(1.04f * 9.81f * traction, 10f, 30f);
            return new CarLimits
            {
                Top = Within(top, 30f, 125f),
                Accel = Within(26.5f * force, 3f, 13f),
                // Brakes stronger than the tires only lock the wheels.
                Brake = Within(Math.Min(0.9f * grip, 65f * brakeForce), 8f, 26f),
                Grip = grip,
            };
        }

        /// <summary>
        /// Every speed times scale, over the same road: braking and turning start at the same places, so a driving style stays
        /// as it is.
        /// </summary>
        public CarLimits Scaled(float scale) =>
            new CarLimits { Top = Top * scale, Accel = Accel * scale * scale, Brake = Brake * scale * scale, Grip = Grip * scale * scale };

        /// <summary>With share more acceleration, and a part of it more top speed.</summary>
        public CarLimits Boosted(float share)
        {
            const float TopPart = 0.15f, MostTop = 125f;
            return new CarLimits { Top = Math.Max(Top, Math.Min(MostTop, Top * (1f + TopPart * share))), Accel = Accel * (1f + share), Brake = Brake, Grip = Grip };
        }

        /// <summary>With less grip: curves at scale times the speed, and braking in step with it. Top speed and acceleration stay.</summary>
        public CarLimits InCurves(float scale) =>
            new CarLimits { Top = Top, Accel = Accel, Brake = Brake * scale * scale, Grip = Grip * scale * scale };
    }

    /// <summary>A driving profile: style only, relative to the car. Read from and written to an INI file that players can share.</summary>
    sealed class Style
    {
        public string Name = "fast";
        /// <summary>Shares of the car's top speed, cornering, and braking; 1 is the recorded laps' driver.</summary>
        public float Pace = 1f, Cornering = 1f, Braking = 0.85f;
        /// <summary>Space liked beside vehicles, m.</summary>
        public float Clearance = 0.7f;
        /// <summary>How readily it moves sideways to gain a little, and uses the oncoming side, 0 to 1.</summary>
        public float Weaving = 0.5f, Oncoming = 0.5f;
        /// <summary>Share of recorded slides shown, and of their angle, 0 to 1.</summary>
        public float Drift = 0.3f;
        /// <summary>How far it wanders off a computed line, 1 as in the recorded laps.</summary>
        public float Wander = 1f;
        /// <summary>Misjudged passes and curves per 10 km.</summary>
        public float CarHits = 0.3f, WallHits = 0.1f;

        /// <summary>Side of the road liked, -1 for left to 1 for right; 0 for its line as it is.</summary>
        public float Lane;
        /// <summary>Shares of Cornering used in left and right curves.</summary>
        public float LeftCurves = 1f, RightCurves = 1f;
        /// <summary>Share of Cornering used in fast, wide curves.</summary>
        public float FastCurves = 1f;
        /// <summary>Share of the car's acceleration used out of curves.</summary>
        public float Throttle = 1f;
        /// <summary>How early it turns into curves, -1 for late to 1 for early.</summary>
        public float TurnIn;
        /// <summary>1 for the same cornering and braking in every curve; lower varies more.</summary>
        public float Consistency = 1f;
        /// <summary>With the player close behind: drives harder up to 1, or slower and with more mistakes down to -1.</summary>
        public float Pressure;
        /// <summary>That of players' own profiles and codes, which don't have it, and the highest.</summary>
        public const float PlayerComposure = 2f;
        /// <summary>How long it stands the player following it in a race of HeatRun, 1 for usual.</summary>
        public float Composure = 1f;
        /// <summary>Share of the road where it's on the computed racing line alone, 0 to 1; 0 for a mix with the recorded laps.</summary>
        public float RacingLine;
        /// <summary>Share of radar alerts it slows for, 0 to 1.</summary>
        public float Radar = 1f;
        /// <summary>1 always has a detector; 0 by DetectorChance.</summary>
        public float Detector;
        /// <summary>1 when names can get it on their own; 0 when it's only for names set to it, which then drive it exactly.</summary>
        public float Random = 1f;

        /// <summary>Cost factors for the path search.</summary>
        public float SideCost => 2f - 1.5f * Weaving;
        public float OncomingCost => 5f - 4.8f * Oncoming;

        /// <summary>A value in the file, with its limits, and how far a name moves it: by Vary, or where Share, by that share of itself, so 0 stays 0.</summary>
        sealed class Key
        {
            public readonly string Name, About;
            public readonly float Low, High, Vary;
            public readonly bool Share;
            public readonly Func<Style, float> Get;
            readonly Action<Style, float> set;

            public Key(string name, string about, float low, float high, float vary, bool share, Func<Style, float> get, Action<Style, float> set)
            {
                Name = name;
                About = about;
                Low = low;
                High = high;
                Vary = vary;
                Share = share;
                Get = get;
                this.set = set;
            }

            public void Set(Style style, float value) => set(style, Math.Max(Low, Math.Min(High, value)));
        }

        static readonly Key[] Keys =
        {
            new Key("Pace", "Share of the car's top speed used where the road is clear.", 0.3f, 1.1f, 0.02f, false, s => s.Pace, (s, v) => s.Pace = v),
            new Key("Cornering", "Share of the car's cornering used; 1 is a fast human lap.", 0.3f, 1.5f, 0.04f, false, s => s.Cornering, (s, v) => s.Cornering = v),
            new Key("Braking", "Share of the car's braking used; higher brakes later.", 0.3f, 1.2f, 0.05f, false, s => s.Braking, (s, v) => s.Braking = v),
            new Key("Clearance", "Space left beside vehicles where there's room, m.", 0.1f, 2.5f, 0.15f, true, s => s.Clearance, (s, v) => s.Clearance = v),
            new Key("Weaving", "How readily it changes position to gain a little, 0 to 1.", 0f, 1f, 0.1f, false, s => s.Weaving, (s, v) => s.Weaving = v),
            new Key("Oncoming", "How readily it uses the oncoming side, 0 to 1.", 0f, 1f, 0.25f, true, s => s.Oncoming, (s, v) => s.Oncoming = v),
            new Key("Drift", "How often and how far it slides in corners, 0 to 1.", 0f, 1f, 0.25f, true, s => s.Drift, (s, v) => s.Drift = v),
            new Key("Wander", "How far it strays from a perfect line where no laps were recorded; 1 is human.", 0f, 2f, 0.25f, true, s => s.Wander, (s, v) => s.Wander = v),
            new Key("CarHits", "Vehicles clipped per 10 km.", 0f, 20f, 0.25f, true, s => s.CarHits, (s, v) => s.CarHits = v),
            new Key("WallHits", "Walls brushed per 10 km.", 0f, 20f, 0.25f, true, s => s.WallHits, (s, v) => s.WallHits = v),
            new Key("Lane", "Side of the road it likes, -1 for left to 1 for right.", -1f, 1f, 0.2f, false, s => s.Lane, (s, v) => s.Lane = v),
            new Key("LeftCurves", "Share of Cornering used in left curves.", 0.5f, 1.3f, 0.04f, false, s => s.LeftCurves, (s, v) => s.LeftCurves = v),
            new Key("RightCurves", "Share of Cornering used in right curves.", 0.5f, 1.3f, 0.04f, false, s => s.RightCurves, (s, v) => s.RightCurves = v),
            new Key("FastCurves", "Share of Cornering used in fast, wide curves.", 0.5f, 1.5f, 0.04f, false, s => s.FastCurves, (s, v) => s.FastCurves = v),
            new Key("Throttle", "Share of the car's acceleration used out of curves.", 0.2f, 1f, 0.08f, false, s => s.Throttle, (s, v) => s.Throttle = v),
            new Key("TurnIn", "How early it turns into curves, -1 for late to 1 for early.", -1f, 1f, 0.2f, false, s => s.TurnIn, (s, v) => s.TurnIn = v),
            new Key("Consistency", "How evenly it drives from curve to curve, 0 to 1.", 0f, 1f, 0.15f, false, s => s.Consistency, (s, v) => s.Consistency = v),
            new Key("Pressure", "With you close behind: 1 drives harder; -1 slower, with more mistakes.", -1f, 1f, 0.2f, false, s => s.Pressure, (s, v) => s.Pressure = v),
            new Key("Composure", "In HeatRun's races, how long it stands you following it before it's rattled; 1 is usual.", 0.4f, PlayerComposure, 0.15f, true, s => s.Composure, (s, v) => s.Composure = v),
            new Key("RacingLine", "Share of the road on the computed racing line alone, 0 to 1.", 0f, 1f, 0f, false, s => s.RacingLine, (s, v) => s.RacingLine = v),
            new Key("Radar", "With a radar detector: share of alerts it slows for, 0 to 1.", 0f, 1f, 0f, false, s => s.Radar, (s, v) => s.Radar = v),
            new Key("Detector", "1 always has a radar detector; 0 by DetectorChance in RivalCars.ini.", 0f, 1f, 0f, false, s => s.Detector, (s, v) => s.Detector = v),
            new Key("Random", "1 for any rival, 0 only for names set to it in names.txt.", 0f, 1f, 0f, false, s => s.Random, (s, v) => s.Random = v),
        };

        /// <summary>For players in supercars: the four basic ones, variants of them, with a dash in their names, and one for a name set to it.</summary>
        public static Style[] Presets => new[]
        {
            Smooth("smooth"),
            new Style { Name = "fast" },
            Reckless("reckless"),
            Drifter("drifter"),
            // Keeps right, and is gentle out of curves.
            Smooth("smooth-right", s => { s.Lane = 0.8f; s.Throttle = 0.5f; s.TurnIn = 0.3f; s.Composure = 1.4f; }),
            // Fast where it's straight, careful where it isn't.
            Smooth("smooth-straights", s => { s.Pace = 0.98f; s.Cornering = 0.68f; s.Pressure = -0.4f; s.Composure = 1f; }),
            new Style { Name = "fast-straights", Pace = 1.05f, Cornering = 0.88f, Braking = 0.75f, Lane = -0.4f, Composure = 0.9f },
            new Style { Name = "fast-curves", Pace = 0.95f, Cornering = 1.12f, Braking = 1f, TurnIn = 0.6f, Pressure = 0.3f, Composure = 1.1f },
            // Weak in left curves.
            new Style { Name = "fast-right", LeftCurves = 0.75f, RightCurves = 1.08f, Lane = 0.4f, Consistency = 0.8f, Composure = 0.9f },
            Reckless("reckless-left", s => { s.Lane = -0.8f; s.LeftCurves = 1.08f; s.RightCurves = 0.85f; s.Pressure = 0.8f; }),
            // Cracks with the player behind.
            Reckless("reckless-nervous", s => { s.Consistency = 0.3f; s.Pressure = -0.9f; s.TurnIn = 0.5f; s.Composure = 0.5f; }),
            Drifter("drifter-late", s => { s.TurnIn = -0.8f; s.Throttle = 0.7f; s.Braking = 0.95f; }),
            Drifter("drifter-wild", s => { s.Consistency = 0.4f; s.Cornering = 1.03f; s.Oncoming = 0.7f; s.Pressure = 0.5f; s.Composure = 0.7f; }),
            new Style { Name = "fast-calm", CarHits = 0.1f, WallHits = 0f, Composure = 1.7f },
            new Style { Name = "fast-nervous", Pace = 1.03f, Consistency = 0.5f, Pressure = -0.6f, Composure = 0.6f },
            Smooth("smooth-nervous", s => { s.Consistency = 0.6f; s.Pressure = -0.7f; s.Composure = 0.7f; }),
            Drifter("drifter-calm", s => { s.CarHits = 0.3f; s.WallHits = 0.3f; s.Pressure = 0.4f; s.Composure = 1.5f; }),
            // The racing line, the car's limits, and no mistakes.
            new Style
            {
                Name = "perfect", Cornering = 1.1f, Braking = 1f, Clearance = 0.5f, Oncoming = 0f, Drift = 0f, Wander = 0f, CarHits = 0f, WallHits = 0f, RacingLine = 1f, Random = 0f, Composure = 2f,
            },
        };

        /// <summary>The profiles rivals get on their own; all of them if none is.</summary>
        public static List<Style> AtRandom(IReadOnlyCollection<Style> styles)
        {
            List<Style> random = styles.Where(s => s.Random > 0f).ToList();
            return random.Count > 0 ? random : styles.ToList();
        }

        /// <summary>The style with this name, or that of a code; null for neither.</summary>
        public static Style Find(IEnumerable<Style> styles, string nameOrCode) =>
            styles.FirstOrDefault(s => s.Name.Equals(nameOrCode, StringComparison.OrdinalIgnoreCase)) ?? (ProfileCode.TryRead(nameOrCode, out Style shared) ? shared : null);

        static Style Smooth(string name, Action<Style> change = null) => Changed(change, new Style
        {
            Name = name, Pace = 0.88f, Cornering = 0.75f, Braking = 0.6f, Clearance = 1.2f, Weaving = 0.15f, Oncoming = 0f, Drift = 0f, CarHits = 0f, WallHits = 0f, Composure = 1.3f,
        });

        static Style Reckless(string name, Action<Style> change = null) => Changed(change, new Style
        {
            Name = name, Pace = 1.03f, Cornering = 1.15f, Braking = 1f, Clearance = 0.3f, Weaving = 1f, Oncoming = 1f, Drift = 0.4f, CarHits = 2f, WallHits = 0.8f, Composure = 0.7f,
        });

        static Style Drifter(string name, Action<Style> change = null) => Changed(change, new Style
        {
            Name = name, Pace = 0.97f, Cornering = 0.95f, Braking = 0.8f, Clearance = 0.6f, Weaving = 0.5f, Oncoming = 0.4f, Drift = 1f, CarHits = 0.8f, WallHits = 0.8f, Composure = 0.9f,
        });

        static Style Changed(Action<Style> change, Style style)
        {
            change?.Invoke(style);
            return style;
        }

        /// <summary>The profile as a rival of this name drives it: each value moved a little, always the same. One that's not Random is as it is.</summary>
        public Style For(string name)
        {
            if (Random <= 0f)
            {
                return this;
            }
            var own = new Style { Name = Name };
            foreach (Key key in Keys)
            {
                float value = key.Get(this), by = key.Vary * RivalName.Spread(name, key.Name);
                key.Set(own, value + (key.Share ? value * by : by));
            }
            return own;
        }

        public Style Copy()
        {
            var copy = new Style { Name = Name };
            foreach (Key key in Keys)
            {
                key.Set(copy, key.Get(this));
            }
            return copy;
        }

        /// <summary>Files from before Composure have that of the preset with their name, or of a player for player.ini.</summary>
        public static Style Load(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            bool Named(string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);
            var style = new Style { Name = name, Composure = Presets.FirstOrDefault(p => Named(p.Name))?.Composure ?? (Named("player") ? PlayerComposure : 1f) };
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts = line.Split(new[] { '=' }, 2);
                if (parts.Length < 2 || line.TrimStart().StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (Key key in Keys.Where(k => k.Name.Equals(parts[0].Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    if (float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && !float.IsNaN(value))
                    {
                        key.Set(style, value);
                    }
                }
            }
            return style;
        }

        public void Save(string path)
        {
            var text = new StringBuilder("; A rival's driving style. The car sets how fast it can go; this sets how it's driven.\n");
            foreach (Key key in Keys)
            {
                text.Append("\n; ").Append(key.About).Append('\n').Append(key.Name).Append(" = ")
                    .Append(key.Get(this).ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Every profile in a folder, by name; the presets are written to it first where they're missing.</summary>
        public static List<Style> LoadAll(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (Style preset in Presets)
            {
                string path = Path.Combine(dir, preset.Name + ".ini");
                if (!File.Exists(path))
                {
                    preset.Save(path);
                }
            }
            return Directory.GetFiles(dir, "*.ini").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).Select(Load).ToList();
        }

        public override string ToString() => Name;
    }
}
