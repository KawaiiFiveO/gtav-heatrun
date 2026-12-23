using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars
{
    /// <summary>Text on the HUD for each rival on the player's road, the same way: who leads, and by how much. The rival furthest ahead is on top.</summary>
    sealed class AdvantageMeter
    {
        const int UpdateMs = 150;
        /// <summary>A rival stays this long after its road was last the player's, ms: junctions and ramps can look like other roads.</summary>
        const int KeepMs = 2000;
        /// <summary>Under this speed, m/s, the car's nose tells its direction.</summary>
        const float Moving = 8f;
        /// <summary>From the car to the name, and to the distance, share of the screen's width at size 1.</summary>
        const float Gap = 0.01f;
        static readonly Color Cars = Color.FromArgb(190, 190, 190), Leading = Color.FromArgb(150, 205, 255), Trails = Color.FromArgb(255, 150, 150);

        sealed class Entry
        {
            public Rival Rival;
            public float Lead;
            public int Seen;
        }

        readonly List<Entry> entries = new List<Entry>();
        int next;

        /// <summary>The rivals it has, and the player's lead over each, m; the furthest ahead first.</summary>
        public IEnumerable<(Rival Rival, float Lead)> Leads => entries.Select(e => (e.Rival, e.Lead));

        public void Update(int now, Ped player, Fleet fleet)
        {
            if (now < next)
            {
                return;
            }
            next = now + UpdateMs;
            Vehicle car = player.CurrentVehicle;
            if (!fleet.Config.Advantage || car == null || car.Driver != player)
            {
                entries.Clear();
                return;
            }
            string street = null;
            foreach (Rival rival in fleet.Rivals.Where(r => r.Wreck == null && r.Car.Exists()))
            {
                if (!(Lead(fleet.Human, car, rival, ref street) is float lead))
                {
                    continue;
                }
                Entry entry = entries.FirstOrDefault(e => e.Rival == rival);
                if (entry == null)
                {
                    entries.Add(entry = new Entry { Rival = rival });
                }
                entry.Lead = lead;
                entry.Seen = now;
            }
            entries.RemoveAll(e => now - e.Seen > KeepMs || e.Rival.Wreck != null || !fleet.Rivals.Contains(e.Rival));
            entries.Sort((a, b) => a.Lead.CompareTo(b.Lead));
        }

        public void Draw(Config config)
        {
            float y = config.AdvantageY;
            foreach (Entry e in entries)
            {
                float x = config.AdvantageX, size = config.AdvantageSize;
                foreach ((string text, Color color) in new[] { ("[" + e.Rival.CarName + "]", Cars), (e.Rival.Name.Length > 0 ? e.Rival.Name : "Rival", Color.White) })
                {
                    PlayerView.DrawText(text, x, y, size, color, false);
                    x += PlayerView.WidthOf(text, size) + Gap * size;
                }
                y += PlayerView.DrawText(Advantage.Text(e.Lead), x, y, size, Advantage.Ahead(e.Lead) ? Leading : Trails, false);
            }
        }

        /// <summary>street is the player's, once asked for.</summary>
        static float? Lead(HumanRoads roads, Vehicle car, Rival rival, ref string street)
        {
            Vector3 player = car.Position, way = WayOf(car), at = rival.Car.Position, theirs = WayOf(rival.Car);
            float? lead = Advantage.OnCourse(roads, player, way, at, theirs);
            Line road = rival.Road?.Road;
            if (lead == null && road != null)
            {
                lead = Advantage.OnLine(road, player, way, at);
            }
            if (lead != null || Vector3.Dot(way, theirs) < 0.5f)
            {
                return lead;
            }
            // Past the ends of the rival's known road: straight, on a street with the same name.
            street = street ?? GameApi.StreetName(player);
            if (street.Length == 0 || street != GameApi.StreetName(at))
            {
                return null;
            }
            Vector3 gap = player - at;
            return gap.Length() * (Vector3.Dot(gap, theirs) < 0f ? -1f : 1f);
        }

        static Vector3 WayOf(Vehicle car) => Flatland.Flat(car.Speed > Moving ? car.Velocity : car.ForwardVector);
    }
}
