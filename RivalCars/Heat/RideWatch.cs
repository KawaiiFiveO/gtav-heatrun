namespace RivalCars.Heat
{
    /// <summary>Tells when the player gets in a car other than the run's. Cars are by handle, 0 for on foot. No game calls.</summary>
    sealed class RideWatch
    {
        int last;

        /// <summary>The player is out of the run car.</summary>
        public bool Away { get; private set; }

        public void Reset()
        {
            last = 0;
            Away = false;
        }

        /// <summary>Call each frame. True once for each time they get in another car.</summary>
        public bool Update(int ride, int own)
        {
            bool entered = ride != 0 && ride != own && ride != last;
            last = ride;
            Away = ride != own;
            return entered;
        }
    }
}
