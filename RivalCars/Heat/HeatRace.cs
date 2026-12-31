using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// A race against rivals, from a challenge on the freeway or a call: their route, the goal on the map and the road, and
    /// standings.
    /// </summary>
    sealed class HeatRace
    {
        const int WaypointMs = 5000, CallMs = 15000;
        /// <summary>A rival called for a duel is let go after this long with the player not there, ms; and slowest player to call one for, m/s.</summary>
        const int DuelCallMs = 40000;
        const float DuelSpeed = 60f / 3.6f;
        /// <summary>Of a challenger that comes before race spots, s.</summary>
        const float ChallengeTime = 45f;
        /// <summary>Called rivals start the race once one is this close, and those farther than CallRange don't take part, m.</summary>
        const float CallNear = 60f, CallRange = 450f;
        /// <summary>Rivals this close to a challenger take part, m.</summary>
        const float GroupRange = 150f;
        /// <summary>A rival with no challenge starts a race after this long close to the player, s; and time between tries with no route, ms.</summary>
        const float MeetTime = 1f;
        const int TryMs = 1000;
        /// <summary>Between looks for a place where a duel can start, ms.</summary>
        const int PlaceMs = 400;
        /// <summary>Rivals come ahead this long before a race spot, s, and at least this far from it, m; and most calls for one.</summary>
        const float SpotTime = 9f, LeastSpotRange = 350f;
        const int MostSpotCalls = 8;
        /// <summary>From a race spot with no race yet, until it's given up, and farthest that its rivals take part, m.</summary>
        const float SpotLeave = 2000f, SpotRange = 700f;
        const int Flag = 38;
        /// <summary>Of the way on the round map; the game's line has fewer.</summary>
        const int MostWayPoints = 250;
        /// <summary>A fork this close shows at any speed, m.</summary>
        const float LeastForkRange = 200f;
        /// <summary>A race spot shows on the road from this far, m; its cylinder's radius and height, and height over the road and size of the flag at the goal, m.</summary>
        const float SpotShown = 1500f, SpotRadius = 20f, SpotHigh = 7f, FlagUp = 17f, FlagSize = 14f;
        /// <summary>Between looks for another way to the goal; and the longest that rivals wait for the player at the start, ms.</summary>
        const int GuideMs = 1000, WaitMs = 20000;
        /// <summary>Of a duel's route: its length, what's left as it's made longer, and its end where it can't be, m; and between log lines, ms.</summary>
        const float DuelRoute = 5000f, DuelLeast = 3000f, DuelEnd = 150f;
        const int DuelLogMs = 10000;
        /// <summary>A slower player isn't going the wrong way, m/s.</summary>
        const float LeastAgainst = 8f;
        /// <summary>From the route, m, for the player to be on another road.</summary>
        const float Beside = 60f;
        static readonly Color GoalColor = Color.FromArgb(90, 255, 200, 0), SpotColor = Color.FromArgb(70, 90, 170, 255), FlagColor = Color.FromArgb(230, 255, 255, 255);

        readonly Fleet fleet;
        readonly Spawner spawner;
        readonly RaceSpots spots;
        readonly Action<string> log;
        readonly List<Rival> rivals = new List<Rival>();
        /// <summary>By their Id: rivals that were in a race, and those logged.</summary>
        readonly HashSet<int> raced = new HashSet<int>(), known = new HashSet<int>(), unraced = new HashSet<int>();
        /// <summary>By their Id: rivals ahead that wait for the player at the start.</summary>
        readonly HashSet<int> waiting = new HashSet<int>();
        /// <summary>The race's, and the player's way to its goal, another one after a missed fork.</summary>
        RaceRoute route, way;
        Race race;
        Duel duel;
        RaceJoin join;
        /// <summary>By a rival's Id, or Player: what was left for the car on the route in the last frame, m.</summary>
        readonly Dictionary<int, float> lefts = new Dictionary<int, float>();
        const int Player = -1;
        /// <summary>In a duel, for how long the route hasn't been the first car's, s.</summary>
        float strayed;
        int nextRejoin;
        /// <summary>Of a duel or free race; null for other races.</summary>
        ForkPick pick;
        /// <summary>Null for other races.</summary>
        FreeRace free;
        /// <summary>Signs of the forks that are picked, by the road that ends there.</summary>
        readonly Dictionary<MapRoad, ForkSign> picked = new Dictionary<MapRoad, ForkSign>();
        /// <summary>The way shows up to the fork at its end, which isn't picked yet; null for all of it. And the names at the fork being chosen at.</summary>
        MapRoad until, named;
        (string Left, string Right) names;
        int nextExtension, nextDuelLog;
        Blip blip;
        Vector3? ownWaypoint;
        int nextWaypoint, nextGuide, waitUntil, calledAt = -1, nextTry;
        bool guided;
        /// <summary>Race spot, and calls for it; and whether the player is past it.</summary>
        int spot = -1, spotCalls;
        bool spotPassed;
        float met;
        /// <summary>The rival called is for a duel.</summary>
        bool duelCalled;

        public HeatRace(Fleet fleet, Spawner spawner, RaceSpots spots, Action<string> log)
        {
            this.spots = spots;
            this.fleet = fleet;
            this.spawner = spawner;
            this.log = log;
        }

        public bool On => race != null;

        /// <summary>Races start by CallDuel only, also with challengers around.</summary>
        public bool DuelsOnly { get; set; }

        /// <summary>Whether a called rival's duel can start here; until then, the rival stays near the player. Null for anywhere.</summary>
        public Func<Vehicle, Rival, RaceRoute, bool> CanStart { get; set; }

        /// <summary>Race spot that the player is at, with its race not started yet; -1 for none.</summary>
        public int Spot => spot;

        /// <summary>A race is on, or its rivals are on the way.</summary>
        public bool Busy => On || calledAt >= 0;

        /// <summary>A duel; null for others.</summary>
        public Duel Duel => duel;

        /// <summary>Name of the rival in a duel; empty for none.</summary>
        public string DuelRival => duel != null ? rivals[0].Name : "";

        /// <summary>The rival in a duel.</summary>
        public Rival Opponent => duel != null ? rivals[0] : null;

        /// <summary>The race's own, also with the player off it.</summary>
        public RaceRoute FullRoute => route;

        /// <summary>The start animation is over, and both cars are in place.</summary>
        public void Go(int now)
        {
            waiting.Clear();
            nextDuelLog = now + DuelLogMs;
        }

        /// <summary>A race whose first car picks the road at forks.</summary>
        public bool Free => free != null;

        /// <summary>Null with no race on, for a duel, and for a free race with a fork still to be picked.</summary>
        public Vector3? Goal => On && duel == null && (free == null || until == null) ? route.Goal : (Vector3?)null;

        /// <summary>Where the route ends as it is, for a player off it, also while there's no Goal; null with no race on, and for a duel.</summary>
        public Vector3? Finish => On && duel == null ? route.Goal : (Vector3?)null;

        /// <summary>The player's; null with no race on.</summary>
        public RaceRoute Route => On ? way : null;
        public int Place => race.Place;
        public int Field => race.Field;
        public bool Hot => race.Hot;
        /// <summary>As Race's.</summary>
        public float? ForfeitIn => race.ForfeitIn;
        public float? LastIn => race.LastIn;
        public float? BehindIn => race.BehindIn;

        /// <summary>The player's way to the goal, over the road; empty with no race on.</summary>
        public IReadOnlyList<Vector3> WayLine { get; private set; } = Array.Empty<Vector3>();

        /// <summary>To the goal, m; in a duel or free race, to the end of the route so far.</summary>
        public float Left { get; private set; }

        /// <summary>Rivals of the race by place, first to last, without those out of it.</summary>
        public IReadOnlyList<RivalRow> Standings { get; private set; } = Array.Empty<RivalRow>();

        /// <summary>Rivals still racing, and how far the player is ahead of each, m; below 0 behind.</summary>
        public IReadOnlyList<(Rival Rival, float Lead)> Leads { get; private set; } = Array.Empty<(Rival, float)>();

        /// <summary>Rivals that joined the race in this frame.</summary>
        public IReadOnlyList<Rival> Joined { get; private set; } = Array.Empty<Rival>();

        /// <summary>The next fork, close enough to show; null for none.</summary>
        public Fork? Fork { get; private set; }

        /// <summary>The next fork of a duel or free race with a road to pick, or that's picked, close enough to show; null for none.</summary>
        public ForkSign? Sign { get; private set; }

        /// <summary>Those still driving; none with no race on.</summary>
        public IReadOnlyList<Rival> Rivals => rivals.Where(IsDriving).ToList();

        /// <summary>Has rivals come from behind for a race. False off the freeway, or with one on.</summary>
        public bool Call(int now, Ped player)
        {
            Vehicle car = player.CurrentVehicle;
            if (Busy || spawner.Busy || car == null || !CopDriver.OnMap(fleet, car))
            {
                return false;
            }
            const int Most = 3;
            spawner.Call(now, player, fleet.Random.Next(1, Most + 1));
            calledAt = now;
            return true;
        }

        /// <summary>
        /// Has one rival come ahead for a duel, the next of the fleet's Duelists where there are any. Gives why none can be called, null when one
        /// is.
        /// </summary>
        public string CallDuel(int now, Ped player)
        {
            if (HoldsDuel(player.CurrentVehicle) is string why)
            {
                return why;
            }
            // One that raced already is only on the way out.
            foreach (Rival old in fleet.Rivals.Where(r => fleet.Duelists.IsNext(r.Name) && raced.Contains(r.Id) && !PlayerView.Sees(r.Car.Position)).ToList())
            {
                fleet.Remove(old, true);
            }
            if (fleet.Rivals.Any(r => fleet.Duelists.IsNext(r.Name)))
            {
                return fleet.Duelists.Next + " on the road";
            }
            spawner.Call(now, player, 1, true, fleet.DuelName);
            calledAt = now;
            duelCalled = true;
            return null;
        }

        string HoldsDuel(Vehicle car) =>
            On ? "race"
            : calledAt >= 0 ? "called rivals"
            : spawner.Busy ? "rival loading"
            : spot >= 0 ? "race spot"
            : !DuelsOnly && Challenged ? "challenger"
            : car == null ? "no car"
            : car.Speed < DuelSpeed ? "slow"
            : !CopDriver.OnMap(fleet, car) ? "off the freeways" : null;

        /// <summary>A rival is on its way to challenge the player, or does.</summary>
        bool Challenged => fleet.Rivals.Any(r => IsDriving(r) && r.Challenger != null && r.Challenger.Active && r.Time < ChallengeTime);

        /// <summary>
        /// At a race spot, has rivals come ahead, or from behind where that fails, until a race starts. Call each frame. True when
        /// the player comes to one.
        /// </summary>
        public bool Approach(int now, Ped player, HeatConfig config)
        {
            Vehicle car = player.CurrentVehicle;
            if (On || car == null)
            {
                return false;
            }
            Vector3 at = car.Position, way = CopDriver.WayOf(car);
            bool came = false;
            if (spot < 0)
            {
                spot = calledAt >= 0 || Challenged ? -1 : spots.Ahead(at, way, Math.Max(LeastSpotRange, car.Speed * SpotTime));
                if (spot >= 0 && !CopDriver.OnMap(fleet, car))
                {
                    spot = -1;
                }
                if (spot < 0)
                {
                    return false;
                }
                came = true;
                spotCalls = 0;
                spotPassed = false;
                log(string.Format(CultureInfo.InvariantCulture, "race spot {0}, {1:0} m ahead", spot + 1, Vector3.Distance2D(spots.Place(spot), at)));
            }
            spotPassed |= spots.IsPassed(spot, at, way);
            if (Vector3.Distance2D(spots.Place(spot), at) > SpotLeave)
            {
                log("race spot left with no race");
                LeaveSpot();
                return false;
            }
            if (calledAt < 0 && !spawner.Busy && now >= nextTry && spotCalls < MostSpotCalls && CopDriver.OnMap(fleet, car))
            {
                nextTry = now + TryMs;
                calledAt = now;
                const int Most = 3;
                spawner.Call(now, player, fleet.Random.Next(1, Most + 1), spotCalls++ == 0 && !spotPassed);
            }
            return came;
        }

        /// <summary>Marks the active race spots on the road, this frame.</summary>
        public void DrawSpots(Vector3 player)
        {
            foreach (int near in spots.Active.Where(s => !On && Vector3.Distance2D(spots.Place(s), player) < SpotShown))
            {
                Vector3 place = spots.Place(near);
                GameApi.DrawCylinder(place - Vector3.WorldUp * 2f, SpotRadius, SpotHigh, SpotColor);
            }
        }

        /// <summary>m along the road or so, below 0 behind the player.</summary>
        static float LeadOf(Rival rival, Vehicle player)
        {
            Vector3 gap = rival.Car.Position - player.Position;
            return Vector3.Dot(gap, CopDriver.WayOf(rival.Car)) < 0f ? -gap.Length() : gap.Length();
        }

        /// <summary>Rivals ahead go slower until the player is there; the closest first.</summary>
        void Gather(IEnumerable<Rival> ahead, Vehicle player)
        {
            int slot = 0;
            foreach ((Rival rival, float lead) in ahead.Where(IsDriving).Select(r => (r, LeadOf(r, player))).OrderBy(r => r.Item2).ToList())
            {
                rival.HeadStart = null;
                rival.ChallengeCap = RaceGrid.CapFor(lead, player.Speed, slot);
                if (RaceGrid.IsInPlace(lead, slot) && waiting.Remove(rival.Id))
                {
                    log(string.Format(CultureInfo.InvariantCulture, "{0} in place: {1:0} m ahead, {2:0} km/h, player {3:0} km/h", rival.Label, lead, rival.Kmh, player.Speed * Rival.ToKmh));
                }
                slot += lead > 0f ? 1 : 0;
            }
        }

        /// <summary>
        /// Starts a race once a challenger drives off, called rivals are here, or the player meets a rival that doesn't
        /// challenge them. True when one starts.
        /// </summary>
        public bool Look(int now, float dt, Vehicle player, HeatConfig config, bool hot)
        {
            if (On)
            {
                return false;
            }
            if (calledAt >= 0)
            {
                return LookForCalled(now, player, config, hot);
            }
            if (DuelsOnly)
            {
                return false;
            }
            LogRivals();
            Vector3 way = CopDriver.WayOf(player);
            List<Rival> able = fleet.Rivals.Where(r => IsDriving(r) && !raced.Contains(r.Id) && !fleet.Duelists.Has(r.Name)).ToList();
            Rival first = able.FirstOrDefault(r => r.Challenger != null && r.Challenger.DroveOff), close = first
                ?? able.FirstOrDefault(r => (r.Challenger == null || !r.Challenger.Active) && Race.Meets(r.Car.Position.DistanceTo(player.Position), Vector3.Dot(CopDriver.WayOf(r.Car), way), player.Speed * Rival.ToKmh));
            met = close != null ? met + dt : 0f;
            if (close == null || (first == null && met < MeetTime) || now < nextTry)
            {
                return false;
            }
            nextTry = now + TryMs;
            List<Rival> field = able.Where(r => r == close
                || (r.Car.Position.DistanceTo(close.Car.Position) < GroupRange && Vector3.Dot(CopDriver.WayOf(r.Car), way) > 0.5f)).ToList();
            return Start(now, player, config, hot, field, first != null && field.Count == 1 && spot < 0 && !fleet.Duelists.Any && fleet.Random.NextDouble() < config.DuelChance);
        }

        /// <summary>For the log: rivals that came, and challenges that ended with no race.</summary>
        void LogRivals()
        {
            foreach (Rival rival in fleet.Rivals)
            {
                if (known.Add(rival.Id))
                {
                    log($"{rival.Label} came, {(rival.Challenger != null ? "to challenge" : "with no challenge")}");
                }
                if (rival.Challenger != null && !rival.Challenger.Active && !rival.Challenger.DroveOff && unraced.Add(rival.Id))
                {
                    log($"{rival.Label}: challenge over, {rival.Challenger.Result}");
                }
            }
        }

        bool LookForCalled(int now, Vehicle player, HeatConfig config, bool hot)
        {
            if (spawner.Busy)
            {
                return false;
            }
            bool atSpot = spot >= 0;
            Gather(spawner.Called, player);
            List<Rival> here = spawner.Called.Where(r => IsDriving(r) && r.Car.Position.DistanceTo(player.Position) < (atSpot ? SpotRange : CallRange)).ToList();
            bool forDuel = duelCalled, close = here.Any(r => r.Car.Position.DistanceTo(player.Position) < CallNear);
            if (here.Count == 0 || (forDuel && !close && now - calledAt > DuelCallMs))
            {
                calledAt = -1;
                duelCalled = false;
                LetGo();
                if (here.Count == 0)
                {
                    log((forDuel ? "duel: no rival came: " : "race: no rivals came: ") + spawner.CallResult);
                }
                else
                {
                    log("duel: the player isn't there");
                }
                if (!forDuel && !atSpot)
                {
                    fleet.Say("No rivals came");
                }
                return false;
            }
            if ((!close && (forDuel || (now - calledAt < CallMs && !spotPassed))) || now < nextTry)
            {
                return false;
            }
            nextTry = now + TryMs;
            if (forDuel && CanStart != null && here.Count == 1)
            {
                RaceRoute from = RaceRoute.Make(fleet.Map, player.Position, CopDriver.WayOf(player), DuelRoute, fleet.Random);
                if (from == null || !CanStart(player, here[0], from))
                {
                    nextTry = now + PlaceMs;
                    return false;
                }
            }
            if (Start(now, player, config, hot, here, forDuel && here.Count == 1))
            {
                return true;
            }
            // At a race spot, those that came try again.
            if (!atSpot)
            {
                calledAt = -1;
                duelCalled = false;
                LetGo();
            }
            return false;
        }

        bool Start(int now, Vehicle player, HeatConfig config, bool hot, IEnumerable<Rival> field, bool alone = false)
        {
            float length = alone ? DuelRoute : BackupWaves.Between(fleet.Random, config.RaceShortest, config.RaceLongest);
            route = RaceRoute.Make(fleet.Map, player.Position, CopDriver.WayOf(player), length, fleet.Random);
            if (route == null)
            {
                log("race: no route from here");
                return false;
            }
            free = alone ? null : MakeFree(player, config);
            rivals.Clear();
            rivals.AddRange(field.Where(r => r.Wreck == null && r.Car.Exists()));
            rivals.ForEach(Enter);
            if (spot >= 0)
            {
                spots.Use(spot);
            }
            waiting.Clear();
            waiting.UnionWith(rivals.Select(r => r.Id));
            waitUntil = now + WaitMs;
            log("race start: " + string.Join(", ", rivals.Select(r => string.Format(CultureInfo.InvariantCulture, "{0} {1:0} m ahead at {2:0} km/h", r.Label, LeadOf(r, player), r.Kmh))));
            LeaveSpot();
            race = new Race(config, rivals.Count, hot);
            duel = alone && rivals.Count == 1 ? new Duel(config.DuelLead, config.DuelTime) : null;
            if (duel != null && fleet.Duelists.Any)
            {
                fleet.Duelists.Use(rivals[0].Name);
                log("duel: next rival " + fleet.Duelists.Next);
            }
            join = new RaceJoin(fleet.Random, config.JoinChance, config.JoinUntil);
            pick = duel != null || free != null ? new ForkPick(config.ForkPick) : null;
            picked.Clear();
            lefts.Clear();
            strayed = 0f;
            until = pick?.FirstOpen(Choices(route.Length), route.Length);
            nextExtension = now;
            nextDuelLog = now + DuelLogMs;
            Left = route.Length;
            MarkGoal();
            way = route;
            WayLine = way.Line(MostWayPoints, until);
            guided = config.Guide != RaceGuide.None;
            ownWaypoint = guided && Game.IsWaypointActive ? World.WaypointPosition : (Vector3?)null;
            nextWaypoint = now;
            nextGuide = now + GuideMs;
            if (GuidesByRoute(config))
            {
                Function.Call(Hash.SET_WAYPOINT_OFF);
                RouteGuide.Show(way.Line(RouteGuide.MostPoints, until), config.GuideWidth);
            }
            log(string.Format(CultureInfo.InvariantCulture, "{6}: {0} rivals, {1:0} m, {2} roads, to {3:0}, {4:0}{5}", rivals.Count, route.Length, route.Roads.Count, route.Goal.X, route.Goal.Y, hot ? ", hot" : "", duel != null ? "duel" : free != null ? "free race" : "race"));
            return true;
        }

        /// <summary>By chance, a free race where its route has a fork to pick at; null for none.</summary>
        FreeRace MakeFree(Vehicle player, HeatConfig config)
        {
            const float Vary = 500f;
            if (fleet.Random.NextDouble() >= config.FreeChance)
            {
                return null;
            }
            float length = BackupWaves.Between(fleet.Random, config.FreeLength - Vary, config.FreeLength + Vary);
            RaceRoute way = RaceRoute.Make(fleet.Map, player.Position, CopDriver.WayOf(player), length, fleet.Random);
            if (way == null || !FreeRace.CanBe(way, player.Speed, config.ForkPick))
            {
                log("free race: no fork to pick at");
                return null;
            }
            route = way;
            return new FreeRace(route, length);
        }

        /// <summary>On the map, once it's known.</summary>
        void MarkGoal()
        {
            if (blip != null || !(Goal is Vector3 goal))
            {
                return;
            }
            blip = GameApi.CreateBlip(goal);
            if (blip != null)
            {
                Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, Flag);
            }
        }

        void Enter(Rival rival)
        {
            raced.Add(rival.Id);
            rival.Challenger = null;
            rival.HeadStart = null;
            // No slowing for radar in a race.
            rival.Brake = null;
            rival.ChallengeCap = float.MaxValue;
            rival.RaceRoads = route.Roads;
        }

        /// <summary>Others driving among the racers can join. racing has the distances to the goal of those still in the race, m.</summary>
        void LookForJoining(float dt, IReadOnlyCollection<float> racing)
        {
            float first = racing.Min(), last = racing.Max();
            List<Rival> joining = fleet.Rivals.Where(r => IsDriving(r) && !rivals.Contains(r) && !fleet.Duelists.Has(r.Name)
                && join.Update(r.Id, dt, route.Left(r.Car.Position, CopDriver.WayOf(r.Car)), first, last)).ToList();
            Joined = joining;
            foreach (Rival rival in joining)
            {
                Enter(rival);
                rivals.Add(rival);
                race.Join();
                log(string.Format(CultureInfo.InvariantCulture, "{0} joins the race, {1:0} km/h, {2:0} m to the goal, racers from {3:0} to {4:0} m", rival.Label, rival.Kmh, route.Left(rival.Car.Position, CopDriver.WayOf(rival.Car)) ?? 0f, first, last));
            }
        }

        /// <summary>With no goal, there's no waypoint to set.</summary>
        bool GuidesByRoute(HeatConfig config) => config.Guide == RaceGuide.Route || (!Goal.HasValue && config.Guide != RaceGuide.None);

        /// <summary>From how far a fork shows, m; speed is m/s.</summary>
        public static float ForkRange(float speed, HeatConfig config) => Math.Max(LeastForkRange, speed * config.ForkArrow);

        /// <summary>The next forks on the way to the goal; null for a player on none of the race's roads.</summary>
        public List<GpsTurn> Turns(Vector3 position, Vector3 facing, int most) => way.Turns(position, facing, most, until);

        /// <summary>One frame of a race.</summary>
        public RaceEnd Update(int now, float dt, Vehicle player, HeatConfig config)
        {
            Joined = Array.Empty<Rival>();
            if (duel != null)
            {
                return UpdateDuel(now, dt, player, config);
            }
            Vector3 at = player.Position, facing = CopDriver.WayOf(player);
            if (free != null)
            {
                PickRoad(now, player, config);
            }
            FindWay(now, at, facing, config);
            var field = new List<Racer>();
            Racer own = Of(way, Player, player);
            Left = Math.Max(0f, own.Left);
            Fork = ForkAhead(at, facing, player.Speed, config);
            if (now > waitUntil)
            {
                waiting.Clear();
            }
            foreach (Rival rival in rivals)
            {
                bool gone = !IsDriving(rival);
                Racer racer = gone ? new Racer { Left = float.MaxValue, ToGoal = float.MaxValue, Out = true } : Of(route, rival.Id, rival.Car);
                racer.Out |= racer.Left - own.Left > fleet.Config.Range;
                field.Add(racer);
                if (!gone && !waiting.Contains(rival.Id))
                {
                    rival.ChallengeCap = float.MaxValue;
                }
            }
            Gather(rivals.Where(r => waiting.Contains(r.Id)).ToList(), player);
            if (Goal is Vector3 goal)
            {
                if (config.Guide == RaceGuide.Waypoint && now >= nextWaypoint)
                {
                    nextWaypoint = now + WaypointMs;
                    Function.Call(Hash.SET_NEW_WAYPOINT, goal.X, goal.Y);
                }
                GameApi.DrawCylinder(goal - Vector3.WorldUp * 2f, config.GoalRadius, 12f, GoalColor);
                GameApi.DrawFlag(goal + Vector3.WorldUp * FlagUp, FlagSize, FlagColor);
            }
            RaceEnd end = race.Update(dt, own, route.Away(at), field, player.Speed > LeastAgainst && IsAgainst(at, facing));
            Standings = RivalRow.Order(own.Left, Enumerable.Range(0, rivals.Count).Where(i => !field[i].Out || race.IsDone(i))
                .Select(i => (rivals[i].Name, rivals[i].CarName, field[i].Left, race.IsDone(i))));
            Leads = Enumerable.Range(0, rivals.Count).Where(i => !field[i].Out && !race.IsDone(i)).Select(i => (rivals[i], field[i].Left - own.Left)).ToList();
            if (end == RaceEnd.None)
            {
                LookForJoining(dt, Leads.Select(l => l.Lead + own.Left).Append(own.Left).ToList());
            }
            return end;
        }

        Fork? ForkAhead(Vector3 at, Vector3 facing, float speed, HeatConfig config)
        {
            Fork? next = config.ForkArrow > 0f ? way.NextFork(at, facing, until) : null;
            return next.HasValue && next.Value.Distance < ForkRange(speed, config) ? next : null;
        }

        RaceEnd UpdateDuel(int now, float dt, Vehicle player, HeatConfig config)
        {
            Rival rival = rivals[0];
            bool gone = !IsDriving(rival);
            Vector3 at = player.Position, facing = CopDriver.WayOf(player);
            if (!gone)
            {
                Rejoin(now, dt, player, rival, config);
                Extend(now, LeftOf(player), LeftOf(rival), config);
                PickRoad(now, player, config);
            }
            float? own = LeftOf(player), other = gone ? null : LeftOf(rival);
            float place = gone ? 0f : rival.Car.Position.DistanceTo(at) * (route.IsAhead(at, facing, rival.Car.Position) == false ? -1f : 1f);
            RaceEnd end = duel.Update(dt, own, other, place, gone);
            Left = Math.Max(0f, own ?? Left);
            Fork = ForkAhead(at, facing, player.Speed, config);
            if (!gone)
            {
                if (now > waitUntil)
                {
                    waiting.Clear();
                }
                if (!waiting.Contains(rival.Id))
                {
                    rival.ChallengeCap = float.MaxValue;
                }
                Gather(rivals.Where(r => waiting.Contains(r.Id)).ToList(), player);
            }
            end = race.UpdateDuel(dt, duel, end, player.Speed > LeastAgainst && route.Away(at) < Beside && route.IsAgainst(at, facing));
            Standings = gone ? Array.Empty<RivalRow>() : RivalRow.Order(0f, new[] { (rival.Name, rival.CarName, duel.Lead, false) });
            Leads = gone ? Array.Empty<(Rival, float)>() : new[] { (rival, duel.Lead) };
            if (now >= nextDuelLog || end != RaceEnd.None)
            {
                nextDuelLog = now + DuelLogMs;
                log(string.Format(CultureInfo.InvariantCulture, "duel: lead {0:0} m, {1:0} s left, player {2:0} km/h, rival {3:0} km/h{4}{5}", duel.Lead, duel.TimeLeft, player.Speed * Rival.ToKmh,
                    gone ? 0f : rival.Kmh, own.HasValue ? "" : ", player off the route", gone ? ", rival out" : other.HasValue ? "" : ", rival off the route"));
            }
            return end;
        }

        void ShowWay(HeatConfig config)
        {
            WayLine = way.Line(MostWayPoints, until);
            MarkGoal();
            if (GuidesByRoute(config))
            {
                RouteGuide.Show(way.Line(RouteGuide.MostPoints, until), config.GuideWidth);
            }
            else if (free != null && guided)
            {
                // The waypoint takes over, with the goal known.
                RouteGuide.Clear();
            }
        }

        /// <summary>The forks where a road can be picked, for a car with left to go, m.</summary>
        List<ForkChoice> Choices(float left) => free != null ? FreeRace.ChoicesOf(route, left) : route.Choices(left);

        /// <summary>Whoever is first picks the road at the next fork of a duel or free race, for all.</summary>
        void PickRoad(int now, Vehicle player, HeatConfig config)
        {
            Vector3 at = player.Position, facing = CopDriver.WayOf(player);
            float? own = LeftOf(player);
            var others = new List<(Rival Rival, float Left)>();
            for (int i = 0; i < rivals.Count; i++)
            {
                if (IsDriving(rivals[i]) && !race.IsDone(i) && LeftOf(rivals[i]) is float left)
                {
                    others.Add((rivals[i], left));
                }
            }
            if (!own.HasValue && others.Count == 0)
            {
                Sign = null;
                return;
            }
            float first = others.Select(o => o.Left).Append(own ?? float.MaxValue).Min(), last = others.Select(o => o.Left).Append(own ?? 0f).Max();
            List<ForkChoice> forks = Choices(last);
            if (pick.Update(forks, own, player.Speed, route.SideAt(at, facing) ?? 0f, others.Select(o => (o.Left, o.Rival.Car.Speed)).ToList()) is int side)
            {
                ForkChoice fork = pick.Picked;
                MapRoad road = side < 0 ? fork.LeftRoad : fork.RightRoad;
                (string Left, string Right) roads = NamesAt(fork);
                RaceRoute next = side == fork.Side ? null : free != null ? free.Take(route, fork, road, last, fleet.Random) : route.Taking(fork, road, last, DuelRoute + last - first, fleet.Random);
                side = next == null ? fork.Side : side;
                picked[fork.From] = new ForkSign { From = fork.From, Left = roads.Left, Right = roads.Right, Side = side, Picked = true };
                log(string.Format(CultureInfo.InvariantCulture, "{0}: {1} picks {2}, {3}, {4:0} m before the fork at {5:0} km/h, player {6}, {7} rivals on the route up to {8:0} m behind{9}", free != null ? "free race" : "duel",
                    pick.Mine ? "player" : others[pick.First].Rival.Label, side < 0 ? "left" : "right", side < 0 ? roads.Left : roads.Right, first - fork.Left, (pick.Mine ? player.Speed : others[pick.First].Rival.Car.Speed) * Rival.ToKmh,
                    own.HasValue ? string.Format(CultureInfo.InvariantCulture, "{0:0} m behind", own.Value - first) : "off the route", others.Count, last - first, next != null ? string.Format(CultureInfo.InvariantCulture, "; another route, {0:0} m left", next.Length - last + first) : ""));
                if (next != null)
                {
                    float gone = last - next.Length;
                    route = way = next;
                    nextGuide = now;
                    rivals.Where(IsDriving).ToList().ForEach(r => r.RaceRoads = route.Roads);
                    Shift(gone);
                    (own, first, last) = (own - gone, first - gone, last - gone);
                    forks = Choices(last);
                }
                until = pick.FirstOpen(forks, first);
                ShowWay(config);
            }
            else if (pick.FirstOpen(forks, first) is MapRoad open ? open != until : until != null)
            {
                until = pick.FirstOpen(forks, first);
                ShowWay(config);
            }
            foreach (MapRoad passed in picked.Keys.Where(r => !forks.Any(f => f.From == r)).ToList())
            {
                picked.Remove(passed);
            }
            Sign = own.HasValue && config.ForkArrow > 0f ? SignAt(own.Value, player.Speed, pick.Mine ? null : others[pick.First].Rival, config) : null;
        }

        /// <summary>For the player with left to go, m, at a speed, m/s; first is the rival that's first, null for the player.</summary>
        ForkSign? SignAt(float left, float speed, Rival first, HeatConfig config)
        {
            const float Seen = 2f;
            float range = Math.Max(ForkRange(speed, config), speed * (config.ForkPick + Seen));
            List<ForkChoice> own = Choices(left);
            if (own.Count == 0 || left - own[0].Left > range)
            {
                return null;
            }
            if (picked.TryGetValue(own[0].From, out ForkSign sign))
            {
                sign.Distance = left - own[0].Left;
                return sign;
            }
            if (!(pick.Open is ForkChoice open) || open.From != own[0].From)
            {
                return null;
            }
            (string Left, string Right) roads = NamesAt(open);
            return new ForkSign { From = open.From, Left = roads.Left, Right = roads.Right, Side = pick.Mine ? pick.Side : 0, Distance = Math.Max(0f, pick.ToLine), Chooser = first == null ? "" : first.Name.Length > 0 ? first.Name : "Rival" };
        }

        (string Left, string Right) NamesAt(ForkChoice fork)
        {
            const float Leads = 4000f, Heading = 600f;
            if (named != fork.From)
            {
                named = fork.From;
                names = ForkSign.NamesOf(fleet.Map.NamesAhead(fork.LeftRoad, Leads), fleet.Map.NamesAhead(fork.RightRoad, Leads),
                    fleet.Map.WayOf(fork.LeftRoad.Index, Heading, false), fleet.Map.WayOf(fork.RightRoad.Index, Heading, false), n => GameApi.NameOfStreet(unchecked((int)n)));
            }
            return names;
        }

        /// <summary>What's left on the route, m; null off it.</summary>
        float? LeftOf(Rival rival) => LeftOf(rival.Id, rival.Car);

        float? LeftOf(Vehicle player) => LeftOf(Player, player);

        float? LeftOf(int id, Vehicle car)
        {
            float? left = route.LeftFor(car.Position, CopDriver.WayOf(car), lefts.TryGetValue(id, out float before) ? before : (float?)null);
            if (left.HasValue)
            {
                lefts[id] = left.Value;
            }
            return left;
        }

        /// <summary>For another route, on which all have this much less left, m.</summary>
        void Shift(float less)
        {
            foreach (int id in lefts.Keys.ToList())
            {
                lefts[id] -= less;
            }
        }

        /// <summary>In a duel, the route goes on from the first car once that one is on another road, with the other car off the route, too, or a rival first.</summary>
        void Rejoin(int now, float dt, Vehicle player, Rival rival, HeatConfig config)
        {
            const float After = 0.7f;
            bool own = LeftOf(player).HasValue, other = LeftOf(rival).HasValue, rivalFirst = duel.Lead < 0f;
            // A player who took another road than the one that's picked is behind.
            strayed = !other && (rivalFirst || !own) ? strayed + dt : 0f;
            if (strayed < After || now < nextRejoin)
            {
                return;
            }
            nextRejoin = now + TryMs;
            Vehicle first = rivalFirst ? rival.Car : player;
            RaceRoute next = RaceRoute.Make(fleet.Map, first.Position, CopDriver.WayOf(first), DuelRoute, fleet.Random);
            if (next == null)
            {
                return;
            }
            strayed = 0f;
            route = way = next;
            rival.RaceRoads = route.Roads;
            lefts.Clear();
            picked.Clear();
            pick = new ForkPick(config.ForkPick);
            until = pick.FirstOpen(route.Choices(route.Length), route.Length);
            ShowWay(config);
            log(string.Format(CultureInfo.InvariantCulture, "duel: off the route, another one from the {0}'s road at {1:0}, {2:0}, lead {3:0} m, {4:0} m, {5} roads", rivalFirst ? "rival" : "player", first.Position.X, first.Position.Y, duel.Lead, route.Length, route.Roads.Count));
        }

        /// <summary>Makes the route of a duel longer before the leader gets to its end. own and other are what's left for both, m.</summary>
        void Extend(int now, float? own, float? other, HeatConfig config)
        {
            float first = Math.Min(own ?? float.MaxValue, other ?? float.MaxValue), last = Math.Max(own ?? 0f, other ?? 0f);
            if (first > DuelLeast || now < nextExtension)
            {
                return;
            }
            nextExtension = now + TryMs;
            RaceRoute next = route.Extended(last, DuelRoute + last - first, fleet.Random);
            if (next.Length < last + 1f)
            {
                if (first < DuelEnd)
                {
                    log("duel: the road ends");
                    duel.Stop();
                }
                return;
            }
            Shift(last - next.Length);
            route = way = next;
            rivals[0].RaceRoads = route.Roads;
            ShowWay(config);
            log(string.Format(CultureInfo.InvariantCulture, "duel: route longer, {0:0} m, {1} roads, to {2:0}, {3:0}", route.Length, route.Roads.Count, route.Goal.X, route.Goal.Y));
        }

        /// <summary>On other roads than the race's, looks for the shortest way from there.</summary>
        void FindWay(int now, Vector3 at, Vector3 facing, HeatConfig config)
        {
            if (now < nextGuide)
            {
                return;
            }
            nextGuide = now + GuideMs;
            RaceRoute next = route.Left(at, facing).HasValue ? route : way.Left(at, facing).HasValue ? way : route.Again(at, facing) ?? way;
            if (next == way)
            {
                return;
            }
            way = next;
            ShowWay(config);
            log(string.Format(CultureInfo.InvariantCulture, "race: {0}, {1:0} m to the goal", way == route ? "back on the route" : "another way", way.Left(at, facing) ?? 0f));
        }

        /// <summary>Beside the route, by its direction; elsewhere, not on the way to the goal, and away from it.</summary>
        bool IsAgainst(Vector3 at, Vector3 facing) => route.IsAgainst(at, facing) && !(way != route && way.Left(at, facing).HasValue && route.Away(at) > Beside);

        void LeaveSpot()
        {
            spot = calledAt = -1;
            spotPassed = duelCalled = false;
            LetGo();
        }

        /// <summary>Called rivals don't wait for the player anymore.</summary>
        void LetGo()
        {
            foreach (Rival rival in spawner.Called.Where(IsDriving))
            {
                rival.ChallengeCap = float.MaxValue;
            }
        }

        /// <summary>Ends a race or a call, and lets its rivals go.</summary>
        public void End()
        {
            LeaveSpot();
            if (race == null)
            {
                return;
            }
            foreach (Rival rival in rivals)
            {
                rival.RaceRoads = null;
                rival.ChallengeCap = float.MaxValue;
            }
            rivals.Clear();
            waiting.Clear();
            Standings = Array.Empty<RivalRow>();
            Leads = Array.Empty<(Rival, float)>();
            WayLine = Array.Empty<Vector3>();
            race = null;
            duel = null;
            pick = null;
            free = null;
            picked.Clear();
            until = null;
            Sign = null;
            Joined = Array.Empty<Rival>();
            Fork = null;
            met = 0f;
            if (blip != null && blip.Exists())
            {
                blip.Delete();
            }
            blip = null;
            if (guided)
            {
                RouteGuide.Clear();
            }
            if (ownWaypoint is Vector3 own)
            {
                Function.Call(Hash.SET_NEW_WAYPOINT, own.X, own.Y);
            }
            else if (guided)
            {
                Function.Call(Hash.SET_WAYPOINT_OFF);
            }
            guided = false;
        }

        bool IsDriving(Rival rival) => rival.Car.Exists() && rival.Wreck == null && fleet.Rivals.Contains(rival);

        /// <summary>A car off the route has at least as much left as it had on it: straight to the goal is shorter.</summary>
        Racer Of(RaceRoute by, int id, Vehicle car)
        {
            float straight = Flatland.Flatten(by.Goal - car.Position).Length();
            bool known = lefts.TryGetValue(id, out float before);
            float left = by.LeftFor(car.Position, CopDriver.WayOf(car), known ? before : (float?)null) ?? Math.Max(straight, known ? before : 0f);
            lefts[id] = left;
            return new Racer { Left = left, ToGoal = straight };
        }
    }
}
