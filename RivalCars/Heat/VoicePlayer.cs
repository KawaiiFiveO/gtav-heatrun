using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>
    /// Plays police voice lines from the WAV files in a ZIP file, one at a time. With no such file, it does nothing. A second one has
    /// lines that name cars.
    /// </summary>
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
        readonly List<ZipArchive> packs = new List<ZipArchive>();
        /// <summary>By name with no extension.</summary>
        readonly Dictionary<string, ZipArchiveEntry> entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        /// <summary>One line's file, read off the game's thread; a pack can be read by one thread at a time.</summary>
        Task<SoundClip> reading;
        SoundVoice playing;
        string file;

        /// <summary>heardPath is a file with the lines heard so far; car is the player's, and own are the entries for VoiceCars.Find.</summary>
        public VoicePlayer(string path, string carPath, string heardPath, CarNames car, IEnumerable<KeyValuePair<string, string>> own, Random random, Action<string> log)
        {
            this.log = log;
            heard = new HeardVoices(heardPath, log);
            List<string> names = Open(path);
            voices = new CopVoices(names, random, heard.Names, names.Count > 0 ? CarFiles(carPath, car, own) : null);
        }

        /// <summary>Files that can play.</summary>
        public int Count => voices.Count;

        public void Want(int now, CopLine line) => voices.Want(now, line);

        /// <summary>Call each frame.</summary>
        public void Update(int now, HeatConfig config, bool inCar)
        {
            if (voices.Count == 0)
            {
                return;
            }
            audio.Update();
            // An arrest cuts off a line that plays, but one that's being read comes to its start first.
            string next = reading != null ? null : voices.Next(now, playing?.Playing == true, config, inCar);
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
            packs.ForEach(p => p.Dispose());
        }

        /// <summary>Two files that are one sentence are read as one.</summary>
        SoundClip Read(string name)
        {
            SoundClip[] parts = name.Split(CarVoices.Joint).Select(ReadFile).ToArray();
            return parts.Length == 1 ? parts[0] : new SoundClip(name, parts.SelectMany(p => p.Samples).ToArray());
        }

        SoundClip ReadFile(string name)
        {
            ZipArchiveEntry entry = entries[name];
            using (Stream packed = entry.Open())
            using (var wav = new MemoryStream((int)entry.Length))
            {
                packed.CopyTo(wav);
                return ScriptAudio.Read(name, wav.ToArray());
            }
        }

        Dictionary<string, List<string>> CarFiles(string path, CarNames names, IEnumerable<KeyValuePair<string, string>> own)
        {
            List<string> there = Open(path);
            if (there.Count == 0)
            {
                return null;
            }
            ZipArchive pack = packs.Last();
            var cars = new VoiceCars(Rows(pack, "car_names.csv"), Rows(pack, "car_lines.csv"));
            VoiceCar car = cars.Find(names, own, out string problem);
            log("voices for the car " + names.Display + ", " + names.Full + ", " + names.Make + ": " + (car?.ToString() ?? "none") + (problem == null ? "" : "; " + problem));
            return CarVoices.Files(cars, car, there);
        }

        static List<string> Rows(ZipArchive pack, string name)
        {
            var rows = new List<string>();
            ZipArchiveEntry entry = pack.GetEntry(name);
            if (entry == null)
            {
                return rows;
            }
            using (var reader = new StreamReader(entry.Open()))
            {
                for (string row = reader.ReadLine(); row != null; row = reader.ReadLine())
                {
                    rows.Add(row);
                }
            }
            return rows;
        }

        /// <summary>Gives the names of the voice files in a pack; none if it's not there.</summary>
        List<string> Open(string path)
        {
            var names = new List<string>();
            if (!File.Exists(path))
            {
                return names;
            }
            try
            {
                var pack = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read);
                packs.Add(pack);
                foreach (ZipArchiveEntry entry in pack.Entries.Where(e => e.Name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)))
                {
                    string name = Path.GetFileNameWithoutExtension(entry.Name);
                    entries[name] = entry;
                    names.Add(name);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
            {
                log(Path.GetFileName(path) + " not read: " + e.Message);
            }
            return names;
        }
    }
}
