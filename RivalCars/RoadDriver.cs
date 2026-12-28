using System;
using System.Collections.Generic;
using System.Linq;
using GTA.Math;

namespace RivalCars
{
    /// <summary>A vehicle, or a fixed thing on the road, to avoid.</summary>
    readonly struct Obstacle
    {
        /// <summary>A vehicle's handle; below zero for fixed things.</summary>
        public readonly int Id;
        public readonly Vector3 Position, Velocity;
        public readonly float HalfWidth, HalfLength;
        /// <summary>Can be moved aside.</summary>
        public readonly bool Nudgeable;

        public Obstacle(int id, Vector3 position, Vector3 velocity, float halfWidth, float halfLength, bool nudgeable)
        {
            Id = id;
            Position = position;
            Velocity = velocity;
            HalfWidth = halfWidth;
            HalfLength = halfLength;
            Nudgeable = nudgeable;
        }

        /// <summary>Half of the width and length along a road that a standing vehicle takes up, by the way it faces; both ways are flat and of unit length.</summary>
        public static (float HalfWidth, float HalfLength) Turned(float halfWidth, float halfLength, Vector3 facing, Vector3 way)
        {
            float along = Math.Abs(Vector3.Dot(facing, way)), across = Math.Abs(Vector3.Dot(facing, Flatland.Right(way)));
            return (along * halfWidth + across * halfLength, along * halfLength + across * halfWidth);
        }
    }

    /// <summary>Room to drive in between walls, as offsets to the right of the road's line, m.</summary>
    readonly struct Room
    {
        public readonly float Left, Right;

        public Room(float left, float right)
        {
            Left = left;
            Right = right;
        }
    }

    /// <summary>A vehicle asked to move aside, positive to the right.</summary>
    readonly struct Nudge
    {
        public readonly int Id;
        public readonly float Side;

        public Nudge(int id, float side)
        {
            Id = id;
            Side = side;
        }
    }

    /// <summary>The car's motion for one frame.</summary>
    struct Motion
    {
        /// <summary>Flat, m/s; Climb is the road's, up.</summary>
        public Vector3 Velocity;
        public float Climb;
        /// <summary>rad/s, positive left.</summary>
        public float YawRate;
        /// <summary>Front wheels' angle, deg, positive left.</summary>
        public float Steering;
        /// <summary>Body's lean, rad, positive to the right.</summary>
        public float Lean;
        /// <summary>Along the road, m/s².</summary>
        public float Accel;
    }

    /// <summary>The road at one place. Offsets are to the right, m.</summary>
    struct RoadPlace
    {
        /// <summary>Own line, racing line, edges for a line, and middle of a two-way road.</summary>
        public float Line, Racing, Low, High, Middle;
        /// <summary>Speed at the cornering limit, m/s, and bend, 1/m, positive to the left.</summary>
        public float Corner, Bend;
        public bool OncomingFree;
        /// <summary>Whether laps were recorded here, and their slide, deg.</summary>
        public bool Recorded;
        public float Slide;
    }

    /// <summary>
    /// Drives a car along a road's nodes. Searches positions across the road over the next few seconds, with where traffic
    /// will be, for the path that loses least time; asks vehicles to move aside when there's no gap. Speed along the road
    /// keeps to the car's limits; sideways movement doesn't. No game calls.
    /// </summary>
    sealed class RoadDriver
    {
        /// <summary>The search: time between steps, s, their number, and the grid across the road, m.</summary>
        const float StepTime = 0.25f, Cell = 0.5f;
        const int Steps = 18, HalfCells = 44, Cells = 2 * HalfCells + 1;
        /// <summary>Sideways speed in cells per step, 2 m/s each, at most MaxRate, changing by MaxRateChange per step.</summary>
        const int MaxRate = 4, Rates = 2 * MaxRate + 1, MaxRateChange = 2;

        /// <summary>Costs. LostMeter is per meter lost; the others are per step.</summary>
        const float WallCost = 2000f, OncomingHit = 1200f, StoppedHit = 800f, SameWayHit = 400f, LostMeter = 0.5f, NudgeCost = 5f;
        const float NearCost = 5f, NearWall = 0.6f, RateCost = 0.15f, ChangeCost = 0.4f, LineCost = 0.06f, ShoulderCost = 0.3f, OncomingSide = 0.6f;
        const float KeepCost = 0.02f;
        /// <summary>The line costs this much more to leave with InLineWith.</summary>
        const float InLine = 5f;
        /// <summary>Per meter outside the part of the road the laps used: it can have dividers and poles the edges don't show.</summary>
        const float UnknownCost = 0.5f;
        const float UsedMargin = 1.2f;
        /// <summary>Space counted as contact beside a vehicle, and ahead and behind it, m.</summary>
        const float SideSpace = 0.35f, EndSpace = 1.5f;
        const float WallSpace = 0.35f;
        /// <summary>A vehicle going over the road at this speed at least, m/s, is seen this far to the side, m.</summary>
        const float LeastCrossing = 3f, CrossingReach = 80f;
        /// <summary>Never slows to less than this for what's ahead, m/s: wrong road data can't stop it, and it pushes past a jam.</summary>
        const float Crawl = 9f;
        /// <summary>Nudged vehicles: how fast and far they move, m/s and m, and how far ahead, m.</summary>
        const float NudgeSpeed = 1.6f, NudgeReach = 1.8f, NudgeRange = 140f;
        /// <summary>A path losing less than this, m, is taken with no search for a nudge.</summary>
        const float FineLoss = 8f;
        /// <summary>The racing line's distance from the room's and the player's side's edges, m.</summary>
        const float LineMargin = 0.5f;
        /// <summary>On roads with no laps: share of the racing line's reach to the sides, and how far inside a driver is in and
        /// before a curve, m, from a fit to recorded laps.</summary>
        const float RacingShare = 0.39f, InsideBias = 1.9f;
        /// <summary>The curve felt around a place, from behind to ahead, m.</summary>
        const int BiasBehind = 60, BiasAhead = 170;
        /// <summary>Wandering off a computed line, m.</summary>
        const float WanderReach = 1.5f;
        /// <summary>Over which the line eases from a recorded road to one with no laps, m.</summary>
        const float JoinEase = 120f;
        /// <summary>Slides smaller than this aren't drifts, deg; a drift is let go of while dodging faster than this, m/s.</summary>
        const float LeastSlide = 12f, DriftDodge = 2f;
        const float MaxSlide = 32f, MinDriftSpeed = 18f;
        /// <summary>A vehicle it would hit within this time is dodged by moving aside, s.</summary>
        const float DodgeTime = 3f;
        /// <summary>
        /// Wrong-side runs on two-way roads: each stretch this long, m, is one with a chance of the style's Oncoming times
        /// RunChance; moving over takes RunEase, m, and curves tighter than RunRadius, m, aren't used.
        /// </summary>
        const float RunLength = 700f, RunEase = 130f, RunRadius = 350f, RunChance = 0.6f;
        /// <summary>A misjudged vehicle looks this much farther to the side than it is, m.</summary>
        const float Misjudged = 0.9f;

        /// <summary>Furthest a style's Lane moves the line to a side, and its TurnIn along the road, m.</summary>
        const float LaneReach = 3.5f, TurnInReach = 25f;
        /// <summary>Radii between which FastCurves eases in, m.</summary>
        const float TightCurve = 150f, FastCurve = 400f;
        /// <summary>Distance after a curve over which a style's Throttle eases back to full, m.</summary>
        const float ThrottleRun = 250f;
        /// <summary>Most that cornering and braking vary with Consistency at 0, and the distance over which they do, m.</summary>
        const float VaryMost = 0.2f, VaryLength = 300f;
        /// <summary>With Pressure at 1 or -1 and the player close behind: change in pace, and in cornering and braking; and at -1, how many more mistakes.</summary>
        const float PressedPace = 0.05f, PressedCurves = 0.1f, PressedMistakes = 4f;

