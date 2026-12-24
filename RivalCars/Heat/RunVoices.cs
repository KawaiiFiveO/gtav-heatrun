using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA;

namespace RivalCars.Heat
{
    /// <summary>Police voices of a run: from files or the game, by the settings. Silent outside a run, and with voices off.</summary>
    sealed class RunVoices
    {
        readonly string voicePath, heardPath;
        readonly Random random;
        readonly CopFleet police;
        readonly Action<string> log;
        readonly ChaseCalls calls = new ChaseCalls();
        IPoliceVoices voices;

        /// <summary>dir is scripts/RivalCars/.</summary>
        public RunVoices(string dir, Random random, CopFleet police, Action<string> log)
        {
            voicePath = Path.Combine(dir, "voices.zip");
            heardPath = Path.Combine(dir, "voices_heard.txt");
            this.random = random;
            this.police = police;
            this.log = log;
        }

        /// <summary>For a new run.</summary>
        public void Start(HeatConfig config)
        {
            calls.Reset();
            voices = config.Voices ? Make(config) : null;
            log(voices == null ? "voices off" : string.Format(CultureInfo.InvariantCulture, "voices: {0} {1}", voices.Count, voices is GameVoices ? "kinds of the game's lines" : "files"));
        }

        /// <summary>At the end of a run.</summary>
        public void Stop()
        {
            IPoliceVoices own = voices;
            voices = null;
            own?.Dispose();
        }

        /// <summary>Call each frame of a run.</summary>
        public void Update(int now, HeatConfig config) => voices?.Update(now, config);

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

        IPoliceVoices Make(HeatConfig config)
        {
            if (config.VoiceSource != VoiceSource.Game)
            {
                var files = new VoicePlayer(voicePath, heardPath, random, log);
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
