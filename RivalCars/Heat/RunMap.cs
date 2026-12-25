using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>What's on a run's round map, and the way to the player's own waypoint. MapHud draws the map.</summary>
    sealed class RunMap
    {
        readonly Fleet fleet;
        readonly CopFleet police;
        readonly StationList stations;
        readonly RaceSpots spots;
        readonly HeatRace race;
        readonly HeatLog log;
        readonly MapZoom zoom = new MapZoom();
        readonly MapSway sway = new MapSway();
        readonly MapWatch mapWatch = new MapWatch();
        readonly ScriptWatch scriptWatch = new ScriptWatch();
        readonly ScriptChanges scriptChanges = new ScriptChanges();
        readonly WaypointGuide guide = new WaypointGuide();
        int nextName;
        string street = "", areaName = "";

        public RunMap(Fleet fleet, CopFleet police, StationList stations, RaceSpots spots, HeatRace race, HeatLog log)
        {
            this.fleet = fleet;
            this.police = police;
            this.stations = stations;
            this.spots = spots;
            this.race = race;
            this.log = log;
        }

        /// <summary>The player's own, outside a race; null for none.</summary>
        public Vector3? Waypoint { get; private set; }

        /// <summary>The map's distance from its place, as of the last Draw.</summary>
        public PointF Sway => sway.Offset;

        /// <summary>For a new run.</summary>
        public void Reset()
        {
            zoom.Reset();
            sway.Reset();
            mapWatch.Reset();
            scriptWatch.Reset();
            scriptChanges.Reset();
            nextName = 0;
        }

        /// <summary>Looks for the player's own waypoint, and the way over the freeways toward it; a race has its own.</summary>
        public void FindWaypoint(int now, Entity target)
        {
            Waypoint = !race.On && Game.IsWaypointActive ? World.WaypointPosition : (Vector3?)null;
            guide.Update(now, fleet.Map, target.Position, WayOf(target), Waypoint);
        }

        /// <summary>On the way to the player's waypoint, as close as a race's forks show; null for none.</summary>
        public Fork? NextFork(Entity target, HeatConfig config)
        {
            Fork? next = config.ForkArrow > 0f ? guide.NextFork(target.Position, WayOf(target)) : null;
            return next?.Distance < HeatRace.ForkRange(target.Speed, config) ? next : null;
        }

        static Vector3 WayOf(Entity target) => target is Vehicle car ? CopDriver.WayOf(car) : target.ForwardVector;

        /// <summary>Draws the round map in place of the game's.</summary>
        public void Draw(int now, float dt, Entity target, Pursuit state, HeatConfig config)
        {
            const int NameMs = 500, FlashMs = 400;
            if (config.MapAlone)
            {
                GameHud.Hide();
            }
            Vector3 at = target.Position;
            if (now >= nextName)
            {
                nextName = now + NameMs;
                street = GameApi.StreetName(at);
                areaName = GameApi.AreaName(at);
            }
            if (target is Vehicle car)
            {
                sway.Update(now, dt, car.Handle, car.Velocity, car.RightVector, car.ForwardVector, car.IsInAir, config.MapSway ? config.MapSwayAmount : 0f);
            }
            else
            {
                sway.Reset();
            }
            var scene = new MapScene
            {
                Player = at,
                Heading = target.Heading,
                View = GameplayCamera.Rotation.Z,
                Range = zoom.Update(dt, target.Speed, config.MapNear, config.MapFar),
                Way = race.On ? race.WayLine : guide.Line,
                Own = !race.On,
                State = state,
                Flash = now / FlashMs % 2 == 0,
                Street = street,
                Area = areaName,
                Sway = sway.Offset,
            };
            if (state == Pursuit.Escaping || state == Pursuit.Searching)
            {
                (scene.SearchMiddle, scene.SearchRadius) = police.SearchPlace;
            }
            MarkPlaces(scene, now, at, config);
            scene.Marks.AddRange(fleet.Rivals.Where(r => r.Car.Exists() && r.Wreck == null).Select(r => new MapMark { Kind = MapMarkKind.Rival, Place = r.Car.Position, Heading = r.Car.Heading }));
            if (config.CopBlips)
            {
                MarkPolice(scene);
            }
            MapHud.Show(config, scene);
        }

        /// <summary>The waypoint, gas stations, and the race's goal or the race spots.</summary>
        void MarkPlaces(MapScene scene, int now, Vector3 at, HeatConfig config)
        {
            const int Stations = 3;
            if (Waypoint is Vector3 own)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Waypoint, Place = own, OnEdge = true });
            }
            int nearest = 0;
            foreach (int station in stations.Nearby(at, Stations))
            {
                scene.Marks.Add(new MapMark { Kind = stations.IsGarage(station) ? MapMarkKind.Garage : MapMarkKind.Station, Place = stations.Middle(station), OnEdge = nearest++ == 0, Faint = !stations.IsReady(station, now, config.StationCooldown) });
            }
            if (race.On)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Goal, Place = race.Goal, OnEdge = true });
                return;
            }
            int spot = spots.Nearest(at);
            scene.Marks.AddRange(spots.Active.Select(s => new MapMark { Kind = MapMarkKind.Spot, Place = spots.Place(s), OnEdge = s == spot }));
        }

        void MarkPolice(MapScene scene)
        {
            scene.Marks.AddRange(police.Active.Select(c => new MapMark { Kind = MapMarkKind.Police, Place = c.Body.Position, Heading = c.Body.Heading }));
            if (police.HelicopterPlace is Vector3 heli)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Helicopter, Place = heli });
            }
            if (police.RoadblockPlace is Vector3 block)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Roadblock, Place = block, OnEdge = true });
            }
        }

        /// <summary>Logs the round map's load, and what makes it blink. drawn is the HUD's textures and rectangles in the last frame.</summary>
        public void Watch(int now, float dt, Vector3 at, string hiddenBy, int drawn, HeatConfig config)
        {
            if (!log.On || !config.ShowMap)
            {
                return;
            }
            // GameHud isn't called with the HUD hidden.
            bool back = hiddenBy == null && GameHud.CameBack, minimapDrawn = hiddenBy == null && GameHud.Drawn;
            string seen = mapWatch.Update(now, HeatHud.Draw.HasMap, hiddenBy, HeatHud.Draw.MapInMemory, back, minimapDrawn, dt, drawn);
            if (seen != null)
            {
                log.Event(seen);
            }
            Dictionary<int, string> threads = ScriptWatch.Threads();
            scriptChanges.Update(now, threads);
            scriptWatch.Update(now, back, () => threads.Values);
            if (back)
            {
                log.Event(FormattableString.Invariant($"game's minimap back at {at.X:0}, {at.Y:0}, {(minimapDrawn ? "drawn" : "not drawn")}, HUD {(GameHud.AllHidden ? "hidden" : "not hidden")}; scripts: {scriptChanges.Describe(now)}"));
            }
        }

        /// <summary>At the end of a run.</summary>
        public void LogScripts()
        {
            string scripts = scriptWatch.Describe();
            if (scripts != null)
            {
                log.Event(scripts);
            }
        }
    }
}