        /// <summary>Looks: the nose's turn into a dodge, as a multiple of the path's, and lean, rad per m/s².</summary>
        const float NoseTurn = 1.6f, LeanPerAccel = 0.006f, MaxLean = 0.07f;
        const float Wheelbase = 2.7f;
        /// <summary>Most the car's sideways speed changes, m/s²; above any curve's or dodge's.</summary>
        const float MaxSideAccel = 70f;

        struct PathPoint
        {
            public double Time;
            /// <summary>Offset to the right of the road's line, m, and cells per step moved off its own line to get there.</summary>
            public float Side;
            public int Rate;
            /// <summary>Offset from its line, m: the search moves across the road relative to it, so following it costs nothing.</summary>
            public float Off;
        }

        /// <summary>An obstacle relative to the road's line.</summary>
        struct Seen
        {
            public Obstacle What;
            public float Along, Side, Speed, SideSpeed;
            /// <summary>Going over the road, not along it.</summary>
            public bool Crossing;
        }

        readonly float halfWidth, halfLength;
        /// <summary>The car's limits, and the ones it keeps to now, with Pacing.</summary>
        readonly CarLimits unpaced;
        CarLimits car;
        readonly Style style;
        readonly List<PathPoint> path = new List<PathPoint>();
        readonly List<Nudge> nudges = new List<Nudge>();
        readonly float[,] cost = new float[Steps, Cells];
        readonly float[] total = new float[Cells * Rates], next = new float[Cells * Rates];
        readonly int[,] from = new int[Steps, Cells * Rates];
        readonly float[] ahead = new float[Steps + 1], old = new float[Steps + 1];

        readonly HumanRoads human;
        readonly LineMix mix;
        readonly Random random;
        readonly int seed;
        /// <summary>Vehicles being passed, by handle, and whether each is misjudged.</summary>
        readonly Dictionary<int, bool> judged = new Dictionary<int, bool>();

        float[] limit = Array.Empty<float>(), line = Array.Empty<float>(), slide = Array.Empty<float>(), throttle = Array.Empty<float>();
        bool wallMistake, inWay;
        double nextCarHit, nextWallHit, travelled, lastPlanned = -1, lastCurve = -1e6;
        float sliding;
        /// <summary>Share of a wrong-side run at each point, 0 to 1.</summary>
        float[] wrongSide = Array.Empty<float>();
        float[] usedLeft = Array.Empty<float>(), usedRight = Array.Empty<float>();
        Room[] room = Array.Empty<Room>();
        Lanes[] lanes = Array.Empty<Lanes>();
        /// <summary>The recorded road a planned route is on at each point, null for none, and a place on it near there.</summary>
        Course[] courses = Array.Empty<Course>();
        int[] hints = Array.Empty<int>();
        /// <summary>By point, for Place.</summary>
        float[] racingLine = Array.Empty<float>(), lowest = Array.Empty<float>(), highest = Array.Empty<float>(), bending = Array.Empty<float>(), corner = Array.Empty<float>(), lapSlide = Array.Empty<float>(), middles = Array.Empty<float>();
        bool[] oncomingFree = Array.Empty<bool>(), recorded = Array.Empty<bool>();
        float speed = -1f, targetSpeed = float.MaxValue, sideAccel;

        /// <summary>human can have no roads. seed makes the rival's own mix of lines, drifts, and mistakes.</summary>
        public RoadDriver(float halfWidth, float halfLength, CarLimits car, Style style, HumanRoads human, int seed)
        {
            this.human = human;
            this.seed = seed;
            mix = new LineMix(seed, style.RacingLine);
            random = new Random(seed);
            nextCarHit = Until(style.CarHits);
            nextWallHit = Until(style.WallHits);
            this.halfWidth = halfWidth;
            this.halfLength = halfLength;
            unpaced = car;
            this.car = car;
            this.style = style;
        }

        /// <summary>Factor for its speeds in curves, such as in rain; it brakes sooner for them.</summary>
        public float Pacing = 1f;
        /// <summary>More acceleration and top speed, as a share, for police that catch up.</summary>
        public float Boost;
        /// <summary>Highest speed set from outside, m/s, such as while braking for radar.</summary>
        public float Cap = float.MaxValue;
        /// <summary>The player is close behind, 0 to 1.</summary>
        public float Pressed { get; set; }
        /// <summary>Keeps in line with this point, such as the player's car, in place of its own line; null for none.</summary>
        public Vector3? InLineWith { get; set; }
        public Line Road { get; private set; }
        public IReadOnlyList<Nudge> Nudges => nudges;
        /// <summary>What sets the speed: pace, curve, a wall, or a vehicle, with its handle.</summary>
        public string LimitedBy { get; private set; } = "";
        public float Limit { get; private set; }
        /// <summary>Offset from the planned path, m.</summary>
        public float Error { get; private set; }
        /// <summary>Offset to the right of the road's line, m.</summary>
        public float Side { get; private set; }
        /// <summary>No path without contact was found.</summary>
        public bool Blocked { get; private set; }
        /// <summary>On a recorded road.</summary>
        public bool OnCourse { get; private set; }
        /// <summary>The recorded line it's on, by its largest share; empty on other roads.</summary>
        public string Following { get; private set; } = "";
        /// <summary>On a wrong-side run now.</summary>
        public bool WrongSide { get; private set; }
        /// <summary>The slide shown now, deg.</summary>
        public float Sliding => sliding;
        /// <summary>It moves aside for a vehicle in its way.</summary>
        public bool Dodging { get; private set; }

        /// <summary>
        /// Plans the path; call about 10 times a second. measure gives the room at a point of the road, from its position,
        /// direction, lanes, and distance ahead. With planned, the nodes are a RoutePlan's, and say where recorded roads are;
        /// otherwise, the nearest one is used.
        /// </summary>
        public void Plan(double now, IReadOnlyList<RoadNode> nodes, Vector3 position, Vector3 velocity, List<Obstacle> traffic,
            Func<Vector3, Vector3, Lanes, float, Room> measure, bool planned = false)
        {
            if (!Look(now, nodes, position, velocity, measure, planned, out Spot here))
            {
                return;
            }
            PathPoint start = Start(now, here.Side, out int kept);
            for (int i = 1; i <= Steps; i++)
            {
                old[i] = OldSide(start.Time + i * StepTime);
            }
            float wait = (float)(start.Time - now);
            List<Seen> seen = See(traffic, here.Along);
            Misjudge(seen, here.Along);

            float full = Roll(here.Along, wait, float.MaxValue);
            float bestCost = float.MaxValue, bestTarget = float.MaxValue;
            int bestNudge = 0;
            List<PathPoint> best = null;
            foreach (float target in new[] { float.MaxValue, Math.Max(Crawl, speed), Math.Max(Crawl, speed * 0.85f), Math.Max(Crawl, speed * 0.7f), Math.Max(Crawl, speed * 0.5f), Math.Max(Crawl, speed * 0.25f) })
            {
                float lost = full - Roll(here.Along, wait, target);
                if (lost * LostMeter < bestCost)
                {
                    Try(seen, start, wait, here.Along, target, 0, lost * LostMeter, ref bestCost, ref bestTarget, ref bestNudge, ref best);
                }
            }
            if (bestCost > FineLoss * LostMeter + 4f)
            {
                foreach (int way in new[] { 1, -1 })
                {
                    foreach (float target in new[] { float.MaxValue, speed * 0.85f })
                    {
                        float lost = full - Roll(here.Along, wait, target);
                        Try(seen, start, wait, here.Along, target, way, NudgeCost + lost * LostMeter, ref bestCost, ref bestTarget, ref bestNudge, ref best);
                    }
                }
            }
            Blocked = bestCost >= SameWayHit * 0.5f;
            targetSpeed = bestTarget;
            path.RemoveRange(kept, path.Count - kept);
            path.AddRange(best);
            Roll(here.Along, wait, bestTarget);
            SetNudges(seen, bestNudge, wait, here.Along);
            Explain(seen, here.Along);
            inWay = seen.Exists(s => IsInWay(s, here));
            if (wallMistake && travelled > nextWallHit + 400f)
            {
                wallMistake = false;
                nextWallHit = Until(style.WallHits);
            }
            wallMistake |= travelled > nextWallHit;
        }

