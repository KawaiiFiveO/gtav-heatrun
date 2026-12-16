using System;
using System.Globalization;
using GTA.Math;

namespace RivalCars
{
    /// <summary>How far the player is ahead of a rival on the same road, the same way. No game calls.</summary>
    static class Advantage
    {
        /// <summary>Further to the side of the rival's road than this, m, or above or below it, is another road.</summary>
        const float Beside = 22f, Above = 8f;

        /// <summary>Along a recorded road; null when the two aren't on the same one. Ways are their directions of travel.</summary>
        public static float? OnCourse(HumanRoads roads, Vector3 player, Vector3 playerWay, Vector3 rival, Vector3 rivalWay)
        {
            Course course = roads.Find(player, playerWay, out int mine);
            if (course == null || roads.Find(rival, rivalWay, out int theirs) != course)
            {
                return null;
            }
            float gap = Along(course, player, mine) - Along(course, rival, theirs), length = course.Count * course.Step;
            return course.Closed ? gap - length * (float)Math.Round(gap / length) : gap;
        }

        static float Along(Course course, Vector3 at, int place)
        {
            Vector3 past = at - course.Points[place], way = course.Ways[place];
            return place * course.Step + past.X * way.X + past.Y * way.Y;
        }

        /// <summary>Along the rival's road as far as it's known, behind and ahead of the rival; null when the player isn't on it.</summary>
        public static float? OnLine(Line road, Vector3 player, Vector3 playerWay, Vector3 rival)
        {
            Spot mine = road.Locate(player);
            if (mine.Index == 0 || mine.Index >= road.Points.Length - 1 || Math.Abs(mine.Side) > Beside
                || Math.Abs(player.Z - road.Points[mine.Index].Z) > Above || Vector3.Dot(road.TangentAt(mine.Along), playerWay) < 0.5f)
            {
                return null;
            }
            return mine.Along - road.Locate(rival).Along;
        }

        /// <summary>Car and driver: [F50] Franklin.</summary>
        public static string Label(string car, string name) => car.Length > 0 ? "[" + car + "] " + name : name;

        /// <summary>The car's name in the game's language; its model's display name when the game has none, as for some add-on cars.</summary>
        public static string CarName(string localized, string display) =>
            string.IsNullOrWhiteSpace(localized) || localized == "NULL" ? display ?? "" : localized.Trim();

        /// <summary>+ with the player ahead: +85m.</summary>
        public static string Text(float lead) =>
            string.Format(CultureInfo.InvariantCulture, "{0}{1:0}m", Ahead(lead) ? "+" : "-", Math.Abs(lead));

        /// <summary>By the distance as it's shown: 0 is +0.</summary>
        public static bool Ahead(float lead) => lead > -0.5f;
    }
}
