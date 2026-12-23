using System;

namespace RivalCars.Heat
{
    enum CopMove { Catch, Hold, Ram, PullUp, Swipe, Block, Pit, Pass }

    /// <summary>A police car next to the player's, along and across the road.</summary>
    struct CopView
    {
        /// <summary>m; Ahead is below 0 behind the player, and Side is to the player's right.</summary>
        public float Ahead, Side;
        /// <summary>m/s.</summary>
        public float PlayerSpeed;
        /// <summary>Free road to the left and right of the player's middle, m.</summary>
        public float LeftRoom, RightRoom;
        /// <summary>One of those that can attack now; the others hold back.</summary>
        public bool Attacker;
        /// <summary>Place in line by distance, 0 for the closest.</summary>
        public int Slot;
        public bool Touching;
    }

    /// <summary>
    /// What a police car on the freeway does near the player: catches up, holds behind, and attacks. It rams the rear; pulls up
    /// and swipes the side, or turns the car around by its rear wheel, a PIT; or passes and blocks in front. Gives a speed and a place to aim at; RoadDriver drives. No game calls.
    /// </summary>
    sealed class CopTactics
    {
        /// <summary>Least speed over the player's while catching up, m/s.</summary>
        const float LeastCatch = 6f;
        /// <summary>Behind the player while holding, for the first car and each one after it, m.</summary>
        const float HoldGap = 12f, SlotGap = 9f;
        /// <summary>Faster than the player in a ram, m/s, and off the middle of their car, m.</summary>
        const float RamSpeed = 9f, RamSide = 0.8f;
        /// <summary>Between the cars' middles while pulling up, and along the road to start a swipe, m; and room needed there.</summary>
        const float BesideSide = 3.2f, SwipeFrom = 3f, BesideRoom = 4.4f;
        /// <summary>For a PIT, the car's middle is this far behind the player's, so that its front is at their rear wheel, give or take PitFrom, m.</summary>
        const float PitBehind = 3.2f, PitFrom = 2f;
        /// <summary>Faster than the player while passing, m/s; and in front of them by this before moving over, m.</summary>
        const float PassSpeed = 16f, PassLead = 12f;
        /// <summary>Attacks start from at most this far behind, m.</summary>
        const float AttackFrom = 40f;
        /// <summary>In front by this, m, a car blocks: slower than the player by BlockSpeed, m/s.</summary>
        const float InFront = 6f, BlockRange = 45f, BlockSpeed = 7f;
        const float FullBoost = 60f;
        /// <summary>Longest time of each move, s.</summary>
        const float RamTime = 9f, PullUpTime = 12f, SwipeTime = 2f, BlockTime = 7f, PitTime = 1.6f, PassTime = 12f;
        /// <summary>A PIT goes on for this long after the first contact, s.</summary>
        const float PitPush = 0.5f;
        /// <summary>Chances of each attack from behind; otherwise it swipes.</summary>
        const double PitChance = 0.4, PassChance = 0.3, RamChance = 0.2;

        readonly HeatConfig config;
        readonly Random random;
        float time, rest, pushed;
        int heat, side = 1;
        /// <summary>Pulls up for a PIT, and not a swipe.</summary>
        bool pit;

        public CopTactics(HeatConfig config, int heat, Random random)
        {
            this.config = config;
            this.heat = heat;
            this.random = random;
            // Not all at once.
            rest = config.AttackEvery[heat] * (float)random.NextDouble();
        }

        /// <summary>The level now.</summary>
        public int Heat { set => heat = value; }

        public CopMove Move { get; private set; }

        /// <summary>Highest speed now, m/s.</summary>
        public float Speed { get; private set; }

        /// <summary>More acceleration to keep up, as a share: in full from FullBoost, m, behind and while attacking.</summary>
        public float Boost { get; private set; }

        /// <summary>To the right of the player's middle, m; null for its own line.</summary>
        public float? Aim { get; private set; }

        /// <summary>Drives into the player rather than around them.</summary>
        public bool Hitting => Move == CopMove.Ram || Move == CopMove.Swipe || Move == CopMove.Pit;

        public bool Attacking => Hitting || Move == CopMove.PullUp || Move == CopMove.Pass || Move == CopMove.Block;

        /// <summary>Side of the player it attacks from, -1 for left and 1 for right.</summary>
        public int Side => side;

