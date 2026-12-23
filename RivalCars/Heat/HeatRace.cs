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
        /// <summary>Called rivals start the race once one is this close, and those farther than CallRange don't take part, m.</summary>
        const float CallNear = 60f, CallRange = 450f;
        /// <summary>Rivals this close to a challenger take part, m.</summary>
        const float GroupRange = 150f;
        const int Flag = 38;
        static readonly Color GoalColor = Color.FromArgb(70, 90, 170, 255);

        readonly Fleet fleet;
        readonly Spawner spawner;
        readonly Action<string> log;
        readonly List<Rival> rivals = new List<Rival>();
        RaceRoute route;
        Race race;
        Blip blip;
        Vector3? ownWaypoint;
        int nextWaypoint, calledAt = -1;

        public HeatRace(Fleet fleet, Spawner spawner, Action<string> log)
        {
            this.fleet = fleet;
            this.spawner = spawner;
            this.log = log;
        }

        public bool On => race != null;

        /// <summary>A race is on, or its rivals are on the way.</summary>
        public bool Busy => On || calledAt >= 0;

        public Vector3 Goal => route.Goal;
        public int Place => race.Place;
        public int Field => race.Field;
        public bool Hot => race.Hot;

        /// <summary>To the goal, m.</summary>
        public float Left { get; private set; }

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

        /// <summary>Starts a race once a challenger drives off, or called rivals are here. True when one starts.</summary>
        public bool Look(int now, Vehicle player, HeatConfig config, bool hot)
        {
            if (On)
            {
                return false;
            }
            if (calledAt >= 0)
            {
                return LookForCalled(now, player, config, hot);
            }
            Rival challenger = fleet.Rivals.FirstOrDefault(r => r.Challenger != null && r.Challenger.DroveOff);
            if (challenger == null)
            {
                return false;
            }
            challenger.Challenger = null;
            Vector3 way = CopDriver.WayOf(player);
            return Start(now, player, config, hot, fleet.Rivals.Where(r => r == challenger
                || (r.Car.Position.DistanceTo(challenger.Car.Position) < GroupRange && Vector3.Dot(CopDriver.WayOf(r.Car), way) > 0.5f)));
        }

        bool LookForCalled(int now, Vehicle player, HeatConfig config, bool hot)
        {
            if (spawner.Busy)
            {
                return false;
            }
            List<Rival> here = spawner.Called.Where(r => fleet.Rivals.Contains(r) && r.Car.Position.DistanceTo(player.Position) < CallRange).ToList();
            if (here.Count == 0)
            {
                calledAt = -1;
                GameApi.Notify("~b~HeatRun~w~: No rivals came");
                return false;
            }
            if (now - calledAt < CallMs && !here.Any(r => r.Car.Position.DistanceTo(player.Position) < CallNear))
            {
                return false;
            }
            calledAt = -1;
            return Start(now, player, config, hot, here);
        }

        bool Start(int now, Vehicle player, HeatConfig config, bool hot, IEnumerable<Rival> field)
        {
            route = RaceRoute.Make(fleet.Map, player.Position, CopDriver.WayOf(player), config.RaceDistance, fleet.Random);
            if (route == null)
            {
                log("race: no route from here");
                return false;
            }
            rivals.Clear();
            rivals.AddRange(field.Where(r => r.Wreck == null && r.Car.Exists()));
            foreach (Rival rival in rivals)
            {
                rival.Challenger = null;
                rival.HeadStart = null;
                // No slowing for radar in a race.
                rival.Brake = null;
                rival.RaceRoads = route.Roads;
            }
            race = new Race(config, rivals.Count, hot);
            Left = route.Length;
            blip = GameApi.CreateBlip(route.Goal);
            if (blip != null)
            {
                Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, Flag);
            }
            ownWaypoint = config.Waypoint && Game.IsWaypointActive ? World.WaypointPosition : (Vector3?)null;
            nextWaypoint = now;
            log(string.Format(CultureInfo.InvariantCulture, "race: {0} rivals, {1:0} m, {2} roads, to {3:0}, {4:0}{5}", rivals.Count, route.Length, route.Roads.Count, route.Goal.X, route.Goal.Y, hot ? ", hot" : ""));
            return true;
        }

        /// <summary>One frame of a race.</summary>
        public RaceEnd Update(int now, float dt, Vehicle player, HeatConfig config)
        {
            Vector3 at = player.Position;
            var field = new List<Racer>();
            Racer own = Of(at, CopDriver.WayOf(player));
            Left = Math.Max(0f, own.Left);
            foreach (Rival rival in rivals)
            {
                bool gone = !IsDriving(rival);
                Racer racer = gone ? new Racer { Left = float.MaxValue, ToGoal = float.MaxValue, Out = true } : Of(rival.Car.Position, CopDriver.WayOf(rival.Car));
                racer.Out |= racer.Left - own.Left > fleet.Config.Range;
                field.Add(racer);
                if (!gone)
                {
                    rival.ChallengeCap = Race.CapFor(own.Left - racer.Left, player.Speed);
                }
            }
            if (config.Waypoint && now >= nextWaypoint)
            {
                nextWaypoint = now + WaypointMs;
                Function.Call(Hash.SET_NEW_WAYPOINT, route.Goal.X, route.Goal.Y);
            }
            GameApi.DrawCylinder(route.Goal - Vector3.WorldUp * 2f, config.GoalRadius, 12f, GoalColor);
            return race.Update(dt, own, route.Away(at), field);
        }

        /// <summary>Ends a race or a call, and lets its rivals go.</summary>
        public void End()
        {
            calledAt = -1;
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
            race = null;
            if (blip != null && blip.Exists())
            {
                blip.Delete();
            }
            blip = null;
            if (ownWaypoint is Vector3 own)
            {
                Function.Call(Hash.SET_NEW_WAYPOINT, own.X, own.Y);
            }
            else if (nextWaypoint > 0)
            {
                Function.Call(Hash.SET_WAYPOINT_OFF);
            }
            nextWaypoint = 0;
        }

        bool IsDriving(Rival rival) => rival.Car.Exists() && rival.Wreck == null && fleet.Rivals.Contains(rival);

        Racer Of(Vector3 position, Vector3 way)
        {
            float straight = Flatland.Flatten(route.Goal - position).Length();
            return new Racer { Left = route.Left(position, way) ?? straight, ToGoal = straight };
        }
    }
}
