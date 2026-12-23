"""Draw the arrows of HeatRun's HUD for heatrun.ytd.

usage: build_hud_textures.py <out_dir>

Writes to out_dir, for each design, arrow<n>_side, which points up and to the right, and arrow<n>_up, as uncompressed DDS
files with mipmaps, and preview.png: every design in the HUD's color, at the size on a 1080p screen and larger. The fill is
white, and takes the color it's drawn in; the outline is dark in any color.

Needs Pillow and NumPy.
"""
import math
import struct
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE = 256            # texels; mipmaps are for smaller sizes
SCALE = 4             # drawn this much larger, then reduced
OUTLINE, SHADOW = 0.035, 0.05     # shares of the size: width of the outline, and blur of the shadow
DARK = (10, 14, 22)
FLAG = (90, 170, 255)
DIAGONAL = math.radians(45)


def turned(points, angle):
    """Points with y up, turned to the right."""
    c, s = math.cos(angle), math.sin(angle)
    return [(x * c + y * s, y * c - x * s) for x, y in points]


def polygon(*shapes, corner=0.0):
    """A mask of shapes, with corners rounded by a radius; coordinates from -0.5 to 0.5, with y up."""
    n = SIZE * SCALE
    mask = Image.new("L", (n, n), 0)
    draw = ImageDraw.Draw(mask)
    for shape in shapes:
        draw.polygon([((x + .5) * n, (.5 - y) * n) for x, y in shape], fill=255)
    return grown(grown(mask, -corner), corner) if corner else mask


def stroke(points, width):
    """A mask of a line with round ends and corners."""
    n = SIZE * SCALE
    mask = Image.new("L", (n, n), 0)
    draw = ImageDraw.Draw(mask)
    line = [((x + .5) * n, (.5 - y) * n) for x, y in points]
    draw.line(line, fill=255, width=int(width * n))
    r = width * n / 2
    for x, y in line:
        draw.ellipse([x - r, y - r, x + r, y + r], fill=255)
    return mask


def both(*masks):
    return Image.fromarray(np.maximum.reduce([np.asarray(m) for m in masks]))


def grown(mask, by):
    """The mask with its edge moved outward, or inward below 0, evenly in all directions."""
    r = abs(by) * mask.width
    a = np.asarray(mask, dtype=np.float32) / 255
    a = a if by > 0 else 1 - a
    f = np.fft.rfft2(np.pad(a, int(r) + 2, mode="edge"))
    h, w = a.shape[0] + 2 * (int(r) + 2), a.shape[1] + 2 * (int(r) + 2)
    y, x = np.minimum(np.arange(h), h - np.arange(h))[:, None], np.minimum(np.arange(w), w - np.arange(w))[None, :]
    disk = (x * x + y * y <= r * r).astype(np.float32)
    hit = np.fft.irfft2(f * np.fft.rfft2(disk), s=(h, w)) > 0.5
    hit = hit[int(r) + 2:int(r) + 2 + a.shape[0], int(r) + 2:int(r) + 2 + a.shape[1]]
    return Image.fromarray(((hit if by > 0 else ~hit) * 255).astype(np.uint8))


def curve(start, bend, end, steps=24):
    """Points from start to end, bending at bend."""
    return [tuple((1 - t) ** 2 * a + 2 * t * (1 - t) * b + t * t * c for a, b, c in zip(start, bend, end)) for t in (i / steps for i in range(steps + 1))]


def solid(angle):
    return polygon(turned([(0, .42), (.36, .06), (.12, .06), (.12, -.42), (-.12, -.42), (-.12, .06), (-.36, .06)], angle), corner=.022)


def line(angle):
    return both(stroke(turned([(0, -.36), (0, .34)], angle), .11), stroke(turned([(-.25, .1), (0, .35), (.25, .1)], angle), .11))


def road(angle):
    """As on a road sign: straight ahead, then to the side."""
    if angle == 0:
        return polygon([(0, .43), (.27, .13), (.095, .13), (.095, -.42), (-.095, -.42), (-.095, .13), (-.27, .13)], corner=.018)
    path = curve((-.16, -.34), (-.16, .02), (.08, .16))
    x, y = path[-1]
    head = [(x + a, y + b) for a, b in turned([(0, .27), (.25, -.03), (-.25, -.03)], math.radians(52))]
    return both(stroke(path, .19), polygon(head, corner=.018))


