using System;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars
{
    /// <summary>Runs a rival's challenge in the game.</summary>
    sealed class Challenger
    {
        /// <summary>Room needed in front of the player, and to each side, m.</summary>
        const float RoomAhead = 38f, RoomSide = 2.2f;
        /// <summary>Within this, m, the lead is measured along the player's direction.</summary>
        const float Near = 60f;
        /// <summary>ms.</summary>
        const int HonkEvery = 600, Honk = 300, FlashEvery = 400, Flash = 200;
        const int Honks = 2, Flashes = 3;
        const int LookMs = 200;
        /// <summary>Nodes lose the highway flag at junctions, up to a few seconds at a time, ms.</summary>
        const int OffHighwayMs = 5000;
        /// <summary>SET_VEHICLE_LIGHTS: the game's choice, and always on.</summary>
        const int NormalLights = 0, LightsOn = 2;

        readonly Rival rival;
        readonly Challenge challenge;
        readonly Action<string> say, log;
        ChallengeStage last;
        Meeting meeting;
        int nextLook, signalStart, honked, lastHighway = -OffHighwayMs;
        bool lit, front;

        /// <summary>say shows a message to the player.</summary>
        public Challenger(Rival rival, Random random, float fastest, Action<string> say, Action<string> log)
        {
            this.say = say;
            this.rival = rival;
            this.log = log;
            challenge = new Challenge(random, fastest);
        }

        public bool Active => challenge.Stage != ChallengeStage.Over;

        /// <summary>It was in place, and has driven off: a race.</summary>
        public bool DroveOff => !Active && challenge.Result == Challenge.DrivesOff;

        /// <summary>How it ended; empty before.</summary>
        public string Result => challenge.Result;

        /// <summary>For the screen; empty before and after.</summary>
        public string State => challenge.Stage == ChallengeStage.MovingIn || challenge.Stage == ChallengeStage.Holding
            ? string.Format(CultureInfo.InvariantCulture, "challenge {0}, {1}, {2:0} m ahead of you", challenge.Way, challenge.Stage, meeting.Lead) : "";

        public void Update(int now, float dt)
        {
            Vehicle car = Game.Player.Character.CurrentVehicle;
            if (challenge.Stage == ChallengeStage.Over || !rival.Car.Exists())
            {
                return;
            }
            if (car == null || car.Driver != Game.Player.Character)
            {
                meeting.Open = false;
            }
            else
            {
                Look(now, car);
            }
            challenge.Update(dt, meeting);
            if (challenge.Stage != last)
            {
                last = challenge.Stage;
                signalStart = now;
                front = meeting.Lead > 0f;
                if (last == ChallengeStage.Holding)
                {
                    say(rival.Name.Length > 0 ? "A new challenger: " + rival.Name + "!" : "A new challenger!");
                }
                log(string.Format(CultureInfo.InvariantCulture, "{0}: challenge {1}, {2}{3}, lead {4:0} m, side {5:0.0} m, player {6:0} km/h, rival {7:0} km/h", rival.Label, challenge.Stage,
                    challenge.Way, challenge.Result.Length > 0 ? ", " + challenge.Result : "", meeting.Lead, meeting.Side, meeting.PlayerSpeed * Rival.ToKmh, rival.Kmh));
            }
            rival.ChallengeCap = challenge.Cap;
            rival.InLineWith = challenge.LineUp && car != null ? car.Position : (Vector3?)null;
            Signal(now);
        }

        /// <summary>Ends it at once, for good.</summary>
        public void Cancel()
        {
            rival.Challenger = null;
            rival.ChallengeCap = float.MaxValue;
            rival.InLineWith = null;
            if (rival.Car.Exists())
            {
                SetHighBeams(false);
            }
        }

        void Look(int now, Vehicle car)
        {
            Vector3 gap = rival.Car.Position - car.Position, way = Flatland.Flat(car.ForwardVector), right = Flatland.Right(way);
            float distance = gap.Length(), along = Vector3.Dot(gap, way);
            // Far off, the player's direction doesn't tell who's ahead.
            meeting.Lead = distance < Near ? along : Vector3.Dot(gap, rival.Car.ForwardVector) < 0f ? -distance : distance;
            Line road = rival.Road?.Road;
            meeting.Side = road != null ? rival.Road.Side - road.Locate(car.Position).Side : Vector3.Dot(gap, right);
            meeting.PlayerSpeed = car.Speed;
            meeting.Cruise = rival.Cruise;
            if (now < nextLook)
            {
                return;
            }
            nextLook = now + LookMs;
            int flags = GameApi.NodeFlags(car.Position);
            if (flags >= 0 && (flags & RoadNode.HighwayFlag) != 0)
            {
                lastHighway = now;
            }
            meeting.Open = now - lastHighway < OffHighwayMs && Vector3.Dot(way, Flatland.Flat(rival.Car.ForwardVector)) > 0.5f;
            if (challenge.Stage != ChallengeStage.Waiting)
            {
                return;
            }
            meeting.RoomInFront = true;
            foreach (Vehicle v in World.GetNearbyVehicles(car.Position, RoomAhead))
            {
                if (v == car || v == rival.Car || !v.Exists())
                {
                    continue;
                }
                Vector3 to = v.Position - car.Position;
                meeting.RoomInFront &= Math.Abs(Vector3.Dot(to, right)) >= RoomSide || Vector3.Dot(to, way) < 0f;
            }
        }

        void Signal(int now)
        {
            int since = now - signalStart;
            bool holding = challenge.Stage == ChallengeStage.Holding;
            if (holding && front && honked < Honks && since >= honked * HonkEvery)
            {
                honked++;
                Function.Call(Hash.START_VEHICLE_HORN, rival.Car.Handle, Honk, 0, false);
            }
            bool light = holding && !front && since < Flashes * FlashEvery && since % FlashEvery < Flash;
            if (light != lit)
            {
                lit = light;
                SetHighBeams(light);
            }
        }

        void SetHighBeams(bool light)
        {
            // High beams need the headlights on, by day too.
            Function.Call(Hash.SET_VEHICLE_LIGHTS, rival.Car.Handle, light ? LightsOn : NormalLights);
            Function.Call(Hash.SET_VEHICLE_FULLBEAM, rival.Car.Handle, light);
        }
    }
}
