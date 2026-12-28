using System;
using System.Diagnostics;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// Busted or wasted: slow motion and a title, then, with the screen faded out, the player and the repaired run car are
    /// moved to a gas station. Times are real, as the game is slowed down.
    /// </summary>
    sealed class ResetScene
    {
        enum Stage { None, Title, FadeOut, Revive, Load, FadeIn }

        const string Effect = "DeathFailOut";
        /// <summary>The game's own: a camera's click and flash, the sound under it, and a hit with the title.</summary>
        const string Sounds = "WastedSounds", Flash = "ScreenFlash", Bed = "Bed", TitleHit = "TextHit";
        const float SlowMotion = 0.3f, TitleY = 0.4f, TitleSize = 2.2f;
        const int TitleAfterMs = 700, TitleMs = 3700, FadeMs = 600, ReviveMs = 1500, LeastLoadMs = 1000, MostLoadMs = 12000;
        /// <summary>Of the title drawn with the movie not loaded.</summary>
        static readonly Color Red = Color.FromArgb(200, 40, 40), Blue = Color.FromArgb(93, 182, 229);

        readonly Stopwatch time = new Stopwatch();
        readonly Action hidden;
        readonly BigMessage message;
        Stage stage;
        bool busted, restored, titled, banded;
        string text;
        Vector3 place;
        float heading;

        /// <summary>hidden is called once the screen is faded out; message is loaded by the run.</summary>
        public ResetScene(BigMessage message, Action hidden)
        {
            this.message = message;
            this.hidden = hidden;
        }

        public bool On => stage != Stage.None;

        /// <summary>The run car is in place at the end; otherwise it couldn't be created.</summary>
        public bool Restored => restored;

        /// <summary>text comes under the title.</summary>
        public void Start(bool busted, string text, Vector3 place)
        {
            this.text = text;
            this.busted = busted;
            this.place = place;
            restored = titled = false;
            Play(Flash);
            Play(Bed);
            Ped player = Game.Player.Character;
            Function.Call(Hash.SET_TIME_SCALE, SlowMotion);
            Function.Call(Hash.ANIMPOSTFX_PLAY, Effect, 0, false);
            SetControl(false);
            player.IsInvincible = true;
            Go(Stage.Title);
        }

        /// <summary>True in the frame the scene ends.</summary>
        public bool Update(RunCar car)
        {
            Ped player = Game.Player.Character;
            long ms = time.ElapsedMilliseconds;
            switch (stage)
            {
                case Stage.Title:
                    if (ms < TitleAfterMs)
                    {
                        break;
                    }
                    if (!titled)
                    {
                        titled = true;
                        Play(TitleHit);
                        banded = message.Ready;
                        if (banded)
                        {
                            message.Show(busted ? "BUSTED" : "WASTED", text, busted ? BigMessage.Blue : BigMessage.Red);
                        }
                    }
                    if (banded)
                    {
                        message.Draw();
                    }
                    else
                    {
                        PlayerView.DrawText(busted ? "BUSTED" : "WASTED", 0.5f, TitleY, TitleSize, busted ? Blue : Red, true, PlayerView.Pricedown);
                    }
                    if (ms >= TitleMs)
                    {
                        Function.Call(Hash.DO_SCREEN_FADE_OUT, FadeMs);
                        Go(Stage.FadeOut);
                    }
                    break;
                case Stage.FadeOut:
                    if (banded)
                    {
                        message.Draw();
                    }
                    if (!Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT) && ms < FadeMs * 3)
                    {
                        break;
                    }
                    Function.Call(Hash.SET_TIME_SCALE, 1f);
                    Function.Call(Hash.ANIMPOSTFX_STOP, Effect);
                    hidden();
                    if (player.IsDead)
                    {
                        // PlayerGuard didn't hold. The game moves the player to a hospital soon after.
                        Vector3 at = player.Position;
                        Function.Call(Hash.NETWORK_RESURRECT_LOCAL_PLAYER, at.X, at.Y, at.Z, player.Heading, false, false, false, 0, 0);
                        Go(Stage.Revive);
                        break;
                    }
                    Go(Stage.Load);
                    break;
                case Stage.Revive:
                    if (ms >= ReviveMs)
                    {
                        Function.Call(Hash.FORCE_GAME_STATE_PLAYING);
                        Function.Call(Hash.SET_TIME_SCALE, 1f);
                        Function.Call(Hash.ANIMPOSTFX_STOP_ALL);
                        player.IsInvincible = true;
                        SetControl(false);
                        Go(Stage.Load);
                    }
                    break;
                case Stage.Load:
                    LoadPlace(player, car, ms);
                    break;
                case Stage.FadeIn:
                    if (Function.Call<bool>(Hash.IS_SCREEN_FADED_IN) || ms > FadeMs * 3)
                    {
                        End();
                        return true;
                    }
                    break;
            }
            return false;
        }

        /// <summary>Sets the game back to normal, wherever the scene is.</summary>
        public void Abort(RunCar car)
        {
            if (!On)
            {
                return;
            }
            if (car.IsUsable)
            {
                car.Car.IsPositionFrozen = false;
            }
            Game.Player.Character.IsPositionFrozen = false;
            Function.Call(Hash.DO_SCREEN_FADE_IN, 0);
            End();
        }

        void LoadPlace(Ped player, RunCar car, long ms)
        {
            Function.Call(Hash.REQUEST_COLLISION_AT_COORD, place.X, place.Y, place.Z);
            // Fires there, and on the player.
            Function.Call(Hash.STOP_FIRE_IN_RANGE, place.X, place.Y, place.Z, 30f);
            Function.Call(Hash.STOP_ENTITY_FIRE, player.Handle);
            bool nodes = GameApi.RequestNodes(place, 100f);
            if (!restored)
            {
                if (ms > MostLoadMs)
                {
                    player.Position = place;
                    FadeIn();
                }
                else if (car.Restore(place, 0f))
                {
                    restored = true;
                    car.Car.IsPositionFrozen = true;
                    player.SetIntoVehicle(car.Car, VehicleSeat.Driver);
                    time.Restart();
                }
                return;
            }
            bool ready = nodes && Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, car.Car.Handle);
            if (ms < LeastLoadMs || (!ready && ms < MostLoadMs))
            {
                return;
            }
            heading = GameApi.TrafficHeading(place, out float way, out _) ? way : 0f;
            car.Car.IsPositionFrozen = false;
            car.Car.Heading = heading;
            Function.Call<bool>(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, car.Car.Handle, 5f);
            Function.Call(Hash.SET_GAMEPLAY_CAM_RELATIVE_HEADING, 0f);
            FadeIn();
        }

        void FadeIn()
        {
            Function.Call(Hash.DO_SCREEN_FADE_IN, FadeMs);
            Go(Stage.FadeIn);
        }

        void End()
        {
            stage = Stage.None;
            Function.Call(Hash.SET_TIME_SCALE, 1f);
            Function.Call(Hash.ANIMPOSTFX_STOP, Effect);
            Game.Player.Character.IsInvincible = false;
            SetControl(true);
        }

        void Go(Stage next)
        {
            stage = next;
            time.Restart();
        }

        static void Play(string sound) => Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, sound, Sounds, true);

        static void SetControl(bool on) => Function.Call(Hash.SET_PLAYER_CONTROL, Game.Player.Handle, on, 0);
    }
}
