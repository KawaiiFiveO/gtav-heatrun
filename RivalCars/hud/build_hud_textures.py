"""Draw the textures of HeatRun's HUD for heatrun.ytd.

usage: build_hud_textures.py <out_dir> [--cs <cs_file>]

Writes to out_dir every texture as an uncompressed DDS file with mipmaps, and preview.png. --cs writes the C# file with the
places of letters and words in font.dds. Fills are white, and take the color they're drawn in; outlines are dark in any color.

Needs Pillow, NumPy, and DIN Next W1G, Medium and Bold.
"""
import argparse
import math
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

SCALE = 4             # drawn this much larger, then reduced
DARK = (10, 14, 22)
FONTS = "C:/Windows/Fonts/"
MEDIUM, BOLD = FONTS + "DINNextW1G-Medium.otf", FONTS + "DINNextW1G-Bold.otf"
LEAN = 0.6            # of a bar's ends: shift to the right by its height

# Font: height of capitals, height of a row, and room around each piece for its outline, texels
CAPITALS, ROW, ROOM = 44, 72, 5
TRIM = 5              # of a row's top and bottom, not drawn: accents of the row below reach there
FONT_WIDTH = 2048
LETTERS = [chr(c) for c in (*range(33, 127), *range(0xC0, 0xD7), *range(0xD8, 0xDF))]
# Each is one sprite in the game; other words are made of PARTS and letters
WORDS = """HEAT STAKES WINNINGS BEST YOU km km/h CHASED BY POLICE ESCAPING SEARCHING BUSTED KEEP LEFT RIGHT STRAIGHT ON ROADBLOCK ROADBLOCK, GAP
IN THE MIDDLE TAKEDOWN CLEAN REINFORCEMENTS ARRIVING HELICOPTER REPAIRED REPAIRED, CASHED OUT OUT, RUN STARTED ENDED, NEW RACE LOST HOT PLACE
ESCAPED GAVE UP SEARCH RIVALS ARE THEIR WAY SPEED TRAP, CHALLENGER RIVAL WRECKED CAR DESTROYED NO CASHING WITH AFTER REPAIRS YOLO MODE
ENDLESS 1ST 2ND 3RD 4TH TURN SHARP AROUND NOW REROUTING GOAL NEAREST GAS, CASH OUT REPAIR WAYPOINT FWY AVE BLVD ST RD DR HWY LN PKWY WAY ROUTE
LOS SANTOS FREEWAY STAKE PAYOUT WRONG WAY, ENDS IN MODE INBOUND AHEAD PERRO LITTLE SEOUL DOWNTOWN EAST BAY MESA PALETO""".split()
# Those that save the most sprites in names of streets, cars, and rivals, and in numbers: the game draws a few hundred in a frame
PARTS = [f"{i:02}" for i in range(100)] + [p + str(i) for p in ".," for i in range(10)] + """AB AC AD AL AM AN AR AS AT BU CA CE CH CO DO DS EE EL EN ER ES ET FI FU GA GE GT
HI IA IC ID IG IR IS IT JI JO KE KO LA LE LI LL LO LT LY MA MI MO NE NI NN OR PA PL PO QU RA RE RO RT RY SE SH SI SK SO SU TA TE TH TO UL UM UN UR
US VA VE VI BAY BER CHO DEL DUT EAS ENT ESE EST ING ITY PER RAN RED SAN VIE ALTA CITY PARK WEST DAVIS GREAT LABOR NORTH OCEAN SOUTH UNION DESERT
EMPIRE FIELDS HAWICK LONDON MILTON MIRROR PUERTA SENORA SIGNAL UTOPIA ANDREAS CAPITAL ECLIPSE ELYSIAN OLYMPIC POPULAR PALOMINO
ROCKFORD VESPUCCI VINEWOOD GRAPESEED INNOCENCE""".split()


