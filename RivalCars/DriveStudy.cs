using System;
using System.Collections.Generic;
using GTA.Math;

namespace RivalCars
{
    /// <summary>Compares a drive with the road map, for a Learner. No game calls.</summary>
    sealed class DriveStudy
    {
        /// <summary>Time between looks at the road, and the longest between updates, s.</summary>
        const double Look = 0.2, Gap = 0.5;
        /// <summary>In the way: reached within this, s, and this close to the side, m.</summary>
        const float InTheWay = 1.5f, WaySpace = 0.6f;
        /// <summary>Space that Clearance comes on top of, m, and least closing speed of a pass, m/s.</summary>
        const float SideSpace = 0.35f, Passing = 3f;
        /// <summary>This far past the edges is another road, m.</summary>
        const float OtherRoad = 4f;

        readonly RoutePlan route;
        readonly RoadDriver road;
        readonly CarLimits car;
        readonly Learner learner;
        readonly float halfWidth, halfLength;
        /// <summary>By handle, at the last look, m.</summary>
        Dictionary<int, float> ahead = new Dictionary<int, float>();
        double last = -1e6, lastLook = -1e6;
        float clearFor, lastSpeed, accel;
        int starts;
        bool on;

        public DriveStudy(Learner learner, RoadMap map, HumanRoads human, CarLimits car, float halfWidth, float halfLength)
        {
            this.learner = learner;
            this.car = car;
            this.halfWidth = halfWidth;
            this.halfLength = halfLength;
            route = new RoutePlan(map, 1) { Straight = true };
            road = new RoadDriver(halfWidth, halfLength, car, new Style { CarHits = 0f, WallHits = 0f, Drift = 0f, Wander = 0f, Oncoming = 0f, Braking = 1f }, human, LineMix.Average);
        }

        public float Weather { set => road.Pacing = value; }

        /// <summary>Call about 20 times a second. throttle is 0 to 1; traffic is only asked for when needed.</summary>
        public void Update(double now, Vector3 position, Vector3 velocity, Vector3 forward, float throttle, bool pressed, Func<List<Obstacle>> traffic,
            Func<Vector3, Vector3, Lanes, float, Room> measure)
        {
            float dt = (float)(now - last), speed = Flatland.Flatten(velocity).Length();
            last = now;
            if (dt <= 0f || dt > Gap)
            {
                learner.Break();
                ahead.Clear();
                clearFor = accel = 0f;
                lastSpeed = speed;
                lastLook = -1e6;
                return;
            }
            accel += ((speed - lastSpeed) / dt - accel) * Math.Min(1f, dt / 0.15f);
            lastSpeed = speed;
            if (now - lastLook >= Look)
            {
                lastLook = now;
                on = route.Update(position, Flatland.Flat(speed > 5f ? velocity : forward)) && road.Study(now, route.Nodes, position, velocity, measure, true);
                if (on && route.Starts != starts)
                {
                    starts = route.Starts;
                    learner.Break();
                    clearFor = 0f;
                }
                if (on)
                {
                    LookAround(traffic(), position, speed);
                }
            }
            if (!on)
            {
                return;
            }
            Spot here = road.Road.Locate(position);
            RoadPlace place = road.Place(here.Along);
            if (here.Side > place.High + OtherRoad || here.Side < (place.OncomingFree ? place.Middle - 2f * Lanes.Width : place.Low) - OtherRoad)
            {
                clearFor = 0f;
                return;
            }
            Vector3 way = Flatland.Flat(velocity);
            learner.Add(new DriveSample
            {
                Dt = dt,
                Speed = speed,
                Accel = accel,
                Side = here.Side,
                Along = here.Along,
                Throttle = throttle,
                Slide = Flatland.Turn(way, Flatland.Flat(forward)) * 57.3f,
                ClearFor = clearFor,
                Pressed = pressed,
            }, car, road.Place);
            clearFor += dt;
        }

        void LookAround(List<Obstacle> traffic, Vector3 position, float speed)
        {
            Spot here = road.Road.Locate(position);
            var now = new Dictionary<int, float>();
            foreach (Obstacle o in traffic)
            {
                Spot at = road.Road.Locate(o.Position);
                float gap = at.Along - here.Along, side = at.Side - here.Side, wide = halfWidth + o.HalfWidth;
                if (at.Index == 0 || at.Index == road.Road.Points.Length - 1 || Math.Abs(at.Side) > 25f || Math.Abs(o.Position.Z - road.Road.Points[at.Index].Z) > 5f)
                {
                    continue;
                }
                float closing = speed - Vector3.Dot(o.Velocity, road.Road.TangentAt(at.Along)), space = Math.Abs(side) - wide;
                if (gap > 0f && (gap < closing * InTheWay || gap < halfLength + o.HalfLength + 10f) && Math.Abs(side - (road.Place(at.Along).Line - road.Place(here.Along).Line)) < wide + WaySpace + SideSpace)
                {
                    clearFor = 0f;
                }
                if (ahead.TryGetValue(o.Id, out float before) && before > 0f && gap <= 0f && closing > Passing && closing < speed)
                {
                    learner.Pass(space - SideSpace);
                }
                now[o.Id] = gap;
            }
            ahead = now;
        }
    }
}
