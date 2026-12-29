using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using RadarDetector;

namespace RivalCars.Heat
{
    /// <summary>A blip of the game or another mod, for the round map.</summary>
    struct GameBlip
    {
        public int Handle;
        /// <summary>The vehicle or ped it's on; 0 for none.</summary>
        public int Entity;
        public MapMark Mark;
        public bool Flashes;
    }

    /// <summary>The blips that the game's minimap would show, as marks for the round map.</summary>
    sealed class GameBlips
    {
        const int ReadMs = 250;
        /// <summary>Each takes 1 to 4 of the textures that the game draws in a frame.</summary>
        const int Most = 30;

        readonly Dictionary<int, Color> colors = new Dictionary<int, Color>();
        readonly SortedDictionary<string, int> leftOut = new SortedDictionary<string, int>();
        List<GameBlip> shown = new List<GameBlip>();
        int nextRead, found;

        /// <summary>Police aren't on the minimap, by Radar Detector.</summary>
        static bool PoliceHidden => AppDomain.CurrentDomain.GetData(SharedData.PoliceHidden) is bool hidden && hidden;

        /// <summary>
        /// Call each frame. reach is how far the map shows, m; blips on vehicles of others are left out; and flash turns those that
        /// flash on and off. minimal is for MapIcons.Minimal.
        /// </summary>
        public IEnumerable<MapMark> Marks(int now, Vector3 player, float reach, ICollection<int> others, bool flash, bool minimal)
        {
            if (now >= nextRead)
            {
                nextRead = now + ReadMs;
                found = 0;
                leftOut.Clear();
                shown = Nearest(Read(others, minimal), player, reach, Most);
            }
            foreach (GameBlip blip in shown)
            {
                if ((blip.Flashes && !flash) || !Function.Call<bool>(Hash.DOES_BLIP_EXIST, blip.Handle))
                {
                    continue;
                }
                MapMark mark = blip.Mark;
                mark.Place = PlaceOf(blip.Handle);
                mark.Heading = blip.Entity != 0 ? Function.Call<float>(Hash.GET_ENTITY_HEADING, blip.Entity) : 0f;
                yield return mark;
            }
        }

        /// <summary>For logs: the last read, with blips left out by reason.</summary>
        public string Describe() => FormattableString.Invariant($"blips: {found} found, {shown.Count} near enough; left out: {(leftOut.Count == 0 ? "none" : string.Join(", ", leftOut.Select(p => p.Key + " " + p.Value)))}");

        public void Reset()
        {
            shown = new List<GameBlip>();
            nextRead = 0;
        }

        /// <summary>Those on the map, and those that stay at its edge; nearest first, up to most.</summary>
        public static List<GameBlip> Nearest(IEnumerable<GameBlip> blips, Vector3 player, float reach, int most) =>
            blips.Select(b => (Blip: b, Far: Vector3.Distance2D(b.Mark.Place, player))).Where(b => b.Blip.Mark.OnEdge || b.Far <= reach).OrderBy(b => b.Far).Take(most).Select(b => b.Blip).ToList();

        IEnumerable<GameBlip> Read(ICollection<int> others, bool minimal)
        {
            // GET_BLIP_INFO_ID_TYPE: 1 to 3 for a vehicle, ped, or object, and 7 for a radius.
            const int Object = 3, LastEntity = 3, Radius = 7;
            bool policeHidden = PoliceHidden;
            foreach (Blip blip in World.GetAllBlips())
            {
                found++;
                int handle = blip.Handle, sprite = Function.Call<int>(Hash.GET_BLIP_SPRITE, handle), type = Function.Call<int>(Hash.GET_BLIP_INFO_ID_TYPE, handle);
                if (type == Radius || !BlipLook.Shows(sprite) || (policeHidden && BlipLook.IsPolice(sprite)))
                {
                    LeaveOut("kind");
                    continue;
                }
                int display = Function.Call<int>(Hash.GET_BLIP_INFO_ID_DISPLAY, handle);
                if (!BlipLook.OnMinimap(display))
                {
                    LeaveOut("display " + display);
                    continue;
                }
                if (Function.Call<int>(Hash.GET_BLIP_ALPHA, handle) == 0)
                {
                    LeaveOut("clear");
                    continue;
                }
                int entity = type <= LastEntity ? Function.Call<int>(Hash.GET_BLIP_INFO_ID_ENTITY_INDEX, handle) : 0;
                if (entity != 0 && (others.Contains(entity) || !GameApi.Exists(entity)))
                {
                    LeaveOut("entity");
                    continue;
                }
                if (minimal && !BlipLook.IsMinimal(sprite, entity != 0 && type != Object, Function.Call<bool>(Hash.DOES_BLIP_HAVE_GPS_ROUTE, handle)))
                {
                    LeaveOut("minimal");
                    continue;
                }
                MapMark mark = BlipLook.MarkOf(sprite);
                mark.Place = PlaceOf(handle);
                mark.OnEdge = !Function.Call<bool>(Hash.IS_BLIP_SHORT_RANGE, handle);
                mark.Color = ColorOf(Function.Call<int>(Hash.GET_BLIP_HUD_COLOUR, handle));
                yield return new GameBlip { Handle = handle, Entity = entity, Mark = mark, Flashes = Function.Call<bool>(Hash.IS_BLIP_FLASHING, handle) };
            }
        }

        void LeaveOut(string why) => leftOut[why] = (leftOut.TryGetValue(why, out int count) ? count : 0) + 1;

        static Vector3 PlaceOf(int blip) => Function.Call<Vector3>(Hash.GET_BLIP_INFO_ID_COORD, blip);

        Color ColorOf(int hudColor)
        {
            if (!colors.TryGetValue(hudColor, out Color color))
            {
                OutputArgument r = new OutputArgument(), g = new OutputArgument(), b = new OutputArgument(), a = new OutputArgument();
                Function.Call(Hash.GET_HUD_COLOUR, hudColor, r, g, b, a);
                colors[hudColor] = color = Color.FromArgb(r.GetResult<int>() & 255, g.GetResult<int>() & 255, b.GetResult<int>() & 255);
            }
            return color;
        }
    }
}
