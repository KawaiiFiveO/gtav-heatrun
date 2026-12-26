using System;
using GTA;
using GTA.Native;

namespace RivalCars.Heat
{
    /// <summary>Police voice lines, from files or the game's own.</summary>
    interface IPoliceVoices : IDisposable
    {
        /// <summary>Lines that can play, for the log.</summary>
        int Count { get; }

        void Want(int now, CopLine line);

        /// <summary>Call each frame. With inCar, the player is in the run car, which lines can name.</summary>
        void Update(int now, HeatConfig config, bool inCar);

        /// <summary>Leaves out lines that wait.</summary>
        void Clear();
    }

    /// <summary>Has officers say the game's own lines, one at a time, at the volume of the game's speech.</summary>
    sealed class GameVoices : IPoliceVoices
    {
        /// <summary>From the order to speak until the game tells that it does, and the longest line, ms.</summary>
        const int StartMs = 500, LongestMs = 8000;

        readonly CopVoices voices;
        /// <summary>Who says a line, and their number, for one from the helicopter with true; null for no one.</summary>
        readonly Func<bool, (Ped Ped, int Number)?> speaker;
        readonly Action<string> log;
        Ped speaking;
        string line;
        int saidAt;
        bool checkedStart;

        public GameVoices(Random random, Func<bool, (Ped Ped, int Number)?> speaker, Action<string> log)
        {
            voices = CopVoices.OfGame(random);
            this.speaker = speaker;
            this.log = log;
        }

        public int Count => voices.Count;

        public void Want(int now, CopLine wanted) => voices.Want(now, wanted);

        public void Clear() => voices.Clear();

        public void Update(int now, HeatConfig config, bool inCar)
        {
            string next = voices.Next(now, IsSpeaking(now), config);
            if (next == null || !(speaker(GameLines.IsHelicopter(next)) is (Ped ped, int number)))
            {
                return;
            }
            Stop();
            string voice = GameLines.VoiceOf(next, number);
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_WITH_VOICE_NATIVE, ped.Handle, next, voice, GameLines.ParamsOf(next), false);
            log("voice: " + next + ", " + voice);
            speaking = ped;
            line = next;
            saidAt = now;
            checkedStart = false;
        }

        bool IsSpeaking(int now)
        {
            if (speaking == null)
            {
                return false;
            }
            int time = now - saidAt;
            if (time >= 0 && time < StartMs)
            {
                return true;
            }
            bool speaks = time >= 0 && time < LongestMs && speaking.Exists() && Function.Call<bool>(Hash.IS_AMBIENT_SPEECH_PLAYING, speaking.Handle);
            if (!checkedStart)
            {
                checkedStart = true;
                if (!speaks)
                {
                    log("voice not playing: " + line);
                }
            }
            speaking = speaks ? speaking : null;
            return speaks;
        }

        void Stop()
        {
            if (speaking != null && speaking.Exists())
            {
                Function.Call(Hash.STOP_CURRENT_PLAYING_AMBIENT_SPEECH, speaking.Handle);
            }
            speaking = null;
        }

        public void Dispose() => Stop();
    }
}
