using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>
    /// The choice of road at the forks of a duel or free race: the first car at a line before a fork picks for all, the player by
    /// their side of the road. No game calls.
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

        /// <summary>The one picked last.</summary>
        public ForkChoice Picked { get; private set; }

        /// <summary>The first car, by its number in others; -1 for the player.</summary>
        public int First { get; private set; } = -1;

        /// <summary>The player is first, and picks.</summary>
        public bool Mine => First < 0;

        /// <summary>-1 for the player on the left side of the road, 1 for the right.</summary>
        public int Side => side;

        /// <summary>From the first car to the line, m.</summary>
        public float ToLine { get; private set; }

        /// <summary>The first fork that's still to be picked, for a first car with left to go, m, by the road that ends there; null for none.</summary>
        public MapRoad FirstOpen(IEnumerable<ForkChoice> forks, float left) => time > 0f ? forks.Where(f => f.Left < left).Select(f => f.From).FirstOrDefault(r => !done.Contains(r)) : null;

        static float LineOf(float speed, float time) => Math.Max(Least, speed * time);

        /// <summary>From a car at a speed, m/s, to a fork, at least, for a choice, m; time is from the line to the fork, s.</summary>
        public static float Needed(float speed, float time) => LineOf(speed, time) + speed * Room;

        /// <summary>
        /// Call each frame. forks has those ahead of the last car, own is what's left on the route for the player, m, null off it,
        /// and beside how far they are right of the middle of the road, m; others has the rivals on the route. Speeds are m/s.
        /// Gives the side in the frame one is picked, -1 or 1; null in others.
        /// </summary>
        public int? Update(IReadOnlyList<ForkChoice> forks, float? own, float ownSpeed, float beside, IReadOnlyList<(float Left, float Speed)> others)
        {
            Open = null;
            // One that's picked stays so until every car is past it, also with the first one off the route.
            done.RemoveWhere(r => !forks.Any(f => f.From == r));
            if (time <= 0f || (!own.HasValue && others.Count == 0))
            {
                return null;
            }
            First = -1;
            float left = own ?? float.MaxValue, speed = ownSpeed;
            for (int i = 0; i < others.Count; i++)
            {
                if (others[i].Left < left)
                {
                    (left, speed, First) = (others[i].Left, others[i].Speed, i);
                }
            }
            List<ForkChoice> ahead = forks.Where(f => f.Left < left).ToList();
            if (ahead.Count == 0)
            {
                return null;
            }
            ForkChoice next = ahead[0];
            float far = left - next.Left, needed = Needed(speed, time);
            ToLine = far - LineOf(speed, time);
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
                    Picked = next;
                    // A rival's is the road its route has.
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
