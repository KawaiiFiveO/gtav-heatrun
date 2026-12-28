using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>The gauges of a race's rivals, what happens to rattled ones, and the slipstream.</summary>
    sealed class RivalPressure
    {
        /// <summary>A car that spins out is left to the game's physics this long, s.</summary>
        const float SpinTime = 2.2f;
        /// <summary>Farthest between the middles of cars that touch, m.</summary>
        const float Reach = 12f;

        sealed class Followed
        {
            public Rival Rival;
            /// <summary>Null while it doesn't fall back.</summary>
            public FallBack FallBack;
            public PressureGauge Gauge;
            /// <summary>The player's velocity against the rival's in the last frame, from before a hit, m/s.</summary>
            public Vector3 Push;
        }

        readonly Random random;
        readonly Dictionary<int, Followed> followed = new Dictionary<int, Followed>();
        int model;
        float accel;

        public RivalPressure(Random random)
        {
            this.random = random;
        }

        /// <summary>The closest rival with any pressure, and its gauge; null for none.</summary>
        public Rival Shown { get; private set; }
        public PressureGauge Gauge { get; private set; }

        public void Clear()
        {
            foreach (int id in followed.Keys.ToList())
            {
                Forget(id);
            }
            Shown = null;
            Gauge = null;
        }

        void Forget(int id)
        {
            if (followed[id].FallBack != null)
            {
                followed[id].Rival.SlowTo = 0f;
            }
            followed.Remove(id);
        }

        /// <summary>One frame of a race. racing are the rivals still in it. Returns what changed; a rival knocked loose spins out, too.</summary>
        public List<(Rival Rival, PressureChange Change)> Update(float dt, Vehicle player, IReadOnlyCollection<Rival> racing, HeatConfig config)
        {
            var changes = new List<(Rival, PressureChange)>();
            foreach (int gone in followed.Keys.Where(id => !racing.Any(r => r.Id == id)).ToList())
            {
                Forget(gone);
            }
            foreach (Rival rival in racing)
            {
                if (!followed.TryGetValue(rival.Id, out Followed state))
                {
                    followed[rival.Id] = state = new Followed { Rival = rival, Gauge = new PressureGauge(config, random, rival.Setup.Composure) };
                }
                if (state.FallBack != null)
                {
                    float? most = state.FallBack.Update(dt);
                    state.FallBack = most.HasValue ? state.FallBack : null;
                    rival.SlowTo = (most ?? 0f) * Rival.ToKmh;
                    continue;
                }
                Vector3 push = player.Velocity - rival.Car.Velocity;
                PressureChange change = state.Gauge.Update(dt, ViewOf(rival, player));
                if (change == PressureChange.SpinsOut)
                {
                    rival.SpinOut(SpinTime);
                }
                else if (change == PressureChange.FallsBack)
                {
                    state.FallBack = new FallBack(config.FallBackTime, rival.Car.Speed, rival.Cruise);
                }
                else if (state.Gauge.IsRattled && Knocks(rival, player, state, push))
                {
                    state.Gauge.Empty();
                    change = PressureChange.SpinsOut;
                }
                state.Push = push;
                if (change != PressureChange.None)
                {
                    changes.Add((rival, change));
                }
            }
            Vector3 at = player.Position;
            Shown = racing.Where(r => followed[r.Id].Gauge.Level > 0f).OrderBy(r => r.Car.Position.DistanceTo(at)).FirstOrDefault();
            Gauge = Shown == null ? null : followed[Shown.Id].Gauge;
            return changes;
        }

        static PressureView ViewOf(Rival rival, Vehicle player)
        {
            bool behind = rival.IsFollowedBy(player, out float back, out float side);
            return new PressureView { Behind = behind, Gap = back - (Rival.SizeOf(rival.Car).Y + Rival.SizeOf(player).Y) / 2f, Side = side, Grip = rival.GripUsed, Dodging = rival.Road?.Dodging == true };
        }

        /// <summary>A hard enough hit by the player, which turns the rival's car.</summary>
        static bool Knocks(Rival rival, Vehicle player, Followed state, Vector3 push)
        {
            Vector3 to = player.Position - rival.Car.Position;
            float far = to.Length();
            if (far > Reach || !Function.Call<bool>(Hash.IS_ENTITY_TOUCHING_ENTITY, rival.Car.Handle, player.Handle))
            {
                return false;
            }
            float Closing(Vector3 v) => -Vector3.Dot(v, to) / Math.Max(0.1f, far) * Rival.ToKmh;
            Vector3 hit = Closing(state.Push) > Closing(push) ? state.Push : push;
            if (!state.Gauge.IsKnockedBy(Closing(hit)))
            {
                return false;
            }
            Vector3 half = Rival.SizeOf(rival.Car) / 2f;
            rival.SpinOut(SpinTime, PressureGauge.TurnOf(Flatland.Flat(rival.Car.ForwardVector), to, hit, half.X, half.Y));
            return true;
        }

        /// <summary>Extra acceleration for the player on the throttle in a rival's slipstream. By velocity, as other mods set the engine's torque.</summary>
        public void Boost(float dt, Vehicle player, IEnumerable<Rival> racing, HeatConfig config)
        {
            if (config.SlipBoost <= 0f || !player.IsOnAllWheels || !racing.Any(r => PressureGauge.IsInSlipstream(ViewOf(r, player), config)))
            {
                return;
            }
            if (player.Model.Hash != model)
            {
                model = player.Model.Hash;
                accel = Rival.LimitsOf(player.Model).Accel;
            }
            player.Velocity += player.ForwardVector * (accel * config.SlipBoost * Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, (int)Control.VehicleAccelerate) * dt);
        }
    }
}
