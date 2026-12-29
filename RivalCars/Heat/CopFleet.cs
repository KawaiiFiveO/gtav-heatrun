using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>How a police car was taken down: by the player's car, with weapons, or crashed on its own in the chase.</summary>
    enum TakedownKind { Rammed, Shot, Clean }

    /// <summary>
    /// A run's police: creates and removes cars, looks for the player, and gives orders. Each car acts by what it knows: those
    /// that see the player chase, and the others go by radio.
    /// </summary>
    sealed class CopFleet
    {
        const float ToKmh = 3.6f;
        const int LookMs = 200, TryMs = 250, LoadMs = 10000, KeepWreckMs = 20000;
        /// <summary>Time between new patrols varies by this share of the average; and share of them that can be on the player's road.</summary>
        const double PatrolVary = 0.5, PatrolOnRoad = 0.25;
        /// <summary>Tries for a car from a nearby road take this long before it comes from behind, ms; and places tried each time.</summary>
        const int MeetMs = 6000, MeetTries = 5;
        const float NodeArea = 600f;
        /// <summary>Such a car starts this far from the place it goes to, m; other roads are this far from a highway, m.</summary>
        const float SideLeast = 120f, SideMost = 420f, OffHighway = 25f;
        /// <summary>Patrols are removed this far away, m.</summary>
        const float PatrolEnd = 1100f;
        /// <summary>New cars come up to this much farther than the closest they can, m; and farther for a fast player, by this time of driving, s, up to FarStart, m.</summary>
        const float StartSpan = 250f, StartTime = 6f, FarStart = 600f;
        /// <summary>A car that appears this far away in plain view isn't noticed, m.</summary>
        const float Unnoticed = 500f;
        /// <summary>Free of vehicles around a new car; to the right of a road node; a wreck is kept this close, m.</summary>
        const float Clear = 9f, LaneOffset = 3f, WreckRange = 150f;
        /// <summary>Officers get out this close to a player on foot; a place searched counts as reached, m.</summary>
        const float FightRange = 40f, Reached = 30f;
        /// <summary>Close enough to the place it was sent to, m; it drives on slowly from there.</summary>
        const float Arrived = 50f;
        /// <summary>A place is searched for this long at most, ms.</summary>
        const int SearchMs = 20000;
        /// <summary>A car that lost the player is removed after standing still for this long out of view, s, and this far from them, m.</summary>
        const float StuckTime = 5f, StuckRange = 100f;
        /// <summary>A crash counts as one in the chase this long after the car was in it, s.</summary>
        const float CrashTime = 8f;
        /// <summary>Police go this far ahead of the player, by their speed, s, and at least and at most, m.</summary>
        const float AheadTime = 8f, AheadLeast = 300f, AheadMost = 700f;
        /// <summary>Speed of a new car on a side road, and at most behind the player, m/s.</summary>
        const float Start = 10f, MostStart = 65f;
        /// <summary>Between reports while the helicopter sees the player, s; they're exact.</summary>
        const float HeliEvery = 1f;
        /// <summary>Time between helicopters varies by this share.</summary>
        const float HeliVary = 0.25f;
        /// <summary>Between a wave's cars, ms.</summary>
        const int WaveGapMs = 1000;
        /// <summary>Player's road of the map is this close, m.</summary>
        const float OnRoad = 14f;
        /// <summary>An officer handed over keeps the player in sight this long, ms.</summary>
        const int HandedMs = 2500;
        /// <summary>Until the first car in a run, a speed for the player's, m/s.</summary>
        const float UsualTop = 80f;
        /// <summary>A stopped car this close to the player isn't broken down, m.</summary>
        const float Beside = 15f;
        /// <summary>Crashes this close to the player do the Heat level's damage, m.</summary>
        const float NearRange = 25f;
        /// <summary>The player's own car can do damage from this close; from farther, it's a weapon, m.</summary>
        const float RamReach = 7f;
        /// <summary>A rival farther than this from the player isn't chased, m.</summary>
        const float RivalRange = 500f;
        /// <summary>From one police car to the next of those together on the player's road, m; and their speed at first, m/s.</summary>
        const float PatrolGap = 130f, PatrolStart = 22f;
        /// <summary>Over the middle of a car, eyes that see over the freeway's low walls, m.</summary>
        const float Eyes = 0.7f;
        /// <summary>Above this speed, m/s, patrols start ahead of the player, within AheadAngle to each side, rad.</summary>
        const float FastPlayer = 20f, AheadAngle = 0.9f;

        readonly List<Cop> cops = new List<Cop>();
        readonly Fleet fleet;
        readonly Random random;
        readonly PoliceRadio radio;
        readonly SearchArea area;
        readonly Helicopter helicopter;
        readonly Roadblock roadblock;
        readonly BackupWaves waves;
        readonly RoadPatrols roadPatrols;
        /// <summary>Places for police on the player's road, whose cars aren't there yet.</summary>
        readonly Queue<RoadNode> places = new Queue<RoadNode>();
        readonly Action<string> log;
        int nextId = 1, nextTry, nextPatrol, nextBackup, loadStart;
        string carName;
        Vector3 lastSeen, lastWay;
        /// <summary>Where the next car to join gets in front of the player. Tries for one from a nearby road end then, game time, ms; below 0 with none needed.</summary>
        Vector3 meet;
        int meetUntil = -1;
        int nextMap, rideModel;
        bool playerOnMap;
        float rideTop = UsualTop;
        Pursuit before, patrolBefore;
        bool raced;
        int quietUntil;

        /// <summary>fleet has the roads and profiles.</summary>
        public CopFleet(Fleet fleet, Action<string> log)
        {
            this.fleet = fleet;
            random = fleet.Random;
            radio = new PoliceRadio(random);
            area = new SearchArea(random);
            this.log = log;
            helicopter = new Helicopter(log);
            roadblock = new Roadblock(random, log);
            waves = new BackupWaves(random);
            roadPatrols = new RoadPatrols(random);
        }

        public HeliShift Heli { get; } = new HeliShift();

        /// <summary>The first of a wave of police came in this frame.</summary>
        public bool Reinforced { get; private set; }

        /// <summary>Time to the next wave of police at least, s.</summary>
        public float NextWave => waves.Rest;

        /// <summary>An attack on the player that began this frame; null for none.</summary>
        public CopMove? Attack { get; private set; }

        /// <summary>This frame, the player drove into a police car, or one drove into them.</summary>
        public bool Rammed { get; private set; }
        public bool Contact { get; private set; }

        public bool HelicopterSees => helicopter.Sees;

        /// <summary>The player hit a car of the roadblock they got past last.</summary>
        public bool BlockHit => roadblock.Hit;

        /// <summary>Where police search for a player they lost: its middle, and radius, m.</summary>
        public (Vector3 Middle, float Radius) SearchPlace => (area.Middle, area.Radius);

        /// <summary>Null with none there.</summary>
        public Vector3? HelicopterPlace => helicopter.Place;
        public Vector3? RoadblockPlace => roadblock.Place;

        /// <summary>The way through a roadblock ahead; null for none.</summary>
        public Fork? BlockGap => roadblock.Gap;

        public IEnumerable<Cop> All => cops;

        public IEnumerable<Cop> Active => cops.Where(c => !c.Condition.Disabled);

        /// <summary>Any of them sees the player, or the helicopter does.</summary>
        public bool PlayerSeen => helicopter.Sees || Active.Any(c => c.Sees);

        /// <summary>Who speaks for the police: the nearest officer, or the helicopter's pilot, with their number; null for no one there.</summary>
        public (Ped Ped, int Number)? Speaker(bool pilot, Vector3 player)
        {
            if (pilot)
            {
                return helicopter.Pilot is Ped flies ? (flies, 0) : ((Ped, int)?)null;
            }
            Cop nearest = Active.Where(c => !c.Officer.IsDead).OrderBy(c => c.Officer.Position.DistanceToSquared(player)).FirstOrDefault();
            return nearest == null ? ((Ped, int)?)null : (nearest.Officer, nearest.Id);
        }

        /// <summary>For Radar Detector: the cars, those after the player first, and their number; with a roadblock's at the end.</summary>
        public List<int> Handles(int now, out int chasing)
        {
            const float Lately = 0.5f;
            chasing = Active.Count(c => c.Chased(now, Lately));
            return Active.OrderBy(c => c.Chased(now, Lately) ? 0 : 1).Select(c => c.Car.Handle).Concat(roadblock.Handles).ToList();
        }

        /// <summary>Distance to the nearest that can arrest the player, m; not those after rivals.</summary>
        public float Nearest(Vector3 player) => Active.Where(c => c.Prey == null).Select(c => c.Body.Position.DistanceTo(player)).DefaultIfEmpty(float.MaxValue).Min();

        /// <summary>
        /// Keeps police that come up from behind off cars in a duel's start animation, which go along way at a speed, m/s; with
        /// all, those ahead and coming the other way, too.
        /// </summary>
        public void HoldBack(float dt, IReadOnlyList<Vector3> places, Vector3 way, float speed, bool all)
        {
            const float Range = 130f, Least = 0.1f;
            foreach (Cop cop in Active.Where(c => places.Any(p => c.Car.Position.DistanceTo(p) < Range)))
            {
                float now = cop.Car.Speed;
                bool ahead = all && places.All(p => Vector3.Dot(cop.Car.Position - p, way) > 0f), coming = all && Vector3.Dot(cop.Car.Velocity, way) < 0f;
                float held = Dogfight.Held(dt, now, speed, ahead, coming);
                if (now > Least && held != now)
                {
                    cop.Car.Velocity *= held / now;
                }
            }
        }

        /// <summary>Takes a roadblock out of the way of a duel's start.</summary>
        public void RemoveRoadblock(HeatConfig config) => roadblock.Remove(config, "a duel starts");

        /// <summary>How the player drives in this frame; set before Update.</summary>
        public BlindRide Ride { get; set; }

        /// <summary>A cop has the player in its view, seen or not.</summary>
        public bool InView => Active.Any(c => c.HasView);

        /// <summary>Cops that the player got past with the headlights off, in the last Update.</summary>
        public int Sneaked { get; private set; }

        /// <summary>racing are the rivals of a race. Returns the takedowns since the last frame.</summary>
        public List<TakedownKind> Update(int now, float dt, Ped player, Pursuit state, IReadOnlyList<Rival> racing, HeatConfig config, int heat)
        {
            Vehicle ride = player.CurrentVehicle;
            Entity target = (Entity)ride ?? player;
            if (ride != null && ride.Model.Hash != rideModel)
            {
                rideModel = ride.Model.Hash;
                rideTop = Rival.LimitsOf(ride.Model).Top;
            }
            foreach (Cop gone in cops.Where(c => !c.Exists).ToList())
            {
                Remove(gone, "gone", true);
            }
            foreach (Cop cop in cops.Where(c => c.Condition.Disabled))
            {
                cop.UpdateFuse(now);
            }
            LookAtMap(now, ride, target, state, racing, config);
            UpdateHelicopter(now, dt, target, state, config, heat);
            if (meetUntil >= 0)
            {
                // The game loads road nodes that are asked for each frame.
                GameApi.RequestNodes(target.Position + Flatland.Flat(target.Velocity) * BackupPlan.MeetAhead(target.Speed, 0.6), NodeArea);
            }
            Inform(now, dt, target, state, config, heat);
            Reinforced = Rammed = Contact = false;
            Sneaked = 0;
            Attack = null;
            waves.Update(dt, state == Pursuit.Chase && radio.Heard, Active.Count(), config.Cops[heat], config.WaveShortest, config.WaveLongest);
            float weather = fleet.Config.InRain(Function.Call<float>(Hash.GET_RAIN_LEVEL));
            var takedowns = new List<TakedownKind>();
            int slot = 0;
            foreach (Cop cop in Active.OrderBy(c => c.Car.Position.DistanceToSquared(target.Position)).ToList())
            {
                if (CheckCondition(cop, now, dt, player, target, config) is TakedownKind kind)
                {
                    takedowns.Add(kind);
                }
                if (cop.Condition.Disabled)
                {
                    continue;
                }
                cop.Update(dt);
                cop.SetDamage(now, target, NearRange);
                Look(cop, now, target, state, config, heat);
                CopMove move = cop.Move;
                Drive(cop, now, dt, player, ride, state, config, heat, weather, ref slot);
                if (cop.Prey == null && cop.Move != move && (cop.Move == CopMove.Ram || cop.Move == CopMove.Swipe || cop.Move == CopMove.Block || cop.Move == CopMove.Pit))
                {
                    Attack = cop.Move;
                }
                cop.ShowBlip(config.CopBlips, state == Pursuit.Chase || state == Pursuit.Escaping, now);
            }
            if (PlayerSeen || state == Pursuit.Patrol)
            {
                lastSeen = target.Position;
                lastWay = target.Velocity;
            }
            if (now >= nextTry)
            {
                nextTry = now + TryMs;
                Clean(now, target, state, config);
                Fill(now, target, state, config, heat);
            }
            return takedowns;
        }

        /// <summary>Now and then: who's on a road of the map, and which police go after rivals.</summary>
        void LookAtMap(int now, Vehicle ride, Entity target, Pursuit state, IReadOnlyList<Rival> racing, HeatConfig config)
        {
            if (now < nextMap)
            {
                return;
            }
            nextMap = now + LookMs;
            playerOnMap = ride != null && CopDriver.OnMap(fleet, ride);
            ShareRivals(now, state, racing, target.Position, config);
            foreach (Cop cop in Active)
            {
                cop.OnMap = CopDriver.OnMap(fleet, cop.Car);
                cop.PreyOnMap = cop.Prey != null && CopDriver.OnMap(fleet, cop.Prey.Car);
            }
        }

        /// <summary>One frame of a car that can drive. slot is the place in line of the next one after the player on the freeway.</summary>
        void Drive(Cop cop, int now, float dt, Ped player, Vehicle ride, Pursuit state, HeatConfig config, int heat, float weather, ref int slot)
        {
            Rival prey = cop.Prey;
            Vehicle chased = prey?.Car ?? ride;
            ChaseOrder order = ChaseOrder.From(ViewOf(cop, now, ride, state, config, heat));
            if (order.Told)
            {
                cop.Tell(now);
            }
            if (order.Waits)
            {
                cop.Ahead = true;
                cop.Goal = null;
            }
            if (order.Knows && prey == null)
            {
                cop.Chases(now);
                cop.Forget();
            }
            CopTask was = cop.Task;
            if (order.Chases && cop.TakesRoad(now, dt, chased, prey != null ? cop.PreyOnMap : playerOnMap))
            {
                cop.DriveRoad(now, dt, chased, rideTop, fleet, config, heat, order.CanAttack, prey != null ? 0 : slot++, weather, log);
                if (was != CopTask.Road)
                {
                    cop.SetSiren(true, true);
                }
                return;
            }
            cop.LeaveRoad();
            if (order.Chases && !order.CatchesUp)
            {
                cop.ChaseSlow(now, dt, prey?.Driver ?? player, chased, config, heat, order.CanAttack, random);
                if (was != CopTask.Chase && was != CopTask.Ram && was != CopTask.Block)
                {
                    cop.SetSiren(true, true);
                }
                return;
            }
            cop.StopAttack();
            Direct(cop, now, player, state, order.Knows);
        }

        ChaseView ViewOf(Cop cop, int now, Vehicle ride, Pursuit state, HeatConfig config, int heat) => new ChaseView
        {
            Chase = state == Pursuit.Chase,
            InCar = ride != null,
            HasPrey = cop.Prey != null,
            Attacking = cop.Attacking,
            Sees = cop.Sees,
            Knows = cop.Knows(now, config.LostAfter),
            Ahead = cop.Ahead,
            Coming = ride != null && IsComing(cop, ride),
            InFront = IsInFront(cop, ride),
            OnRoad = cop.OnMap && cop.Driving,
            PlayerOnRoad = playerOnMap,
            Distance = ride == null ? 0f : cop.Car.Position.DistanceTo(ride.Position),
            PlayerSeen = PlayerSeen,
            RadioHeard = radio.Heard,
            Attackers = cops.Count(c => c.Prey == null && c.Attacking),
            MostAttackers = config.Attackers[heat],
        };

        /// <summary>Roadblocks on the player's road ahead, a race's route or the road straight on. True in the frame the player gets past one.</summary>
        public bool UpdateRoadblock(int now, float dt, Entity target, Pursuit state, RaceRoute route, HeatConfig config, int heat)
        {
            return roadblock.Update(now, dt, target, state == Pursuit.Chase && heat >= config.RoadblockFrom, state == Pursuit.Escaping, PlayerSeen, () => RoadAhead(target, route), config, heat);
        }

        /// <summary>Nodes by their distance ahead of the player, on a race's route or the road straight on; null off the freeway.</summary>
        Func<float, RoadNode?> RoadAhead(Entity target, RaceRoute route)
        {
            Vector3 way = Flatland.Flat(target.Velocity);
            if (route != null)
            {
                return route.Ahead(target.Position, way);
            }
            return fleet.Map.Find(target.Position, way, OnRoad, out MapRoad road, out float along) ? distance => fleet.Map.NodeAhead(road, along, distance) : (Func<float, RoadNode?>)null;
        }

        /// <summary>
        /// With no chase, puts police on the player's road ahead now and then, for them to meet: around the middle of a race,
        /// too. toGoal is the race's distance left, m, null for a duel or no race; route is null with no race on.
        /// </summary>
        public void UpdateRoadPatrols(int now, float dt, Entity target, Pursuit state, RaceRoute route, float? toGoal, HeatConfig config, int heat)
        {
            bool racing = toGoal.HasValue;
            if (racing && !raced)
            {
                roadPatrols.StartRace(route.Length);
            }
            else if (!racing && (raced || state != patrolBefore))
            {
                roadPatrols.Rest(config.RoadPatrolEvery[heat]);
            }
            raced = racing;
            patrolBefore = state;
            roadPatrols.Drive(target.Speed * dt);
            if (state != Pursuit.Patrol || now < quietUntil)
            {
                places.Clear();
                return;
            }
            if (places.Count > 0)
            {
                CreateOnRoad(now, target, config, heat);
                return;
            }
            if (config.RoadPatrol[heat] == 0 || target.Speed < FastPlayer || !(roadPatrols.Due(target.Speed, toGoal) is float distance) || !(RoadAhead(target, route) is Func<float, RoadNode?> ahead))
            {
                return;
            }
            roadPatrols.Rest(config.RoadPatrolEvery[heat], distance);
            for (int i = 0; i < config.RoadPatrol[heat]; i++)
            {
                if (ahead(distance + i * PatrolGap) is RoadNode node)
                {
                    places.Enqueue(node);
                }
            }
            log(I($"{places.Count} police on patrol {distance:0} m ahead on the player's road{(toGoal.HasValue ? I($", {toGoal.Value:0} m to the goal") : "")}"));
        }

        /// <summary>The next car of those together, or none where the player is too close by now.</summary>
        void CreateOnRoad(int now, Entity target, HeatConfig config, int heat)
        {
            if (!Load(now, config, heat))
            {
                return;
            }
            RoadNode node = places.Dequeue();
            Vector3 place = node.Beside(node.Lanes.Offset(random.Next(node.Lanes.Count)));
            if (place.DistanceTo(target.Position) < config.AppearFrom || !IsFree(place, target.Position) || !(Create(place, Roads.HeadingOf(node.Direction), PatrolStart, config, heat) is Cop cop))
            {
                log("no room for police on the player's road");
                return;
            }
            cop.OnFreeway = true;
            log(I($"cop {cop.Id} created: {cop.Car.DisplayName}, on the player's road, {place.DistanceTo(target.Position):0} m away"));
        }

        /// <summary>A car of the model picked by Load, and its officer; null when the game has no room for them. speed is m/s.</summary>
        Cop Create(Vector3 position, float heading, float speed, HeatConfig config, int heat)
        {
            Vehicle car = GameApi.CreateVehicle(new Model(carName), position, heading);
            Ped officer = car == null ? null : GameApi.CreateCop(car, new Model(OfficerFor(carName)));
            if (officer == null)
            {
                car?.Delete();
                return null;
            }
            GameApi.Claim(car);
            GameApi.Claim(officer);
            Cop cop = Make(car, officer, config, heat);
            car.Velocity = car.ForwardVector * speed;
            cops.Add(cop);
            carName = null;
            return cop;
        }

        /// <summary>On its way to a place that the player still has in front of them.</summary>
        static bool IsComing(Cop cop, Entity player) =>
            cop.Ahead && cop.Goal is Vector3 goal && BackupPlan.IsAhead(goal, player.Position, Flatland.Flat(player.Velocity), 0f);

        /// <summary>On the freeway, ahead of the player and going their way.</summary>
        bool IsInFront(Cop cop, Vehicle ride) => ride != null && playerOnMap && cop.OnMap && cop.Driving && cop.IsAheadOf(ride);

        /// <summary>From its Heat level, a helicopter comes for a time; while it sees the player, every police car knows where they are.</summary>
        void UpdateHelicopter(int now, float dt, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            Heli.Update(dt, state == Pursuit.Chase && heat >= config.HeliFrom, state != Pursuit.Patrol,
                BackupWaves.Between(random, config.HeliShortest, config.HeliLongest), config.HeliEvery * BackupWaves.Between(random, 1f - HeliVary, 1f + HeliVary), config.HeliDelay);
            if (Heli.On)
            {
                helicopter.Call(target);
            }
            else
            {
                helicopter.Leave(now, target);
            }
            helicopter.Update(now, dt, target, state, area.Middle, config);
            if (helicopter.Sees)
            {
                foreach (Cop cop in Active)
                {
                    cop.Tell(now);
                }
            }
        }

        /// <summary>What police without sight of the player go by: the radio in a chase, and the area to search after it.</summary>
        void Inform(int now, float dt, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            bool searching = state == Pursuit.Escaping || state == Pursuit.Searching, searched = before == Pursuit.Escaping || before == Pursuit.Searching;
            if (state != before)
            {
                if (searching != searched)
                {
                    cops.ForEach(c => c.Forget());
                }
                if (state != Pursuit.Chase)
                {
                    radio.Clear();
                    meetUntil = -1;
                }
                if (searching && !searched)
                {
                    area.Begin(now, lastSeen, lastWay);
                }
                before = state;
            }
            if (searching)
            {
                area.Update(now, dt, target.Position);
            }
            else if (state == Pursuit.Chase && radio.Update(now, PlayerSeen, target.Position, target.Velocity, helicopter.Sees ? HeliEvery : config.RadioEvery, helicopter.Sees ? 0f : config.RadioError))
            {
                SendAhead(now, config, heat);
            }
        }

        /// <summary>After a report, sends cars that are ahead of the player already farther ahead, up to the Heat level's number.</summary>
        void SendAhead(int now, HeatConfig config, int heat)
        {
            Vector3 way = Flatland.Flat(radio.Velocity);
            if (radio.Velocity.Length() < 3f || !PlaceAhead(radio.Seen, way, Math.Max(AheadLeast, Math.Min(AheadMost, radio.Velocity.Length() * AheadTime)), out Vector3 place))
            {
                return;
            }
            float left = radio.Seen.DistanceTo(place);
            // The player has passed them, or the place they were sent to.
            foreach (Cop cop in Active.Where(c => c.Ahead && !BackupPlan.IsAhead(c.Goal ?? c.Car.Position, radio.Seen, way, 0f)))
            {
                cop.Forget();
            }
            IEnumerable<Cop> able = Active.Where(c => c.Prey == null && c.Driving && !c.Ahead && !c.Knows(now, config.LostAfter) && c.Car.Position.DistanceTo(place) < left * 0.8f);
            foreach (Cop cop in able.OrderBy(c => c.Car.Position.DistanceTo(place)).Take(Math.Max(0, config.Ahead[heat] - Active.Count(c => c.Ahead))).ToList())
            {
                cop.Ahead = true;
                cop.Goal = place;
                log(I($"cop {cop.Id} sent ahead: {cop.Car.Position.DistanceTo(place):0} m to go, {left:0} m ahead of the player"));
            }
        }

        /// <summary>A place on the player's road ahead of them, where they go if they go straight on.</summary>
        bool PlaceAhead(Vector3 from, Vector3 way, float distance, out Vector3 place)
        {
            if (fleet.Map.Find(from, way, OnRoad, out MapRoad road, out float along))
            {
                place = fleet.Map.NodeAhead(road, along, distance).Position;
                return true;
            }
            return GameApi.TrafficHeading(from + way * distance, out _, out place);
        }

        /// <summary>In a race with a chase on, one police car goes after each rival, and at least one that sees the player, or is the closest, stays with them.</summary>
        void ShareRivals(int now, Pursuit state, IReadOnlyList<Rival> racing, Vector3 player, HeatConfig config)
        {
            List<Rival> rivals = state == Pursuit.Chase ? racing.Where(r => r.Car.Position.DistanceTo(player) < RivalRange).ToList() : new List<Rival>();
            foreach (Cop cop in cops.Where(c => c.Prey != null))
            {
                if (!rivals.Contains(cop.Prey) || !cop.Driving || cop.Stuck > StuckTime || cop.Car.Position.DistanceTo(cop.Prey.Car.Position) > RivalChase.Lost)
                {
                    log(I($"cop {cop.Id} leaves rival {cop.Prey.Id}"));
                    cop.Prey = null;
                }
            }
            List<Cop> own = Active.Where(c => c.Prey == null).ToList();
            if (own.Count == 0)
            {
                Cop back = Active.OrderBy(c => c.Car.Position.DistanceTo(player)).FirstOrDefault();
                if (back != null)
                {
                    back.Prey = null;
                }
                return;
            }
            Cop stays = own.OrderBy(c => c.Knows(now, config.LostAfter) ? 0 : 1).ThenBy(c => c.Car.Position.DistanceTo(player)).First();
            List<Cop> free = own.Where(c => c != stays && c.Driving && !c.Attacking).ToList();
            List<Rival> alone = rivals.Where(r => !cops.Any(c => c.Prey == r)).ToList();
            foreach ((int cop, int rival) in RivalChase.Share(free.Select(c => c.Car.Position).ToList(), alone.Select(r => r.Car.Position).ToList(), own.Count - 1))
            {
                free[cop].Prey = alone[rival];
                log(I($"cop {free[cop].Id} goes after rival {alone[rival].Id}"));
            }
        }

        /// <summary>Deletes every car.</summary>
        public void DeleteAll()
        {
            foreach (Cop cop in cops.ToList())
            {
                Remove(cop, "cleared", true);
            }
            Reset();
        }

        /// <summary>Deletes the cars out of view, and gives the others back to the game.</summary>
        public void ReleaseAll()
        {
            foreach (Cop cop in cops.ToList())
            {
                Remove(cop, "run ended", !cop.Exists || !PlayerView.Sees(cop.Car.Position));
            }
            Reset();
        }

        void Reset()
        {
            helicopter.Remove("cleared");
            roadblock.Reset();
            Heli.Reset();
            carName = null;
            meetUntil = -1;
            radio.Clear();
            before = Pursuit.Patrol;
            places.Clear();
            quietUntil = 0;
        }

        /// <summary>Takes over a speed trap's car and officer, who have seen the player.</summary>
        public void Adopt(int now, int handle, HeatConfig config, int heat)
        {
            if (handle <= 0 || !(Entity.FromHandle(handle) is Vehicle car) || !car.Exists() || car.IsDead
                || !(car.Driver is Ped officer) || !officer.Exists() || officer.IsDead)
            {
                log("speed trap's officer not taken over");
                return;
            }
            GameApi.Claim(car);
            GameApi.Claim(officer);
            car.IsPositionFrozen = false;
            Cop cop = Make(car, officer, config, heat);
            // Its radar told it where the player is, headlights or not.
            cop.Look(now, true, cop.Blind.Look(0f, true, false, false, false, true, config.SpotTime, config.LostAfter));
            cop.NextLook = now + HandedMs;
            cops.Add(cop);
            log(I($"cop {cop.Id} taken over from a speed trap: {car.DisplayName}"));
        }

        /// <summary>Gives a speed trap's car and officer back to the game, for a reading that doesn't count.</summary>
        public static void Dismiss(int handle)
        {
            if (handle <= 0 || !(Entity.FromHandle(handle) is Vehicle car) || !car.Exists())
            {
                return;
            }
            Ped officer = car.Driver;
            GameApi.Claim(car);
            car.IsPositionFrozen = false;
            if (officer != null && officer.Exists())
            {
                GameApi.Claim(officer);
                GameApi.LetGo(officer);
                GameApi.Release(officer);
            }
            GameApi.Release(car);
        }

        Cop Make(Vehicle car, Ped officer, HeatConfig config, int heat)
        {
            var cop = new Cop(nextId++, car, officer, config, heat, rideTop);
            CarLimits own = Rival.LimitsOf(car.Model), limits = cop.LimitsNow(config, heat, rideTop);
            log(I($"cop {cop.Id}, {car.DisplayName}: {Rival.MassOf(car.Model):0} kg, {own.Top * ToKmh:0} km/h, grip {own.Grip:0.0}; up to {limits.Top * ToKmh:0} km/h, {limits.Accel:0.0} m/s2, grip {limits.Grip:0.0} after the player's {rideTop * ToKmh:0} km/h; health {HitDamage.Health(rideTop, config.SportsCarHealth) * 100f:0}%"));
            return cop;
        }

        /// <summary>No new cars for a time, ms.</summary>
        public void Hold(int now, int ms) => nextPatrol = nextBackup = quietUntil = now + ms;

        /// <summary>The kind of takedown in the frame the car is disabled in, where it is one.</summary>
        TakedownKind? CheckCondition(Cop cop, int now, float dt, Ped player, Entity target, HeatConfig config)
        {
            if (HitBy(cop.Car, target, true) || HitBy(cop.Car, player, true) || HitBy(cop.Officer, player, true))
            {
                bool weapon = IsWeapon(cop, player, target);
                cop.Condition.Contact(weapon);
                if (!weapon)
                {
                    cop.Hit();
                    Rammed |= cop.WasRammed;
                    Contact |= !cop.WasRammed && cop.Prey == null;
                }
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, cop.Car.Handle);
                Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, cop.Officer.Handle);
            }
            bool after = cop.Task == CopTask.Road || cop.Task == CopTask.Chase || cop.Task == CopTask.Ram || cop.Task == CopTask.Block;
            bool holding = !cop.Driving || !after || cop.Car.Position.DistanceTo(target.Position) < Beside;
            if (!cop.Condition.Update(dt, cop.Car.IsDead ? 0f : cop.Car.BodyHealth, cop.Car.Speed, cop.Car.IsUpsideDown, holding, cop.Officer.IsDead || cop.Car.IsDead, config))
            {
                return null;
            }
            TakedownKind? kind = cop.Condition.IsTakedown(config) ? cop.Condition.ByWeapon ? TakedownKind.Shot : TakedownKind.Rammed
                : cop.Prey == null && cop.Chased(now, CrashTime) ? TakedownKind.Clean : (TakedownKind?)null;
            log(I($"cop {cop.Id} disabled{(kind.HasValue ? ", takedown: " + kind : "")}: {cop.Doing}, body {cop.Car.BodyHealth:0}, engine {cop.Car.EngineHealth:0}, {cop.Car.Speed * ToKmh:0} km/h, {cop.Car.Position.DistanceTo(target.Position):0} m away, on its roof {cop.Car.IsUpsideDown}, officer dead {cop.Officer.IsDead}"));
            cop.Disable(now);
            if (kind.HasValue && kind != TakedownKind.Clean && config.Explode)
            {
                cop.LightFuse(now);
            }
            return kind;
        }

        /// <summary>orCar counts damage by the attacker's car, too.</summary>
        static bool HitBy(Entity victim, Entity attacker, bool orCar) =>
            Function.Call<bool>(Hash.HAS_ENTITY_BEEN_DAMAGED_BY_ENTITY, victim.Handle, attacker.Handle, orCar);

        /// <summary>Whether the player's hit was a weapon's, and not their car's.</summary>
        static bool IsWeapon(Cop cop, Ped player, Entity target)
        {
            if (!(target is Vehicle) || cop.Car.Position.DistanceTo(target.Position) > RamReach)
            {
                return true;
            }
            return !Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, cop.Car.Handle, target.Handle) && (HitBy(cop.Car, player, false) || HitBy(cop.Officer, player, false));
        }

        void Look(Cop cop, int now, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            if (now < cop.NextLook)
            {
                return;
            }
            const int MapAndObjects = 17;
            cop.NextLook = now + LookMs;
            bool chasing = state == Pursuit.Chase && cop.Knows(now, config.LostAfter);
            bool reaches = CopSight.Reaches(cop.Body.Position, cop.Body.ForwardVector, target.Position, config.View[heat], config.RearView, chasing);
            bool view = reaches
                && (Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, cop.Body.Handle, target.Handle, MapAndObjects)
                    || GameApi.MapClear(cop.Body.Position + Vector3.WorldUp * Eyes, target.Position + Vector3.WorldUp * Eyes));
            bool searching = state == Pursuit.Searching, behind = Vector3.Dot(cop.Body.Position - target.Position, Flatland.Flat(target.Velocity)) < 0f;
            // Those after the player already look for them; and brake lights can't be seen from the front.
            bool brakes = Ride.On && Ride.Brakes && behind, atOnce = state == Pursuit.Chase || state == Pursuit.Escaping || Ride.Clocked || brakes;
            float inView = cop.Blind.InView, time = !Ride.On ? config.SpotTime : searching ? config.BlindSearchTime : config.BlindTime;
            cop.Look(now, view, cop.Blind.Look(LookMs / 1000f, view, Ride.On, searching || Ride.Offends, behind, atOnce, time, config.LostAfter));
            if (cop.Blind.Passed)
            {
                Sneaked++;
                log(I($"blind attack: past cop {cop.Id} after {inView:0.0} s in view, {state}, {target.Speed * ToKmh:0} km/h, cop {cop.Car.Speed * ToKmh:0} km/h"));
            }
            else if (cop.Blind.Noticed && Ride.On && (searching || state == Pursuit.Patrol))
            {
                log(I($"headlights off: cop {cop.Id} sees the player after {cop.Blind.InView:0.0} s in view{(brakes ? ", by the brake lights" : Ride.Clocked ? ", by a speed trap" : "")}"));
            }
        }

        /// <summary>Orders for those not after a car: on patrol, by radio, in a search, and for a player on foot. knows is whether it sees the player in a chase.</summary>
        void Direct(Cop cop, int now, Ped player, Pursuit state, bool knows)
        {
            CopTask was = cop.Task;
            if (state == Pursuit.Chase)
            {
                if (knows)
                {
                    bool close = cop.Body.Position.DistanceTo(player.Position) < FightRange;
                    cop.Order(close ? CopTask.Fight : CopTask.Respond, player, player.Position, now);
                }
                else if (cop.Ahead && (!cop.Goal.HasValue || cop.Car.Position.DistanceTo2D(cop.Goal.Value) < Arrived))
                {
                    cop.Goal = null;
                    cop.Order(CopTask.Ahead, player, Vector3.Zero, now);
                }
                else if (radio.Heard)
                {
                    cop.Order(CopTask.Respond, player, cop.Ahead ? cop.Goal.Value : radio.PlaceFor(cop.Id), now);
                }
                else
                {
                    cop.Order(CopTask.Patrol, player, Vector3.Zero, now);
                }
            }
            else if (state == Pursuit.Patrol)
            {
                cop.Order(CopTask.Patrol, player, Vector3.Zero, now);
            }
            else
            {
                Search(cop, now, player);
            }
            if (cop.Task != was)
            {
                bool called = cop.Task != CopTask.Patrol;
                cop.SetSiren(called, called && state == Pursuit.Chase);
            }
        }

        /// <summary>Each car goes from place to place in the area, away from the others.</summary>
        void Search(Cop cop, int now, Ped player)
        {
            if (cop.Goal is Vector3 goal && (now > cop.GoalUntil || cop.Car.Position.DistanceTo2D(goal) < Reached))
            {
                area.Done(goal);
                cop.Goal = null;
            }
            if (!cop.Goal.HasValue)
            {
                Vector3 place = area.Pick(Active.Where(c => c != cop && c.Goal.HasValue).Select(c => c.Goal.Value).ToList());
                cop.Goal = GameApi.TrafficHeading(place, out _, out Vector3 node) ? node : place;
                cop.GoalUntil = now + SearchMs;
            }
            cop.Order(CopTask.Search, player, cop.Goal.Value, now);
        }

        /// <summary>Removes old wrecks, far patrols, and cars that lost the player and are far behind or stuck.</summary>
        void Clean(int now, Entity target, Pursuit state, HeatConfig config)
        {
            foreach (Cop cop in cops.ToList())
            {
                float distance = cop.Car.Position.DistanceTo(target.Position);
                if (cop.Condition.Disabled)
                {
                    if (now - cop.DisabledAt > KeepWreckMs || distance > WreckRange)
                    {
                        Remove(cop, "wreck", !PlayerView.Sees(cop.Car.Position));
                    }
                    continue;
                }
                if (cop.Prey != null || cop.Saw(now, config.LostAfter))
                {
                    continue;
                }
                bool chase = state == Pursuit.Chase, stuck = chase && !cop.Ahead && cop.Driving && cop.Stuck > StuckTime && distance > StuckRange;
                if ((stuck || distance > (chase && !IsComing(cop, target) ? config.GiveUp : PatrolEnd)) && !PlayerView.Sees(cop.Car.Position))
                {
                    Remove(cop, I($"{(stuck ? "stuck" : "far away")}, {distance:0} m"), true);
                }
            }
        }

        /// <summary>
        /// Creates a car when there are too few: on patrol, around the player; in a chase, once it's on the radio, on a road near
        /// the freeway ahead of a fast player, or behind them where there's none; or around a slow one.
        /// </summary>
        void Fill(int now, Entity target, Pursuit state, HeatConfig config, int heat)
        {
            bool chase = state == Pursuit.Chase;
            bool wanted = state == Pursuit.Patrol ? Active.Count() < config.Patrols[heat] : chase && PlayerSeen && waves.Left > 0;
            if (now < (chase ? nextBackup : nextPatrol) || !wanted || places.Count > 0 || !Load(now, config, heat))
            {
                return;
            }
            bool fast = chase && playerOnMap && target.Speed > FastPlayer, behind = false;
            Vector3 position;
            float heading;
            if (!fast)
            {
                meetUntil = -1;
                if (!Around(target, config, !chase && random.NextDouble() < PatrolOnRoad, out position, out heading))
                {
                    return;
                }
            }
            else if (!FromNearbyRoad(now, target, config, out position, out heading))
            {
                behind = now > meetUntil && OnRoadBehind(target, config, out position, out heading);
                if (!behind)
                {
                    return;
                }
            }
            string model = carName;
            if (!(Create(position, heading, behind ? Math.Min(MostStart, target.Speed) : Start, config, heat) is Cop cop))
            {
                return;
            }
            cop.Ahead = fast && !behind;
            cop.Goal = cop.Ahead ? meet : (Vector3?)null;
            log(I($"cop {cop.Id} created: {model}, {state}{(behind ? ", behind" : cop.Ahead ? I($", from a road {position.DistanceTo(meet):0} m from a place {meet.DistanceTo(target.Position):0} m ahead") : "")}, {position.DistanceTo(target.Position):0} m away"));
            Reinforced |= chase && waves.Came(config.WaveShortest, config.WaveLongest);
            // With no road near, the rest of a wave comes from behind at once.
            meetUntil = behind && waves.Left > 0 ? now - 1 : -1;
            if (chase)
            {
                nextBackup = now + WaveGapMs;
            }
            else
            {
                nextPatrol = now + (int)(config.PatrolEvery * 1000.0 * (1.0 + PatrolVary * (2.0 * random.NextDouble() - 1.0)));
            }
        }

        /// <summary>Picks a car, one of the Heat level's or a heavy one, and is true once it and its officer are loaded.</summary>
        bool Load(int now, HeatConfig config, int heat)
        {
            if (carName == null)
            {
                List<string> Usable(string[] cars) => cars.Where(c => new Model(c).IsInCdImage && new Model(c).IsVehicle).ToList();
                List<string> usable = random.NextDouble() < config.Heavy[heat] ? Usable(config.HeavyCars) : new List<string>();
                usable = usable.Count > 0 ? usable : Usable(config.Cars[heat]);
                if (usable.Count == 0)
                {
                    return false;
                }
                carName = usable[random.Next(usable.Count)];
                loadStart = now;
            }
            bool car = GameApi.Load(new Model(carName)), officer = GameApi.Load(new Model(OfficerFor(carName)));
            if (car && officer)
            {
                return true;
            }
            if (now - loadStart > LoadMs)
            {
                log("not loaded: " + carName);
                carName = null;
            }
            return false;
        }

        public static string OfficerFor(string car)
        {
            string name = car.ToLowerInvariant();
            return name == "riot" ? "s_m_y_swat_01" : name.Contains("sheriff") ? "s_m_y_sheriff_01" : name.StartsWith("fbi", StringComparison.Ordinal) ? "s_m_m_fibsec_01" : "s_m_y_cop_01";
        }

        /// <summary>The closest a car can appear, m: farther from a fast player, who is there sooner.</summary>
        static float NearestStart(Entity target, HeatConfig config) => Math.Max(config.AppearFrom, Math.Min(FarStart, target.Speed * StartTime));

        /// <summary>
        /// A free place out of view on a road near one ahead on the player's, from where a car gets there in time, headed that
        /// way. Some tries at random; call again until the time for it is over.
        /// </summary>
        bool FromNearbyRoad(int now, Entity target, HeatConfig config, out Vector3 position, out float heading)
        {
            position = Vector3.Zero;
            heading = 0f;
            if (meetUntil < 0)
            {
                meetUntil = now + MeetMs;
            }
            if (!fleet.Map.Find(target.Position, Flatland.Flat(target.Velocity), OnRoad, out MapRoad road, out float along))
            {
                return false;
            }
            Vector3 goal = meet = fleet.Map.NodeAhead(road, along, BackupPlan.MeetAhead(target.Speed, random.NextDouble())).Position;
            float most = BackupPlan.MostTravel(goal.DistanceTo(target.Position), target.Speed);
            for (int i = 0; i < MeetTries; i++)
            {
                double angle = random.NextDouble() * Math.PI * 2.0, away = SideLeast + random.NextDouble() * (SideMost - SideLeast);
                Vector3 near = goal + new Vector3((float)(Math.Cos(angle) * away), (float)(Math.Sin(angle) * away), 0f);
                if (!GameApi.TrafficHeading(near, out heading, out Vector3 node) || node.DistanceTo(goal) > SideMost * 1.2f || fleet.Map.HasHighway(node, OffHighway))
                {
                    continue;
                }
                double turn = heading * Math.PI / 180.0;
                Vector3 facing = new Vector3(-(float)Math.Sin(turn), (float)Math.Cos(turn), 0f);
                position = node + Flatland.Right(facing) * LaneOffset;
                if (Vector3.Dot(facing, goal - node) > 0f && position.DistanceTo(target.Position) >= config.AppearFrom && position.DistanceTo(target.Position) < PatrolEnd - 50f && IsFree(position, target.Position)
                    && Function.Call<float>(Hash.CALCULATE_TRAVEL_DISTANCE_BETWEEN_POINTS, node.X, node.Y, node.Z, goal.X, goal.Y, goal.Z) <= most)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A free place out of view on the player's road behind them, going their way.</summary>
        bool OnRoadBehind(Entity target, HeatConfig config, out Vector3 position, out float heading)
        {
            const float Step = 50f;
            position = Vector3.Zero;
            heading = 0f;
            if (!fleet.Map.Find(target.Position, Flatland.Flat(target.Velocity), OnRoad, out MapRoad road, out float along))
            {
                return false;
            }
            for (float distance = config.AppearFrom; distance <= config.AppearFrom + StartSpan; distance += Step)
            {
                RoadNode node = fleet.Map.NodeBehind(road, along, distance);
                position = node.Beside(node.Lanes.Last);
                if (position.DistanceTo(target.Position) >= config.AppearFrom * 0.9f && IsFree(position, target.Position))
                {
                    heading = Roads.HeadingOf(node.Direction);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A free place out of view on a road around the player, ahead when they're fast; one try at random. onRoad is whether it
        /// can be on theirs, or on a highway.
        /// </summary>
        bool Around(Entity target, HeatConfig config, bool onRoad, out Vector3 position, out float heading)
        {
            position = Vector3.Zero;
            heading = 0f;
            float least = NearestStart(target, config);
            GameApi.RequestNodes(target.Position, least + StartSpan);
            Vector3 way = target.Velocity;
            double angle = target.Speed > FastPlayer ? Math.Atan2(way.Y, way.X) + (random.NextDouble() * 2.0 - 1.0) * AheadAngle : random.NextDouble() * Math.PI * 2.0;
            double away = least + random.NextDouble() * StartSpan;
            Vector3 near = target.Position + new Vector3((float)(Math.Cos(angle) * away), (float)(Math.Sin(angle) * away), 0f);
            if (!GameApi.TrafficHeading(near, out heading, out Vector3 node))
            {
                return false;
            }
            double turn = heading * Math.PI / 180.0;
            position = node + new Vector3((float)Math.Cos(turn), (float)Math.Sin(turn), 0f) * LaneOffset;
            float distance = position.DistanceTo(target.Position);
            if (!onRoad && (fleet.Map.HasHighway(node, OffHighway) || (target.Speed > FastPlayer && !BackupPlan.IsBeside(node, target.Position, Flatland.Flat(way)))))
            {
                return false;
            }
            return distance >= config.AppearFrom && distance <= PatrolEnd - 100f && IsFree(position, target.Position);
        }

        static bool IsFree(Vector3 place, Vector3 player) =>
            World.GetNearbyVehicles(place, Clear).Length == 0 && (place.DistanceTo(player) > Unnoticed || !PlayerView.Sees(place));

        void Remove(Cop cop, string why, bool delete)
        {
            cops.Remove(cop);
            log(I($"cop {cop.Id} removed: {why}"));
            if (delete)
            {
                cop.Delete();
            }
            else
            {
                cop.Release();
            }
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
