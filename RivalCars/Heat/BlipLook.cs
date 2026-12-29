using System.Collections.Generic;
using System.Linq;

namespace RivalCars.Heat
{
    /// <summary>How the game's blips look on the round map, by sprite. No game calls.</summary>
    static class BlipLook
    {
        public const string Dot = "dot";

        /// <summary>Areas, the player, north, the waypoint, arrows, and gas stations.</summary>
        static readonly HashSet<int> LeftOut = new HashSet<int> { 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 161, 185, 361, 406, 415, 425, 482 };

        static readonly HashSet<int> Police = new HashSet<int> { 3, 41, 42, 56, 58 }, Helicopters = new HashSet<int> { 15, 43 };

        /// <summary>Textures of heatrun.ytd, less icon_, with their sprites.</summary>
        static readonly Dictionary<int, string> Icons = BySprite(new Dictionary<string, int[]>
        {
            ["house"] = new[] { 40, 176, 350, 411, 417, 475 },
            ["garage"] = new[] { 50, 357, 369, 473, 524, 779, 856 },
            ["bag"] = new[] { 52, 59, 374, 375 },
            ["gun"] = new[] { 110, 119, 150, 156, 157, 158, 159, 160, 173, 174, 313, 556, 844 },
            ["scissors"] = new[] { 71 },
            ["shirt"] = new[] { 73, 366, 801 },
            ["mask"] = new[] { 102, 362 },
            ["needle"] = new[] { 75 },
            ["drop"] = new[] { 100 },
            ["wrench"] = new[] { 72, 402, 446, 544, 777 },
            ["car"] = new[] { 85, 198, 225, 227, 289, 290, 291, 326, 380, 426, 523, 663, 724, 756, 780, 781, 782, 794, 810, 831 },
            ["bike"] = new[] { 226, 348, 376, 512, 522, 661, 859 },
            ["truck"] = new[] { 67, 68, 317, 318, 477, 479, 513, 616, 631, 635, 636, 637 },
            ["plane"] = new[] { 16, 90, 251, 307, 314, 359, 372, 423, 569 },
            ["helicopter"] = new[] { 64, 353, 360, 370, 422, 481 },
            ["boat"] = new[] { 316, 356, 371, 404, 410, 427, 455, 471, 754, 755 },
            ["cross"] = new[] { 61, 153, 621 },
            ["skull"] = new[] { 84, 274, 303, 310, 418, 833 },
            ["package"] = new[] { 306, 351, 365, 408, 440, 457, 478, 501, 514, 568, 842 },
            ["parachute"] = new[] { 94, 377, 550, 829 },
            ["golf"] = new[] { 109, 358 },
            ["racket"] = new[] { 122 },
            ["target"] = new[] { 103, 390, 432 },
            ["glass"] = new[] { 93, 121, 614, 766 },
            ["film"] = new[] { 135, 184, 744, 790 },
            ["police"] = new[] { 60, 137, 526 },
            ["money"] = new[] { 108, 207, 272, 276, 277, 278, 431, 434, 500 },
            ["goal"] = new[] { 38, 127, 309, 315, 379, 435, 488, 490 },
            ["info"] = new[] { 162, 407 },
        });

        /// <summary>Characters who give missions, strangers, heists, and numbers.</summary>
        static readonly Dictionary<int, string> Letters = BySprite(new Dictionary<string, int[]>
        {
            ["M"] = new[] { 78, 124, 352 },
            ["T"] = new[] { 79, 208, 209 },
            ["F"] = new[] { 88, 210, 211 },
            ["L"] = new[] { 77, 86, 445 },
            ["S"] = new[] { 76, 120, 293 },
            ["D"] = new[] { 355 },
            ["E"] = new[] { 206 },
            ["H"] = new[] { 80, 96, 104, 105, 107, 118, 363, 428 },
            ["?"] = new[] { 66, 205, 381, 382, 383, 384, 385, 386, 387, 388, 389, 400 },
        }).Concat(Enumerable.Range(1, 10).ToDictionary(n => 16 + n, Number)).Concat(Enumerable.Range(11, 6).ToDictionary(n => 188 + n, Number)).ToDictionary(p => p.Key, p => p.Value);

        public static bool Shows(int sprite) => !LeftOut.Contains(sprite);

        /// <summary>By SET_BLIP_DISPLAY, as the game's minimap: 4 is a new blip's, 3 is on the pause map only, and 0, 1, and 7 are nowhere.</summary>
        public static bool OnMinimap(int display) => display == 2 || (display >= 4 && display != 7);

        public static bool IsPolice(int sprite) => Police.Contains(sprite) || Helicopters.Contains(sprite);

        /// <summary>Shows with MapIcons.Minimal: police, vehicles and peds, and places with a GPS route.</summary>
        public static bool IsMinimal(int sprite, bool onVehicleOrPed, bool hasRoute) => IsPolice(sprite) || onVehicleOrPed || hasRoute;

        /// <summary>A mark with the sprite's look: an icon, or a letter or number on a dot; a dot alone for others.</summary>
        public static MapMark MarkOf(int sprite)
        {
            if (Helicopters.Contains(sprite))
            {
                return new MapMark { Kind = MapMarkKind.Helicopter };
            }
            if (Police.Contains(sprite))
            {
                return new MapMark { Kind = MapMarkKind.Police };
            }
            return new MapMark { Kind = MapMarkKind.Blip, Letter = Letters.TryGetValue(sprite, out string letter) ? letter : null, Icon = Icons.TryGetValue(sprite, out string icon) ? icon : Dot };
        }

        static string Number(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

        static Dictionary<int, string> BySprite(Dictionary<string, int[]> looks) => looks.SelectMany(l => l.Value.Select(s => (Sprite: s, Look: l.Key))).ToDictionary(p => p.Sprite, p => p.Look);
    }
}
