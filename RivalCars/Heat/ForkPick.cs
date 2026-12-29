using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>
    /// The choice of road at the forks of a duel: the first car at a line before a fork picks for both, the player by their side
    /// of the road. No game calls.
    /// </summary>
    sealed class ForkPick
    {
        /// <summary>The line is at least this far from the fork, m; a choice with less time before the line isn't given, s.</summary>
        const float Least = 150f, Room = 2f;
        /// <summary>This close to the middle of the road, m, the player's side stays as it was.</summary>
        const float Middle = 0.3f;

        readonly float time;
        /// <summary>Roads that end at forks that are picked, or give no choice.</summary>
        readonly HashSet<MapRoad> done = new HashSet<MapRoad>();
        MapRoad from;
        int side;

        /// <summary>time is from the line to the fork, s; 0 for no choices.</summary>
        public ForkPick(float time)
        {
            this.time = time;
        }

        /// <summary>The next fork, not picked yet; null for none.</summary>
        public ForkChoice? Open { get; private set; }

        /// <summary>The player is first, and picks.</summary>
        public bool Mine { get; private set; }

        /// <summary>-1 for the player on the left side of the road, 1 for the right.</summary>
        public int Side => side;

        /// <summary>From the first car to the line, m.</summary>
        public float ToLine { get; private set; }

        /// <summary>The first of the forks that's still to be picked, by the road that ends there; null for none.</summary>
        public MapRoad FirstOpen(IEnumerable<ForkChoice> ahead) => time > 0f ? ahead.Select(f => f.From).FirstOrDefault(r => !done.Contains(r)) : null;

        /// <summary>
        /// Call each frame. ahead has the forks ahead of the first car, own and other what's left on the route for the player and
        /// the rival, m, null for one off it, speeds are m/s, and beside is how far the player is right of the middle of the road, m.
        /// Gives the side in the frame one is picked, -1 or 1; null in others.
        /// </summary>
        public int? Update(IReadOnlyList<ForkChoice> ahead, float? own, float? other, float ownSpeed, float otherSpeed, float beside)
        {
            Open = null;
            done.RemoveWhere(r => !ahead.Any(f => f.From == r));
            if (ahead.Count == 0 || time <= 0f || (!own.HasValue && !other.HasValue))
            {
                return null;
            }
            ForkChoice next = ahead[0];
            Mine = own.HasValue && !(other < own);
            float speed = Mine ? ownSpeed : otherSpeed, far = (Mine ? own : other).Value - next.Left, line = Math.Max(Least, speed * time), needed = line + speed * Room;
            ToLine = far - line;
            if (next.From != from)
            {
                from = next.From;
                side = next.Side;
                if (far < needed)
                {
                    done.Add(from);
                }
            }
            side = Math.Abs(beside) > Middle ? Math.Sign(beside) : side;
            if (!done.Contains(from))
            {
                if (ToLine <= 0f)
                {
                    done.Add(from);
                    // The rival's is the road its route has.
                    return Mine ? side : next.Side;
                }
                Open = next;
            }
            for (int i = 1; i < ahead.Count && done.Contains(ahead[i - 1].From); i++)
            {
                if (ahead[i - 1].Left - ahead[i].Left < needed)
                {
                    done.Add(ahead[i].From);
                }
            }
            return null;
        }
    }
}
