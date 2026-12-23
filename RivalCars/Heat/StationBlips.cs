using System.Collections.Generic;
using GTA;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>Gas stations and garages on the map during a run; faint while they can't be used again yet.</summary>
    sealed class StationBlips
    {
        const int GasStation = 361, Garage = 72, Faint = 90, Full = 255;
        readonly List<Blip> blips = new List<Blip>();
        readonly List<bool> ready = new List<bool>();

        public void Show(StationList stations)
        {
            for (int i = 0; i < stations.Count; i++)
            {
                Blip blip = GameApi.CreateBlip(stations.Middle(i));
                if (blip != null)
                {
                    Function.Call(Hash.SET_BLIP_SPRITE, blip.Handle, stations.IsGarage(i) ? Garage : GasStation);
                    Function.Call(Hash.SET_BLIP_AS_SHORT_RANGE, blip.Handle, true);
                    Function.Call(Hash.SET_BLIP_SCALE, blip.Handle, 0.8f);
                }
                blips.Add(blip);
                ready.Add(true);
            }
        }

        public void Update(StationList stations, int now, float cooldown)
        {
            for (int i = 0; i < blips.Count; i++)
            {
                bool can = stations.IsReady(i, now, cooldown);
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
