using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>Keeps the GPS's turns from flickering. No game calls.</summary>
    sealed class TurnKeeper
    {
        List<GpsTurn> last = new List<GpsTurn>();
        /// <summary>From the turn that shows in the middle to the destination, m; null for none.</summary>
        float? shown;

        /// <summary>For no race, or another one.</summary>
        public void Forget() => last.Clear();

        /// <summary>A race's next turns; with found null, off its route for a moment, the last ones, closer by driven, m.</summary>
        public List<GpsTurn> Keep(List<GpsTurn> found, float driven)
        {
            last = found ?? last.Where(t => t.Distance > driven).Select(t => new GpsTurn { Distance = t.Distance - driven, Left = t.Left, Kind = t.Kind, Street = t.Street }).ToList();
            return last;
        }

        /// <summary>The next turn once it's within range, m, and from then on, as range changes with speed; null for none.</summary>
        public GpsRow? Next(GpsRow? turn, float range)
        {
            const float Same = 5f;
            bool shows = turn is GpsRow next && (next.Distance < range || (shown is float left && Math.Abs(next.Left - left) < Same));
            shown = shows ? turn.Value.Left : (float?)null;
            return shows ? turn : null;
        }
    }
}
