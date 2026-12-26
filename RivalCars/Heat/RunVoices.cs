using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Police voices of a run: from files or the game, by the settings. Silent outside a run, and with voices off.</summary>
    sealed class RunVoices
    {
        readonly string voicePath, carPath, heardPath;
        readonly Random random;
        readonly CopFleet police;
        readonly Action<string> log;
        readonly ChaseCalls calls = new ChaseCalls();
        IPoliceVoices voices;

        /// <summary>dir is scripts/RivalCars/.</summary>
        public RunVoices(string dir, Random random, CopFleet police, Action<string> log)
        {
            voicePath = Path.Combine(dir, "voices.zip");
            carPath = Path.Combine(dir, "voices-addon.zip");
            heardPath = Path.Combine(dir, "voices_heard.txt");
            this.random = random;
            this.police = police;
            this.log = log;
        }

        /// <summary>For a new run in a car; entries are those of VoiceCars in HeatRun.ini.</summary>
        public void Start(HeatConfig config, Vehicle car, IEnumerable<KeyValuePair<string, string>> entries)
        {
            calls.Reset();
            voices = config.Voices ? Make(config, NamesOf(car), entries) : null;
            log(voices == null ? "voices off" : string.Format(CultureInfo.InvariantCulture, "voices: {0} {1}", voices.Count, voices is GameVoices ? "kinds of the game's lines" : "files"));
        }

        /// <summary>At the end of a run.</summary>
        public void Stop()
        {
            IPoliceVoices own = voices;
            voices = null;
            own?.Dispose();
        }

        /// <summary>Call each frame of a run. With inCar, the player is in the run car.</summary>
        public void Update(int now, HeatConfig config, bool inCar) => voices?.Update(now, config, inCar);

        public void Want(int now, CopLine line) => voices?.Want(now, line);

        /// <summary>Police comment on a frame of the run.</summary>
        public void Comment(int now, float dt, CallView view, HeatConfig config)
        {
            if (voices != null)
            {
                calls.Update(dt, view, config).ForEach(line => voices.Want(now, line));
            }
        }

        public void Want(int now, PursuitChange change)
        {
            if (voices != null && calls.Of(change) is CopLine line)
            {
                // Those before it don't fit anymore.
                voices.Clear();
                voices.Want(now, line);
            }
        }

        /// <summary>The player was busted, or otherwise wasted.</summary>
        public void Lose(int now, bool busted)
        {
            calls.Lose();
            voices?.Clear();
            if (busted)
            {
                voices?.Want(now, CopLine.Busted);
            }
        }

        static CarNames NamesOf(Vehicle car)
        {
            string make = Function.Call<string>(Hash.GET_MAKE_NAME_FROM_VEHICLE_MODEL, car.Model.Hash) ?? "";
            return new CarNames { Full = Advantage.CarName(car.LocalizedName, ""), Display = car.DisplayName ?? "", Make = Advantage.CarName(Game.GetLocalizedString(make), make) };
        }

        IPoliceVoices Make(HeatConfig config, CarNames car, IEnumerable<KeyValuePair<string, string>> entries)
        {
            if (config.VoiceSource != VoiceSource.Game)
            {
                var files = new VoicePlayer(voicePath, carPath, heardPath, car, entries, random, log);
                if (files.Count > 0 || config.VoiceSource == VoiceSource.Files)
                {
                    return files;
                }
                files.Dispose();
            }
            return new GameVoices(random, pilot => police.Speaker(pilot, Game.Player.Character.Position), log);
        }
    }
}