def points(*path, steps=20):
    """A closed outline from points and curves: (x, y) is a corner, (bend, end) a curve from the last point; y is up."""
    line = []
    for p in path:
        if isinstance(p[0], tuple):
            a, (b, c) = line[-1], p
            line += [tuple((1 - t) ** 2 * u + 2 * t * (1 - t) * v + t * t * w for u, v, w in zip(a, b, c)) for t in (i / steps for i in range(1, steps + 1))]
        else:
            line.append(p)
    return line


def mirrored(shape):
    return [(-x, y) for x, y in shape]


def turned(shape, degrees):
    """Turned to the right."""
    c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    return [(x * c + y * s, y * c - x * s) for x, y in shape]


def ellipse(x, y, rx, ry, start=0, end=360, steps=48):
    return [(x + rx * math.cos(math.radians(a)), y + ry * math.sin(math.radians(a))) for a in (start + (end - start) * i / steps for i in range(steps + 1))]


def box(left, bottom, right, top):
    return [(left, bottom), (left, top), (right, top), (right, bottom)]


def star(x, y, outer, inner, tips=5):
    return [(x + (inner if i % 2 else outer) * math.sin(math.pi * i / tips), y + (inner if i % 2 else outer) * math.cos(math.pi * i / tips)) for i in range(2 * tips)]


def mask(size, *shapes, cut=()):
    """Shapes, less those of cut; coordinates from -0.5 to 0.5."""
    n = size * SCALE
    m = Image.new("L", (n, n), 0)
    draw = ImageDraw.Draw(m)
    for fill, group in ((255, shapes), (0, cut)):
        for shape in group:
            draw.polygon([((x + .5) * n, (.5 - y) * n) for x, y in shape], fill=fill)
    return m


def grown(m, by):
    """The mask with its edge moved outward, or inward below 0, by a share of its height, evenly in all directions."""
    r = abs(by) * m.height
    a = np.asarray(m, dtype=np.float32) / 255
    a = a if by > 0 else 1 - a
    pad = int(r) + 2
    f = np.fft.rfft2(np.pad(a, pad, mode="edge"))
    h, w = a.shape[0] + 2 * pad, a.shape[1] + 2 * pad
    y, x = np.minimum(np.arange(h), h - np.arange(h))[:, None], np.minimum(np.arange(w), w - np.arange(w))[None, :]
    disk = (x * x + y * y <= r * r).astype(np.float32)
    hit = np.fft.irfft2(f * np.fft.rfft2(disk), s=(h, w)) > 0.5
    hit = hit[pad:pad + a.shape[0], pad:pad + a.shape[1]]
    return Image.fromarray(((hit if by > 0 else ~hit) * 255).astype(np.uint8))


def rounded(m, corner):
    return grown(grown(m, -corner), corner)


