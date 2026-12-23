using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Places on the map during a run, such as gas stations; faint while they can't be used again yet.</summary>
    sealed class PlaceBlips
    {
        public const int GasStation = 361, Garage = 72, RaceSpot = 38;
        const int Faint = 90, Full = 255;
        readonly List<Blip> blips = new List<Blip>();
        readonly List<bool> ready = new List<bool>();

        public void Show(IEnumerable<(Vector3 Place, int Sprite)> places)
        {
            foreach ((Vector3 place, int sprite) in places)
            {
                Blip blip = GameApi.CreateBlip(place);
                if (blip != null)
                {
                    Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, sprite);
                    Function.Call(Hash.SET_BLIP_AS_SHORT_RANGE, blip.Handle, true);
                    Function.Call(Hash.SET_BLIP_SCALE, blip.Handle, 0.8f);
                }
                blips.Add(blip);
                ready.Add(true);
            }
        }

        /// <summary>isReady is by number, in the order they were shown.</summary>
        public void Update(Func<int, bool> isReady)
        {
            for (int i = 0; i < blips.Count; i++)
            {
                bool can = isReady(i);
                if (can != ready[i] && blips[i] != null)
                {
                    ready[i] = can;
                    Function.Call(Hash.SET_BLIP_ALPHA, blips[i].Handle, can ? Full : Faint);
                }
            }
        }

        public void Remove()
        {
            foreach (Blip blip in blips)
            {
                if (blip != null && blip.Exists())
                {
                    blip.Delete();
                }
            }
            blips.Clear();
            ready.Clear();
        }
    }
}
