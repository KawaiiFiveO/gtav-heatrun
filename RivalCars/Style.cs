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

        /// <summary>Cost factors for the path search.</summary>
        public float SideCost => 2f - 1.5f * Weaving;
        public float OncomingCost => 5f - 4.8f * Oncoming;

        static readonly (string Key, string About, float Low, float High, Func<Style, float> Get, Action<Style, float> Set)[] Keys =
        {
            ("Pace", "Share of the car's top speed used where the road is clear.", 0.3f, 1.1f, s => s.Pace, (s, v) => s.Pace = v),
            ("Cornering", "Share of the car's cornering used; 1 is a fast human lap.", 0.3f, 1.5f, s => s.Cornering, (s, v) => s.Cornering = v),
            ("Braking", "Share of the car's braking used; higher brakes later.", 0.3f, 1.2f, s => s.Braking, (s, v) => s.Braking = v),
            ("Clearance", "Space left beside vehicles where there's room, m.", 0.1f, 2.5f, s => s.Clearance, (s, v) => s.Clearance = v),
            ("Weaving", "How readily it changes position to gain a little, 0 to 1.", 0f, 1f, s => s.Weaving, (s, v) => s.Weaving = v),
            ("Oncoming", "How readily it uses the oncoming side, 0 to 1.", 0f, 1f, s => s.Oncoming, (s, v) => s.Oncoming = v),
            ("Drift", "How often and how far it slides in corners, 0 to 1.", 0f, 1f, s => s.Drift, (s, v) => s.Drift = v),
            ("Wander", "How far it strays from a perfect line where no laps were recorded; 1 is human.", 0f, 2f, s => s.Wander, (s, v) => s.Wander = v),
            ("CarHits", "Vehicles clipped per 10 km.", 0f, 20f, s => s.CarHits, (s, v) => s.CarHits = v),
            ("WallHits", "Walls brushed per 10 km.", 0f, 20f, s => s.WallHits, (s, v) => s.WallHits = v),
        };

        /// <summary>For players in supercars.</summary>
        public static Style[] Presets => new[]
        {
            new Style { Name = "smooth", Pace = 0.88f, Cornering = 0.75f, Braking = 0.6f, Clearance = 1.2f, Weaving = 0.15f, Oncoming = 0f, Drift = 0f, CarHits = 0f, WallHits = 0f },
            new Style { Name = "fast" },
            new Style { Name = "reckless", Pace = 1.03f, Cornering = 1.15f, Braking = 1f, Clearance = 0.3f, Weaving = 1f, Oncoming = 1f, Drift = 0.4f, CarHits = 2f, WallHits = 0.8f },
            new Style { Name = "drifter", Pace = 0.97f, Cornering = 0.95f, Braking = 0.8f, Clearance = 0.6f, Weaving = 0.5f, Oncoming = 0.4f, Drift = 1f, CarHits = 0.8f, WallHits = 0.8f },
        };

        public static Style Load(string path)
        {
            var style = new Style { Name = Path.GetFileNameWithoutExtension(path) };
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts = line.Split(new[] { '=' }, 2);
                if (parts.Length < 2 || line.TrimStart().StartsWith(";", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (var key in Keys.Where(k => k.Key.Equals(parts[0].Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    if (float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && !float.IsNaN(value))
                    {
                        key.Set(style, Math.Max(key.Low, Math.Min(key.High, value)));
                    }
                }
            }
            return style;
        }

        public void Save(string path)
        {
            var text = new StringBuilder("; A rival's driving style. The car sets how fast it can go; this sets how it's driven.\n");
            foreach (var key in Keys)
            {
                text.Append("\n; ").Append(key.About).Append('\n').Append(key.Key).Append(" = ")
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
