using System;
using System.Globalization;
using GTA;

namespace RivalCars.Heat
{
    /// <summary>With Log: heat_events.log, and heat.csv, each police car twice a second. Files are opened at the first line.</summary>
    sealed class HeatLog : IDisposable
    {
        const string Header = "time,state,heat,escape,bust,life,car,player_kmh,cop,model,task,distance,kmh,sees,body,engine,disabled,stuck,x,y,z,player_x,player_y,player_z";
        readonly LogFile events, cars;

        public HeatLog(string dir)
        {
            events = new LogFile(dir, "heat_events.log", null);
            cars = new LogFile(dir, "heat.csv", Header);
        }

        public bool On { get; set; }

        public void Event(string text)
        {
            if (On)
            {
                events.Write(I($"{DateTime.Now:HH:mm:ss} {Game.GameTime / 1000.0:0.00} {text}"));
            }
        }

        /// <summary>Written with Log off, too.</summary>
        public void Error(string during, Exception e)
        {
            bool on = On;
            On = true;
            events.Retry();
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
            GTA.Math.Vector3 p = cop.Body.Position, own = player.Position;
            cars.Write(I($"{Game.GameTime / 1000.0:0.00},{run},{cop.Id},{cop.Car.DisplayName},{cop.Doing},{p.DistanceTo(player.Position):0.0},{cop.Car.Speed * 3.6f:0},")
                + I($"{(cop.Sees ? 1 : 0)},{cop.Car.BodyHealth:0},{cop.Car.EngineHealth:0},{(cop.Condition.Disabled ? 1 : 0)},{cop.Stuck:0.0},{p.X:0.0},{p.Y:0.0},{p.Z:0.0},{own.X:0.0},{own.Y:0.0},{own.Z:0.0}"));
        }

        /// <summary>For a new run: files that couldn't be written are tried again.</summary>
        public void Retry()
        {
            events.Retry();
            cars.Retry();
        }

        public void Dispose()
        {
            events.Dispose();
            cars.Dispose();
        }

        static string I(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
