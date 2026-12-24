using System;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>
    /// Keeps the player from dying in a run, as a death changes custom characters. In a car, they take no damage. On foot, health
    /// is raised far over the usual, and what's lost is taken from Life instead.
    /// </summary>
    sealed class PlayerGuard
    {
        const int Reserve = 5000;
        /// <summary>Health at which the game counts a player as dead.</summary>
        const int Dead = 100;
        /// <summary>Ped config flags: can fly through the windshield; drowns in water, and in a sinking car.</summary>
        const int Windshield = 32, Drowns = 3, DrownsInCar = 4;

        /// <summary>The one protected; it stays in the game after a switch to another character.</summary>
        Ped kept;
        int usual;
        readonly Action<string> log;
        /// <summary>The windshield flag was found on in this run, and logged.</summary>
        bool flagLogged;

        public PlayerGuard(Action<string> log)
        {
            this.log = log;
        }

        public Life Life { get; private set; } = new Life(1f);

        public void Start(Ped player)
        {
            flagLogged = false;
            Take(player);
            Function.Call(Hash.PAUSE_DEATH_ARREST_RESTART, true);
            Function.Call(Hash.SET_FADE_OUT_AFTER_DEATH, false);
        }

        public void Update(Ped player, float dt)
        {
            if (player.IsDead)
            {
                return;
            }
            if (kept == null || player.Handle != kept.Handle)
            {
                Restore();
                Take(player);
            }
            else if (player.MaxHealth != usual + Reserve)
            {
                // Changed by another script.
                Protect(player, true);
            }
            HoldInCar(player);
            // A reset or another script can change it.
            bool inCar = player.IsInVehicle();
            if (player.IsInvincible != inCar)
            {
                player.IsInvincible = inCar;
            }
            int full = usual + Reserve;
            Life.Update(dt, Math.Max(0, full - player.Health));
            if (player.Health != full)
            {
                player.Health = full;
            }
        }

        /// <summary>Keeps the player from flying through the windshield; each frame, as the flag can be turned on again.</summary>
        void HoldInCar(Ped player)
        {
            if (!Function.Call<bool>(Hash.GET_PED_CONFIG_FLAG, player.Handle, Windshield, true))
            {
                return;
            }
            Function.Call(Hash.SET_PED_CONFIG_FLAG, player.Handle, Windshield, false);
            if (!flagLogged)
            {
                flagLogged = true;
                log("windshield flag was on again");
            }
        }

        /// <summary>Full health, after a reset.</summary>
        public void Refill(Ped player)
        {
            if (kept == null || player.Handle != kept.Handle)
            {
                Restore();
                Take(player);
            }
            Life.Fill();
            Protect(player, true);
        }

        public void End()
        {
            Restore();
            Function.Call(Hash.PAUSE_DEATH_ARREST_RESTART, false);
            Function.Call(Hash.SET_FADE_OUT_AFTER_DEATH, true);
        }

        void Take(Ped player)
        {
            kept = player;
            usual = Math.Max(Dead + 1, player.MaxHealth);
            Life = new Life(usual - Dead);
            Protect(player, true);
        }

        void Restore()
        {
            if (kept != null && kept.Exists() && !kept.IsDead)
            {
                Protect(kept, false);
                kept.IsInvincible = false;
                kept.Health = Dead + Math.Max(1, (int)Math.Round((usual - Dead) * Life.Left));
            }
            kept = null;
        }

        void Protect(Ped player, bool on)
        {
            int ped = player.Handle;
            player.MaxHealth = on ? usual + Reserve : usual;
            if (on)
            {
                player.Health = usual + Reserve;
            }
            Function.Call(Hash.SET_PED_SUFFERS_CRITICAL_HITS, ped, !on);
            // Explosions and fire; the others stay.
            Function.Call(Hash.SET_ENTITY_PROOFS, ped, false, on, on, false, false, false, false, false);
            Function.Call(Hash.SET_PED_CONFIG_FLAG, ped, Windshield, !on);
            Function.Call(Hash.SET_PED_CONFIG_FLAG, ped, Drowns, !on);
            Function.Call(Hash.SET_PED_CONFIG_FLAG, ped, DrownsInCar, !on);
        }
    }
}
