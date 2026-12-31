using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>What's on the round map, in a run, or with blips, outside one. MapHud draws the map.</summary>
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
        readonly RunGps gps;
        readonly GameBlips blips;
        int nextName, nextBlipLog;
        string street = "", areaName = "";

        public RunMap(Fleet fleet, CopFleet police, StationList stations, RaceSpots spots, HeatRace race, RunGps gps, HeatLog log, GameBlips blips = null)
        {
            this.blips = blips;
            this.fleet = fleet;
            this.police = police;
            this.stations = stations;
            this.spots = spots;
            this.race = race;
            this.gps = gps;
            this.log = log;
        }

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
            GameHud.ClearPauses();
            nextName = nextBlipLog = 0;
            blips?.Reset();
        }

        /// <summary>Draws the round map in place of the game's. car is the run car's place while it's marked.</summary>
        public void Draw(int now, float dt, Entity target, Pursuit state, HeatConfig config, Vector3? car = null)
        {
            const int NameMs = 500, FlashMs = 400;
            if (config.MapAlone)
            {
                GameHud.Hide(blips != null);
            }
            Vector3 at = target.Position;
            if (now >= nextName)
            {
                nextName = now + NameMs;
                street = GameApi.StreetName(at);
                areaName = GameApi.AreaName(at);
            }
            if (target is Vehicle ride)
            {
                sway.Update(now, dt, ride.Handle, ride.Velocity, ride.RightVector, ride.ForwardVector, ride.IsInAir, config.MapSway ? config.MapSwayAmount : 0f);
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
                Way = gps.Line,
                Own = gps.View.Aim == GpsAim.Waypoint,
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
            if (car is Vector3 own)
            {
                scene.Marks.Add(new MapMark { Kind = MapMarkKind.Car, Place = own, OnEdge = true });
            }
            scene.Marks.AddRange(fleet.Rivals.Where(r => r.Car.Exists() && r.Wreck == null).Select(r => new MapMark { Kind = MapMarkKind.Rival, Place = r.Car.Position, Heading = r.Car.Heading }));
            if (blips != null)
            {
                var others = new HashSet<int>(fleet.Rivals.Select(r => r.Car.Handle)) { target.Handle };
                scene.Marks.AddRange(blips.Marks(now, at, Math.Max(config.MapNear, config.MapFar), others, scene.Flash, config.FreeIcons == MapIcons.Minimal));
                LogBlips(now, scene, config);
            }
            else if (config.CopBlips)
            {
                MarkPolice(scene);
            }
            MapHud.Show(config, scene);
        }

        /// <summary>Outside a run.</summary>
        void LogBlips(int now, MapScene scene, HeatConfig config)
        {
            const int BlipLogMs = 5000;
            if (log.On && now >= nextBlipLog)
            {
                nextBlipLog = now + BlipLogMs;
                log.Event(FormattableString.Invariant($"{blips.Describe()}; {scene.Marks.Count} marks, icons {config.FreeIcons}, heatrun.ytd {(HeatHud.Draw.Textured ? "loaded" : "not loaded")}, at {scene.Player.X:0}, {scene.Player.Y:0}"));
            }
        }

        /// <summary>The waypoint, gas stations, and the race's goal or the race spots.</summary>
        void MarkPlaces(MapScene scene, int now, Vector3 at, HeatConfig config)
        {
            const int Stations = 3;
            if (gps.Waypoint is Vector3 own)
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
                if (race.Goal is Vector3 goal)
                {
                    scene.Marks.Add(new MapMark { Kind = MapMarkKind.Goal, Place = goal, OnEdge = true });
                }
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
                log.Event(FormattableString.Invariant($"game's minimap back at {at.X:0}, {at.Y:0}, {(minimapDrawn ? "drawn" : "not drawn")}, HUD {(GameHud.AllHidden ? "hidden" : "not hidden, paused by " + GameHud.DescribePause(now))}; scripts: {scriptChanges.Describe(now)}"));
            }
        }

        /// <summary>At the end of a run.</summary>
        public void LogScripts()
        {
            log.Event(GameHud.DescribePauses());
            string scripts = scriptWatch.Describe();
            if (scripts != null)
            {
                log.Event(scripts);
            }
        }
    }
}
