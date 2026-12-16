using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GTA;
using RadarDetector;

namespace RivalCars
{
    /// <summary>
    /// With Log: events.log; drive.csv, each rival 5 times a second; runs.csv, a line per rival; and cars.csv, installed
    /// cars. Files are opened at the first line written.
    /// </summary>
    sealed class DebugLog : IDisposable
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        const string DriveHeader = "time,rival,test,setup,model,speed,target,weather,limit,brake,throttle,player_distance,player_ahead,flags,street,side_offset,"
            + "lanes,side,error,blocked,nudging,pushing,room_left,room_right,following,off_line,sliding,tilt,wheels_down,limited_by,route_length,nodes_loaded,"
            + "collision_loaded,collision_waiting,held,hit,body,cop_speed,cop_distance,x,y,z";
        const string RunsHeader = "rival,test,setup,model,planned_s,time_s,average,max,at_speed_share,highway_share,hits,crashes,holds,resets,off_highway,route_ends,"
            + "ended,brake_from,brake_s,brake_m,score";

        readonly string dir;
        StreamWriter events, drive, runs;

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
            if (events == null)
            {
                events = Open("events.log", null);
                Event(Versions());
            }
            events.WriteLine(I($"{DateTime.Now:HH:mm:ss} {Game.GameTime / 1000.0:0.00} {message}"));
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
            drive = drive ?? Open("drive.csv", DriveHeader);
            Vehicle car = rival.Car;
            GTA.Math.Vector3 at = car.Position, gap = at - player.Position;
            drive.WriteLine(I($"{Game.GameTime / 1000.0:0.00},{rival.Id},{test},{rival.Setup},{car.DisplayName},{rival.Kmh:0.0},{rival.Target:0},{rival.Weather:0.00},{rival.LimitKmh:0},")
                + I($"{car.BrakePower:0.00},{car.ThrottlePower:0.00},{gap.Length():0},{GTA.Math.Vector3.Dot(gap, player.ForwardVector):0},")
                + I($"0x{rival.Flags:X},{GameApi.StreetName(at)},{rival.Route.SideOffset(at):0.0},{RoadState(rival)},{rival.Route.Length:0},{rival.NodesLoaded},")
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
            Lanes lanes = r.Route.Nodes.Count > 0 ? r.Route.Nodes[Math.Min(r.Route.Ahead, r.Route.Nodes.Count - 1)].Lanes : Lanes.OneWay(1);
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
            runs = runs ?? Open("runs.csv", RunsHeader);
            float time = Math.Max(0.01f, rival.Time), average = rival.Distance / time * Rival.ToKmh, highway = rival.HighwayTime / time, score = rival.Score(planned);
            string name = rival.Car.Exists() ? rival.Car.DisplayName : "";
            runs.WriteLine(I($"{rival.Id},{test},{rival.Setup},{name},{planned:0},{rival.Time:0.0},{average:0},{rival.MaxSpeed:0},{rival.AtSpeedTime / time:0.00},{highway:0.00},")
                + I($"{rival.Hits},{rival.Crashes},{rival.Holds},{rival.Resets},{rival.OffHighway},{rival.RouteEnds},{ended},{brake},{score:0.0}"));
            Event(I($"rival {rival.Id} gone: {rival.Setup}, {(ended.Length > 0 ? ended : "full time")}, {rival.Time:0} s, average {average:0} km/h, ")
                + I($"{rival.Hits} hits, {rival.Crashes} crashes, {rival.Holds} holds, {rival.Resets} resets, highway {highway * 100f:0}%, score {score:0.0}"));
        }

        /// <summary>A new cars.csv, or a writer to nowhere.</summary>
        public TextWriter Cars() => On ? new StreamWriter(Path.Combine(dir, "cars.csv"), false, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" } : TextWriter.Null;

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
            events = drive = runs = null;
        }

        static string I(FormattableString text) => text.ToString(Inv);
    }
}