def texture(m, outline=.035, shadow=.05, strength=.45, shade=.84):
    """White fill, darker to the bottom, with a dark outline and a shadow."""
    w, h = m.width // SCALE, m.height // SCALE
    fill, edge = (np.asarray(i.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255 for i in (m, grown(m, outline)))
    blur = Image.fromarray((edge * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(shadow * h / 2))
    alpha = np.maximum(edge, np.asarray(blur, dtype=np.float32) / 255 * strength)
    light = np.linspace(1.0, shade, h, dtype=np.float32)[:, None]
    color = np.stack([fill * 255 * light + (1 - fill) * d for d in DARK], axis=-1)
    return np.dstack([color, alpha * 255]).round().clip(0, 255).astype(np.uint8)


def square(half):
    """A diamond, by half of its diagonal."""
    return [(0, half), (half, 0), (0, -half), (-half, 0)]


def sign():
    """Background of a road sign."""
    return texture(rounded(mask(256, square(.45)), .02), outline=.018, shadow=.07, strength=.5, shade=.9)


def sign_face(degrees):
    """Border and arrow of a road sign, with no outline."""
    border = ImageChops.subtract(rounded(mask(256, square(.415)), .016), rounded(mask(256, square(.375)), .012))
    arrow = [(0, .25), (.215, .02), (.075, .02), (.075, -.235), (-.075, -.235), (-.075, .02), (-.215, .02)]
    m = ImageChops.lighter(border, mask(256, turned(arrow, degrees)))
    alpha = np.asarray(m.resize((256, 256), Image.LANCZOS))
    return np.dstack([np.full((256, 256, 3), 255, dtype=np.uint8), alpha])


def stroke(path, width):
    """A line of even width with sharp corners."""
    sides = [], []
    for i, (x, y) in enumerate(path):
        before, after = path[max(0, i - 1)], path[min(len(path) - 1, i + 1)]
        ways = [(b[0] - a[0], b[1] - a[1]) for a, b in ((before, (x, y)), ((x, y), after)) if a != b]
        normals = [(-v / math.hypot(u, v), u / math.hypot(u, v)) for u, v in (ways[0], ways[-1])]
        middle = [sum(n) for n in zip(*normals)]
        far = width / 2 / max(.35, middle[0] * normals[0][0] + middle[1] * normals[0][1])
        for side, way in zip(sides, (far, -far)):
            side.append((x + middle[0] * way, y + middle[1] * way))
    return sides[0] + sides[1][::-1]


# Way of a turn to the right, direction of its head, deg, and the road of a fork that isn't taken
TURNS = {"straight": ([(0, -.42), (0, .14)], 0, None), "keep": ([(-.1, -.42), (-.1, -.08), (.13, .15)], 45, [(-.1, -.16), (-.1, .38)]),
         "side": ([(-.18, -.42), (-.18, .14), (.12, .14)], 90, None), "sharp": ([(-.2, -.42), (-.2, .36), (.08, .08)], 135, None),
         "around": ([(.2, -.42), (.2, .32), (-.18, .32), (-.18, -.02)], 180, None)}


def turn_arrow(name, left=False):
    """An arrow for the GPS, with the other road of a fork in grey."""
    way, degrees, other = TURNS[name]
    side = mirrored if left else list
    head = [(x + way[-1][0], y + way[-1][1]) for x, y in turned([(0, .28), (.25, -.04), (-.25, -.04)], degrees)]
    made = texture(mask(256, side(stroke(way, .14)), side(head)), outline=.03, shadow=.06, shade=.95)
    if other:
        under = texture(mask(256, side(stroke(other, .11))), outline=.03, shadow=.06)
        under[..., :3] //= 2
        made = np.asarray(Image.alpha_composite(Image.fromarray(under), Image.fromarray(made)))
    return made


def marker():
    """A police car on the round map: a triangle that points up."""
    return texture(mask(128, [(0, .4), (.3, -.4), (-.3, -.4)]), outline=.06, shadow=.03, shade=.95)


FLAME = points((.02, .46), ((.0, .28), (-.16, .12)), ((-.32, -.04), (-.28, -.22)), ((-.22, -.44), (.02, -.44)), ((.28, -.42), (.30, -.16)), ((.30, .0), (.19, .12)), ((.19, .02), (.12, -.02)), ((.18, .24), (.02, .46)))
FLAME_HOLE = points((.02, -.38), ((-.14, -.36), (-.13, -.22)), ((-.11, -.12), (.0, -.03)), ((.02, -.14), (.08, -.16)), ((.16, -.34), (.02, -.38)))
SHIELD = points((0, .45), ((.16, .36), (.35, .35)), ((.38, -.22), (0, -.45)), ((-.38, -.22), (-.35, .35)), ((-.16, .36), (0, .45)))


def shape_flame():
    return mask(128, FLAME, cut=[FLAME_HOLE])


def shape_police():
    inner = [(x * .83, y * .83 + .005) for x, y in SHIELD]
    return ImageChops.lighter(mask(128, SHIELD, cut=[inner]), mask(128, star(0, .03, .21, .088)))


def shape_helicopter():
    body = points((-.08, .17), ((.36, .19), (.38, -.06)), ((.36, -.17), (.14, -.17)), (-.02, -.17), ((-.16, -.14), (-.18, .0)), (-.40, .07), (-.45, .20), (-.49, .20), (-.46, -.03), ((-.24, -.06), (-.16, .06)), ((-.14, .15), (-.08, .17)))
    window = points((.15, .11), ((.29, .08), (.31, -.03)), (.15, -.03))
    parts = [body, box(-.34, .27, .42, .32), box(.02, .15, .07, .29), box(-.12, -.31, .34, -.265), box(-.02, -.29, .02, -.15), box(.2, -.29, .24, -.15), window]
    *parts, window = [[(x * .92 + .02, y * .92) for x, y in part] for part in parts]
    return mask(128, *parts, cut=[window])


def shape_wrench():
    """Open at the top, held at the bottom; turned."""
    head, handle = ellipse(0, .25, .2, .2), box(-.075, -.36, .075, .15)
    return mask(128, turned(head, 45), turned(handle, 45), turned(ellipse(0, -.36, .075, .075), 45), cut=[turned(box(-.075, .22, .075, .5), 45)])


def shape_pump():
    hose = [box(.2, .16, .26, .3), box(.3, -.3, .355, .16), box(.17, -.33, .355, -.275), box(.17, -.33, .225, -.05), box(.1, -.09, .225, -.04)]
    nozzle = [(.2, .3), (.26, .33), (.355, .2), (.355, .1), (.3, .1)]
    return mask(128, box(-.3, -.42, .12, .42), box(-.36, -.44, .18, -.36), nozzle, *hose[1:], cut=[box(-.22, .1, .04, .32)])


def shape_goal():
    """A checkered flag."""
    cells = [box(-.25 + c * .15, .4 - (r + 1) * .15, -.25 + (c + 1) * .15, .4 - r * .15) for r in range(4) for c in range(4) if (r + c) % 2]
    return mask(128, box(-.36, -.46, -.29, .44), box(-.29, -.2, .35, .44), cut=cells)


def shape_money():
    n = 128 * SCALE
    m = mask(128)
    ImageDraw.Draw(m).text((n / 2, n / 2), "$", font=ImageFont.truetype(BOLD, int(n * .92)), fill=255, anchor="mm")
    return m


def shape_points():
    """A burst."""
    tips = 9
    burst = [((.46 if i % 4 == 0 else .36 if i % 2 == 0 else .2) * math.sin(math.pi * i / tips), (.46 if i % 4 == 0 else .36 if i % 2 == 0 else .2) * math.cos(math.pi * i / tips)) for i in range(2 * tips)]
    return mask(128, burst)


def shape_info():
    return mask(128, [(-.09, .42), (.09, .42), (.055, -.14), (-.055, -.14)], ellipse(0, -.33, .095, .095))


def shape_bad():
    return mask(128, *(turned(box(-.085, -.44, .085, .44), a) for a in (45, -45)))


ICONS = {"flame": shape_flame, "police": shape_police, "helicopter": shape_helicopter, "wrench": shape_wrench, "pump": shape_pump,
         "goal": shape_goal, "money": shape_money, "points": shape_points, "info": shape_info, "bad": shape_bad}


def diamond():
    """White, with a dark border; its icon is drawn over it in black."""
    return texture(mask(128, [(0, .42), (.42, 0), (0, -.42), (-.42, 0)]), outline=.045, shadow=.08, shade=.95)


def band():
    """A strip that fades out at both ends, with a brighter middle."""
    w, h = 512, 32
    side = 1 - np.abs(np.linspace(-1, 1, w, dtype=np.float32))
    out = np.full((h, w, 4), 255, dtype=np.float32)
    out[..., 3] = (.55 * np.clip(side / .55, 0, 1) ** 1.3 + .45 * np.clip((side - .3) / .25, 0, 1))[None, :] * 255
    return out.round().astype(np.uint8)


def bar(fill):
    """
    A bar with diagonal ends; the track is dark, with a light border. For any length, its ends are drawn at their own
    proportions, and only the middle is stretched.
    """
    w, h, edge = 512, 32, 3
    big = Image.new("L", (w * SCALE, h * SCALE), 0)
    draw, lean, pad = ImageDraw.Draw(big), int(h * SCALE * LEAN), SCALE
    # A border of even width along the slanted ends
    near, far = .57, 1.77
    shape = lambda k: [(lean + pad + k * near, pad + k), (w * SCALE - pad - k * far, pad + k), (w * SCALE - lean - pad - k * near, h * SCALE - pad - k), (pad + k * far, h * SCALE - pad - k)]
    draw.polygon(shape(0), fill=255)
    whole = np.asarray(big.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255
    out = np.zeros((h, w, 4), dtype=np.float32)
    if fill:
        out[..., :3] = (255 * np.linspace(1, .78, h))[:, None, None]
        out[..., 3] = whole * 255
    else:
        inside = Image.new("L", big.size, 0)
        ImageDraw.Draw(inside).polygon(shape(edge * SCALE), fill=255)
        inner = np.asarray(inside.resize((w, h), Image.LANCZOS), dtype=np.float32) / 255
        out[..., :3] = ((1 - inner) * 255)[..., None]
        out[..., 3] = (whole - inner).clip(0, 1) * 150 + inner * 140
    return out.round().clip(0, 255).astype(np.uint8)


def font():
    """Letters and words in rows, and for each its left and top, width, and advance, texels; and the advance of a space."""
    size = CAPITALS
    while -ImageFont.truetype(MEDIUM, size * 8).getbbox("H", anchor="ls")[1] < CAPITALS * 8:
        size += 1
    big = ImageFont.truetype(MEDIUM, size * SCALE)
    base = (ROW + CAPITALS) // 2 * SCALE
    pieces = sorted(((p, big.getlength(p) / SCALE) for p in dict.fromkeys(LETTERS + WORDS + PARTS)), key=lambda p: -p[1])
    x, y, places = 0, 0, {}
    for p, advance in pieces:
        wide = math.ceil(advance + 2 * ROOM)
        if x + wide > FONT_WIDTH:
            x, y = 0, y + ROW
        places[p] = (x, y, wide, advance)
        x += wide
    reach = max(-big.getbbox(p, anchor="ls")[1] for p in places) / SCALE + 2 - (ROW + CAPITALS) // 2
    if reach > TRIM:
        sys.exit(f"accents reach {reach:.1f} texels into the row above")
    height = 2 ** math.ceil(math.log2(y + ROW))
    print(f"font: {y + ROW} of {height} texels high")
    m = Image.new("L", (FONT_WIDTH * SCALE, height * SCALE), 0)
    draw = ImageDraw.Draw(m)
    for p, (x, y, _, _) in places.items():
        draw.text(((x + ROOM) * SCALE, y * SCALE + base), p, font=big, fill=255, anchor="ls")
    small = m.resize((FONT_WIDTH, height), Image.LANCZOS)
    fill = np.asarray(small, dtype=np.float32) / 255
    edge = np.asarray(small.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.1)), dtype=np.float32) / 255
    color = np.stack([fill * 255 + (1 - fill) * d for d in DARK], axis=-1)
    pixels = np.dstack([color, np.maximum(fill, edge * .8) * 255]).round().clip(0, 255).astype(np.uint8)
    return pixels, places, big.getlength(" ") / SCALE


def write_cs(path, pixels, places, space):
    height, width = pixels.shape[:2]
    quoted = lambda p: p.replace("\\", "\\\\").replace('"', '\\"')
    rows = [f'            ["{quoted(p)}"] = new[] {{ {x / width:.6f}f, {(y + TRIM) / height:.6f}f, {(x + wide) / width:.6f}f, {(y + ROW - TRIM) / height:.6f}f, {advance / CAPITALS:.4f}f }},'
            for p, (x, y, wide, advance) in sorted(places.items())]
    text = f"""// Generated by RivalCars/hud/build_hud_textures.py; edit that script and run it again.

namespace RivalCars.Heat
{{
    /// <summary>Letters and whole words in the font texture of heatrun.ytd. Sizes are shares of the height of capitals.</summary>
    static class HudFont
    {{
        public const string Texture = "font";
        /// <summary>Height of a piece, room on each of its sides, and width of a space.</summary>
        public const float Row = {(ROW - 2 * TRIM) / CAPITALS:.4f}f, Room = {ROOM / CAPITALS:.4f}f, Space = {space / CAPITALS:.4f}f;

        /// <summary>By letter or word: u1, v1, u2, v2, and its advance.</summary>
        public static readonly System.Collections.Generic.Dictionary<string, float[]> Pieces =
            new System.Collections.Generic.Dictionary<string, float[]>
        {{
"""
    Path(path).write_text(text + "\n".join(rows) + "\n        };\n    }\n}\n", encoding="utf-8", newline="\n")


def write_dds(path, pixels):
    """Uncompressed, with every mipmap; sides are powers of 2."""
    levels, a = [], pixels
    while True:
        levels.append(a[..., [2, 1, 0, 3]].tobytes())
        h, w = a.shape[:2]
        if h == w == 1:
            break
        # Colors weighted by alpha, for clean edges.
        f = a.astype(np.float32)
        f[..., :3] *= f[..., 3:] / 255
        down, across = min(2, h), min(2, w)
        f = f.reshape(h // down, down, w // across, across, 4).mean(axis=(1, 3))
        f[..., :3] = np.where(f[..., 3:] > 0, f[..., :3] * 255 / np.maximum(f[..., 3:], 1e-3), 0)
        a = f.round().clip(0, 255).astype(np.uint8)
    height, width = pixels.shape[:2]
    head = struct.pack("<4s7I44x", b"DDS ", 124, 0x2100F, height, width, width * 4, 0, len(levels))
    head += struct.pack("<8I", 32, 0x41, 0, 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000) + struct.pack("<5I", 0x401008, 0, 0, 0, 0)
    Path(path).write_bytes(head + b"".join(levels))


def build():
    """Every texture by name."""
    made = {"sign": sign(), "sign_left": sign_face(-45), "sign_right": sign_face(45), "sign_up": sign_face(0), "diamond": diamond(), "band": band(), "bar": bar(True), "bar_track": bar(False)}
    made.update({"turn_straight": turn_arrow("straight"), "turn_around": turn_arrow("around")})
    for name, turn in (("turn_keep", "keep"), ("turn", "side"), ("turn_sharp", "sharp")):
        made.update({name + "_right": turn_arrow(turn), name + "_left": turn_arrow(turn, True)})
    made["marker"] = marker()
    made.update({"icon_" + name: texture(draw(), outline=.03, shade=.95) for name, draw in ICONS.items()})
    return made


def preview(made, path):
    sheet = Image.new("RGB", (2068, 1460), (70, 84, 100))
    x, y, high = 10, 10, 0
    for name, pixels in made.items():
        image = Image.fromarray(pixels)
        if x + image.width > sheet.width:
            x, y, high = 10, y + high + 14, 0
        sheet.paste(image, (x, y), image)
        x, high = x + image.width + 14, max(high, image.height)
    sheet.save(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("out_dir", type=Path)
    parser.add_argument("--cs", type=Path)
    args = parser.parse_args()
    args.out_dir.mkdir(parents=True, exist_ok=True)
    made = build()
    made["font"], places, space = font()
    for name, pixels in made.items():
        write_dds(args.out_dir / f"{name}.dds", pixels)
    preview(made, args.out_dir / "preview.png")
    if args.cs:
        write_cs(args.cs, made["font"], places, space)


if __name__ == "__main__":
    main()