        /// <summary>Reads the road for Place, for a car driven by someone else. False with no road.</summary>
        public bool Study(double now, IReadOnlyList<RoadNode> nodes, Vector3 position, Vector3 velocity, Func<Vector3, Vector3, Lanes, float, Room> measure, bool planned)
        {
            speed = Flatland.Flatten(velocity).Length();
            return Look(now, nodes, position, velocity, measure, planned, out _);
        }

        public RoadPlace Place(float along)
        {
            int i = Index(along);
            return new RoadPlace
            {
                Line = LineAt(along),
                Racing = racingLine[i],
                Low = lowest[i],
                High = highest[i],
                Middle = middles[i],
                Corner = corner[i],
                Bend = bending[i],
                OncomingFree = oncomingFree[i],
                Recorded = recorded[i],
                Slide = lapSlide[i],
            };
        }

        /// <summary>Finds the road, its edges, and the line and speeds along it.</summary>
        bool Look(double now, IReadOnlyList<RoadNode> nodes, Vector3 position, Vector3 velocity, Func<Vector3, Vector3, Lanes, float, Room> measure, bool planned, out Spot here)
        {
            here = default;
            car = unpaced.InCurves(Pacing).Boosted(Boost);
            if (!planned)
            {
                Course course = human.Find(position, Flatland.Flat(velocity), out int place);
                OnCourse = course != null && (course.Closed || (course.Count - place) * course.Step > 300f);
                if (OnCourse)
                {
                    // The recorded road takes the place of the game's nodes, which jump sideways where lanes change.
                    nodes = Places(course, place);
                }
            }
            if (nodes.Count < 3)
            {
                return false;
            }
            var centers = new List<Vector3>();
            foreach (RoadNode node in nodes)
            {
                centers.Add(node.Position);
            }
            var road = new Line(centers);
            here = road.Locate(position);
            if (Road != null)
            {
                // The path keeps its place as the road's line changes.
                float moved = here.Side - Road.Locate(position).Side;
                for (int i = 0; i < path.Count; i++)
                {
                    PathPoint p = path[i];
                    p.Side += moved;
                    path[i] = p;
                }
            }
            Road = road;
            if (speed < 0f)
            {
                speed = Flatland.Flatten(velocity).Length();
            }
            float since = lastPlanned < 0 ? 0f : (float)Math.Max(0, Math.Min(0.5, now - lastPlanned));
            lastPlanned = now;
            travelled += speed * since;
            if (style.Pressure < 0f)
            {
                double sooner = speed * since * PressedMistakes * -style.Pressure * Pressed;
                nextCarHit -= sooner;
                nextWallHit -= sooner;
            }
            Survey(nodes, here.Along, measure);
            if (planned)
            {
                OnCourse = courses[here.Index] != null;
            }
            SetLine(here.Along, planned);
            return true;
        }

        /// <summary>A recorded road as nodes, from a little behind a place to past the furthest the car can plan.</summary>
        static List<RoadNode> Places(Course course, int place)
        {
            const int Every = 4, Behind = 16, Ahead = 130;
            var nodes = new List<RoadNode>();
            for (int i = place - Behind; i <= place + Ahead; i += Every)
            {
                if (!course.Closed && (i < 0 || i >= course.Count))
                {
                    continue;
                }
                int at = course.Wrap(i);
                nodes.Add(new RoadNode(course.Points[at], course.Ways[at], RoadNode.HighwayFlag).With(Lanes.Between(course.Left[at], course.Right[at], course.TwoWay[at])));
            }
            return nodes;
        }

