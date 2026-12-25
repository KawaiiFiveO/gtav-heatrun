using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GTA;
using GTA.Math;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// With Log: events.log; drive.csv, each rival 5 times a second; runs.csv, a line per rival; and cars.csv, installed
    /// cars; and player.csv, the player's driving while it's learned, for rival-sim learndrive. Files are opened at the
    /// first line written; lines are lost while another program has the file locked.
    /// </summary>
    sealed class DebugLog : IDisposable
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string DriveHeader = "time,rival,test,setup,model,speed,target,weather,limit,brake,throttle,player_distance,player_ahead,flags,street,side_offset,"
            + "lanes,side,error,blocked,nudging,pushing,room_left,room_right,following,off_line,sliding,tilt,wheels_down,limited_by,route_length,on_map,nodes_loaded,"
            + "collision_loaded,collision_waiting,held,hit,body,cop_speed,cop_distance,x,y,z";
        const string RunsHeader = "rival,test,setup,model,planned_s,time_s,average,max,at_speed_share,highway_share,hits,crashes,holds,resets,off_highway,route_ends,"
            + "ended,brake_from,brake_s,brake_m,score";

        readonly string dir;
        /// <summary>Range of vehicles in player.csv, m.</summary>
        const float PlayerTraffic = 130f;
        StreamWriter events, drive, runs, player;
        string versions;
        /// <summary>Files that couldn't be written; each is told once.</summary>
        readonly HashSet<string> unwritten = new HashSet<string>();

        public DebugLog(string dir)
        {
            this.dir = dir;
        }

        public bool On { get; set; }

        public void Event(string message)
        {
            if (!On)
            {
                return;
            }
            string time = I($"{DateTime.Now:HH:mm:ss} {Game.GameTime / 1000.0:0.00} "), line = time + message;
            if (events == null)
            {
                versions = versions ?? Versions();
                line = time + versions + "\n" + line;
            }
            Write(ref events, "events.log", null, line);
        }

        static string Versions()
        {
            string exe;
            using (var process = Process.GetCurrentProcess())
            {
                exe = process.MainModule.FileName;
            }
            return I($"start: {Path.GetFileName(exe)} {FileVersionInfo.GetVersionInfo(exe).FileVersion}, ")
                + I($"ScriptHookVDotNet {typeof(Script).Assembly.GetName().Version}, Rival Cars {typeof(DebugLog).Assembly.GetName().Version}");
        }

        /// <summary>police is the police car's speed, km/h, and distance from the rival, m, or a comma.</summary>
        public void Drive(Rival rival, string test, Entity player, string police)
        {
            if (!On || rival.Wreck != null || !rival.Car.Exists())
            {
                return;
            }
            Vehicle car = rival.Car;
            GTA.Math.Vector3 at = car.Position, gap = at - player.Position;
            Write(ref drive, "drive.csv", DriveHeader, I($"{Game.GameTime / 1000.0:0.00},{rival.Id},{test},{rival.Setup},{car.DisplayName},{rival.Kmh:0.0},{rival.Target:0},{rival.Weather:0.00},{rival.LimitKmh:0},")
                + I($"{car.BrakePower:0.00},{car.ThrottlePower:0.00},{gap.Length():0},{GTA.Math.Vector3.Dot(gap, player.ForwardVector):0},")
                + I($"0x{rival.Flags:X},{GameApi.StreetName(at)},{(rival.OnMap ? 0f : rival.Route.SideOffset(at)):0.0},{RoadState(rival)},{rival.RouteLength:0},{rival.OnMap},{rival.NodesLoaded},")
                + I($"{Fleet.CollisionLoaded(car)},{rival.WaitingForCollision},{rival.Held},{rival.HitNow},{car.BodyHealth:0},{police},{at.X:0.0},{at.Y:0.0},{at.Z:0.0}"));
        }

        /// <summary>Columns of drive.csv from RoadDriver.</summary>
        static string RoadState(Rival r)
        {
            RoadDriver road = r.Road;
            if (road?.Road == null)
            {
                return ",,,,,,,,,,,,,game";
            }
            Lanes lanes = road.LanesAt(r.Car.Position);
            Room room = road.RoomAt(r.Car.Position);
            return I($"{lanes.Count}{(lanes.TwoWay ? I($" two-way {lanes.Median:0.0}") : "")},{road.Side:0.0},{road.Error:0.0},{road.Blocked},{road.Nudges.Count},")
                + I($"{r.Pushing},{room.Left:0.0},{room.Right:0.0},{road.Following},{road.OffLine(road.Road.Locate(r.Car.Position).Along):0.0},{road.Sliding:0},{r.Tilt:0.0},{r.Car.IsOnAllWheels},{r.Limiter()}");
        }

        /// <summary>brake is the braking check's starting speed, km/h, time, s, and distance, m, or two commas.</summary>
        public void Run(Rival rival, string test, float planned, string ended, string brake)
        {
            if (!On)
            {
                return;
            }
            float time = Math.Max(0.01f, rival.Time), average = rival.Distance / time * Rival.ToKmh, highway = rival.HighwayTime / time, score = rival.Score(planned);
            string name = rival.Car.Exists() ? rival.Car.DisplayName : "";
            Write(ref runs, "runs.csv", RunsHeader, I($"{rival.Id},{test},{rival.Setup},{name},{planned:0},{rival.Time:0.0},{average:0},{rival.MaxSpeed:0},{rival.AtSpeedTime / time:0.00},{highway:0.00},")
                + I($"{rival.Hits},{rival.Crashes},{rival.Holds},{rival.Resets},{rival.OffHighway},{rival.RouteEnds},{ended},{brake},{score:0.0}"));
            Event(I($"{rival.Label} gone: {rival.Setup}, {(ended.Length > 0 ? ended : "full time")}, {rival.Time:0} s, average {average:0} km/h, ")
                + I($"{rival.Hits} hits, {rival.Crashes} crashes, {rival.Holds} holds, {rival.Resets} resets, highway {highway * 100f:0}%, score {score:0.0}"));
        }

        public void Player(Vehicle car, float throttle, bool pressed)
        {
            if (On)
            {
                Vector3 p = car.Position, v = car.Velocity, f = car.ForwardVector;
                Write(ref player, "player.csv", null, I($"p,{Game.GameTime / 1000.0:0.000},{car.DisplayName},{p.X:0.00},{p.Y:0.00},{p.Z:0.00},{v.X:0.00},{v.Y:0.00},{v.Z:0.00},{f.X:0.000},{f.Y:0.000},{throttle:0.00},{(pressed ? 1 : 0)}"));
            }
        }

        public void Traffic(List<Obstacle> traffic, Vector3 from)
        {
            if (!On || player == null)
            {
                return;
            }
            foreach (Obstacle o in traffic.Where(o => o.Position.DistanceTo(from) < PlayerTraffic))
            {
                Vector3 p = o.Position, v = o.Velocity;
                Write(ref player, "player.csv", null, I($"v,{o.Id},{p.X:0.0},{p.Y:0.0},{p.Z:0.0},{v.X:0.0},{v.Y:0.0},{v.Z:0.0},{o.HalfWidth:0.0},{o.HalfLength:0.0}"));
            }
        }

        /// <summary>A new cars.csv, or a writer to nowhere.</summary>
        public TextWriter Cars()
        {
            const string Name = "cars.csv";
            try
            {
                return On ? new StreamWriter(Path.Combine(dir, Name), false, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" } : TextWriter.Null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                TellUnwritten(Name);
                return TextWriter.Null;
            }
        }

        void Write(ref StreamWriter file, string name, string header, string line)
        {
            try
            {
                file = file ?? Open(name, header);
                file.WriteLine(line);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                TellUnwritten(name);
            }
        }

        void TellUnwritten(string name)
        {
            if (unwritten.Add(name))
            {
                GameApi.Notify("~b~Rival Cars~w~: " + name + " not written.");
            }
        }

        StreamWriter Open(string name, string header)
        {
            string path = Path.Combine(dir, name);
            if (header != null && File.Exists(path) && File.ReadLines(path).FirstOrDefault() != header)
            {
                // Keeps a log with other columns under another name.
                File.Move(path, Path.Combine(dir, I($"{Path.GetFileNameWithoutExtension(name)}-{DateTime.Now:yyyyMMdd-HHmmss}.csv")));
            }
            bool fresh = !File.Exists(path) || new FileInfo(path).Length == 0;
            var writer = new StreamWriter(path, true, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (fresh && header != null)
            {
                writer.WriteLine(header);
            }
            return writer;
        }

        public void Dispose()
        {
            events?.Dispose();
            drive?.Dispose();
            runs?.Dispose();
            player?.Dispose();
            events = drive = runs = player = null;
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
