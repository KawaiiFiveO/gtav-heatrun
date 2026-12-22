namespace RivalCars.Heat
{
    /// <summary>Tells when a car has come to rest on its roof or side. No game calls.</summary>
    sealed class RoofTimer
    {
        /// <summary>A car whose up direction points up less than this isn't on its wheels; one faster than this, m/s, can still roll back.</summary>
        const float Upright = 0.3f, Rest = 2f;
        float time;

        /// <summary>True once it has rested so for after, s; 0 for never. up is the up direction's height, -1 to 1.</summary>
        public bool Update(float dt, float up, float speed, float after)
        {
            time = up < Upright && speed < Rest ? time + dt : 0f;
            if (after <= 0f || time < after)
            {
                return false;
            }
            time = 0f;
            return true;
        }
    }
}
