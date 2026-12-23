using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Plays police voice lines from the WAV files in a ZIP file, one at a time. With no such file, it does nothing.</summary>
    sealed class VoicePlayer : IPoliceVoices
    {
        const string Extension = ".wav";
        /// <summary>Of a line cut off by a more important one, s; and longest wait for the disk at the end, ms.</summary>
        const float FadeTime = 0.1f;
        const int CloseMs = 1000;

        readonly CopVoices voices;
        readonly HeardVoices heard;
        readonly ScriptAudio audio = new ScriptAudio("");
        readonly Action<string> log;
        /// <summary>Null for no file.</summary>
        readonly ZipArchive pack;
        /// <summary>One line's file, read off the game's thread; the pack can be read by one thread at a time.</summary>
        Task<SoundClip> reading;
        SoundVoice playing;
        string file;

        /// <summary>heardPath is a file with the lines heard so far.</summary>
        public VoicePlayer(string path, string heardPath, Random random, Action<string> log)
        {
            this.log = log;
            heard = new HeardVoices(heardPath, log);
            pack = Open(path, log);
            voices = new CopVoices(pack == null ? Enumerable.Empty<string>() : pack.Entries.Where(e => e.Name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)).Select(e => Path.GetFileNameWithoutExtension(e.Name)), random, heard.Names);
        }

        /// <summary>Files that can play.</summary>
        public int Count => voices.Count;

        public void Want(int now, CopLine line) => voices.Want(now, line);

        /// <summary>Call each frame.</summary>
        public void Update(int now, HeatConfig config)
        {
            if (voices.Count == 0)
            {
                return;
            }
            audio.Update();
            // An arrest cuts off a line that plays, but one that's being read comes to its start first.
            string next = reading != null ? null : voices.Next(now, playing?.Playing == true, config);
            if (next != null)
            {
                audio.Stop(playing, FadeTime);
                playing = null;
                file = next;
                heard.Save(next);
                reading = Task.Run(() => Read(next));
            }
            if (reading?.IsCompleted == true)
            {
                if (reading.Status == TaskStatus.RanToCompletion)
                {
                    playing = audio.Play(reading.Result, false, config.VoiceVolume);
                    log("voice: " + file);
                }
                else
                {
                    log("voice not read: " + file + ": " + reading.Exception?.GetBaseException().Message);
                }
                reading = null;
            }
            foreach (string problem in audio.Messages)
            {
                log("voices: " + problem);
            }
            audio.Messages.Clear();
        }

        /// <summary>Leaves out lines that wait.</summary>
        public void Clear() => voices.Clear();

        public void Dispose()
        {
            audio.Dispose();
            if (reading != null)
            {
                Task.WaitAny(new Task[] { reading }, CloseMs);
            }
            pack?.Dispose();
        }

        SoundClip Read(string name)
        {
            ZipArchiveEntry entry = pack.Entries.First(e => e.Name.Equals(name + Extension, StringComparison.OrdinalIgnoreCase));
            using (Stream packed = entry.Open())
            using (var wav = new MemoryStream((int)entry.Length))
            {
                packed.CopyTo(wav);
                return ScriptAudio.Read(name, wav.ToArray());
            }
        }

        static ZipArchive Open(string path, Action<string> log)
        {
            if (!File.Exists(path))
            {
                return null;
            }
            try
            {
                return new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
            {
                log("voices.zip not read: " + e.Message);
                return null;
            }
        }
    }
}