        public void Update(float dt, CopView view)
        {
            time += dt;
            rest = Math.Max(0f, rest - dt);
            pushed = Move == CopMove.Pit && (view.Touching || pushed > 0f) ? pushed + dt : 0f;
            CopMove move = Choose(view);
            if (move != Move)
            {
                bool over = Attacking && move == CopMove.Hold;
                Move = move;
                time = 0f;
                rest = over ? config.AttackEvery[heat] : rest;
                if (move == CopMove.PullUp || move == CopMove.Pass || move == CopMove.Ram)
                {
                    side = view.Side < 0f ? -1 : 1;
                    side = move != CopMove.Ram && !HasRoom(view, side) ? -side : side;
                }
            }
            Aim = null;
            float player = view.PlayerSpeed;
            switch (Move)
            {
                case CopMove.Catch:
                    Speed = player + Math.Max(LeastCatch, -view.Ahead / 100f * config.CatchUp / 3.6f);
                    break;
                case CopMove.Hold:
                    Speed = player + Within(-view.Ahead - HoldGap - SlotGap * view.Slot, 0.5f, 8f, 10f);
                    break;
                case CopMove.Ram:
                    Speed = player + RamSpeed;
                    Aim = side * RamSide;
                    break;
                case CopMove.PullUp:
                    Speed = player + Within((pit ? -PitBehind : 2f) - view.Ahead, 1.2f, 6f, 15f);
                    Aim = side * BesideSide;
                    break;
                case CopMove.Pit:
                    Speed = player + Within(-PitBehind - view.Ahead, 1f, 3f, 3f) + 1f;
                    Aim = 0f;
                    break;
                case CopMove.Pass:
                    Speed = player + PassSpeed;
                    Aim = side * BesideSide;
                    break;
                case CopMove.Swipe:
                    Speed = player + Within(-view.Ahead, 1f, 4f, 4f);
                    Aim = 0f;
                    break;
                default:
                    Speed = player - BlockSpeed;
                    Aim = 0f;
                    break;
            }
            Speed = Math.Max(5f, Speed);
            Boost = BoostAt(config, heat, Attacking ? FullBoost : -view.Ahead);
        }

        CopMove Choose(CopView view)
        {
            if (view.Ahead < -config.RamRange)
            {
                return CopMove.Catch;
            }
            switch (Move)
            {
                case CopMove.Ram:
                    return view.Touching || time > RamTime || view.Ahead > 0f ? CopMove.Hold : Move;
                case CopMove.PullUp:
                    bool beside = Math.Abs(view.Side) < BesideSide * 1.8f;
                    return time > PullUpTime ? CopMove.Hold
                        : pit ? beside && Math.Abs(view.Ahead + PitBehind) < PitFrom ? CopMove.Pit : Move
                        : beside && Math.Abs(view.Ahead) < SwipeFrom ? CopMove.Swipe : Move;
                case CopMove.Pit:
                    return pushed > PitPush || time > PitTime ? CopMove.Hold : Move;
                case CopMove.Pass:
                    return view.Ahead > PassLead ? CopMove.Block : time > PassTime ? CopMove.Hold : Move;
                case CopMove.Swipe:
                    return view.Touching || time > SwipeTime ? CopMove.Hold : Move;
                case CopMove.Block:
                    return view.Touching || time > BlockTime || view.Ahead < InFront || view.Ahead > BlockRange ? CopMove.Hold : Move;
            }
            if (!view.Attacker || rest > 0f)
            {
                return CopMove.Hold;
            }
            if (view.Ahead > InFront)
            {
                return view.Ahead < BlockRange ? CopMove.Block : CopMove.Hold;
            }
            if (view.Ahead < -AttackFrom)
            {
                return CopMove.Hold;
            }
            if (!HasRoom(view, 1) && !HasRoom(view, -1))
            {
                return CopMove.Ram;
            }
            double pick = random.NextDouble();
            pit = pick < PitChance;
            return pit ? CopMove.PullUp : pick < PitChance + PassChance ? CopMove.Pass : pick < PitChance + PassChance + RamChance ? CopMove.Ram : CopMove.PullUp;
        }

        /// <summary>By distance behind the player, m.</summary>
        public static float BoostAt(HeatConfig config, int heat, float behind) => config.CatchPower[heat] * Math.Max(0f, Math.Min(1f, behind / FullBoost));

        static bool HasRoom(CopView view, int side) => (side > 0 ? view.RightRoom : view.LeftRoom) >= BesideRoom;

