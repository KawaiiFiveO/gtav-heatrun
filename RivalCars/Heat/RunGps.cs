using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>A turn for the HUD to show.</summary>
    struct GpsRow
    {
        public TurnKind Kind;
        /// <summary>To it, and from it to the destination, m.</summary>
        public float Distance, Left;
        /// <summary>Name of the road to take; empty for none.</summary>
        public string Street;
    }

    /// <summary>What the GPS shows; Aim is None with it off, or nowhere to go.</summary>
    sealed class GpsView
    {
        public GpsAim Aim;
        /// <summary>To the destination, m.</summary>
        public float Left;
        /// <summary>The player left the way, and another is being looked for.</summary>
        public bool Lost;
        /// <summary>Where a player off all roads gets to the route; null on a road.</summary>
        public Vector3? Join;
        public IReadOnlyList<GpsRow> Turns = Array.Empty<GpsRow>();
    }

    /// <summary>A run's GPS: to a race's goal, over its route; otherwise, to the best place to go, by the way that takes the least time.</summary>
    sealed class RunGps
    {
        /// <summary>Off the race's roads for this long, s, the goal is reached over any road.</summary>
        const float OffRace = 1.5f;

        readonly Fleet fleet;
        readonly StationList stations;
        readonly RaceSpots spots;
        readonly HeatRace race;
        readonly Action<string> log;
        readonly GpsGuide guide = new GpsGuide();
        readonly GpsChoice choice = new GpsChoice();
        readonly TurnKeeper keeper = new TurnKeeper();
        readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        float offRace;

        public RunGps(Fleet fleet, StationList stations, RaceSpots spots, HeatRace race, Action<string> log)
        {
            (this.fleet, this.stations, this.spots, this.race, this.log) = (fleet, stations, spots, race, log);
        }

        /// <summary>The player's own, outside a race; null for none.</summary>
        public Vector3? Waypoint { get; private set; }

        public GpsView View { get; private set; } = new GpsView();

        /// <summary>The way on the map, from the player on.</summary>
        public IReadOnlyList<Vector3> Line { get; private set; } = Array.Empty<Vector3>();

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            choice.Reset();
            Clear();
        }

        /// <summary>Forgets the way, not what the key was set to.</summary>
        public void Clear()
        {
            guide.Clear();
            offRace = 0f;
            View = new GpsView();
            Line = Array.Empty<Vector3>();
        }

        /// <summary>The key was pressed. Gives the new mode's name.</summary>
        public string Switch(HeatConfig config) => GpsChoice.NameOf(choice.Next(Waypoint.HasValue), config.Gps);

        /// <summary>The same outside a run, where it's on or off only.</summary>
        public string Toggle() => choice.Toggle() == GpsMode.Off ? "Off" : "On";

        /// <summary>The next turn, once it's close enough to show in the middle; null for none, and with no way to show.</summary>
        public GpsRow? NextTurn(float speed, HeatConfig config) =>
            keeper.Next(config.ForkArrow > 0f && !View.Join.HasValue && View.Aim != GpsAim.None && View.Turns.Count > 0 ? View.Turns[0] : (GpsRow?)null, HeatRace.ForkRange(speed, config));

        /// <summary>Call each frame. needs has what the run knows; the rest is added here.</summary>
        public void Update(int now, float dt, Entity target, GpsNeeds needs, HeatConfig config)
        {
            Waypoint = !race.On && Game.IsWaypointActive ? World.WaypointPosition : (Vector3?)null;
            Vector3 at = target.Position, way = Flatland.Flat(target is Vehicle car ? CopDriver.WayOf(car) : target.ForwardVector);
            List<GpsTurn> onRace = race.On ? race.Turns(at, way, config.GpsTurns) : null;
            offRace = race.On && onRace == null ? offRace + dt : 0f;
            if (!race.On)
            {
                keeper.Forget();
            }
            if (!(target is Vehicle))
            {
                // On foot.
                guide.Clear();
                View = new GpsView();
                Line = Array.Empty<Vector3>();
                return;
            }
            if (config.Gps == GpsUse.Off)
            {
                View = new GpsView();
                Line = race.On ? race.WayLine : Array.Empty<Vector3>();
                return;
            }
            needs.Racing = race.On;
            // With no end of the route, there's no other way to it.
            bool off = race.On && offRace >= OffRace && race.Finish.HasValue;
            needs.NoGoal = !race.Goal.HasValue && !off;
            needs.HasWaypoint = Waypoint.HasValue;
            needs.HasSpot = spots.Active.Count > 0;
            needs.HasStation = stations.Count > 0;
            GpsAim was = choice.Aim, aim = choice.Update(needs, config);
            if (aim != was)
            {
                log(FormattableString.Invariant($"GPS: {aim}, health {needs.Health:0.00}, stake {needs.Stake}"));
            }
            if (race.On && !off)
            {
                guide.Clear();
                Line = race.WayLine;
                View = new GpsView { Aim = aim, Left = race.Left, Turns = Rows(keeper.Keep(onRace, target.Speed * dt)) };
                return;
            }
            if (guide.Update(now, dt, fleet.Streets, at, way, target.Speed, Goals(aim, now, config)))
            {
                log(FormattableString.Invariant($"GPS: way to {aim} at {guide.Route.Goal.Place.X:0}, {guide.Route.Goal.Place.Y:0}, {guide.Left:0} m, {guide.Route.TimeLeft(guide.Route.Start):0} s, from {at.X:0}, {at.Y:0}"));
            }
            Line = race.On && guide.Route == null ? race.WayLine : guide.Join.HasValue ? new[] { at }.Concat(guide.Line(LineReach(config))).ToList() : guide.Line(LineReach(config));
            View = new GpsView { Aim = guide.Route != null || race.On ? aim : GpsAim.None, Left = guide.Route != null ? guide.Left : race.Left, Lost = guide.Lost, Join = guide.Join, Turns = Rows(guide.Turns(config.GpsTurns)) };
        }

        /// <summary>Past the edge of the round map at any speed, m.</summary>
        static float LineReach(HeatConfig config) => 2f * Math.Max(config.MapNear, config.MapFar);

        List<GpsGoal> Goals(GpsAim aim, int now, HeatConfig config)
        {
            switch (aim)
            {
                case GpsAim.Goal:
                    return new List<GpsGoal> { new GpsGoal { Place = race.Finish.Value } };
                case GpsAim.Waypoint:
                    return new List<GpsGoal> { new GpsGoal { Place = Waypoint.Value, Flat = true } };
                case GpsAim.Race:
                    return spots.Active.OrderBy(s => s).Select(s => new GpsGoal { Id = s, Place = spots.Place(s), Freeway = true, Ahead = true }).ToList();
                case GpsAim.Repair:
                case GpsAim.CashOut:
                case GpsAim.Station:
                    // Points can be cashed out during a station's cooldown; the car isn't repaired.
                    List<int> ready = Enumerable.Range(0, stations.Count).Where(s => aim == GpsAim.CashOut || stations.IsReady(s, now, config.StationCooldown)).ToList();
                    return ready.Select(s => new GpsGoal { Id = s, Place = stations.Node(s) }).ToList();
                default:
                    return new List<GpsGoal>();
            }
        }

        List<GpsRow> Rows(List<GpsTurn> turns) => turns.Select(t => new GpsRow { Kind = t.Kind, Distance = t.Distance, Left = t.Left, Street = NameOf(t.Street) }).ToList();

        string NameOf(uint street)
        {
            if (street == 0)
            {
                return "";
            }
            if (!names.TryGetValue(street, out string name))
            {
                names[street] = name = GameApi.NameOfStreet(unchecked((int)street));
            }
            return name;
        }
    }
}
