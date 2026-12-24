namespace RivalCars.Heat
{
    /// <summary>A police car, and what police know of the player, as ChaseOrder needs them.</summary>
    struct ChaseView
    {
        /// <summary>A chase is on; and the player is in a car.</summary>
        public bool Chase, InCar;
        /// <summary>The police car is after a rival.</summary>
        public bool HasPrey;
        /// <summary>It's in an attack; it sees the player; it knows where they are, from its own sight or the helicopter's.</summary>
        public bool Attacking, Sees, Knows;
        /// <summary>It was sent ahead of the player; and the player still has the place it goes to in front of them.</summary>
        public bool Ahead, Coming;
        /// <summary>It's in front of the player on the freeway, going their way.</summary>
        public bool InFront;
        /// <summary>It drives on a road of the map; and the player does.</summary>
        public bool OnRoad, PlayerOnRoad;
        /// <summary>To the player's car, m.</summary>
        public float Distance;
        /// <summary>Any police see the player; and the radio told where they are.</summary>
        public bool PlayerSeen, RadioHeard;
        /// <summary>Police cars attacking the player now, and the most at once.</summary>
        public int Attackers, MostAttackers;
    }

    /// <summary>
    /// What a police car does in a frame: chases, catches up, waits ahead of the player, or goes by other orders; and whether it
    /// can attack. CopTactics and SlowTactics have the moves. No game calls.
    /// </summary>
    struct ChaseOrder
    {
        /// <summary>Police in front of the player join the chase from this close, m.</summary>
        const float JoinRange = 140f;

        /// <summary>Those behind the player tell it where they are, for it to block.</summary>
        public bool Told { get; private set; }

        /// <summary>It drives on in front of the player until they come.</summary>
        public bool Waits { get; private set; }

        /// <summary>It goes after the player by what it knows, and not by the radio.</summary>
        public bool Knows { get; private set; }

        /// <summary>On the freeway behind the player, it drives after them by the radio alone.</summary>
        public bool CatchesUp { get; private set; }

        /// <summary>It drives after the player, or its rival; otherwise, it goes by other orders.</summary>
        public bool Chases { get; private set; }

        public bool CanAttack { get; private set; }

        public static ChaseOrder From(ChaseView view)
        {
            bool free = view.Chase && !view.HasPrey && !view.Attacking, far = view.InCar && view.Distance > JoinRange, inFront = free && view.InFront;
            var order = new ChaseOrder { Told = inFront && !far && view.PlayerSeen };
            // An attack goes on to its end, such as a block with the player in its blind spot.
            order.Knows = view.Chase && (view.Knows || order.Told || view.Attacking);
            if (free && far && !view.Sees && view.Coming)
            {
                order.Knows = false;
            }
            else if (inFront && (!order.Knows || far))
            {
                order.Waits = true;
                order.Knows = false;
            }
            order.CatchesUp = free && !order.Knows && !order.Waits && !view.Ahead && view.InCar && view.RadioHeard && view.PlayerOnRoad && view.OnRoad;
            order.Chases = view.Chase && (view.HasPrey || (view.InCar && (order.Knows || order.CatchesUp)));
            // One car after a rival can always attack.
            order.CanAttack = view.HasPrey || view.Attacking || (order.Knows && view.Attackers < view.MostAttackers);
            return order;
        }
    }
}
