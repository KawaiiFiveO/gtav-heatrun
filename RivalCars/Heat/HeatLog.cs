using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GTA;

namespace RivalCars.Heat
{
    /// <summary>With Log: heat_events.log, and heat.csv, each police car twice a second. Files are opened at the first line.</summary>
    sealed class HeatLog : IDisposable
    {
        const string Header = "time,state,heat,escape,bust,life,car,player_kmh,cop,model,task,distance,kmh,sees,body,engine,disabled,stuck,x,y,z,player_x,player_y,player_z";
        readonly string dir;
        StreamWriter events, cars;

        public HeatLog(string dir)
        {
            this.dir = dir;
        }

        public bool On { get; set; }

        public void Event(string text)
        {
            if (On)
            {
                events = events ?? Open("heat_events.log", null);
                events.WriteLine(I($"{DateTime.Now:HH:mm:ss} {Game.GameTime / 1000.0:0.00} {text}"));
            }
        }

        /// <summary>Written with Log off, too.</summary>
        public void Error(string during, Exception e)
        {
            bool on = On;
            On = true;
            Event("error, " + during + ": " + e);
            On = on;
        }

        /// <summary>run is the first columns, up to the player's speed.</summary>
        public void Cop(string run, Cop cop, Entity player)
        {
            if (!On || !cop.Exists)
            {
                return;
            }
            cars = cars ?? Open("heat.csv", Header);
            GTA.Math.Vector3 p = cop.Body.Position, own = player.Position;
            cars.WriteLine(I($"{Game.GameTime / 1000.0:0.00},{run},{cop.Id},{cop.Car.DisplayName},{cop.Doing},{p.DistanceTo(player.Position):0.0},{cop.Car.Speed * 3.6f:0},")
                + I($"{(cop.Sees ? 1 : 0)},{cop.Car.BodyHealth:0},{cop.Car.EngineHealth:0},{(cop.Condition.Disabled ? 1 : 0)},{cop.Stuck:0.0},{p.X:0.0},{p.Y:0.0},{p.Z:0.0},{own.X:0.0},{own.Y:0.0},{own.Z:0.0}"));
        }

        public void Dispose()
        {
            events?.Dispose();
            cars?.Dispose();
            events = cars = null;
        }

        StreamWriter Open(string name, string header)
        {
            string path = Path.Combine(dir, name);
            if (header != null && File.Exists(path) && File.ReadLines(path).FirstOrDefault() != header)
            {
                // Of a version with other columns.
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

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
