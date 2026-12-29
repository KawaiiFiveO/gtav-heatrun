using System;
using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>Events with a sound, least important first: of those at the same time, the last one here plays first.</summary>
    enum RunSound { None, Points, Denied, Repair, Start, Fork, ForkPicked, Takedown, SpeedTrap, Race, Countdown, Roadblock, Reinforcements, Helicopter, Chase, HeatUp, Escaped, RaceLost, RacePlaced, RaceWon, CashOut, BustedTick }

    /// <summary>Which sound plays, for events that come together. No game calls.</summary>
    sealed class RunSounds
    {
        /// <summary>Least time between sounds, and after a tick; and how long one waits for others, ms.</summary>
        const int GapMs = 700, TickGapMs = 150, WaitMs = 1500;
        /// <summary>Between ticks of the busted meter, when it starts to fill and once it's nearly full, ms.</summary>
        const float SlowTick = 900f, FastTick = 300f;

        /// <summary>
        /// The game's sounds: name and set, or the name of its mission audio alone. Those for a race's end are the ones of the
        /// game's own races.
        /// </summary>
        public static readonly IReadOnlyDictionary<RunSound, string> Defaults = new Dictionary<RunSound, string>
        {
            [RunSound.Denied] = "ERROR, HUD_FRONTEND_DEFAULT_SOUNDSET",
            [RunSound.Points] = "CHECKPOINT_NORMAL, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Repair] = "PURCHASE, HUD_LIQUOR_STORE_SOUNDSET",
            [RunSound.Start] = "CONFIRM_BEEP, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Fork] = "INFO, HUD_FRONTEND_DEFAULT_SOUNDSET",
            [RunSound.ForkPicked] = "SELECT, HUD_FRONTEND_DEFAULT_SOUNDSET",
            [RunSound.Race] = "GO, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Countdown] = "3_2_1, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Takedown] = "CHECKPOINT_PERFECT, HUD_MINI_GAME_SOUNDSET",
            [RunSound.SpeedTrap] = "ScreenFlash, WastedSounds",
            [RunSound.Roadblock] = "CHECKPOINT_AHEAD, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Reinforcements] = "TIMER_STOP, HUD_MINI_GAME_SOUNDSET",
            [RunSound.Helicopter] = "OTHER_TEXT, HUD_AWARDS",
            [RunSound.Chase] = "CHECKPOINT_MISSED, HUD_MINI_GAME_SOUNDSET",
            [RunSound.RaceLost] = "LOSER, HUD_AWARDS",
            [RunSound.RacePlaced] = "RACE_PLACED, HUD_AWARDS",
            [RunSound.Escaped] = "CHALLENGE_UNLOCKED, HUD_AWARDS",
            [RunSound.HeatUp] = "RANK_UP, HUD_AWARDS",
            [RunSound.RaceWon] = "MEDAL_UP, HUD_MINI_GAME_SOUNDSET",
            [RunSound.CashOut] = "FRANKLIN_BIG_01",
            [RunSound.BustedTick] = "TIMER, HUD_FRONTEND_DEFAULT_SOUNDSET",
        };

        /// <summary>By sound, game time it was wanted at, ms.</summary>
        readonly Dictionary<RunSound, int> wanted = new Dictionary<RunSound, int>();
        int next, nextTick;

        public void Want(int now, RunSound sound)
        {
            if (sound != RunSound.None)
            {
                wanted[sound] = now;
            }
        }

        public void Clear() => wanted.Clear();

        /// <summary>Call each frame; None for nothing now. Small ones don't wait for others.</summary>
        public RunSound Next(int now)
        {
            foreach (RunSound late in wanted.Where(w => now - w.Value > WaitMs || now < w.Value).Select(w => w.Key).ToList())
            {
                wanted.Remove(late);
            }
            if (wanted.Count == 0 || (now < next && next - now <= GapMs))
            {
                return RunSound.None;
            }
            RunSound sound = wanted.Keys.Max();
            foreach (RunSound small in wanted.Keys.Where(w => w == sound || w <= RunSound.Takedown).ToList())
            {
                wanted.Remove(small);
            }
            next = now + (sound == RunSound.BustedTick ? TickGapMs : GapMs);
            return sound;
        }

        /// <summary>Ticks faster as the busted meter, 0 to 1, fills. Call each frame.</summary>
        public void Tick(int now, float busted, bool filling)
        {
            if (!filling || busted <= 0f)
            {
                nextTick = now;
                return;
            }
            if (now >= nextTick)
            {
                nextTick = now + (int)(SlowTick + (FastTick - SlowTick) * busted);
                Want(now, RunSound.BustedTick);
            }
        }

        /// <summary>A setting's name and set; set is null for mission audio, and name for none.</summary>
        public static (string Name, string Set) Parse(string text)
        {
            string[] parts = text.Split(',');
            string name = parts[0].Trim();
            return name.Length == 0 || name.Equals("None", StringComparison.OrdinalIgnoreCase) ? (null, null) : (name, parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : null);
        }
    }
}
