"""Draw the textures of HeatRun's round map for heatmap.ytd, from the game's road nodes.

usage: build_map_textures.py <ynd folder> <out_dir> [--cs <cs_file>]

The .ynd files are from update.rpf/x64/levels/gta5/paths.rpf, exported with OpenIV. Writes to out_dir the map in tiles, as DXT5
DDS files with mipmaps, the round map's other parts, and preview.png. --cs writes the C# file with the places of the tiles.
Roads are white, by alpha: freeways, streets, and minor roads.

Needs Pillow and NumPy.
"""
import argparse
import math
import struct
import sys
import zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_hud_textures as hud  # noqa: E402

WEST, NORTH = -3700, 8100     # corner of the first tile, m
PIXELS, METERS = 2048, 4096   # of a tile's side
COLUMNS, ROWS = 2, 3
SMOOTH = 4                    # drawn this much larger, then reduced
SOUTH = -4000                 # nodes south of this are North Yankton's and Cayo Perico's
GPS, WATER, HIGHWAY = 2, 32, 64     # node flags, the first in another byte
SHORTCUT = 2                  # link flag: a lane change between roads side by side
# Alpha, least width, and width of a lane, m
MINOR, STREET, FREEWAY = (.2, 5, 0), (.45, 8, 3), (.82, 9, 3)
RING_BAND = .1                # dark band around the round map that hides the strips' corners, share of its radius
RING_SIZE = 1.25              # half of the ring's texture, the same


def read_links(folder):
    """Both ends of each stretch of road, m, and its kind and lanes; boats' ways aren't among them."""
    nodes, links = {}, {}
    files = sorted(Path(folder).glob("*.ynd"))
    if not files:
        sys.exit(f"no .ynd files in {folder}")
    for path in files:
        data = zlib.decompressobj(-15).decompress(path.read_bytes()[16:])
        _, vehicle = struct.unpack_from("<II", data, 0x18)
        node_at, link_at = (struct.unpack_from("<Q", data, o)[0] & 0xFFFFFFF for o in (0x10, 0x28))
        for i in range(vehicle):
            area, number, first, x, y, flags, _, _, more, count = struct.unpack_from("<16xHH6xHhhBBhBB", data, node_at + 40 * i)
            if y / 4 < SOUTH or more & WATER:
                continue
            nodes[area, number] = (x / 4, y / 4, FREEWAY if more & HIGHWAY else STREET if flags & GPS else MINOR)
            for j in range(first, first + (count >> 3)):
                to_area, to_number, lanes = struct.unpack_from("<HH2xBx", data, link_at + 8 * j)
                if not lanes & SHORTCUT:
                    ends = tuple(sorted(((area, number), (to_area, to_number))))
                    links[ends] = max(links.get(ends, 0), (lanes >> 5) + (lanes >> 2 & 7))
    return [(nodes[a][:2], nodes[b][:2], min(nodes[a][2], nodes[b][2]), lanes) for (a, b), lanes in links.items() if a in nodes and b in nodes]


def draw_tile(links, column, row):
    west, north, size, scale = WEST + column * METERS, NORTH - row * METERS, PIXELS * SMOOTH, PIXELS * SMOOTH / METERS
    image = Image.new("L", (size, size))
    d = ImageDraw.Draw(image)
    for kind in (MINOR, STREET, FREEWAY):
        alpha, least, lane = kind
        for a, b, _, lanes in (link for link in links if link[2] == kind):
            half = max(least, lanes * lane) * scale / 2
            (ax, ay), (bx, by) = (((x - west) * scale, (north - y) * scale) for x, y in (a, b))
            if max(ax, bx) < -half or min(ax, bx) > size + half or max(ay, by) < -half or min(ay, by) > size + half:
                continue
            fill = round(alpha * 255)
            d.line((ax, ay, bx, by), fill=fill, width=max(1, round(half * 2)))
            for x, y in ((ax, ay), (bx, by)):
                d.ellipse((x - half, y - half, x + half, y + half), fill=fill)
    return np.asarray(image.resize((PIXELS, PIXELS), Image.BOX))


