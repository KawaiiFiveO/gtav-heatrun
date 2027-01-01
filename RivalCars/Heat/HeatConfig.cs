using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Whose police voice lines: of the files where there are any, and of the game elsewhere; of the files only; or of the game only.</summary>
    enum VoiceSource { Auto, Files, Game }

    /// <summary>When the run car's health shows: after damage and while it's low, for Hurt.</summary>
    enum CarHealthShown { Always, Hurt, Never }

    /// <summary>What leads to a race's goal on the map: a line over the race's roads, the game's waypoint, or nothing.</summary>
    enum RaceGuide { Route, Waypoint, None }

    /// <summary>The game's blips on the round map outside a run: all, or for Minimal, by BlipLook.IsMinimal.</summary>
    enum MapIcons { All, Minimal }

    /// <summary>Settings from HeatRun.ini.</summary>
    sealed class HeatConfig
    {
        /// <summary>HeatRun's keys work.</summary>
        public bool On;
        public Keys Start;
        /// <summary>Debug: calls rivals for a race.</summary>
        public Keys Race;
        /// <summary>Debug: shows the start animation of a duel.</summary>
        public Keys Intro;
        /// <summary>Debug: ends a run at once, in a chase, too, with the stakes lost.</summary>
        public Keys EndRun;
        /// <summary>For the next run, switched by a key; and repairs in a Yolo run.</summary>
        public RunMode Mode;
        public Keys SwitchMode;
        public int Repairs;
        /// <summary>The run car is put back on its wheels after this long on its roof or side, s; 0 for never.</summary>
        public float FlipAfter;

        /// <summary>Gains of the Heat meter, %: 1st to 3rd place in a race, and the other events.</summary>
        public float[] HeatRaces;
        public float HeatTakedown, HeatCleanTakedown, HeatTrap, HeatTrapPer10, HeatEscape, HeatEscapeTakedown;
        /// <summary>% per second of a chase.</summary>
        public float HeatChase;
        /// <summary>Points added per Heat level, as a share.</summary>
        public float HeatBonus;

        /// <summary>1st to 3rd place in a race.</summary>
        public int[] Races;
        public int Takedown, CleanTakedown, ComboStep, TrapPerKmh, Escape, EscapePerSecond, RivalWreck, RivalMistake, Roadblock;
        /// <summary>For each % of Heat past a full meter at the highest level.</summary>
        public int ExcessHeat;
        /// <summary>s.</summary>
        public float ComboTime;
        /// <summary>Points factor of a race started during a chase.</summary>
        public float HotRace;

        // By Heat level.
        /// <summary>Police cars around with no chase, and in one.</summary>
        public int[] Patrols, Cops;
        /// <summary>Those together on the player's road ahead with no chase; and the player's driving from some to the next, m.</summary>
        public int[] RoadPatrol;
        public float[] RoadPatrolEvery;
        /// <summary>Model names.</summary>
        public string[][] Cars;
        /// <summary>
        /// Damage factor of police cars; power added, and added on top while behind the player, and top speed of the player's
        /// car, as shares; how far they see to the front, m; time to escape, s.
        /// </summary>
        public float[] Damage, CopPower, CatchPower, CopTop, View, EscapeTime;
        /// <summary>Police see the player this close all around, m.</summary>
        public float RearView;
        /// <summary>Police cars sent ahead of the player in a chase.</summary>
        public int[] Ahead;
        /// <summary>Least top speed of police cars, before the differences between models, m/s.</summary>
        public float CopLeastTop;

        /// <summary>At Heat 0, police start a chase over these, on streets and highways, km/h.</summary>
        public float SpeedLimit, HighwayLimit;
        /// <summary>They do at any other Heat level, too.</summary>
        public bool SpeedingAnyHeat;
        /// <summary>Police cars that can attack at once, and time between a car's attacks, s.</summary>
        public int[] Attackers;
        public float[] AttackEvery;
        /// <summary>Speed over the player's while catching up, km/h per 100 m behind.</summary>
        public float CatchUp;
        /// <summary>Police catch up from farther than this, and hold or attack from closer, m.</summary>
        public float RamRange;
        /// <summary>How fast a police car's PIT turns the player's car, rad/s; 0 for the contact alone.</summary>
        public float PitSpin;
        /// <summary>Names of rivals' profiles police drive with.</summary>
        public string[] CopProfiles;
        /// <summary>Heat level from which a helicopter comes, over 5 for never; time it stays, at random between both, and until the next one, s; how far it sees, m; and its top speed, m/s.</summary>
        public int HeliFrom;
        public float HeliShortest, HeliLongest, HeliEvery, HeliView, HeliSpeed;
        /// <summary>From the call for it until it's there, s.</summary>
        public float HeliDelay;
        /// <summary>Heat level from which roadblocks come, over 5 for never; time between them, s; and least width of the gap in them, m.</summary>
        public int RoadblockFrom;
        public float RoadblockEvery, RoadblockGap;
        /// <summary>Models of roadblocks, and of heavy units; and chance for each new police car to be one of those, by Heat level, 0 to 1.</summary>
        public string[] RoadblockCars, HeavyCars;
        public float[] Heavy;
        /// <summary>km/h.</summary>
        public float TrapSpeed;
        /// <summary>Police lose the player after this long out of sight, s.</summary>
        public float LostAfter;

        /// <summary>Police on patrol, or searching, notice the player after this long in view, s.</summary>
        public float SpotTime;

        /// <summary>
        /// With the headlights off at night, police on patrol see the player after this long in view, and those that search, s; and
        /// night, hours.
        /// </summary>
        public float BlindTime, BlindSearchTime, NightFrom, NightTo;

        /// <summary>Points for getting past a cop with the headlights off.</summary>
        public int BlindAttack;
        /// <summary>Police search for this long after that, s.</summary>
        public float SearchTime;
        /// <summary>Time between reports to police with no sight of the player, s, and the most a report is off, m.</summary>
        public float RadioEvery, RadioError;
        /// <summary>Time between waves of police that join a chase, at random between both, and average between new patrols, s; and the closest any appear to the player, m.</summary>
        public float WaveShortest, WaveLongest, PatrolEvery, AppearFrom;
        /// <summary>A police car this far away, out of view and with no sight of the player, leaves the chase, m.</summary>
        public float GiveUp;
        /// <summary>Vehicles and walls police clip, and times they spin out, per 10 km on the freeway.</summary>
        public float CopCarHits, CopWallHits, CopSpins;
        /// <summary>Share of the damage left for a police car that drives into a slow player.</summary>
        public float RammedDamage;
        /// <summary>Police cars' health shows over them this close, m; 0 for not at all.</summary>
        public float CopHealth;
        /// <summary>A police car with body health under this is disabled, of 1000.</summary>
        public float WreckHealth;
        /// <summary>Share of their health that police cars have against a usual sports car of the game; see HitDamage.Health.</summary>
        public float SportsCarHealth;
        /// <summary>A takedown counts this long after the player's hit, s.</summary>
        public float TakedownWindow;
        /// <summary>Police cars taken down explode.</summary>
        public bool Explode;
        public bool CopBlips;

        /// <summary>Stunts and speed traps worth fewer points have no message.</summary>
        public int LeastShown;
        /// <summary>Points per second of a stunt, and the stunts that count.</summary>
        public float StuntPoints;
        public bool Drift, AirTime, NearMiss;
        /// <summary>Least slide, deg, and speed, m/s, of a drift; time in the air, s, and speed, m/s, of a jump; and largest gap, m, and least relative speed, m/s, of a near miss, and time it counts, s.</summary>
        public float DriftAngle, DriftSpeed, AirMinTime, AirSpeed, NearMissGap, NearMissSpeed, NearMissTime;

        /// <summary>Rivals in a race can be put under pressure by following them.</summary>
        public bool Pressure;
        /// <summary>Time behind a rival of usual composure that fills its gauge, and time it takes to empty, s.</summary>
        public float PressureTime, PressureFade;
        /// <summary>Longest slipstream, m; how many times as fast the gauge fills in it; and the player's extra acceleration in it, as a share of their car's.</summary>
        public float SlipRange, SlipFactor, SlipBoost;
        /// <summary>A rival is rattled this long, s, and spins out in a hard curve, or while it dodges a vehicle, or falls back at the end, at these chances, 0 to 1; and how long it eases off then, s.</summary>
        public float RattledTime, RattledSpin, RattledDodge, RattledFallBack, FallBackTime;
        /// <summary>Share of its grip that a rival uses in a hard curve.</summary>
        public float RattledGrip;
        /// <summary>Least closing speed of a hit that knocks a rattled rival loose, km/h.</summary>
        public float BumpSpeed;

        /// <summary>Busted under this speed, km/h, with police this close, m, for this long, s.</summary>
        public float BustSpeed, BustRange, BustTime;
        /// <summary>Damage factor of the run car.</summary>
        public float PlayerDamage;
        /// <summary>The run car's damage doesn't change how it drives.</summary>
        public bool CosmeticDamage;
        /// <summary>With that, dents deeper than this are smoothed out, m.</summary>
        public float MostDent;

        /// <summary>Length of a race, at random between both, distance that counts as at the goal, and distance from the route that ends it, m; and longest time, s.</summary>
        public float RaceShortest, RaceLongest, GoalRadius, RaceLeave, RaceTimeout;
        /// <summary>A sign or an arrow shows the next fork or turn this long before it, s; 0 for never.</summary>
        public float ForkArrow;

        /// <summary>In a duel or free race, the first car picks the road this long before a fork, s; 0 for no choice.</summary>
        public float ForkPick;
        /// <summary>At forks, that's the GPS's arrow in place of a road sign.</summary>
        public bool ForkGpsArrows;
        /// <summary>The HUD shows outside a run, too; and the key that turns it on and off.</summary>
        public bool FreeHud;
        public Keys FreeHudKey;
        /// <summary>With FreeHud, the round map shows on foot, too.</summary>
        public bool FreeOnFoot;
        public MapIcons FreeIcons;
        /// <summary>The GPS's list is this much lower outside a run, for wanted stars and money over it, as a share of the screen's height.</summary>
        public float FreeGpsDown;
        /// <summary>The compass shows outside a run with no waypoint, too.</summary>
        public bool FreeCompassAlways;
        public GpsUse Gps;
        /// <summary>A list of the next turns, up to GpsTurns, with its right end and top here, 0 to 1 across and down the screen.</summary>
        public int GpsTurns;
        public float GpsX, GpsY;
        /// <summary>Switches the GPS's destination.</summary>
        public Keys GpsKey;
        /// <summary>Gamepad buttons that switch it too, empty for none; and they count only with the last one pressed last.</summary>
        public GTA.Control[] GpsPad;
        public bool PadComboOrder;
        /// <summary>The GPS leads to a station with the car's health under this, 0 to 1, or from this many points at stake on; 0 for never.</summary>
        public float GasHealth;
        public int GasStake;
        public RaceGuide Guide;
        /// <summary>Width of the line of RaceGuide.Route.</summary>
        public int GuideWidth;
        /// <summary>Share of rivals driving among a race's that join it, 0 to 1; and distance to the goal from which none do, m.</summary>
        public float JoinChance, JoinUntil;

        /// <summary>Share of challenges by a single rival that are a duel, 0 to 1; lead that wins one, m; and its longest time, s.</summary>
        public float DuelChance, DuelLead, DuelTime;

        /// <summary>Longest time between duels, s; 0 for only those by a challenge.</summary>
        public float DuelEvery;

        /// <summary>In Dogfight, from a win until the next rival comes, s; and share of the car's health that a win repairs.</summary>
        public float DogfightBreak, DogfightRepair;

        /// <summary>Share of races with a fork on their way whose first car picks the road at forks; and their length, m.</summary>
        public float FreeChance, FreeLength;

        /// <summary>Duels start with an animation; share of them with the long one, and volume of its sound, 0 to 1.</summary>
        public bool DuelIntro;
        public float DuelLongIntro, DuelVolume;
        /// <summary>A race ends for a player who goes the wrong way this long, and with everyone else at the goal this long, s; 0 for never.</summary>
        public float RaceForfeit, RaceLast;
        /// <summary>Distance behind the last racer that forfeits a race, m; 0 for none.</summary>
        public float RaceBehind;

        /// <summary>Race spots active at once, 0 for none; and time until one of them moves, s, 0 for never.</summary>
        public int Spots;
        public float SpotsMove;

        /// <summary>Highest speed at a gas station to use it, km/h, and time until it can be used again, s.</summary>
        public float StationSpeed, StationCooldown;
        /// <summary>Stations repair the car with its health under this, 0 to Undamaged; 0 for never.</summary>
        public float RepairUnder;
        /// <summary>Health falls a little short of 1 with no damage.</summary>
        const float Undamaged = 0.995f;
        public bool StationBlips;

        /// <summary>Gas stations and the goal on a compass at the top; its middle, 0 to 1 across and down the screen.</summary>
        public bool ShowCompass;
        public float CompassX, CompassY;

        /// <summary>Middle of the line with the chase, and left end of the car's health, 0 to 1 across and down the screen; and size of the HUD.</summary>
        public float ChaseX, ChaseY, CarX, CarY, HudScale;

        /// <summary>Outside a race, rivals in the list are at full strength; otherwise, faint, as those not in the race are in one.</summary>
        public bool SolidRivals;

        /// <summary>Size of the arrows for the race's rivals out of view, 0 for none; and distance where they start to fade out, m.</summary>
        public float RivalArrows, RivalArrowRange;

        /// <summary>The run car is marked while the player is out of it.</summary>
        public bool CarMark;

        public CarHealthShown CarHealth;
        /// <summary>How long it shows after damage, s.</summary>
        public float CarHealthTime;

        /// <summary>How fast the Heat bar fills, %/s; 0 for at once.</summary>
        public float HeatBarSpeed;

        /// <summary>A round map, once heatmap.ytd is there; its middle, 0 to 1 across and down the screen, radius, in pixels of a screen 1080 high, and how far it shows at rest and at speed, m.</summary>
        public bool ShowMap;
        public float MapX, MapY, MapRadius, MapNear, MapFar;
        /// <summary>It turns with the camera; otherwise, north is up. And the game's minimap and names are hidden meanwhile.</summary>
        public bool MapRotate, MapAlone;
        /// <summary>It moves with the car's g-force, by MapSwayAmount times the usual distance.</summary>
        public bool MapSway;
        public float MapSwayAmount;
        /// <summary>Time it takes to appear once it's loaded, s.</summary>
        public float MapFadeIn;

        /// <summary>Texts are in the game's font, not that of heatrun.ytd.</summary>
        public bool GameFont;

        /// <summary>By event, a game sound's name and set, or the name of mission audio; empty for none.</summary>
        public Dictionary<RunSound, string> Sounds;

        /// <summary>Police speak; and whose lines.</summary>
        public bool Voices;
        public VoiceSource VoiceSource;

        /// <summary>Shares of the lines for the start of a run's first chase, of later ones, and of orders to stop, that name the car, where there are any.</summary>
        public float VoiceCarChase, VoiceCarChaseAgain, VoiceCarOrders;

        /// <summary>0 to 1; least time between lines, between two for the same kind of event, and between orders to stop and the dispatcher's questions, s, 0 for none.</summary>
        public float VoiceVolume, VoicePause, VoiceRepeat, VoiceOrders, VoiceStatus;

        /// <summary>Debug features.</summary>
        public bool Log, Overlay;

        /// <summary>Debug: runs with no police. Patrols and RoadPatrol are 0, Radar Detector has no speed traps, and a chase needs police that see the player.</summary>
        public bool NoPolice;

        /// <summary>Debug: name of the rival in every duel; empty for any.</summary>
        public string[] DuelRivals;

        public static HeatConfig Load(string path)
        {
            IniFile ini = IniFile.Load(path);
            var config = new HeatConfig
            {
                On = ini.GetValue("HeatRun", "On", true),
                Start = KeyName.TryParse(ini.GetValue("HeatRun", "Start", "F8"), out Keys start) ? start : Keys.None,
                Race = KeyName.TryParse(ini.GetValue("Debug", "Race", "None"), out Keys race) ? race : Keys.None,
                Intro = KeyName.TryParse(ini.GetValue("Debug", "Intro", "None"), out Keys intro) ? intro : Keys.None,
                EndRun = KeyName.TryParse(ini.GetValue("Debug", "EndRun", "None"), out Keys end) ? end : Keys.None,
                Mode = Enum.TryParse(ini.GetValue("HeatRun", "Mode", "YOLO").Trim(), true, out RunMode mode) && Enum.IsDefined(typeof(RunMode), mode) ? mode : RunMode.Yolo,
                SwitchMode = KeyName.TryParse(ini.GetValue("HeatRun", "SwitchMode", "Ctrl+F8"), out Keys change) ? change : Keys.None,
                Repairs = (int)Clamp(ini.GetValue("HeatRun", "Repairs", 5f), 0f, 100f),
                FlipAfter = Clamp(ini.GetValue("HeatRun", "FlipAfter", 1.5f), 0f, 60f),
                HeatRaces = new[] { Percent(ini, "Heat", "HeatRace1", 50f), Percent(ini, "Heat", "HeatRace2", 30f), Percent(ini, "Heat", "HeatRace3", 20f) },
                HeatTakedown = Percent(ini, "Heat", "HeatTakedown", 15f),
                HeatCleanTakedown = Percent(ini, "Heat", "HeatCleanTakedown", 10f),
                HeatTrap = Percent(ini, "Heat", "HeatTrap", 3f),
                HeatTrapPer10 = Percent(ini, "Heat", "HeatTrapPer10", 0.3f),
                HeatEscape = Percent(ini, "Heat", "HeatEscape", 20f),
                HeatEscapeTakedown = Percent(ini, "Heat", "HeatEscapeTakedown", 5f),
                HeatChase = Percent(ini, "Heat", "HeatChase", 0.5f),
                HeatBonus = Clamp(ini.GetValue("Heat", "HeatBonus", 50f), 0f, 500f) / 100f,
                Races = new[] { Points(ini, "Race1", 1000), Points(ini, "Race2", 500), Points(ini, "Race3", 250) },
                Takedown = Points(ini, "Takedown", 200),
                CleanTakedown = Points(ini, "CleanTakedown", 200),
                ComboStep = Points(ini, "ComboStep", 100),
                ComboTime = Clamp(ini.GetValue("Score", "ComboTime", 10f), 0f, 60f),
                TrapPerKmh = Points(ini, "TrapPerKmh", 5),
                Escape = Points(ini, "Escape", 300),
                EscapePerSecond = Points(ini, "EscapePerSecond", 10),
                RivalWreck = Points(ini, "RivalWreck", 250),
                RivalMistake = Points(ini, "RivalMistake", 250),
                Roadblock = Points(ini, "Roadblock", 150),
                ExcessHeat = Points(ini, "ExcessHeat", 2),
                HotRace = Clamp(ini.GetValue("Score", "HotRace", 1.5f), 1f, 10f),
                LeastShown = Points(ini, "LeastShown", 25),
                StuntPoints = Clamp(ini.GetValue("Stunts", "StuntPoints", 10f), 0f, 10000f),
                Drift = ini.GetValue("Stunts", "Drift", true),
                AirTime = ini.GetValue("Stunts", "AirTime", true),
                NearMiss = ini.GetValue("Stunts", "NearMiss", true),
                DriftAngle = Clamp(ini.GetValue("Stunts", "DriftAngle", 15f), 1f, 90f),
                DriftSpeed = Clamp(ini.GetValue("Stunts", "DriftSpeed", 8f), 1f, 100f),
                AirMinTime = Clamp(ini.GetValue("Stunts", "AirMinTime", 0.3f), 0f, 10f),
                AirSpeed = Clamp(ini.GetValue("Stunts", "AirSpeed", 10f), 0f, 100f),
                NearMissGap = Clamp(ini.GetValue("Stunts", "NearMissGap", 1f), 0.1f, 5f),
                NearMissSpeed = Clamp(ini.GetValue("Stunts", "NearMissSpeed", 10f), 0f, 100f),
                NearMissTime = Clamp(ini.GetValue("Stunts", "NearMissTime", 0.5f), 0f, 10f),
                Pressure = ini.GetValue("Pressure", "On", true),
                PressureTime = Clamp(ini.GetValue("Pressure", "PressureTime", 20f), 1f, 600f),
                PressureFade = Clamp(ini.GetValue("Pressure", "PressureFade", 20f), 1f, 600f),
                SlipRange = Clamp(ini.GetValue("Pressure", "SlipRange", 15f), 0f, 45f),
                SlipFactor = Clamp(ini.GetValue("Pressure", "SlipFactor", 3f), 1f, 20f),
                SlipBoost = Percent(ini, "Pressure", "SlipBoost", 1f) / 100f,
                RattledTime = Clamp(ini.GetValue("Pressure", "RattledTime", 12f), 1f, 120f),
                RattledSpin = Percent(ini, "Pressure", "RattledSpin", 60f) / 100f,
                RattledDodge = Percent(ini, "Pressure", "RattledDodge", 80f) / 100f,
                RattledGrip = Clamp(ini.GetValue("Pressure", "RattledGrip", 90f), 10f, 300f) / 100f,
                RattledFallBack = Percent(ini, "Pressure", "RattledFallBack", 50f) / 100f,
                FallBackTime = Clamp(ini.GetValue("Pressure", "FallBackTime", 3f), 0.5f, 30f),
                BumpSpeed = Clamp(ini.GetValue("Pressure", "BumpSpeed", 15f), 1f, 200f),
                Patrols = Levels(ini, "Patrols", 0f, 12f, 2, 3, 4, 4, 5, 6).Select(n => (int)n).ToArray(),
                Cops = Levels(ini, "Cops", 1f, 12f, 2, 3, 4, 5, 6, 8).Select(n => (int)n).ToArray(),
                RoadPatrol = Levels(ini, "RoadPatrol", 0f, 6f, 1, 1, 2, 2, 3, 3).Select(n => (int)n).ToArray(),
                RoadPatrolEvery = Levels(ini, "RoadPatrolEvery", 1f, 50f, 6, 5, 4, 4, 3, 3).Select(k => k * 1000f).ToArray(),
                Cars = DefaultCars.Select((cars, level) => Names(ini.GetValue("Police", "Cars" + level, cars))).ToArray(),
                Damage = Levels(ini, "Damage", 0.1f, 20f, 4f, 3.8f, 3.6f, 3.4f, 3.2f, 3f),
                CopPower = Levels(ini, "CopPower", 0f, 200f, 10, 20, 30, 40, 50, 60).Select(p => p / 100f).ToArray(),
                CatchPower = Levels(ini, "CatchPower", 0f, 300f, 30, 40, 50, 65, 80, 100).Select(p => p / 100f).ToArray(),
                CopTop = Levels(ini, "CopTop", 50f, 150f, 90, 93, 96, 100, 103, 106).Select(p => p / 100f).ToArray(),
                CopLeastTop = Clamp(ini.GetValue("Police", "CopLeastTop", 200f), 100f, 400f) / 3.6f,
                Ahead = Levels(ini, "Ahead", 0f, 12f, 0, 1, 1, 2, 2, 3).Select(n => (int)n).ToArray(),
                View = Levels(ini, "View", 20f, 500f, 80, 90, 100, 110, 120, 140),
                RearView = Clamp(ini.GetValue("Police", "RearView", 12f), 0f, 100f),
                EscapeTime = Levels(ini, "EscapeTime", 1f, 300f, 6, 6, 6.5f, 7, 7.5f, 8),
                Attackers = Levels(ini, "Attackers", 0f, 12f, 1, 1, 1, 2, 2, 3).Select(n => (int)n).ToArray(),
                AttackEvery = Levels(ini, "AttackEvery", 0.5f, 60f, 8, 7, 6, 5, 4, 3),
                CatchUp = Clamp(ini.GetValue("Police", "CatchUp", 40f), 0f, 200f),
                RamRange = Clamp(ini.GetValue("Police", "RamRange", 50f), 20f, 150f),
                PitSpin = Clamp(ini.GetValue("Police", "PitSpin", 60f), 0f, 360f) * (float)Math.PI / 180f,
                CopProfiles = Names(ini.GetValue("Police", "CopProfiles", "fast, fast-straights, reckless")),
                SpotTime = Clamp(ini.GetValue("Police", "SpotTime", 0.6f), 0f, 10f),
                BlindTime = Clamp(ini.GetValue("Police", "BlindTime", 5f), 0f, 60f),
                BlindSearchTime = Clamp(ini.GetValue("Police", "BlindSearchTime", 3f), 0f, 60f),
                NightFrom = Clamp(ini.GetValue("Police", "NightFrom", 21f), 0f, 24f),
                NightTo = Clamp(ini.GetValue("Police", "NightTo", 5f), 0f, 24f),
                BlindAttack = Points(ini, "BlindAttack", 200),
                LostAfter = Clamp(ini.GetValue("Police", "LostAfter", 3f), 0.5f, 30f),
                SearchTime = Clamp(ini.GetValue("Police", "SearchTime", 60f), 0f, 600f),
                RadioEvery = Clamp(ini.GetValue("Police", "RadioEvery", 5f), 0.5f, 60f),
                RadioError = Clamp(ini.GetValue("Police", "RadioError", 60f), 0f, 500f),
                WaveShortest = Clamp(ini.GetValue("Police", "WaveShortest", 35f), 5f, 600f),
                WaveLongest = Clamp(ini.GetValue("Police", "WaveLongest", 55f), 5f, 600f),
                PatrolEvery = Clamp(ini.GetValue("Police", "PatrolEvery", 20f), 1f, 600f),
                AppearFrom = Clamp(ini.GetValue("Police", "AppearFrom", 350f), 200f, 600f),
                GiveUp = Clamp(ini.GetValue("Police", "GiveUp", 600f), 300f, 1500f),
                CopCarHits = Clamp(ini.GetValue("Police", "CopCarHits", 2.5f), 0f, 20f),
                CopWallHits = Clamp(ini.GetValue("Police", "CopWallHits", 1.5f), 0f, 20f),
                CopSpins = Clamp(ini.GetValue("Police", "CopSpins", 0.6f), 0f, 20f),
                RammedDamage = Percent(ini, "Police", "RammedDamage", 25f) / 100f,
                CopHealth = Clamp(ini.GetValue("Police", "CopHealth", 80f), 0f, 300f),
                SportsCarHealth = Clamp(ini.GetValue("Police", "SportsCarHealth", 80f), 50f, 100f) / 100f,
                WreckHealth = Clamp(ini.GetValue("Police", "WreckHealth", 400f), 0f, 990f),
                TakedownWindow = Clamp(ini.GetValue("Police", "TakedownWindow", 10f), 0f, 30f),
                Explode = ini.GetValue("Police", "Explode", true),
                SpeedLimit = Clamp(ini.GetValue("Police", "SpeedLimit", 100f), 30f, 500f),
                HighwayLimit = Clamp(ini.GetValue("Police", "HighwayLimit", 150f), 30f, 500f),
                SpeedingAnyHeat = ini.GetValue("Police", "SpeedingAnyHeat", true),
                CopBlips = ini.GetValue("Police", "CopBlips", true),
                BustSpeed = Clamp(ini.GetValue("Busted", "BustSpeed", 15f), 1f, 100f),
                BustRange = Clamp(ini.GetValue("Busted", "BustRange", 10f), 3f, 50f),
                BustTime = Clamp(ini.GetValue("Busted", "BustTime", 4f), 0.5f, 60f),
                PlayerDamage = Clamp(ini.GetValue("Busted", "PlayerDamage", 0.6f), 0.1f, 20f),
                CosmeticDamage = ini.GetValue("Busted", "CosmeticDamage", true),
                MostDent = Clamp(ini.GetValue("Busted", "MostDent", 5f), 0f, 100f) / 100f,
                Log = ini.GetValue("Debug", "Log", false),
                Overlay = ini.GetValue("Debug", "Overlay", false),
                NoPolice = ini.GetValue("Debug", "NoPolice", false),
                DuelRivals = Names(ini.GetValue("Debug", "DuelRival", "")),
                HeliFrom = (int)Clamp(ini.GetValue("Police", "HeliFrom", 4f), 0f, 6f),
                HeliShortest = Clamp(ini.GetValue("Police", "HeliShortest", 50f), 5f, 600f),
                HeliLongest = Clamp(ini.GetValue("Police", "HeliLongest", 70f), 5f, 600f),
                HeliEvery = Clamp(ini.GetValue("Police", "HeliEvery", 120f), 15f, 3600f),
                HeliDelay = Clamp(ini.GetValue("Police", "HeliDelay", 10f), 0f, 120f),
                HeliView = Clamp(ini.GetValue("Police", "HeliView", 250f), 50f, 1000f),
                HeliSpeed = Clamp(ini.GetValue("Police", "HeliSpeed", 350f), 100f, 500f) / 3.6f,
                RoadblockFrom = (int)Clamp(ini.GetValue("Police", "RoadblockFrom", 5f), 0f, 6f),
                RoadblockEvery = Clamp(ini.GetValue("Police", "RoadblockEvery", 30f), 5f, 3600f),
                RoadblockGap = Clamp(ini.GetValue("Police", "RoadblockGap", 4.5f), 3.5f, 12f),
                RoadblockCars = Names(ini.GetValue("Police", "RoadblockCars", "policet, riot")),
                HeavyCars = Names(ini.GetValue("Police", "HeavyCars", "policet, riot")),
                Heavy = Levels(ini, "Heavy", 0f, 100f, 0f, 0f, 0f, 10f, 20f, 30f).Select(h => h / 100f).ToArray(),
                TrapSpeed = Clamp(ini.GetValue("Police", "TrapSpeed", 200f), 50f, 500f),
                RaceShortest = Clamp(ini.GetValue("Race", "RaceShortest", 4f), 0.5f, 20f) * 1000f,
                RaceLongest = Clamp(ini.GetValue("Race", "RaceLongest", 6f), 0.5f, 20f) * 1000f,
                GoalRadius = Clamp(ini.GetValue("Race", "GoalRadius", 25f), 10f, 200f),
                RaceLeave = Clamp(ini.GetValue("Race", "RaceLeave", 1000f), 100f, 10000f),
                RaceTimeout = Clamp(ini.GetValue("Race", "RaceTimeout", 400f), 30f, 3600f),
                ForkArrow = Clamp(ini.GetValue("Race", "ForkArrow", 8f), 0f, 60f),
                ForkPick = Clamp(ini.GetValue("Race", "ForkPick", 3f), 0f, 10f),
                ForkGpsArrows = ini.GetValue("Race", "ForkGpsArrows", false),
                FreeHud = ini.GetValue("FreeRoam", "Hud", false),
                FreeHudKey = KeyName.TryParse(ini.GetValue("FreeRoam", "Key", "Ctrl+Shift+F8"), out Keys freeKey) ? freeKey : Keys.None,
                FreeOnFoot = ini.GetValue("FreeRoam", "OnFoot", true),
                FreeIcons = Enum.TryParse(ini.GetValue("FreeRoam", "Icons", "All").Trim(), true, out MapIcons icons) && Enum.IsDefined(typeof(MapIcons), icons) ? icons : MapIcons.All,
                FreeCompassAlways = ini.GetValue("FreeRoam", "CompassAlways", false),
                FreeGpsDown = Clamp(ini.GetValue("FreeRoam", "GpsDown", 8f), 0f, 50f) / 100f,
                Gps = Enum.TryParse(ini.GetValue("Gps", "Mode", "Auto").Trim(), true, out GpsUse use) && Enum.IsDefined(typeof(GpsUse), use) ? use : GpsUse.Auto,
                GpsKey = KeyName.TryParse(ini.GetValue("Gps", "Key", "Shift+F8"), out Keys gpsKey) ? gpsKey : Keys.None,
                GpsPad = PadButtons.Parse(ini.GetValue("Gps", "Pad", "")),
                PadComboOrder = ini.GetValue("Gps", "PadComboOrder", false),
                GpsTurns = (int)Clamp(ini.GetValue("Gps", "Turns", 4f), 1f, 8f),
                GpsX = Percent(ini, "Gps", "X", 98.4f) / 100f,
                GpsY = Percent(ini, "Gps", "Y", 1.8f) / 100f,
                GasHealth = Percent(ini, "Gps", "GasHealth", 40f) / 100f,
                GasStake = (int)Clamp(ini.GetValue("Gps", "GasStake", 20000f), 0f, 10000000f),
                Guide = Enum.TryParse(ini.GetValue("Race", "Guide", "Route").Trim(), true, out RaceGuide guide) && Enum.IsDefined(typeof(RaceGuide), guide) ? guide : RaceGuide.Route,
                GuideWidth = (int)Clamp(ini.GetValue("Race", "GuideWidth", 20f), 1f, 100f),
                JoinChance = Percent(ini, "Race", "JoinChance", 50f) / 100f,
                JoinUntil = Clamp(ini.GetValue("Race", "JoinUntil", 2.5f), 0f, 20f) * 1000f,
                DuelChance = Percent(ini, "Race", "DuelChance", 50f) / 100f,
                DogfightBreak = Clamp(ini.GetValue("Dogfight", "DogfightBreak", 10f), 0f, 600f),
                DogfightRepair = Percent(ini, "Dogfight", "DogfightRepair", 10f) / 100f,
                FreeChance = Percent(ini, "Race", "FreeChance", 50f) / 100f,
                FreeLength = Clamp(ini.GetValue("Race", "FreeLength", 7f), 2f, 30f) * 1000f,
                DuelEvery = Clamp(ini.GetValue("Race", "DuelEvery", 300f), 0f, 7200f),
                DuelIntro = ini.GetValue("Race", "DuelIntro", true),
                DuelLongIntro = Percent(ini, "Race", "DuelLongIntro", 33f) / 100f,
                DuelVolume = Percent(ini, "Race", "DuelVolume", 25f) / 100f,
                DuelLead = Clamp(ini.GetValue("Race", "DuelLead", 200f), 50f, 400f),
                DuelTime = Clamp(ini.GetValue("Race", "DuelTime", 120f), 20f, 1800f),
                RaceForfeit = Clamp(ini.GetValue("Race", "RaceForfeit", 6f), 0f, 60f),
                RaceBehind = Clamp(ini.GetValue("Race", "RaceBehind", 1500f), 0f, 20000f),
                RaceLast = Clamp(ini.GetValue("Race", "RaceLast", 20f), 0f, 300f),
                Spots = (int)Clamp(ini.GetValue("Race", "Spots", 5f), 0f, 50f),
                SpotsMove = Clamp(ini.GetValue("Race", "SpotsMove", 180f), 0f, 3600f),
                StationSpeed = Clamp(ini.GetValue("Stations", "StationSpeed", 60f), 5f, 300f),
                StationCooldown = Clamp(ini.GetValue("Stations", "StationCooldown", 180f), 0f, 3600f),
                RepairUnder = Math.Min(Undamaged, Percent(ini, "Stations", "RepairUnder", 95f) / 100f),
                StationBlips = ini.GetValue("Stations", "StationBlips", true),
                ShowCompass = ini.GetValue("Hud", "Compass", true),
                CompassX = Percent(ini, "Hud", "CompassX", 50f) / 100f,
                CompassY = Percent(ini, "Hud", "CompassY", 3f) / 100f,
                ChaseX = Percent(ini, "Hud", "ChaseX", 50f) / 100f,
                ChaseY = Percent(ini, "Hud", "ChaseY", 93.7f) / 100f,
                SolidRivals = ini.GetValue("Hud", "SolidRivals", true),
                RivalArrows = Clamp(ini.GetValue("Hud", "RivalArrows", 1f), 0f, 3f),
                RivalArrowRange = Clamp(ini.GetValue("Hud", "RivalArrowRange", 100f), 20f, 500f),
                CarMark = ini.GetValue("Hud", "CarMark", true),
                CarHealth = Enum.TryParse(ini.GetValue("Hud", "CarHealth", "Always").Trim(), true, out CarHealthShown health) && Enum.IsDefined(typeof(CarHealthShown), health) ? health : CarHealthShown.Always,
                CarHealthTime = Clamp(ini.GetValue("Hud", "CarHealthTime", 4f), 0f, 60f),
                CarX = Percent(ini, "Hud", "CarX", 1.6f) / 100f,
                CarY = Percent(ini, "Hud", "CarY", 77.6f) / 100f,
                ShowMap = ini.GetValue("Map", "On", true),
                MapX = Percent(ini, "Map", "MapX", 11.6f) / 100f,
                MapY = Percent(ini, "Map", "MapY", 78.9f) / 100f,
                MapRadius = Clamp(ini.GetValue("Map", "MapRadius", 112f), 50f, 400f),
                MapNear = Clamp(ini.GetValue("Map", "MapNear", 200f), 50f, 2000f),
                MapFar = Clamp(ini.GetValue("Map", "MapFar", 450f), 50f, 2000f),
                MapRotate = ini.GetValue("Map", "MapRotate", true),
                MapSway = ini.GetValue("Map", "MapSway", true),
                MapSwayAmount = Clamp(ini.GetValue("Map", "MapSwayAmount", 1f), 0f, 4f),
                MapAlone = ini.GetValue("Map", "HideGameHud", true),
                MapFadeIn = Clamp(ini.GetValue("Map", "FadeIn", 1f), 0f, 10f),
                HeatBarSpeed = Clamp(ini.GetValue("Hud", "HeatBarSpeed", 50f), 0f, 1000f),
                HudScale = Clamp(ini.GetValue("Hud", "Scale", 1f), 0.5f, 2f),
                GameFont = ini.GetValue("Hud", "Font", "DIN").Trim().Equals("Game", StringComparison.OrdinalIgnoreCase),
                Sounds = ini.GetValue("Sounds", "On", true) ? RunSounds.Defaults.ToDictionary(s => s.Key, s => ini.GetValue("Sounds", s.Key.ToString(), s.Value)) : new Dictionary<RunSound, string>(),
                Voices = ini.GetValue("Voices", "On", true),
                VoiceSource = Enum.TryParse(ini.GetValue("Voices", "Source", "Auto").Trim(), true, out VoiceSource source) && Enum.IsDefined(typeof(VoiceSource), source) ? source : VoiceSource.Auto,
                VoiceVolume = Percent(ini, "Voices", "Volume", 30f) / 100f,
                VoiceCarChase = Percent(ini, "Voices", "CarChase", 60f) / 100f,
                VoiceCarChaseAgain = Percent(ini, "Voices", "CarChaseAgain", 30f) / 100f,
                VoiceCarOrders = Percent(ini, "Voices", "CarOrders", 20f) / 100f,
                VoicePause = Clamp(ini.GetValue("Voices", "Pause", 1f), 0f, 60f),
                VoiceRepeat = Clamp(ini.GetValue("Voices", "Repeat", 15f), 0f, 600f),
                VoiceOrders = Clamp(ini.GetValue("Voices", "Orders", 25f), 0f, 600f),
                VoiceStatus = Clamp(ini.GetValue("Voices", "Status", 60f), 0f, 600f),
            };
            if (config.NoPolice)
            {
                config.Patrols = new int[config.Patrols.Length];
                config.RoadPatrol = new int[config.RoadPatrol.Length];
            }
            return config;
        }

        static readonly string[] DefaultCars =
        {
            "police, police2, sheriff", "police, police2, police3, sheriff2", "police3, police4, sheriff2", "police3, police4, fbi", "police4, fbi, fbi2", "police4, fbi, fbi2",
        };

        /// <summary>A key per Heat level: name0 to name5.</summary>
        static float[] Levels(IniFile ini, string name, float low, float high, params float[] fallbacks) =>
            fallbacks.Select((f, level) => Clamp(ini.GetValue("Police", name + level, f), low, high)).ToArray();

        static string[] Names(string list) => list.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();

        static float Percent(IniFile ini, string section, string name, float percent) => Clamp(ini.GetValue(section, name, percent), 0f, 100f);

        static int Points(IniFile ini, string name, int points) => Math.Max(0, Math.Min(100000, ini.GetValue("Score", name, points)));

        static float Clamp(float value, float low, float high) => float.IsNaN(value) ? low : Math.Max(low, Math.Min(high, value));
    }
}