def chevrons(angle):
    step = lambda y: turned([(0, y + .17), (.28, y - .11), (.28, y - .28), (0, y), (-.28, y - .28), (-.28, y - .11)], angle)
    return polygon(step(.2), step(-.08), corner=.012)


def pointer(angle):
    return polygon(turned([(0, .43), (.33, -.38), (0, -.2), (-.33, -.38)], angle), corner=.03)


DESIGNS = (("Solid", solid), ("Line", line), ("Road sign", road), ("Chevrons", chevrons), ("Pointer", pointer))


def texture(mask):
    """White fill with a soft edge of light, a dark outline, and a shadow."""
    n = SIZE
    fill, edge = (np.asarray(m.resize((n, n), Image.LANCZOS), dtype=np.float32) / 255 for m in (mask, grown(mask, OUTLINE)))
    blur = Image.fromarray((edge * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(SHADOW * n / 2))
    shadow = np.asarray(blur, dtype=np.float32) / 255 * .45
    # A little darker to the bottom.
    shade = np.linspace(1.0, .84, n, dtype=np.float32)[:, None]
    alpha = np.maximum(edge, shadow)
    color = np.stack([fill * 255 * shade + (1 - fill) * d for d in DARK], axis=-1)
    return np.dstack([color, alpha * 255]).round().clip(0, 255).astype(np.uint8)


def write_dds(path, pixels):
    """Uncompressed, with every mipmap."""
    levels, image = [], Image.fromarray(pixels)
    while True:
        a = np.asarray(image)
        levels.append(a[..., [2, 1, 0, 3]].tobytes())
        if image.width == 1:
            break
        # Colors weighted by alpha, for clean edges.
        f = a.astype(np.float32)
        f[..., :3] *= f[..., 3:] / 255
        f = f.reshape(image.height // 2, 2, image.width // 2, 2, 4).mean(axis=(1, 3))
        f[..., :3] = np.where(f[..., 3:] > 0, f[..., :3] * 255 / np.maximum(f[..., 3:], 1e-3), 0)
        image = Image.fromarray(f.round().clip(0, 255).astype(np.uint8))
    height, width = pixels.shape[:2]
    head = struct.pack("<4s7I44x", b"DDS ", 124, 0x2100F, height, width, width * 4, 0, len(levels))
    head += struct.pack("<8I", 32, 0x41, 0, 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000) + struct.pack("<5I", 0x401008, 0, 0, 0, 0)
    Path(path).write_bytes(head + b"".join(levels))


def tinted(pixels, size, mirror=False):
    image = Image.fromarray(pixels).resize((size, size), Image.LANCZOS)
    a = np.asarray(image).astype(np.float32)
    a[..., :3] *= np.array(FLAG, dtype=np.float32) / 255
    image = Image.fromarray(a.astype(np.uint8))
    return image.transpose(Image.FLIP_LEFT_RIGHT) if mirror else image


def preview(made, path):
    """A row per design: left, up, and right, larger, and at the size on a 1080p screen."""
    row, top = 190, 15
    sheet = Image.new("RGB", (1060, row * len(made)), (0, 0, 0))
    draw = ImageDraw.Draw(sheet)
    for y in range(sheet.height):
        t = (y % row) / row
        draw.line([(0, y), (sheet.width, y)], fill=(int(140 - 70 * t), int(158 - 80 * t), int(180 - 95 * t)))
    font = ImageFont.load_default(24)
    for i, (name, side, up) in enumerate(made):
        y = top + i * row
        draw.text((20, y + 70), f"{i + 1}  {name}", font=font, fill=(255, 255, 255), stroke_width=1, stroke_fill=(0, 0, 0))
        for k, (pixels, mirror) in enumerate(((side, True), (up, False), (side, False))):
            big, small = tinted(pixels, 160, mirror), tinted(pixels, 81, mirror)
            sheet.paste(big, (200 + k * 175, y), big)
            sheet.paste(small, (760 + k * 95, y + 42), small)
    sheet.save(path)


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    made = []
    for i, (name, draw) in enumerate(DESIGNS, 1):
        side, up = texture(draw(DIAGONAL)), texture(draw(0))
        write_dds(out / f"arrow{i}_side.dds", side)
        write_dds(out / f"arrow{i}_up.dds", up)
        made.append((name, side, up))
    preview(made, out / "preview.png")


if __name__ == "__main__":
    main()