def compress(alpha):
    """DXT5 blocks, white with this alpha."""
    h, w = alpha.shape
    blocks = alpha.reshape(h // 4, 4, w // 4, 4).swapaxes(1, 2).reshape(-1, 16).astype(np.int32)
    high, low = blocks.max(1), blocks.min(1)
    # With the first value the higher one, a block has 8 steps between both: 0 is the first, 1 the second, and 2 to 7 between.
    step = np.rint((high[:, None] - blocks) * 7 / np.maximum(1, high - low)[:, None]).astype(np.uint64)
    code = np.where(step == 0, 0, np.where(step == 7, 1, step + 1)).astype(np.uint64)
    code[high == low] = 0
    bits = (code << (np.arange(16, dtype=np.uint64) * np.uint64(3))).sum(1, dtype=np.uint64)
    out = np.zeros((len(blocks), 16), np.uint8)
    out[:, 0], out[:, 1] = high, low
    out[:, 2:8] = bits.view(np.uint8).reshape(-1, 8)[:, :6]
    out[:, 8:12] = 255
    return out.tobytes()


def write_tile(path, alpha):
    levels, size = [], PIXELS
    image = Image.fromarray(alpha)
    while size >= 4:
        levels.append(compress(np.asarray(image if size == PIXELS else image.resize((size, size), Image.BOX))))
        size //= 2
    head = struct.pack("<4s7I44x", b"DDS ", 124, 0xA1007, PIXELS, PIXELS, PIXELS * PIXELS, 0, len(levels))
    path.write_bytes(head + struct.pack("<2I4s5I", 32, 4, b"DXT5", 0, 0, 0, 0, 0) + struct.pack("<5I", 0x401008, 0, 0, 0, 0) + b"".join(levels))


def circle(size, radius, soft=1.0):
    """1 inside; radius and soft, the width of the edge, are in pixels."""
    y, x = np.mgrid[:size, :size] + .5 - size / 2
    return np.clip((radius - np.hypot(x, y)) / soft + .5, 0, 1)


def white(alpha):
    return np.dstack([np.full((*alpha.shape, 3), 255, np.uint8), np.rint(alpha * 255).astype(np.uint8)])


def ring():
    """A light line around the map, and a dark band outside it that fades out."""
    size = 512
    unit = size / 2 / RING_SIZE
    line = circle(size, unit * 1.012, 3) - circle(size, unit * .985, 3)
    glow = np.clip(circle(size, unit * 1.0, unit * .06) - circle(size, unit * .93, unit * .1), 0, 1) * .35
    y, x = np.mgrid[:size, :size] + .5 - size / 2
    far = np.hypot(x, y) / unit
    band = np.where(far < 1, 0, np.clip((RING_SIZE - .02 - far) / (RING_SIZE - .02 - 1 - RING_BAND), 0, 1) ** 1.5)
    light = np.maximum(line, glow)
    alpha = light + band * (1 - light)
    color = np.array([14, 17, 28]) + (np.array([168, 214, 240]) - np.array([14, 17, 28])) * (light / np.maximum(alpha, 1e-6))[..., None]
    return np.dstack([color, alpha * 255]).round().clip(0, 255).astype(np.uint8)


def arrow(notch, wide):
    """A pointer up, with a dark outline that stays dark in any color."""
    return hud.texture(hud.mask(256, [(0, .42), (wide, -.38), (0, notch), (-wide, -.38)]), outline=.09, shadow=.03, shade=1)


def line():
    """Soft at its long sides."""
    alpha = np.interp(np.abs(np.arange(32) - 15.5), [11, 15.5], [1, 0])
    return white(np.repeat(alpha[:, None], 32, 1))


def block():
    """A red and white barrier."""
    size = 256
    n = size * SMOOTH
    left, top, right, bottom = (round(v * n / 100) for v in (10, 32, 90, 68))
    image = Image.new("RGBA", (n, n))
    ImageDraw.Draw(image).rounded_rectangle((left - .06 * n, top - .06 * n, right + .06 * n, bottom + .06 * n), .07 * n, fill=(12, 12, 20, 255))
    # Stripes go past the board, and are cut off at its edges.
    y, x = np.mgrid[:bottom - top, :right - left]
    stripe = (right - left) / 5
    red = (x + y * .8) // stripe % 2 == 0
    board = np.where(red[..., None], (230, 30, 50, 255), (255, 255, 255, 255)).astype(np.uint8)
    image.paste(Image.fromarray(board), (left, top))
    return np.asarray(image.resize((size, size), Image.LANCZOS))


def write_cs(path):
    path.write_text(f"""namespace RivalCars.Heat
{{
    /// <summary>Places of the map's tiles in heatmap.ytd. Written by build_map_textures.py.</summary>
    static class MapTiles
    {{
        /// <summary>Northwest corner of the first tile, and side of a tile, m.</summary>
        public const float West = {WEST}f, North = {NORTH}f, Side = {METERS}f;
        public const int Columns = {COLUMNS}, Rows = {ROWS};
        /// <summary>Dark band around the round map in map_ring, and half of that texture, as shares of the map's radius.</summary>
        public const float RingBand = {RING_BAND}f, RingSize = {RING_SIZE}f;

        public static string NameOf(int column, int row) => "map_" + column + "_" + row;
    }}
}}
""", encoding="utf-8", newline="\n")


def tile(job):
    links, column, row, out = job
    alpha = draw_tile(links, column, row)
    write_tile(out / f"map_{column}_{row}.dds", alpha)
    return column, row, np.asarray(Image.fromarray(alpha).resize((512, 512), Image.BOX))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("nodes", type=Path)
    parser.add_argument("out_dir", type=Path)
    parser.add_argument("--cs", type=Path)
    args = parser.parse_args()
    args.out_dir.mkdir(parents=True, exist_ok=True)
    links = read_links(args.nodes)
    parts = {"map_disc": white(circle(256, 126, 2)), "map_dot": white(circle(64, 30, 2)), "map_ring": ring(), "map_line": line(),
             "map_player": arrow(-.2, .32), "map_rival": arrow(-.26, .38), "map_block": block()}
    for name, pixels in parts.items():
        hud.write_dds(args.out_dir / f"{name}.dds", pixels)
    sheet = Image.new("L", (512 * COLUMNS, 512 * ROWS))
    with ProcessPoolExecutor(COLUMNS * ROWS) as pool:
        for column, row, small in pool.map(tile, [(links, c, r, args.out_dir) for r in range(ROWS) for c in range(COLUMNS)]):
            sheet.paste(Image.fromarray(small), (column * 512, row * 512))
    sheet.save(args.out_dir / "preview.png")
    if args.cs:
        write_cs(args.cs)
    print(f"{len(links)} stretches of road, {COLUMNS * ROWS} tiles, {len(parts)} other textures in {args.out_dir}")


if __name__ == "__main__":
    main()
