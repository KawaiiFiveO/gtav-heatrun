using System;

namespace RivalCars.Heat
{
    /// <summary>Points of a run: stakes, lost when busted or wasted, until they are cashed out as winnings. No game calls.</summary>
    sealed class RunScore
    {
        readonly HeatConfig config;
        readonly int oldBest;
        readonly bool points;
        int comboEnd;
        /// <summary>Of a point, from excess Heat, and from stunts.</summary>
        float rest, stuntRest;

        /// <summary>best is the most winnings of a run in the same mode; with points false, wins of duels count in their place.</summary>
        public RunScore(HeatConfig config, int best, bool points = true)
        {
            this.points = points;
            this.config = config;
            Best = oldBest = best;
        }

        public int Stakes { get; private set; }

        public int Winnings { get; private set; }

        /// <summary>Most winnings or wins of a run, this one included.</summary>
        public int Best { get; private set; }

        public bool HasPoints => points;

        /// <summary>Duels won, with no points.</summary>
        public int Wins { get; private set; }

        /// <summary>What the best is of.</summary>
        public int Total => points ? Winnings : Wins;

        /// <summary>This run is the best so far.</summary>
        public bool IsBest => Total > oldBest;

        public void Win()
        {
            Wins++;
            Best = Math.Max(Best, Wins);
        }

        /// <summary>For the player to read.</summary>
        public static string WinsText(int wins) => wins == 1 ? "1 win" : wins.ToString(System.Globalization.CultureInfo.InvariantCulture) + " wins";

        /// <summary>Cashing out now makes this run the best.</summary>
        public bool CanBeatBest => oldBest > 0 && Winnings <= oldBest && Winnings + Stakes > oldBest;

        /// <summary>Takedowns in the last combo.</summary>
        public int Combo { get; private set; }

        /// <summary>Time is the game's, ms.</summary>
        public bool InCombo(int now) => Combo > 0 && now <= comboEnd;

        // Each event returns its points, with the Heat level's bonus.

        /// <summary>place is 1 for first; hot is for a race started during a chase.</summary>
        public int Race(int place, bool hot, int heat) =>
            place >= 1 && place <= config.Races.Length ? Add(config.Races[place - 1] * (hot ? config.HotRace : 1f), heat) : 0;

        /// <summary>clean is for a police car that crashed on its own.</summary>
        public int Takedown(int now, int heat, bool clean)
        {
            Combo = InCombo(now) ? Combo + 1 : 1;
            comboEnd = now + (int)(config.ComboTime * 1000f);
            return Add((clean ? config.CleanTakedown : config.Takedown) + (Combo - 1) * config.ComboStep, heat);
        }

        /// <summary>A police car taken down with weapons: no combo, and no Heat bonus.</summary>
        public int Shot() => Add(config.Takedown, 0);

        public int Trap(float kmh, int heat) => Add(Math.Max(0f, kmh - config.TrapSpeed) * config.TrapPerKmh, heat);

        /// <summary>seconds is the length of the chase.</summary>
        public int Escape(float seconds, int heat) => Add(config.Escape + seconds * config.EscapePerSecond, heat);

        /// <summary>Past a roadblock, through its gap or its cars: no combo, and no Heat bonus.</summary>
        public int Roadblock() => Add(config.Roadblock, 0);

        /// <summary>Past a cop with the headlights off.</summary>
        public int BlindAttack(int heat) => Add(config.BlindAttack, heat);

        public int RivalWreck(int heat) => Add(config.RivalWreck, heat);

        /// <summary>A rival that spins out or falls back by pressure.</summary>
        public int RivalMistake(int heat) => Add(config.RivalMistake, heat);

        /// <summary>Heat gained past a full meter at the highest level, %: whole points, with what's left kept for the next, and no Heat bonus.</summary>
        public int ExcessHeat(float percent)
        {
            rest += percent * config.ExcessHeat;
            int points = (int)rest;
            rest -= points;
            return Add(points, 0);
        }

        /// <summary>Time in a stunt, s: whole points, with what's left kept for the next.</summary>
        public int Stunt(float seconds, int heat)
        {
            stuntRest += seconds * config.StuntPoints * (1f + config.HeatBonus * heat);
            int points = (int)stuntRest;
            stuntRest -= points;
            return Add(points, 0);
        }

        /// <summary>Returns the points cashed out.</summary>
        public int CashOut()
        {
            int points = Stakes;
            Stakes = 0;
            Winnings += points;
            Best = Math.Max(Best, Winnings);
            return points;
        }

        /// <summary>Returns the points lost.</summary>
        public int Lose()
        {
            int points = Stakes;
            Stakes = 0;
            Combo = 0;
            return points;
        }

        int Add(float gained, int heat)
        {
            int added = points ? (int)Math.Round(gained * (1f + config.HeatBonus * heat)) : 0;
            Stakes += added;
            return added;
        }
    }
}