        /// <summary>The path's next point, where the new search starts; kept is how many points stay.</summary>
        PathPoint Start(double now, float side, out int kept)
        {
            while (path.Count > 2 && path[1].Time < now - StepTime)
            {
                path.RemoveAt(0);
            }
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i].Time >= now)
                {
                    kept = i + 1;
                    return path[i];
                }
            }
            path.Clear();
            var start = new PathPoint { Time = now, Side = side };
            path.Add(start);
            kept = 1;
            return start;
        }

        /// <summary>Lanes, recorded road, and room at each point of the road's line.</summary>
        void Survey(IReadOnlyList<RoadNode> nodes, float along, Func<Vector3, Vector3, Lanes, float, Room> measure)
        {
            int n = Road.Points.Length;
            lanes = new Lanes[n];
            room = new Room[n];
            courses = new Course[n];
            hints = new int[n];
            int at = 0;
            for (int node = 0; node < nodes.Count; node++)
            {
                // Lanes at a node are those of the link before it.
                int to = node == nodes.Count - 1 ? n - 1 : Math.Min(n - 1, Math.Max(at, (int)(Road.Locate(nodes[node].Position).Along / Line.Step)));
                for (; at <= to; at++)
                {
                    lanes[at] = nodes[node].Lanes;
                    courses[at] = node > 0 && nodes[node - 1].Course == nodes[node].Course ? nodes[node].Course : null;
                    hints[at] = nodes[node].Place;
                }
            }
            float reach = speed * (Steps + 2) * StepTime + 60f;
            for (int i = 0; i < n; i++)
            {
                float d = i * Line.Step - along;
                room[i] = d < -15f || d > reach ? new Room(-50f, 50f)
                    : i % 2 == 1 && d > -10f ? room[i - 1]
                    : measure(Road.Points[i], Road.Tangents[i], lanes[i], d);
            }
        }

        /// <summary>Distance to the next mistake, m, at a rate per 10 km.</summary>
        double Until(float rate) => travelled + (rate <= 0f ? 1e12 : -Math.Log(1.0 - random.NextDouble()) * 10000.0 / rate);

        /// <summary>When a mistake is due, the next vehicle passed looks farther to the side than it is.</summary>
        void Misjudge(List<Seen> seen, float along)
        {
            for (int i = 0; i < seen.Count; i++)
            {
                Seen s = seen[i];
                float gap = s.Along - along;
                if (gap < -20f)
                {
                    judged.Remove(s.What.Id);
                    continue;
                }
                if (!judged.TryGetValue(s.What.Id, out bool wrong))
                {
                    if (gap > 70f || gap < 5f || s.Speed < -2f || s.What.Id < 0)
                    {
                        continue;
                    }
                    wrong = travelled > nextCarHit;
                    judged[s.What.Id] = wrong;
                    if (wrong)
                    {
                        nextCarHit = Until(style.CarHits);
                    }
                }
                if (wrong)
                {
                    s.Side += s.Side > Side ? Misjudged : -Misjudged;
                    seen[i] = s;
                }
            }
            if (judged.Count > 400)
            {
                judged.Clear();
            }
        }

        /// <summary>
        /// The line it'd take with no traffic: its mix of recorded ones, or on other roads, the racing line as a person would
        /// drive it. Sets the speed at each point that still allows slowing for every curve after it, and slides.
        /// </summary>
        void SetLine(float along, bool planned)
        {
            int n = Road.Points.Length;
            LinePlace[] places = FindPlaces(along, planned);
            SetEdges(places, out float[] low, out float[] high);
            float[] racing = RacingLine.Solve(Road, low, high);
            line = new float[n];
            for (int i = 0; i < n; i++)
            {
                line[i] = places[i].Found ? Across(i, places[i].Point) : Habit(i, racing[i], low[i], high[i], along);
                // A recorded line can use a bit more than the lane data's side, but not a wall.
                line[i] = Math.Max(room[i].Left + halfWidth, Math.Min(room[i].Right - halfWidth, line[i]));
            }
            EaseJoins(places, low, high);
            KeepHabits(low, high);
            TakeWrongSide(places, along);
            for (int i = 0; style.RacingLine > 0f && i < n; i++)
            {
                // It's on the racing line where the laps weren't, too.
                usedLeft[i] += (Math.Min(usedLeft[i], line[i] - UsedMargin) - usedLeft[i]) * style.RacingLine;
                usedRight[i] += (Math.Max(usedRight[i], line[i] + UsedMargin) - usedRight[i]) * style.RacingLine;
            }
            if (InLineWith.HasValue)
            {
                float side = Road.Locate(InLineWith.Value).Side;
                for (int i = 0; i < n; i++)
                {
                    line[i] = Math.Max(low[i], Math.Min(high[i], side));
                    wrongSide[i] = 0f;
                }
            }
            if (places.Any(p => p.Found))
            {
                line = Ease(Ease(line));
            }
            racingLine = racing;
            lowest = low;
            highest = high;
            bending = RacingLine.Bends(Road, line);
            SetSpeeds(places, along);
        }

        /// <summary>The place on a recorded road at each point, and Following.</summary>
        LinePlace[] FindPlaces(float along, bool planned)
        {
            int n = Road.Points.Length, place = 0;
            var places = new LinePlace[n];
            Course course = null;
            Following = "";
            for (int i = 0; human.Courses.Count > 0 && i < n; i++)
            {
                Vector3 way = Road.Tangents[i];
                if (planned && courses[i] != course)
                {
                    course = courses[i];
                    place = hints[i] - 1;
                }
                if (course != null)
                {
                    // Carries on along the course; places on it are as far apart as the road's points, but not in step.
                    place = course.Wrap(place + 1);
                    int near = place;
                    // A node's place is up to 4 ahead of the road's point.
                    for (int d = planned ? -5 : -2; d <= 2; d++)
                    {
                        int other = course.Wrap(place + d);
                        near = Flat2(course.Points[other] - Road.Points[i]) < Flat2(course.Points[near] - Road.Points[i]) ? other : near;
                    }
                    place = near;
                    if (Flat2(course.Points[place] - Road.Points[i]) > 25f * 25f || Vector3.Dot(course.Ways[place], way) < 0.7f)
                    {
                        course = null;
                    }
                }
                if (!planned && course == null && i % 4 == 0)
                {
                    course = human.Find(Road.Points[i], way, out place);
                }
                if (course != null)
                {
                    places[i] = mix.At(course, place);
                    if (Following.Length == 0 && i * Line.Step >= along)
                    {
                        float[] shares = mix.Shares(course, place);
                        int most = 0;
                        for (int l = 1; l < shares.Length; l++)
                        {
                            most = shares[l] > shares[most] ? l : most;
                        }
                        Following = FormattableString.Invariant($"{course.Names[most]} {shares[most] * 100f:0}%");
                    }
                }
            }
            return places;
        }

        /// <summary>The edges for the line at each point, and the part of the road the laps used; also narrows the room to a recorded road's edges.</summary>
        void SetEdges(LinePlace[] places, out float[] low, out float[] high)
        {
            int n = places.Length;
            float edge = halfWidth + LineMargin;
            low = new float[n];
            high = new float[n];
            usedLeft = new float[n];
            usedRight = new float[n];
            for (int i = 0; i < n; i++)
            {
                usedLeft[i] = places[i].Found ? Across(i, places[i].UsedLeft) - UsedMargin : -100f;
                usedRight[i] = places[i].Found ? Across(i, places[i].UsedRight) + UsedMargin : 100f;
                Lanes l = lanes[i];
                float left = l.TwoWay ? l.Middle : l.First - Lanes.Width / 2f, right = l.Last + Lanes.Width / 2f;
                if (places[i].Found)
                {
                    // Measured while driving there, and better than lane data.
                    left = Across(i, places[i].Left);
                    right = Across(i, places[i].Right);
                    room[i] = new Room(places[i].TwoWay ? Math.Min(room[i].Left, left) : Math.Max(room[i].Left, left - 0.5f),
                        room[i].Right < right - 4f ? right + 0.3f : Math.Max(right + 0.3f, Math.Min(room[i].Right, right + 1.5f)));
                }
                low[i] = Math.Max(room[i].Left, left) + edge;
                high[i] = Math.Min(room[i].Right, right) - edge;
                if (high[i] < low[i])
                {
                    low[i] = high[i] = (low[i] + high[i]) / 2f;
                }
            }
        }

        /// <summary>The speed at each point of the line that still allows slowing for every curve after it, the throttle out of curves, and slides.</summary>
        void SetSpeeds(LinePlace[] places, float along)
        {
            int n = line.Length;
            float hard = 1f + PressedCurves * style.Pressure * Pressed;
            float grip = car.Grip * style.Cornering * hard, brake = car.Brake * style.Braking * hard;
            float[] bends = bending;
            corner = new float[n];
            lapSlide = new float[n];
            recorded = new bool[n];
            limit = new float[n];
            var curve = new bool[n];
            for (int i = n - 1; i >= 0; i--)
            {
                float bend = Math.Abs(bends[i]), vary = Vary(places[i].Found ? places[i].Along : travelled + i * Line.Step - along);
                // Left curves are positive. Eased in, as a straight has a bit of both.
                float side = 1f + ((bends[i] > 0f ? style.LeftCurves : style.RightCurves) - 1f) * Math.Min(1f, bend * 1000f);
                float used = grip * side * vary * (1f + (style.FastCurves - 1f) * Fastness(bend));
                float most = bend < 0.0002f ? 200f : (float)Math.Sqrt(used * 1.1f / bend);
                if (places[i].Found && places[i].Speed > 0f)
                {
                    // As hard as the recorded car was driven there, for this car's grip.
                    most = Math.Min(most, places[i].Speed * (float)Math.Sqrt(used / places[i].Grip));
                }
                else if (!places[i].Found && bend >= 0.0002f)
                {
                    most = Math.Min(most, (float)Math.Sqrt(used * (style.RacingLine + (1f - style.RacingLine) * ShareOfGrip(1f / bend)) / bend));
                }
                corner[i] = most;
                recorded[i] = places[i].Found;
                lapSlide[i] = places[i].Slide;
                limit[i] = most;
                curve[i] = most < Pace;
                if (i + 1 < n)
                {
                    limit[i] = Math.Min(limit[i], (float)Math.Sqrt(limit[i + 1] * limit[i + 1] + 2f * brake * vary * Line.Step));
                }
            }
            SetThrottle(curve, along);
            SetSlides(places, bends);
        }

        /// <summary>
        /// Where a recorded road starts or ends, the line on the other side of it starts from the recorded one, and eases to
        /// its own. Between two recorded roads, the one that's not a shortcut's does.
        /// </summary>
        void EaseJoins(LinePlace[] places, float[] low, float[] high)
        {
            int n = line.Length, over = (int)(JoinEase / Line.Step);
            for (int i = 1; i < n; i++)
            {
                Course before = places[i - 1].Course, after = places[i].Course;
                if (before == after)
                {
                    continue;
                }
                bool back = before == null || (after != null && after.Street);
                int step = back ? -1 : 1, first = back ? i - 1 : i;
                float jump = line[first - step] - line[first];
                for (int k = 0; k < over && first + k * step >= 0 && first + k * step < n && places[first + k * step].Course == (back ? before : after); k++)
                {
                    int j = first + k * step;
                    float part = 1f - k / (float)over;
                    line[j] = Math.Max(low[j], Math.Min(high[j], line[j] + jump * part * part * (3f - 2f * part)));
                }
            }
        }

        /// <summary>Moves the line to the side the style likes, within what the laps used, and along the road for an early or late turn-in.</summary>
        void KeepHabits(float[] low, float[] high)
        {
            int n = line.Length;
            for (int i = 0; style.Lane != 0f && i < n; i++)
            {
                float to = style.Lane > 0f ? Math.Min(high[i], usedRight[i] - UsedMargin) : Math.Max(low[i], usedLeft[i] + UsedMargin);
                float gap = (to - line[i]) * Math.Sign(style.Lane);
                line[i] += Math.Max(0f, Math.Min(LaneReach, gap)) * style.Lane;
            }
            if (style.TurnIn == 0f)
            {
                return;
            }
            var moved = new float[n];
            for (int i = 0; i < n; i++)
            {
                float from = Math.Max(0f, Math.Min(n - 1.001f, i + style.TurnIn * TurnInReach / Line.Step));
                int at = (int)from;
                float side = line[at] + (line[at + 1] - line[at]) * (from - at);
                // Where the line itself is past the edges, it's no further out.
                moved[i] = Math.Max(Math.Min(low[i], line[i]), Math.Min(Math.Max(high[i], line[i]), side));
            }
            line = moved;
        }

        /// <summary>Share of the car's acceleration used at each point: the style's Throttle in curves, easing to 1 after them.</summary>
        void SetThrottle(bool[] curve, float along)
        {
            throttle = new float[curve.Length];
            double last = lastCurve;
            for (int i = 0; i < curve.Length; i++)
            {
                double at = travelled + i * Line.Step - along;
                last = curve[i] ? at : last;
                if (curve[i] && at <= travelled)
                {
                    lastCurve = Math.Max(lastCurve, at);
                }
                throttle[i] = style.Throttle + (1f - style.Throttle) * (float)Math.Max(0.0, Math.Min(1.0, (at - last) / ThrottleRun));
            }
        }

        /// <summary>0 for tight to 1 for fast, by bend, 1/m.</summary>
        public static float Fastness(float bend) => Math.Max(0f, Math.Min(1f, (1f / Math.Max(1e-5f, bend) - TightCurve) / (FastCurve - TightCurve)));

        /// <summary>Factor for cornering and braking at a place, the rival's own there.</summary>
        float Vary(double at)
        {
            if (style.Consistency >= 1f)
            {
                return 1f;
            }
            double knot = Math.Floor(at / VaryLength);
            float part = (float)(at / VaryLength - knot), a = Chance(new Vector3((float)knot, 0f, 0f), 1f, 4), b = Chance(new Vector3((float)knot + 1f, 0f, 0f), 1f, 4);
            part = part * part * (3f - 2f * part);
            return 1f + (1f - style.Consistency) * VaryMost * (2f * (a + (b - a) * part) - 1f);
        }

        /// <summary>
        /// Moves the line to the oncoming side for some stretches of two-way road, chosen at random but the same each time
        /// they're asked for. Traffic still comes first: the path leaves the line to dodge.
        /// </summary>
        void TakeWrongSide(LinePlace[] places, float along)
        {
            int n = line.Length;
            wrongSide = new float[n];
            oncomingFree = new bool[n];
            middles = new float[n];
            // Distance to the nearest place it can't be used, from both ends.
            var room = new float[n];
            for (int pass = 0; pass < 2; pass++)
            {
                float free = RunEase;
                for (int k = 0; k < n; k++)
                {
                    int i = pass == 0 ? k : n - 1 - k;
                    bool two = places[i].Found ? places[i].TwoWay && !places[i].Course.Street : lanes[i].TwoWay;
                    float left = this.room[i].Left, middle = places[i].Found ? Across(i, places[i].Left) : lanes[i].Middle;
                    bool usable = two && left < middle - Lanes.Width + 0.6f && Math.Abs(Road.Curvature[i]) < 1f / RunRadius;
                    oncomingFree[i] = usable;
                    middles[i] = middle;
                    free = usable ? Math.Min(RunEase, free + Line.Step) : 0f;
                    room[i] = pass == 0 ? free : Math.Min(room[i], free);
                }
            }
            for (int i = 0; style.Oncoming > 0f && i < n; i++)
            {
                double at = places[i].Found ? places[i].Along : travelled + i * Line.Step - along;
                int stretch = (int)Math.Floor(at / RunLength);
                if (room[i] <= 0f || new Random(unchecked(seed * 31 + stretch * 7907)).NextDouble() >= style.Oncoming * RunChance)
                {
                    continue;
                }
                float into = (float)(at - stretch * (double)RunLength), edge = Math.Min(into, RunLength - into);
                float part = Math.Min(1f, Math.Min(edge, room[i]) / RunEase);
                part = part * part * (3f - 2f * part);
                float middle = places[i].Found ? Across(i, places[i].Left) : lanes[i].Middle;
                line[i] += (middle - Lanes.Width / 2f - line[i]) * part;
                usedLeft[i] = Math.Min(usedLeft[i], line[i] - UsedMargin);
                wrongSide[i] = part;
            }
        }

        static float Flat2(Vector3 v) => v.X * v.X + v.Y * v.Y;

        /// <summary>A point's offset to the right of the road's line at i, m.</summary>
        float Across(int i, Vector3 point)
        {
            Vector3 right = Flatland.Right(Road.Tangents[i]), gap = point - Road.Points[i];
            return gap.X * right.X + gap.Y * right.Y;
        }

        static float[] Ease(float[] values)
        {
            var result = new float[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                int reach = Math.Min(3, Math.Min(i, values.Length - 1 - i));
                float sum = 0f;
                for (int j = i - reach; j <= i + reach; j++)
                {
                    sum += values[j];
                }
                result[i] = sum / (2 * reach + 1);
            }
            return result;
        }

        /// <summary>The racing line as a person drives it: less of its reach, inside earlier, and wandering.</summary>
        float Habit(int i, float racing, float low, float high, float along)
        {
            int from = Math.Max(0, i - (int)(BiasBehind / Line.Step)), to = Math.Min(Road.Points.Length - 1, i + (int)(BiasAhead / Line.Step));
            float bend = 0f;
            for (int j = from; j <= to; j++)
            {
                bend += Math.Max(-1f, Math.Min(1f, Road.Curvature[j] * 300f));
            }
            bend /= to - from + 1;
            double at = travelled + i * Line.Step - along;
            float wander = (float)(Math.Sin(at / 47.0 + seed % 17) * 0.4 + Math.Sin(at / 29.0 + seed % 11) * 0.25 + Math.Sin(at / 83.0 + seed % 23) * 0.5);
            float middle = (low + high) / 2f;
            // Left curves are positive, and their inside is to the left.
            float side = middle + RacingShare * (racing - middle) - InsideBias * bend + style.Wander * WanderReach * wander;
            side += (racing - side) * style.RacingLine;
            return Math.Max(low, Math.Min(high, side));
        }

        /// <summary>The share of a car's grip people use in a curve of a radius, m, when nothing else limits them, from recorded laps.</summary>
        static float ShareOfGrip(float radius)
        {
            float[] radii = { 200f, 325f, 550f, 1100f }, shares = { 0.95f, 0.77f, 0.61f, 0.41f };
            if (radius <= radii[0])
            {
                return shares[0];
            }
            for (int i = 1; i < radii.Length; i++)
            {
                if (radius < radii[i])
                {
                    return shares[i - 1] + (shares[i] - shares[i - 1]) * (radius - radii[i - 1]) / (radii[i] - radii[i - 1]);
                }
            }
            return shares[shares.Length - 1];
        }

        /// <summary>A number from 0 to 1 that's this rival's own at a place, the same each time it's asked.</summary>
        float Chance(Vector3 at, float size, int salt)
        {
            unchecked
            {
                int h = seed * 486187739 + salt;
                h = (h ^ (int)Math.Floor(at.X / size)) * 16777619;
                h = (h ^ (int)Math.Floor(at.Y / size)) * 16777619;
                h ^= h >> 13;
                h *= 1540483477;
                h ^= h >> 15;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>
        /// Drifts: where a recorded lap slid, at its angle, and in other tight curves, at a typical one. The style's Drift is
        /// the share of them shown, and scales their angle.
        /// </summary>
        void SetSlides(LinePlace[] places, float[] bends)
        {
            int n = Road.Points.Length;
            slide = new float[n];
            if (style.Drift <= 0f)
            {
                return;
            }
            float size = 0.6f + 0.4f * style.Drift;
            for (int i = 0; i < n; i++)
            {
                if (!places[i].Found || Math.Abs(places[i].Slide) < LeastSlide)
                {
                    continue;
                }
                int from = i, peak = i;
                while (i + 1 < n && places[i + 1].Found && Math.Abs(places[i + 1].Slide) >= LeastSlide * 0.5f)
                {
                    i++;
                    peak = Math.Abs(places[i].Slide) > Math.Abs(places[peak].Slide) ? i : peak;
                }
                if (Chance(Road.Points[peak], 60f, 1) < style.Drift * 1.1f)
                {
                    for (int j = from; j <= i; j++)
                    {
                        slide[j] = places[j].Slide * size;
                    }
                }
            }
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(bends[i]) < 1f / 400f)
                {
                    continue;
                }
                int from = i, peak = i;
                bool already = slide[i] != 0f;
                while (i + 1 < n && bends[i + 1] * bends[from] > 0f && Math.Abs(bends[i + 1]) >= 1f / 400f)
                {
                    i++;
                    already |= slide[i] != 0f;
                    peak = Math.Abs(bends[i]) > Math.Abs(bends[peak]) ? i : peak;
                }
                // The loop's slides were in 29% of tight curves' length, and 7% of wider ones'.
                float share = Math.Abs(bends[peak]) > 1f / 250f ? 0.8f : 0.25f;
                if (already || i - from < 4 || Chance(Road.Points[peak], 60f, 2) >= style.Drift * share)
                {
                    continue;
                }
                float angle = (16f + 10f * Chance(Road.Points[peak], 60f, 3)) * size * Math.Sign(bends[peak]);
                for (int j = from; j <= i; j++)
                {
                    slide[j] = angle * Math.Min(1f, 1.3f * (float)Math.Sin(Math.PI * (j - from + 1) / (i - from + 2)));
                }
            }
        }

        float Pace => Math.Min(Cap, car.Top * style.Pace * (1f + PressedPace * style.Pressure * Pressed));

        int Index(float along) => Math.Max(0, Math.Min(limit.Length - 1, (int)(along / Line.Step + 0.5f)));

        /// <summary>Fills where the car is along the road at each step, aiming for target speed; gives the last.</summary>
        float Roll(float along, float wait, float target)
        {
            float v = speed;
            const int Parts = 2;
            for (float t = 0f; t < wait; t += 0.05f)
            {
                float dt = Math.Min(0.05f, wait - t);
                v = NextSpeed(v, along, target, dt);
                along += v * dt;
            }
            ahead[0] = along;
            for (int i = 1; i <= Steps; i++)
            {
                for (int part = 0; part < Parts; part++)
                {
                    v = NextSpeed(v, along, target, StepTime / Parts);
                    along += v * StepTime / Parts;
                }
                ahead[i] = along;
            }
            return along;
        }

        float NextSpeed(float v, float along, float target, float dt)
        {
            float goal = Math.Min(target, Math.Min(Pace, limit[Index(along)]));
            return Math.Max(0f, v + Math.Max(-car.Brake * dt, Math.Min(car.AccelAt(v) * throttle[Index(along)] * dt, goal - v)));
        }

        List<Seen> See(List<Obstacle> traffic, float along)
        {
            var seen = new List<Seen>();
            foreach (Obstacle o in traffic)
            {
                Spot at = Road.Locate(o.Position);
                Vector3 t = Road.TangentAt(at.Along), r = Flatland.Right(t);
                float ahead = o.Velocity.X * t.X + o.Velocity.Y * t.Y, across = o.Velocity.X * r.X + o.Velocity.Y * r.Y;
                // On its way over the road, as at a junction, rather than along it.
                bool crossing = Math.Abs(across) > LeastCrossing && Math.Abs(across) > Math.Abs(ahead);
                if (at.Along < along - 60f || Math.Abs(at.Side) > (crossing && at.Side * across < 0f ? CrossingReach : 25f) || at.Index == 0 || at.Index == Road.Points.Length - 1
                    || Math.Abs(o.Position.Z - Road.Points[at.Index].Z) > 5f)
                {
                    continue;
                }
                seen.Add(new Seen
                {
                    What = crossing ? new Obstacle(o.Id, o.Position, o.Velocity, o.HalfLength, o.HalfWidth, false) : o,
                    Crossing = crossing,
                    Along = at.Along,
                    Side = at.Side,
                    Speed = ahead,
                    SideSpeed = across,
                });
            }
            return seen;
        }

        /// <summary>Where a vehicle will be across the road after time s, nudged to way.</summary>
        float SideOf(Seen s, float time, int way, float along)
        {
            float side = s.Side + s.SideSpeed * (s.Crossing ? time : Math.Min(1f, time));
            if (way == 0 || !Moves(s, along))
            {
                return side;
            }
            Room r = room[Index(s.Along + s.Speed * time)];
            float moved = side + way * Math.Min(NudgeReach, NudgeSpeed * Math.Max(0f, time - 0.2f));
            return way > 0 ? Math.Max(side, Math.Min(moved, r.Right - s.What.HalfWidth)) : Math.Min(side, Math.Max(moved, r.Left + s.What.HalfWidth));
        }

        static bool Moves(Seen s, float along) => s.What.Nudgeable && s.Speed > 2f && s.Along > along + 4f && s.Along < along + NudgeRange;

        void Try(List<Seen> seen, PathPoint start, float wait, float along, float target, int way, float extra,
            ref float bestCost, ref float bestTarget, ref int bestNudge, ref List<PathPoint> best)
        {
            start.Off = start.Side - LineAt(ahead[0]);
            SetCosts(seen, start.Off, wait, way, along);
            float found = Search(start, out int end) + extra;
            if (best != null && found >= bestCost - 0.01f)
            {
                return;
            }
            bestCost = found;
            bestTarget = target;
            bestNudge = way;
            best = new List<PathPoint>();
            for (int i = Steps - 1, state = end; i >= 0; i--)
            {
                int cell = state / Rates, rate = state % Rates - MaxRate;
                best.Add(new PathPoint { Time = start.Time + (i + 1) * StepTime, Off = start.Off + (cell - HalfCells) * Cell, Rate = rate });
                state = from[i, state];
            }
            best.Reverse();
            for (int i = 0; i < Steps; i++)
            {
                PathPoint p = best[i];
                p.Side = LineAt(ahead[i + 1]) + p.Off;
                best[i] = p;
            }
        }

        float LineAt(float along)
        {
            float f = Math.Max(0f, Math.Min(line.Length - 1.001f, along / Line.Step));
            int i = (int)f;
            return line[i] + (line[i + 1] - line[i]) * (f - i);
        }

        /// <summary>Cost of being in each cell during each step, with the car along the road as Roll left it.</summary>
        void SetCosts(List<Seen> seen, float zero, float wait, int way, float along)
        {
            for (int i = 0; i < Steps; i++)
            {
                int at = Index(ahead[i + 1]);
                Lanes l = lanes[at];
                Room r = room[at], before = room[Index(ahead[i])];
                float space = wallMistake ? -0.2f : WallSpace;
                float left = Math.Max(r.Left, before.Left) + halfWidth + space, right = Math.Min(r.Right, before.Right) - halfWidth - space;
                float own = l.TwoWay ? l.Middle + halfWidth * 0.5f : float.MinValue;
                float paved = l.Last + Lanes.Width / 2f - halfWidth, pavedLeft = l.TwoWay ? float.MinValue : l.First - Lanes.Width / 2f + halfWidth;
                float mine = LineAt(ahead[i + 1]), keep = LineCost * (0.5f + 0.5f * style.SideCost) * (InLineWith.HasValue ? InLine : 1f);
                for (int c = 0; c < Cells; c++)
                {
                    float off = zero + (c - HalfCells) * Cell, d = mine + off, sum = keep * Math.Min(off * off, 6f * Math.Abs(off) - 9f > 0f ? 6f * Math.Abs(off) - 9f : off * off);
                    sum += UnknownCost * Math.Max(0f, Math.Max(d - usedRight[at], usedLeft[at] - d));
                    float inside = Math.Min(d - left, right - d);
                    if (inside < 0f)
                    {
                        sum += WallCost * (1f - inside);
                    }
                    else if (inside < NearWall)
                    {
                        float near = 1f - inside / NearWall;
                        sum += NearCost * near * near;
                    }
                    if (d < own)
                    {
                        sum += OncomingSide * style.OncomingCost * (1f - wrongSide[at]);
                    }
                    if (d > paved || d < pavedLeft)
                    {
                        sum += ShoulderCost;
                    }
                    cost[i, c] = sum;
                }
            }
            foreach (Seen s in seen)
            {
                float length = halfLength + s.What.HalfLength + EndSpace, wide = halfWidth + s.What.HalfWidth + SideSpace;
                // All of the way it goes across during a step.
                wide += s.Crossing ? Math.Abs(s.SideSpeed) * StepTime / 2f : 0f;
                float hit = s.Speed < -2f ? OncomingHit : s.Speed < 2f ? StoppedHit : SameWayHit;
                for (int i = 0; i < Steps; i++)
                {
                    float t = wait + i * StepTime;
                    float gap0 = s.Along + s.Speed * t - ahead[i], gap1 = s.Along + s.Speed * (t + StepTime) - ahead[i + 1];
                    if (Math.Min(gap0, gap1) > length || Math.Max(gap0, gap1) < -length)
                    {
                        continue;
                    }
                    // Catching up from behind later on: it slows down itself.
                    if (gap0 < -halfLength - s.What.HalfLength && s.Speed > 0f && i > 4)
                    {
                        continue;
                    }
                    // Against the line where the two are side by side.
                    float beside = Math.Max(ahead[i], Math.Min(ahead[i + 1], s.Along + s.Speed * (t + StepTime / 2f)));
                    float side = SideOf(s, t + StepTime / 2f, way, along) - LineAt(beside);
                    int low = Math.Max(0, (int)Math.Floor((side - wide - style.Clearance - zero) / Cell) + HalfCells);
                    int high = Math.Min(Cells - 1, (int)Math.Ceiling((side + wide + style.Clearance - zero) / Cell) + HalfCells);
                    for (int c = low; c <= high; c++)
                    {
                        float space = Math.Abs(zero + (c - HalfCells) * Cell - side) - wide;
                        if (space < 0f)
                        {
                            // Deeper costs more, so the way out of contact is found.
                            cost[i, c] += hit * (1f - space * 0.2f);
                        }
                        else if (space < style.Clearance)
                        {
                            float near = 1f - space / style.Clearance;
                            cost[i, c] += NearCost * near * near;
                        }
                    }
                }
            }
        }

        /// <summary>The cheapest path from start through the costs; end is its last state.</summary>
        float Search(PathPoint start, out int end)
        {
            float[] now = total, after = next;
            for (int s = 0; s < now.Length; s++)
            {
                now[s] = float.MaxValue;
            }
            now[HalfCells * Rates + Math.Max(-MaxRate, Math.Min(MaxRate, start.Rate)) + MaxRate] = 0f;
            for (int i = 0; i < Steps; i++)
            {
                for (int s = 0; s < after.Length; s++)
                {
                    after[s] = float.MaxValue;
                }
                float kept = old[i + 1], here = LineAt(ahead[i + 1]) + start.Off;
                int reach = Math.Min(HalfCells, i * MaxRate);
                for (int c = HalfCells - reach; c <= HalfCells + reach; c++)
                {
                    for (int r = 0; r < Rates; r++)
                    {
                        float sum = now[c * Rates + r];
                        if (sum == float.MaxValue)
                        {
                            continue;
                        }
                        sum += cost[i, c] * 0.5f;
                        for (int r2 = Math.Max(0, r - MaxRateChange); r2 <= Math.Min(Rates - 1, r + MaxRateChange); r2++)
                        {
                            int c2 = c + r2 - MaxRate;
                            if (c2 < 0 || c2 >= Cells)
                            {
                                continue;
                            }
                            float rate = r2 - MaxRate, change = r2 - r;
                            float value = sum + cost[i, c2] * 0.5f + style.SideCost * (RateCost * rate * rate + ChangeCost * change * change);
                            if (!float.IsNaN(kept))
                            {
                                value += KeepCost * Math.Min(2f, Math.Abs(here + (c2 - HalfCells) * Cell - kept));
                            }
                            int state = c2 * Rates + r2;
                            if (value < after[state])
                            {
                                after[state] = value;
                                from[i, state] = c * Rates + r;
                            }
                        }
                    }
                }
                float[] swap = now;
                now = after;
                after = swap;
            }
            end = 0;
            float best = float.MaxValue;
            for (int s = 0; s < now.Length; s++)
            {
                if (now[s] == float.MaxValue)
                {
                    continue;
                }
                int rate = s % Rates - MaxRate;
                float value = now[s] + 0.3f * rate * rate;
                if (value < best)
                {
                    best = value;
                    end = s;
                }
            }
            return best;
        }

        float OldSide(double time)
        {
            foreach (PathPoint p in path)
            {
                if (Math.Abs(p.Time - time) < 0.01)
                {
                    return p.Side;
                }
            }
            return float.NaN;
        }

        /// <summary>Asks each vehicle in the path's way to move.</summary>
        void SetNudges(List<Seen> seen, int way, float wait, float along)
        {
            // Vehicles already moving over keep to it until the car is past them.
            nudges.RemoveAll(n => !seen.Exists(s => s.What.Id == n.Id && s.Along > along - halfLength - s.What.HalfLength - 3f && s.Along < along + 70f));
            if (way == 0)
            {
                return;
            }
            foreach (Seen s in seen)
            {
                if (!Moves(s, along))
                {
                    continue;
                }
                float length = halfLength + s.What.HalfLength + EndSpace, wide = halfWidth + s.What.HalfWidth + SideSpace + style.Clearance;
                for (int i = 0; i < Steps; i++)
                {
                    float t = wait + i * StepTime;
                    float gap0 = s.Along + s.Speed * t - ahead[i], gap1 = s.Along + s.Speed * (t + StepTime) - ahead[i + 1];
                    float mine = path[path.Count - Steps + i].Side;
                    if (Math.Min(gap0, gap1) < length && Math.Max(gap0, gap1) > -length && Math.Abs(mine - SideOf(s, t, 0, along)) < wide)
                    {
                        nudges.RemoveAll(n => n.Id == s.What.Id);
                        nudges.Add(new Nudge(s.What.Id, way));
                        break;
                    }
                }
            }
        }

        /// <summary>A vehicle, and not a wall, that the car would hit soon where it is across the road now.</summary>
        bool IsInWay(Seen s, Spot here)
        {
            float gap = s.Along - here.Along - halfLength - s.What.HalfLength, closing = speed - s.Speed;
            return s.What.Id >= 0 && gap > 0f && gap < closing * DodgeTime
                && Math.Abs(SideOf(s, gap / closing, 0, here.Along) - here.Side) < halfWidth + s.What.HalfWidth + SideSpace;
        }

        void Explain(List<Seen> seen, float along)
        {
            float curve = limit[Index(along)];
            Limit = Math.Min(Pace, Math.Min(curve, targetSpeed));
            if (targetSpeed > Math.Min(Pace, curve))
            {
                LimitedBy = curve < Pace ? "curve" : "pace";
                return;
            }
            float nearest = float.MaxValue;
            LimitedBy = "vehicle";
            foreach (Seen s in seen)
            {
                float gap = s.Along - along;
                if (gap > 0f && gap < nearest && Math.Abs(s.Side - Side) < 3f)
                {
                    nearest = gap;
                    LimitedBy = s.What.Id < 0 ? FormattableString.Invariant($"wall {gap:0} m ahead side {s.Side - Side:0.0}")
                        : FormattableString.Invariant($"vehicle {s.What.Id} {gap:0} m ahead at {s.Speed * 3.6f:0} km/h side {s.Side - Side:0.0}");
                }
            }
        }

        /// <summary>The path at a time, smooth through its points; rate is m/s to the right.</summary>
        void Sample(double time, out float side, out float rate, out float dodge)
        {
            dodge = 0f;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                if (time > path[i + 1].Time && i + 2 < path.Count)
                {
                    continue;
                }
                float span = (float)Math.Max(0.01, path[i + 1].Time - path[i].Time);
                float t = (float)Math.Max(0.0, Math.Min(1.0, (time - path[i].Time) / span)), t2 = t * t, t3 = t2 * t;
                float a = path[i].Side, b = path[i + 1].Side;
                float m0 = Slope(i), m1 = Slope(i + 1);
                dodge = path[i + 1].Rate * Cell / StepTime;
                side = a * (2f * t3 - 3f * t2 + 1f) + m0 * (t3 - 2f * t2 + t) + b * (3f * t2 - 2f * t3) + m1 * (t3 - t2);
                rate = (a * (6f * t2 - 6f * t) + m0 * (3f * t2 - 4f * t + 1f) + b * (6f * t - 6f * t2) + m1 * (3f * t2 - 2f * t)) / span;
                return;
            }
            side = path.Count > 0 ? path[path.Count - 1].Side : 0f;
            rate = 0f;
        }

        /// <summary>Sideways movement per step at a point, m.</summary>
        float Slope(int i)
        {
            float before = i > 0 ? path[i].Side - path[i - 1].Side : path[i].Rate * Cell;
            float after = i + 1 < path.Count ? path[i + 1].Side - path[i].Side : 0f;
            return (before + after) / 2f;
        }

        /// <summary>The motion for this frame; call every frame after Plan. pushing: touching a vehicle, which doesn't slow the car.</summary>
        public Motion Step(double now, float dt, Vector3 position, Vector3 velocity, Vector3 forward, bool pushing)
        {
            dt = Math.Max(dt, 0.001f);
            Spot here = Road.Locate(position);
            Vector3 tangent = Road.TangentAt(here.Along), right = Flatland.Right(tangent);
            float actual = Math.Max(0f, velocity.X * tangent.X + velocity.Y * tangent.Y);
            if (actual < speed - 4f && !pushing)
            {
                speed = actual;
            }
            float before = speed;
            speed = NextSpeed(speed, here.Along, targetSpeed, dt);

            Sample(now, out float side, out float rate, out float dodge);
            Side = here.Side;
            Dodging = inWay && Math.Abs(dodge) >= DriftDodge;
            WrongSide = wrongSide.Length > 0 && wrongSide[Index(here.Along)] > 0.5f;
            Error = here.Side - side;
            float most = Math.Min(10f, 1f + speed * 0.5f);
            float move = Math.Max(-most, Math.Min(most, rate - 4f * Error));
            float moving = velocity.X * right.X + velocity.Y * right.Y;
            // The road's direction can change from one frame to the next, as when the route changes.
            move = Math.Max(moving - MaxSideAccel * dt, Math.Min(moving + MaxSideAccel * dt, move));
            sideAccel += (Math.Max(-20f, Math.Min(20f, (move - moving) / dt)) - sideAccel) * Math.Min(1f, 6f * dt);

            float curvature = Road.CurvatureAt(here.Along + speed * 0.05f);
            float want = slide.Length > 0 && speed > MinDriftSpeed && Math.Abs(dodge) < DriftDodge && nudges.Count == 0
                ? Math.Max(-MaxSlide, Math.Min(MaxSlide, slide[Index(here.Along + speed * 0.15f)])) : 0f;
            sliding += (want - sliding) * Math.Min(1f, 4f * dt);
            float drift = (float)(sliding * Math.PI / 180.0);
            float nose = drift - (float)Math.Atan2(rate * NoseTurn, Math.Max(speed, 8f));
            float yaw = speed * curvature + 6f * (Flatland.Turn(Flatland.Flat(forward), tangent) + nose);
            return new Motion
            {
                Velocity = tangent * speed + right * move,
                Climb = speed * ClimbAt(here.Along),
                YawRate = Math.Max(-2.5f, Math.Min(2.5f, yaw)),
                Steering = Math.Max(-30f, Math.Min(30f, (float)(Math.Atan(Wheelbase * yaw / Math.Max(speed, 5f)) * 180.0 / Math.PI) + (nose - drift) * 60f - sliding * 0.8f)),
                // Away from the turn: left curves and dodges to the left lean right.
                Lean = Math.Max(-MaxLean, Math.Min(MaxLean, LeanPerAccel * (speed * speed * curvature * 0.3f - sideAccel))),
                Accel = (speed - before) / dt,
            };
        }

        float ClimbAt(float along)
        {
            Vector3 a = Road.At(along), b = Road.At(along + 8f);
            float flat = Flatland.Flatten(b - a).Length();
            return flat < 1f ? 0f : (b.Z - a.Z) / flat;
        }

        /// <summary>How far it is to the right of its line, m.</summary>
        public float OffLine(float along) => Side - line[Index(along)];

        /// <summary>The point of its line at a distance along the road.</summary>
        public Vector3 OnLine(float along) => Road.At(along) + Flatland.Right(Road.TangentAt(along)) * line[Index(along)];

        /// <summary>Debug: the room beside a position.</summary>
        public Room RoomAt(Vector3 position) => room[Index(Road.Locate(position).Along)];

        /// <summary>Debug: the lanes at a position.</summary>
        public Lanes LanesAt(Vector3 position) => lanes[Index(Road.Locate(position).Along)];

        /// <summary>Debug: the planned path's points on the road.</summary>
        public List<Vector3> Trail(float along)
        {
            var points = new List<Vector3>();
            for (int i = Math.Max(0, path.Count - Steps), k = 1; i < path.Count && k <= Steps; i++, k++)
            {
                if (ahead[k] > along && ahead[k] < Road.Length)
                {
                    points.Add(Road.At(ahead[k]) + Flatland.Right(Road.TangentAt(ahead[k])) * path[i].Side);
                }
            }
            return points;
        }

        /// <summary>Debug: the room's edges and the racing line at points ahead.</summary>
        public void Edges(float along, List<Vector3> left, List<Vector3> right, List<Vector3> racing)
        {
            for (int i = Index(along); i < room.Length && i * Line.Step < along + 150f; i += 2)
            {
                Vector3 side = Flatland.Right(Road.Tangents[i]);
                left.Add(Road.Points[i] + side * Math.Max(-25f, room[i].Left));
                right.Add(Road.Points[i] + side * Math.Min(25f, room[i].Right));
                racing.Add(Road.Points[i] + side * line[i]);
            }
        }
    }
}
