using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RivalCars.Heat;

namespace RivalCars
{
    /// <summary>The recorded roads and the road map, read from a folder's files. No game calls, so it can be read on any thread.</summary>
    sealed class RoadData
    {
        public HumanRoads Human { get; private set; } = new HumanRoads();
        public RoadMap Map { get; private set; } = new RoadMap();
        /// <summary>For HeatRun's GPS.</summary>
        public StreetMap Streets { get; private set; } = new StreetMap();
        /// <summary>For the log.</summary>
        public List<string> Events { get; } = new List<string>();
        /// <summary>Files that couldn't be read, for a notification each; their roads are left out.</summary>
        public List<string> Unread { get; } = new List<string>();

        public static RoadData Read(string dir)
        {
            var data = new RoadData();
            data.Try("roads", "roads.csv or shortcuts.csv", () =>
            {
                HumanRoads human = HumanRoads.Load(Path.Combine(dir, "roads.csv"), Path.Combine(dir, "shortcuts.csv"));
                data.Human = human;
                return I($"{human.Courses.Count} recorded, {human.Streets.Count} shortcuts") + string.Concat(human.Courses.Select(c => I($", {c.Count * c.Step / 1000f:0.0} km with {c.Lines} lines")));
            });
            data.Try("road map", "roadmap.csv", () =>
            {
                RoadMap map = RoadMap.Load(Path.Combine(dir, "roadmap.csv"), data.Human);
                data.Map = map;
                return I($"{map.Roads.Count} roads, {map.Roads.Sum(r => r.Length) / 1000f:0.0} km");
            });
            data.Try("streets", "streets.csv", () =>
            {
                StreetMap streets = StreetMap.Load(Path.Combine(dir, "streets.csv"));
                data.Streets = streets;
                return I($"{streets.Arcs.Count} directions of roads, {streets.Arcs.Sum(a => a.Length) / 1000f:0} km");
            });
            return data;
        }

        void Try(string what, string files, Func<string> read)
        {
            try
            {
                Events.Add(what + ": " + read());
            }
            catch (Exception e) when (Unreadable(e))
            {
                Events.Add(what + ": not read, " + e.Message);
                Unread.Add(files);
            }
        }

        /// <summary>What a file that's missing, locked, cut off, or not in its format can give.</summary>
        static bool Unreadable(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is FormatException || e is OverflowException
            || e is IndexOutOfRangeException || e is ArgumentOutOfRangeException || e is NullReferenceException;

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
