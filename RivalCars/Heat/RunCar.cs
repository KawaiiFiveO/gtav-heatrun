using System;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>The run's car: the player's at the start, kept from being unloaded, and created again if it's gone.</summary>
    sealed class RunCar
    {
        /// <summary>Share of the car under water at which it's wrecked.</summary>
        const float Sunk = 0.8f;
        const float Full = 1000f;
        const int DentMs = 200;
        /// <summary>Places dents are measured at, as shares of half the car's width, length, and height.</summary>
        static readonly Vector3[] DentPlaces =
        {
            new Vector3(0f, 0.95f, 0f), new Vector3(-0.8f, 0.9f, 0f), new Vector3(0.8f, 0.9f, 0f), new Vector3(0f, 0.6f, 0.4f),
            new Vector3(0f, -0.95f, 0f), new Vector3(-0.8f, -0.9f, 0f), new Vector3(0.8f, -0.9f, 0f), new Vector3(0f, -0.6f, 0.4f),
            new Vector3(-0.95f, 0.3f, 0f), new Vector3(0.95f, 0.3f, 0f), new Vector3(-0.95f, -0.3f, 0f), new Vector3(0.95f, -0.3f, 0f), new Vector3(0f, 0f, 0.9f),
        };

        readonly CarLook look;
        readonly float damage;
        /// <summary>Damage shows, and doesn't change how the car drives.</summary>
        readonly bool cosmetic;
        /// <summary>As the car was before the run: false with bulletproof tires.</summary>
        readonly bool tiresBurst;
        /// <summary>Deepest dent left, with cosmetic damage, m.</summary>
        readonly float mostDent;
        int nextDents;
        /// <summary>Kept by the mod, and not by the game or another mod before it.</summary>
        bool claimed;
        Blip blip;

        /// <summary>damage is the factor of damage it takes.</summary>
        public RunCar(Vehicle car, float damage, bool cosmetic, float mostDent)
        {
            this.mostDent = mostDent;
            this.damage = damage;
            this.cosmetic = cosmetic;
            tiresBurst = Function.Call<bool>(Hash.GET_VEHICLE_TYRES_CAN_BURST, car.Handle);
            look = new CarLook(car);
            Take(car);
        }

        public Vehicle Car { get; private set; }

        public bool IsUsable => Car != null && Car.Exists() && !Car.IsDead;

        /// <summary>Body health, 0 to 1; with damage that's not only cosmetic, engine health where it's lower.</summary>
        public float Health => IsUsable ? Math.Max(0f, Math.Min(1f, (cosmetic ? Car.BodyHealth : Math.Min(Car.BodyHealth, Car.EngineHealth)) / 1000f)) : 0f;

        public bool OnFire => Car.Exists() && Function.Call<bool>(Hash.IS_ENTITY_ON_FIRE, Car.Handle);

        /// <summary>Call each frame. Returns the depth of dents smoothed out, m; 0 for none.</summary>
        public float Update(int now)
        {
            if (!cosmetic || !IsUsable)
            {
                return 0f;
            }
            Car.EngineHealth = Math.Max(Full, Car.EngineHealth);
            Car.PetrolTankHealth = Math.Max(Full, Car.PetrolTankHealth);
            if (now < nextDents)
            {
                return 0f;
            }
            nextDents = now + DentMs;
            float dent = DeepestDent();
            if (dent <= mostDent)
            {
                return 0f;
            }
            Function.Call(Hash.SET_VEHICLE_DEFORMATION_FIXED, Car.Handle);
            return dent;
        }

        float DeepestDent()
        {
            Vector3 half = Rival.SizeOf(Car) / 2f;
            float deepest = 0f;
            foreach (Vector3 place in DentPlaces)
            {
                deepest = Math.Max(deepest, Function.Call<Vector3>(Hash.GET_VEHICLE_DEFORMATION_AT_POS, Car.Handle, place.X * half.X, place.Y * half.Y, place.Z * half.Z).Length());
            }
            return deepest;
        }

        public bool IsWrecked => Health <= 0f || Function.Call<float>(Hash.GET_ENTITY_SUBMERGED_LEVEL, Car.Handle) > Sunk;

        /// <summary>
        /// The car repaired and moved, or a new one in its place if it's gone or destroyed. Call each frame until true: the
        /// model can need to load.
        /// </summary>
        public bool Restore(Vector3 position, float heading)
        {
            if (!IsUsable)
            {
                var model = new Model(look.Model);
                if (!GameApi.Load(model))
                {
                    return false;
                }
                Vehicle made = GameApi.CreateVehicle(model, position, heading);
                if (made == null)
                {
                    return false;
                }
                Release();
                look.Apply(made);
                Take(made);
            }
            // A repair leaves a fire burning.
            Function.Call(Hash.STOP_ENTITY_FIRE, Car.Handle);
            Function.Call(Hash.SET_VEHICLE_FIXED, Car.Handle);
            Car.Velocity = Vector3.Zero;
            Car.Position = position;
            Car.Heading = heading;
            Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, Car.Handle, 5f);
            return true;
        }

        /// <summary>As new, where it is.</summary>
        public void Repair()
        {
            Function.Call(Hash.STOP_ENTITY_FIRE, Car.Handle);
            Function.Call(Hash.SET_VEHICLE_FIXED, Car.Handle);
            Function.Call(Hash.SET_VEHICLE_DEFORMATION_FIXED, Car.Handle);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, Car.Handle, true, true, false);
        }

        /// <summary>Repairs a share of its health; dents stay.</summary>
        public void Mend(float share)
        {
            if (IsUsable)
            {
                Car.BodyHealth = Math.Min(Full, Car.BodyHealth + Full * share);
                Car.EngineHealth = Math.Min(Full, Math.Max(0f, Car.EngineHealth) + Full * share);
            }
        }

        /// <summary>Puts the car back on its wheels where it is, with its damage.</summary>
        public void Flip()
        {
            float heading = Roads.HeadingOf(Flatland.Flat(Car.ForwardVector));
            Car.Velocity = Vector3.Zero;
            Car.Position += Vector3.WorldUp * 0.5f;
            Car.Rotation = new Vector3(0f, 0f, heading);
            Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, Car.Handle, 5f);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, Car.Handle, true, true, false);
        }

        /// <summary>On the game's maps, at the minimap's edge while it's farther.</summary>
        public void ShowBlip(bool shown)
        {
            const int CarSprite = 225;
            if (!shown || !IsUsable)
            {
                if (blip != null && blip.Exists())
                {
                    blip.Delete();
                }
                blip = null;
                return;
            }
            if (blip != null && blip.Exists())
            {
                return;
            }
            blip = Car.AddBlip();
            if (blip != null)
            {
                Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, CarSprite);
                blip.Name = "Run car";
            }
        }

        /// <summary>Gives the car back to the game.</summary>
        public void Release()
        {
            ShowBlip(false);
            if (Car.Exists())
            {
                Function.Call(Hash.SET_VEHICLE_DAMAGE_SCALE, Car.Handle, 1f);
                Function.Call(Hash.SET_VEHICLE_EXPLODES_ON_HIGH_EXPLOSION_DAMAGE, Car.Handle, true);
                ProofBlasts(Car, false);
                KeepRunning(Car, false);
            }
            if (claimed)
            {
                GameApi.Release(Car);
            }
            claimed = false;
        }

        /// <summary>No burst tires, bent or lost wheels, lost parts, broken lights, engine wear, fires, or leaks.</summary>
        void KeepRunning(Vehicle car, bool on)
        {
            int handle = car.Handle;
            Function.Call(Hash.SET_VEHICLE_TYRES_CAN_BURST, handle, !on && tiresBurst);
            Function.Call(Hash.SET_VEHICLE_WHEELS_CAN_BREAK, handle, !on);
            Function.Call(Hash.SET_VEHICLE_CAN_DEFORM_WHEELS, handle, !on);
            Function.Call(Hash.SET_VEHICLE_HAS_STRONG_AXLES, handle, on);
            Function.Call(Hash.SET_VEHICLE_CAN_BREAK, handle, !on);
            Function.Call(Hash.SET_VEHICLE_HAS_UNBREAKABLE_LIGHTS, handle, on);
            Function.Call(Hash.SET_VEHICLE_ENGINE_CAN_DEGRADE, handle, !on);
            Function.Call(Hash.SET_DISABLE_VEHICLE_ENGINE_FIRES, handle, on);
            Function.Call(Hash.SET_DISABLE_VEHICLE_PETROL_TANK_DAMAGE, handle, on);
            Function.Call(Hash.SET_VEHICLE_CAN_LEAK_OIL, handle, !on);
            Function.Call(Hash.SET_VEHICLE_CAN_LEAK_PETROL, handle, !on);
        }

        /// <summary>No damage from explosions and fire.</summary>
        static void ProofBlasts(Vehicle car, bool on) =>
            Function.Call(Hash.SET_ENTITY_PROOFS, car.Handle, false, on, on, false, false, false, false, false);

        void Take(Vehicle car)
        {
            Car = car;
            Function.Call(Hash.SET_VEHICLE_DAMAGE_SCALE, car.Handle, damage);
            // Police cars explode beside it.
            Function.Call(Hash.SET_VEHICLE_EXPLODES_ON_HIGH_EXPLOSION_DAMAGE, car.Handle, false);
            ProofBlasts(car, true);
            KeepRunning(car, cosmetic);
            claimed = !GameApi.IsMissionEntity(car);
            if (claimed)
            {
                GameApi.Claim(car);
            }
        }
    }
}