        /// <summary>A share of a gap, m, as speed, from -slower to faster, m/s.</summary>
        static float Within(float gap, float share, float slower, float faster) => Math.Max(-slower, Math.Min(faster, gap * share));
    }

    /// <summary>Whether RoadDriver or the game drives a police car in a chase. No game calls.</summary>
    sealed class RoadChoice
    {
        /// <summary>Player's least speed for RoadDriver, to start and to go on, km/h: slower, the game's chase boxes them in.</summary>
        const float StartKmh = 60f, StayKmh = 40f;
        /// <summary>Player at most this far behind the police car, which can't turn around, m; farther over FastKmh, as they pass soon.</summary>
        const float MostBehind = 40f, MostBehindFast = 150f;
        const float FastKmh = 100f;
        /// <summary>Time for a change, s; OffMap when only the player is off the map, often for a moment beside the road.</summary>
        const float ToRoad = 0.3f, ToGame = 0.8f, OffMap = 2.5f;
        float changing;

        public bool Road { get; private set; }

        /// <summary>playerAhead is along the police car's way, m; sameWay is the cosine between both ways.</summary>
        public bool Update(float dt, bool copOnMap, bool playerOnMap, float playerKmh, float playerAhead, float sameWay)
        {
            bool drives = copOnMap && playerKmh > (Road ? StayKmh : StartKmh) && playerAhead > -(playerKmh > FastKmh ? MostBehindFast : MostBehind) && sameWay > 0.2f, road = drives && playerOnMap;
            changing = road != Road ? changing + dt : 0f;
            if (changing > (road ? ToRoad : drives ? OffMap : ToGame))
            {
                Set(road);
            }
            return Road;
        }

        public void Set(bool road)
        {
            Road = road;
            changing = 0f;
        }
    }

    /// <summary>Driving profiles of rivals, as police drive them. No game calls.</summary>
    static class CopStyle
    {
        /// <summary>With more mistakes than rivals make.</summary>
        public static Style From(Style style, int heat, HeatConfig config)
        {
            Style own = style.Copy();
            own.Pace = 1f;
            own.Cornering = Math.Min(1.3f, Math.Max(0.95f, style.Cornering) + 0.03f * heat);
            own.Braking = Math.Max(0.95f, style.Braking);
            own.Clearance = Math.Min(0.35f, style.Clearance);
            own.Weaving = Math.Max(0.8f, style.Weaving);
            own.Oncoming = Math.Min(0.5f, style.Oncoming);
            own.Drift = Math.Min(0.3f, style.Drift);
            own.Throttle = 1f;
            own.Pressure = 0f;
            own.CarHits = Math.Max(config.CopCarHits, style.CarHits);
            own.WallHits = Math.Max(config.CopWallHits, style.WallHits);
            own.Consistency = Math.Min(0.6f, style.Consistency);
            return own;
        }

        /// <summary>0 for a car to 1 for a truck, by weight, kg.</summary>
        public static float Heaviness(float mass)
        {
            const float Car = 1900f, Truck = 2500f;
            return Math.Max(0f, Math.Min(1f, (mass - Car) / (Truck - Car)));
        }

        /// <summary>
        /// Limits of a police car on the freeway: top speed by the player's car's, playerTop, m/s, with a floor, and the rest
        /// by its own and the Heat level's power. Each model differs a little, and heavy ones are slower and corner worse.
        /// </summary>
        public static CarLimits Limits(CarLimits own, float heavy, float playerTop, HeatConfig config, int heat)
        {
            // The game's police cars are weak for freeways: a usual one's top speed, m/s, and the least acceleration, m/s².
            const float UsualTop = 53f, LeastAccel = 7f;
            // Shares a model's top speed varies by at most, and that a truck loses.
            const float Vary = 0.07f, TopLoss = 0.08f, AccelLoss = 0.2f, BrakeLoss = 0.15f, GripLoss = 0.25f;
            float power = config.CopPower[heat], vary = Math.Max(-Vary, Math.Min(Vary, own.Top / UsualTop - 1f));
            return new CarLimits
            {
                Top = Math.Max(config.CopLeastTop, playerTop * config.CopTop[heat]) * (1f + vary) * (1f - TopLoss * heavy),
                Accel = Math.Max(LeastAccel, own.Accel) * (1f + power) * (1f - AccelLoss * heavy),
                Brake = own.Brake * (1f + power / 3f) * (1f - BrakeLoss * heavy),
                Grip = own.Grip * (1f + power / 3f) * (1f - GripLoss * heavy),
            };
        }
    }
}
