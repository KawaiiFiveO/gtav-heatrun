using System;

namespace RivalCars.Heat
{
    /// <summary>Runs every step, also after one fails. No game calls.</summary>
    static class Cleanup
    {
        /// <summary>failed gets each error.</summary>
        public static void Run(Action<Exception> failed, params Action[] steps)
        {
            foreach (Action step in steps)
            {
                try
                {
                    step();
                }
                catch (Exception e)
                {
                    failed(e);
                }
            }
        }
    }
}
