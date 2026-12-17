"""Draws the display's textures for radardetector.ytd, and the C# constants that place them.

usage: build_display_textures.py <out_dir> [--cs <cs_file>] [--screen <screenshot>] [--fonts]

Writes to out_dir body.dds, the display with lights off and the speed readout below it; lit.dds, each light on; star.dds,
wanted stars, half lit and unlit; and preview.png and preview_star.png. --screen adds preview_screen.png on a 16:9 screenshot, --cs writes the C# constants, and --fonts adds
preview_fonts.png, one state in each pair of FONT_PAIRS.

Layout is in texels of body. Needs Pillow, NumPy, DIN Next W1G Medium Italic, and Gill Sans Bold Italic.
"""
import argparse
import math
import os
import struct

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

FONTS = os.path.join(os.environ.get("WINDIR", "C:/Windows"), "Fonts")
# Fonts: file in the Windows font folder, and slant in x per y for fonts with no italic.
LABEL_FONT = ("DINNextW1G-MediumItalic.otf", 0.0)
PLATE_FONT = ("GILBI___.TTF", 0.0)
OBLIQUE = 0.2
# Model name and labels, for preview_fonts.png.
FONT_PAIRS = [
    ("Georgia, Arial", ("georgiaz.ttf", 0.0), ("arialbi.ttf", 0.0)),
    ("Arial", ("arialbi.ttf", 0.0), ("arialbi.ttf", 0.0)),
    ("DIN Next", ("DINNextW1G-BoldItalic.otf", 0.0), ("DINNextW1G-MediumItalic.otf", 0.0)),
    ("Eurostile", ("eurostile.TTF", OBLIQUE), ("eurostile.TTF", OBLIQUE)),
    ("Microgramma, Eurostile", ("microgramma-d-bold-extended.otf", OBLIQUE), ("eurostile.TTF", OBLIQUE)),
    ("Futura, Century Gothic", ("Futura Extra Bold.otf", OBLIQUE), ("GOTHICBI.TTF", 0.0)),
    ("Franklin Gothic", ("FRADMIT.TTF", 0.0), ("FRADMIT.TTF", 0.0)),
    ("Segoe UI", ("segoeuiz.ttf", 0.0), ("segoeuiz.ttf", 0.0)),
    ("Myriad Pro Condensed", ("MyriadPro-BoldCondIt.otf", 0.0), ("MyriadPro-BoldIt.otf", 0.0)),
    ("Gill Sans", ("GILBI___.TTF", 0.0), ("GILBI___.TTF", 0.0)),
]

BODY_W, BODY_H = 1024, 512
DISPLAY_H = 410  # display's height in body; the readout is below it
DISPLAY_W = 200.0  # pixels at scale 1
SS = 4  # supersampling for edges
ATLAS_W = 1024
GLOW_SIGMA, GLOW_ALPHA = 12.0, 0.55
ATLAS_PAD = 40  # texels around each light, room for its glow
# Lit center's blend toward white: round lights, and the arrows and digits.
LED_HOT, SHAPE_HOT = 0.35, 0.08
# Lens over round lights, alpha when off and on: rim shadow, highlight, and low reflection.
LENS_RIM, LENS_SPOT, LENS_GLINT = (0.5, 0.3), (0.6, 0.8), (0.18, 0.25)
LEDS = ("band_", "strength_", "power")

NAME = "FuzzBuster II"

# Wanted stars, measured from the game's on a 2560x1440 screenshot: a square cell each in star.dds, the star's middle in the
# cell's. In pixels of a 720-high screen: the cell, the white star's outer radius, and the black outline around it.
STAR_TEXELS, STAR_CELL, STAR_R, STAR_OUTLINE = 64, 24.0, 8.8, 1.5
STAR_INNER = 0.382  # inner radius as a share of the outer
STAR_LIT, STAR_UNLIT = (240, 240, 240, 255), (0, 0, 0, 102)

# Colors, lit; unlit lights are UNLIT times their lit color.
RED = (255, 38, 28)
GREEN = (40, 230, 80)
YELLOW = (255, 205, 30)
BLUE = (60, 150, 255)
POWER_GREEN = (60, 255, 110)
SPEED_GREEN = (70, 255, 130)
UNLIT = 0.16
LABEL = (236, 236, 236)
SMALL_LABEL = (190, 190, 194)

# Case: face color, edge falloff, and bevel colors, top and bottom.
FACE = (20, 20, 22)
VIGNETTE = 0.3
BEVEL_TOP, BEVEL_BOTTOM, BEVEL_W = (92, 92, 98), (6, 6, 7), 3
WINDOW_FACE, WINDOW_RIM = (6, 6, 7), (40, 40, 44)
SHEEN_ALPHA = 0.035

# Display: body, the window over the lights, and the knob at the left.
BODY = (6, 6, BODY_W - 6, DISPLAY_H - 6)
BODY_RADIUS = 36
WINDOW = (250, 22, 1000, DISPLAY_H - 22)
WINDOW_RADIUS = 16
KNOB = (128, 212, 70)  # center x, y, radius
POWER_LED = (128 + 44, 212 - 44, 8)
MUTE_LABEL_Y = 124
SMALL_CAP = 16  # Mute/Mode, Count/Mode, and Strength labels

# Count digit: box, segment thickness, gap between segments; slant in x per y for every digit.
DIGIT = (318, 116, 80, 140)
SEG_T, SEG_GAP, SLANT = 12, 3, 0.1
PLATE = (300, 38, 760, 88)
PLATE_CAP = 27
BANDS = [("laser", "Laser", BLUE, 126), ("ka", "Ka", RED, 186), ("k", "K", YELLOW, 246)]
BAND_LABEL_RIGHT, BAND_LED_X, BAND_LED_R, BAND_CAP = 640, 682, 18, 26
WAVE_X = (714, 760)
WAVES = {"ka": (5, 7), "k": (2.5, 9)}  # cycles and amplitude
COUNT_LABEL_Y = 300
STRENGTH_Y, STRENGTH_X0, STRENGTH_STEP, STRENGTH_R = 326, 318, 58, 16
STRENGTH_LABEL_Y = 368
STRENGTH_COLORS = [GREEN, GREEN, YELLOW, YELLOW, YELLOW, RED, RED, RED]
# Count/Mode and Strength labels, from the strength lights' left edge.
LABEL_X = STRENGTH_X0 - STRENGTH_R - 6
ARROW_CX, ARROW_HALF = 888, 90
ARROW_FRONT, ARROW_SIDE, ARROW_REAR = (36, 138), 194, (250, 352)  # front and rear: top and bottom y; side: center y

# Speed readout below the display: case, window, and each digit's box.
READOUT = (6, DISPLAY_H + 8, 256, BODY_H - 6)
READOUT_RADIUS = 14
READOUT_WINDOW = (16, DISPLAY_H + 18, 246, BODY_H - 16)
READOUT_WINDOW_RADIUS = 8
SPEED_DIGITS = [(62 + i * 52, DISPLAY_H + 28, 30, 56) for i in range(3)]
SPEED_T, SPEED_GAP = 6, 2

# Segments a to g; the count digit adds diagonals h, up right, and i, down right.
SEGMENTS = "abcdefghi"
SPEED_SEGMENTS = "abcdefg"
GLYPHS = {
    "0": "abcdef", "1": "bc", "2": "abdeg", "3": "abcdg", "4": "bcfg", "5": "acdfg", "6": "acdefg", "7": "abc",
    "8": "abcdefg", "9": "abcdfg", "A": "abcefg", "R": "abefgi",
}


def font(path, cap):
    """Font at the size that makes its cap height cap texels."""
    path = os.path.join(FONTS, path)
    probe = ImageFont.truetype(path, 100)
    l, t, r, b = probe.getbbox("H")
    return ImageFont.truetype(path, max(1, round(100 * cap / (b - t))))


def mask(draw_fn):
    """Antialiased coverage of the shapes draw_fn draws, given a draw and the scale, at body size."""
    big = Image.new("L", (BODY_W * SS, BODY_H * SS), 0)
    draw_fn(ImageDraw.Draw(big), SS)
    return big.resize((BODY_W, BODY_H), Image.BOX)


def poly(points):
    return lambda d, s: d.polygon([(x * s, y * s) for x, y in points], fill=255)


def circle(cx, cy, r):
    return lambda d, s: d.ellipse([(cx - r) * s, (cy - r) * s, (cx + r) * s, (cy + r) * s], fill=255)


def rounded(box, radius, inset=0):
    x0, y0, x1, y1 = box
    return mask(lambda d, s: d.rounded_rectangle([(x0 + inset) * s, (y0 + inset) * s, (x1 - inset) * s, (y1 - inset) * s],
                                                 max(1, radius - inset) * s, fill=255))


def text_mask(text, spec, cap, x, y, anchor, max_width=None):
    """Text in font spec at cap height cap, at x, y by a Pillow anchor; shrunk to fit max_width."""
    path, oblique = spec
    f = font(path, cap * SS)
    if max_width:
        l, t, r, b = f.getbbox(text)
        if r - l > max_width * SS:
            f = font(path, cap * SS * max_width * SS / (r - l))

    def draw(d, s):
        d.text((x * s, y * s), text, font=f, fill=255, anchor=anchor)
        if oblique:
            # Slant about the baseline.
            img = d._image
            sheared = img.transform(img.size, Image.AFFINE, (1, oblique, -oblique * y * s, 0, 1, 0), Image.BICUBIC)
            img.paste(sheared)
    return mask(draw)


def paint(canvas, m, color, alpha=1.0):
    """Composites color through mask m onto canvas, an RGBA image."""
    layer = Image.new("RGBA", canvas.size, color + (0,))
    layer.putalpha(m.point(lambda v: round(v * alpha)))
    canvas.alpha_composite(layer)


def paint_array(canvas, m, rgb, alpha=1.0):
    """Composites an H × W × 3 float color array, 0 to 255, through mask m."""
    a = np.asarray(m, dtype=np.float32)[..., None] * alpha
    layer = np.concatenate([np.clip(rgb, 0, 255), a], axis=2).astype(np.uint8)
    canvas.alpha_composite(Image.fromarray(layer))


def minus(a, b):
    """Coverage of mask a outside mask b."""
    return Image.fromarray(np.clip(np.asarray(a, np.int16) - np.asarray(b, np.int16), 0, 255).astype(np.uint8))


GRID_Y, GRID_X = np.mgrid[0:BODY_H, 0:BODY_W].astype(np.float32)


def solid(color):
    rgb = np.empty((BODY_H, BODY_W, 3), np.float32)
    rgb[...] = color
    return rgb


def vertical(top_color, bottom_color, y0, y1):
    t = np.clip((GRID_Y - y0) / (y1 - y0), 0, 1)[..., None]
    return np.array(top_color, np.float32) * (1 - t) + np.array(bottom_color, np.float32) * t


def slant(points, base):
    return [(x + SLANT * (base - y), y) for x, y in points]


def segment_points(name, box, t, g):
    x0, y0, w, h = box
    left, right = x0 + t / 2, x0 + w - t / 2
    top, mid, bottom = y0 + t / 2, y0 + h / 2, y0 + h - t / 2

    def hseg(a, b, y):
        return [(a, y), (a + t / 2, y - t / 2), (b - t / 2, y - t / 2), (b, y), (b - t / 2, y + t / 2), (a + t / 2, y + t / 2)]

    def vseg(x, a, b):
        return [(x, a), (x + t / 2, a + t / 2), (x + t / 2, b - t / 2), (x, b), (x - t / 2, b - t / 2), (x - t / 2, a + t / 2)]

    def dseg(p0, p1, width):
        """Bar from p0 to p1 with pointed tips."""
        dx, dy = p1[0] - p0[0], p1[1] - p0[1]
        n = np.hypot(dx, dy)
        ux, uy = dx / n * width / 2, dy / n * width / 2
        nx, ny = -uy, ux
        return [p0, (p0[0] + ux + nx, p0[1] + uy + ny), (p1[0] - ux + nx, p1[1] - uy + ny), p1,
                (p1[0] - ux - nx, p1[1] - uy - ny), (p0[0] + ux - nx, p0[1] + uy - ny)]

    center, inset, dw = (left + right) / 2 - 1, t / 2 + g, t
    shapes = {
        "a": lambda: hseg(left + g, right - g, top),
        "b": lambda: vseg(right, top + g, mid - g),
        "c": lambda: vseg(right, mid + g, bottom - g),
        "d": lambda: hseg(left + g, right - g, bottom),
        "e": lambda: vseg(left, mid + g, bottom - g),
        "f": lambda: vseg(left, top + g, mid - g),
        "g": lambda: hseg(left + g, right - g, mid),
        "h": lambda: dseg((center, mid - inset), (right - inset, top + inset), dw),
        "i": lambda: dseg((center, mid + inset), (right - inset, bottom - inset), dw),
    }
    return slant(shapes[name](), y0 + h)


def decimal_point(box, t):
    x0, y0, w, h = box
    x, y = slant([(x0 + w + t * 0.8, y0 + h - t / 2)], y0 + h)[0]
    return circle(x, y, t * 0.62)


def arrow_points(name):
    cx, hw = ARROW_CX, ARROW_HALF
    if name == "front":
        top, bottom = ARROW_FRONT
        return [(cx, top), (cx + hw, bottom), (cx - hw, bottom)]
    if name == "rear":
        top, bottom = ARROW_REAR
        return [(cx - hw, top), (cx + hw, top), (cx, bottom)]
    y, head, bar = ARROW_SIDE, 30, 13
    return [(cx - hw, y), (cx - hw / 2, y - head), (cx - hw / 2, y - bar), (cx + hw / 2, y - bar), (cx + hw / 2, y - head),
            (cx + hw, y), (cx + hw / 2, y + head), (cx + hw / 2, y + bar), (cx - hw / 2, y + bar), (cx - hw / 2, y + head)]


def lights():
    """Each light: name, mask, lit color, and shading function or None."""
    out = []
    for seg in SEGMENTS:
        out.append((f"seg_{seg}", mask(poly(segment_points(seg, DIGIT, SEG_T, SEG_GAP))), RED, None))
    out.append(("seg_dp", mask(decimal_point(DIGIT, SEG_T)), RED, None))
    for name in ("front", "side", "rear"):
        out.append((f"arrow_{name}", mask(poly(arrow_points(name))), RED, facets(name)))
    for key, _, color, y in BANDS:
        out.append((f"band_{key}", mask(circle(BAND_LED_X, y, BAND_LED_R)), color, dome(BAND_LED_X, y, BAND_LED_R)))
    for i, color in enumerate(STRENGTH_COLORS):
        x = STRENGTH_X0 + i * STRENGTH_STEP
        out.append((f"strength_{i + 1}", mask(circle(x, STRENGTH_Y, STRENGTH_R)), color, dome(x, STRENGTH_Y, STRENGTH_R)))
    out.append(("power", mask(circle(*POWER_LED)), POWER_GREEN, dome(*POWER_LED)))
    for d, box in enumerate(SPEED_DIGITS):
        for seg in SPEED_SEGMENTS:
            out.append((f"speed{d + 1}_{seg}", mask(poly(segment_points(seg, box, SPEED_T, SPEED_GAP))), SPEED_GREEN, None))
    return out


def facets(name):
    """Bevel: two facets split along the arrow's axis, one darker."""
    def shade(x, y):
        if name == "side":
            return np.where(y < ARROW_SIDE, 1.0, 0.8)
        return np.where(x < ARROW_CX, 1.0, 0.8)
    return shade


def dome(cx, cy, r):
    """Round lens: brighter toward a highlight up and left of center."""
    def shade(x, y):
        d = np.hypot(x - (cx - r * 0.3), y - (cy - r * 0.3)) / (r * 1.4)
        return 1.15 - 0.45 * np.clip(d, 0, 1)
    return shade


def lens_of(name):
    """Center and radius of a round light, or None for other lights."""
    for key, _, _, y in BANDS:
        if name == f"band_{key}":
            return BAND_LED_X, y, BAND_LED_R
    if name.startswith("strength_"):
        return STRENGTH_X0 + (int(name.split("_")[1]) - 1) * STRENGTH_STEP, STRENGTH_Y, STRENGTH_R
    return POWER_LED if name == "power" else None


def within(a, b):
    """Coverage of mask a inside mask b."""
    return Image.fromarray(np.minimum(np.asarray(a), np.asarray(b)))


def lens(canvas, cx, cy, r, lit):
    """Glass lens: dark rim, highlight up left, and faint reflection low right."""
    disc = mask(circle(cx, cy, r))
    rim = minus(disc, mask(circle(cx, cy, r * 0.84))).filter(ImageFilter.GaussianBlur(r * 0.05))
    paint(canvas, within(rim, disc), (0, 0, 0), LENS_RIM[lit])
    spot = mask(lambda d, s: d.ellipse([(cx - 0.62 * r) * s, (cy - 0.70 * r) * s, (cx + 0.05 * r) * s, (cy - 0.20 * r) * s], fill=255))
    paint(canvas, within(spot.filter(ImageFilter.GaussianBlur(r * 0.08)), disc), (255, 255, 255), LENS_SPOT[lit])
    glint = mask(lambda d, s: d.ellipse([(cx + 0.12 * r) * s, (cy + 0.38 * r) * s, (cx + 0.62 * r) * s, (cy + 0.70 * r) * s], fill=255))
    paint(canvas, within(glint.filter(ImageFilter.GaussianBlur(r * 0.12)), disc), (255, 255, 255), LENS_GLINT[lit])


def shaded(color, shade, k=1.0):
    rgb = solid(color) * k
    if shade:
        rgb *= shade(GRID_X, GRID_Y)[..., None]
    return rgb


def wave_mask(kind, y):
    """Band symbol: a line for Laser, a tight wave for Ka, a wider one for K."""
    a, b = WAVE_X

    def draw(d, s):
        if kind == "laser":
            d.line([(a * s, y * s), (b * s, y * s)], fill=255, width=3 * s)
            return
        cycles, amp = WAVES[kind]
        pts = [((a + (b - a) * i / 200) * s, (y + amp * np.sin(2 * np.pi * cycles * i / 200)) * s) for i in range(201)]
        d.line(pts, fill=255, width=3 * s, joint="curve")
    return mask(draw)


def housing(canvas, box, radius, window, window_radius):
    """Matte case with a top-lit bevel, and a black window with rim and sheen."""
    x0, y0, x1, y1 = box
    outer = rounded(box, radius)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    falloff = 1 - VIGNETTE * np.clip(((GRID_X - cx) / ((x1 - x0) / 2)) ** 2 * 0.6 + ((GRID_Y - cy) / ((y1 - y0) / 2)) ** 2 * 0.4, 0, 1)
    paint_array(canvas, outer, solid(FACE) * falloff[..., None])
    paint_array(canvas, minus(outer, rounded(box, radius, BEVEL_W)), vertical(BEVEL_TOP, BEVEL_BOTTOM, y0, y0 + (y1 - y0) * 0.6))

    wx0, wy0, wx1, wy1 = window
    win = rounded(window, window_radius)
    paint_array(canvas, win, solid(WINDOW_FACE))
    # Shadow under the window's top edge.
    shadow = minus(win, rounded(window, window_radius, 6).filter(ImageFilter.GaussianBlur(5)))
    paint(canvas, shadow, (0, 0, 0), 0.8)
    paint_array(canvas, minus(win, rounded(window, window_radius, 2)), vertical(WINDOW_RIM, (20, 20, 22), wy0, wy1))
    # Sheen: a soft diagonal band.
    band = np.clip(1 - np.abs((GRID_X - wx0) * 0.35 + (GRID_Y - wy0) - (wy1 - wy0) * 0.35) / ((wy1 - wy0) * 0.3), 0, 1)
    sheen = Image.fromarray((np.asarray(win, np.float32) * band).astype(np.uint8))
    paint(canvas, sheen, (255, 255, 255), SHEEN_ALPHA)


def body(light_list):
    canvas = Image.new("RGBA", (BODY_W, BODY_H), (0, 0, 0, 0))
    housing(canvas, BODY, BODY_RADIUS, WINDOW, WINDOW_RADIUS)

    # Knob, with its label above.
    kx, ky, kr = KNOB
    paint(canvas, mask(circle(kx, ky, kr + 3)), (52, 52, 56))
    paint(canvas, mask(circle(kx, ky, kr)), (17, 17, 19))
    ticks = mask(lambda d, s: [d.line([((kx + (kr - 2) * np.cos(a)) * s, (ky + (kr - 2) * np.sin(a)) * s),
                                       ((kx + (kr - 10) * np.cos(a)) * s, (ky + (kr - 10) * np.sin(a)) * s)],
                                      fill=255, width=2 * s) for a in np.linspace(0, 2 * np.pi, 72, endpoint=False)])
    paint(canvas, ticks, (40, 40, 44))
    paint_array(canvas, mask(circle(kx, ky, kr - 14)), shaded((44, 44, 48), dome(kx, ky, kr - 14), 0.8))
    paint(canvas, text_mask("Mute/Mode", LABEL_FONT, SMALL_CAP, kx, MUTE_LABEL_Y, "ms"), SMALL_LABEL)

    # Name plate.
    px0, py0, px1, py1 = PLATE
    plate = mask(lambda d, s: d.polygon([((px0 + 12) * s, py0 * s), (px1 * s, py0 * s), ((px1 - 12) * s, py1 * s), (px0 * s, py1 * s)], fill=255))
    paint_array(canvas, plate, vertical((216, 216, 220), (196, 196, 200), py0, py1))
    paint(canvas, text_mask(NAME, PLATE_FONT, PLATE_CAP, (px0 + px1) / 2, py1 - (py1 - py0 - PLATE_CAP) / 2, "ms",
                            px1 - px0 - 48), (16, 16, 20))

    # Clocked speed readout.
    housing(canvas, READOUT, READOUT_RADIUS, READOUT_WINDOW, READOUT_WINDOW_RADIUS)

    # Lights, off.
    for name, m, color, shade in light_list:
        paint_array(canvas, m, shaded(color, shade, UNLIT))
        if lens_of(name):
            lens(canvas, *lens_of(name), False)

    # Labels.
    for key, label, _, y in BANDS:
        cap = BAND_CAP * (0.8 if key == "laser" else 1.0)
        paint(canvas, text_mask(label, LABEL_FONT, cap, BAND_LABEL_RIGHT, y + cap / 2, "rs"), LABEL)
        paint(canvas, wave_mask(key, y), LABEL)
    paint(canvas, text_mask("Count/Mode", LABEL_FONT, SMALL_CAP, LABEL_X, COUNT_LABEL_Y, "ls"), SMALL_LABEL)
    paint(canvas, text_mask("Strength", LABEL_FONT, SMALL_CAP, LABEL_X, STRENGTH_LABEL_Y, "ls"), SMALL_LABEL)
    return canvas


def lit_sprite(m, color, shade, hot, lens_at=None):
    """Light on: core, whiter at the center by hot, over a glow; body size."""
    canvas = Image.new("RGBA", (BODY_W, BODY_H), (0, 0, 0, 0))
    glow = m.filter(ImageFilter.GaussianBlur(GLOW_SIGMA))
    paint(canvas, glow, color, GLOW_ALPHA)
    core = shaded(color, shade)
    hot_mask = np.asarray(m.filter(ImageFilter.MinFilter(9)).filter(ImageFilter.GaussianBlur(4)), np.float32)[..., None] / 255
    core = core + (255 - core) * hot_mask * hot
    paint_array(canvas, m, core)
    if lens_at:
        lens(canvas, *lens_at, True)
    return canvas


def atlas(light_list):
    """Packs each lit light with room for its glow; returns the atlas and each light's rects."""
    sprites = []
    for name, m, color, shade in light_list:
        l, t, r, b = m.getbbox()
        box = (max(0, l - ATLAS_PAD), max(0, t - ATLAS_PAD), min(BODY_W, r + ATLAS_PAD), min(BODY_H, b + ATLAS_PAD))
        hot = LED_HOT if name.startswith(LEDS) else SHAPE_HOT
        sprites.append((name, lit_sprite(m, color, shade, hot, lens_of(name)).crop(box), box))
    rects, x, y, row_h = {}, 0, 0, 0
    for name, img, box in sorted(sprites, key=lambda s: -s[1].size[1]):
        w, h = img.size
        if x + w > ATLAS_W:
            x, y, row_h = 0, y + row_h, 0
        rects[name] = (x, y, w, h, box)
        x, row_h = x + w, max(row_h, h)
    height = 1 << (y + row_h - 1).bit_length()
    out = Image.new("RGBA", (ATLAS_W, height), (0, 0, 0, 0))
    for name, img, box in sprites:
        ax, ay = rects[name][:2]
        out.paste(img, (ax, ay))
    return out, rects


def compose(body_img, lit, rects, on, readout):
    img = body_img.copy()
    if not readout:
        img.paste((0, 0, 0, 0), (0, DISPLAY_H, BODY_W, BODY_H))
    for name in on:
        ax, ay, w, h, box = rects[name]
        img.alpha_composite(lit.crop((ax, ay, ax + w, ay + h)), (box[0], box[1]))
    return img


def digit(text):
    """Lights for the count digit: one glyph, with a trailing period for the decimal point."""
    on = [f"seg_{s}" for s in GLYPHS[text.rstrip(".")]]
    return on + (["seg_dp"] if text.endswith(".") else [])


def speed(value):
    """Readout lights: up to three digits, right-aligned."""
    text = str(value)[-3:].rjust(3)
    return [f"speed{d + 1}_{s}" for d, c in enumerate(text) if c != " " for s in GLYPHS[c]]


STATES = [
    ("Radar mode, no alerts", ["power"] + digit("R"), False),
    ("Ka speed trap ahead, 5 of 8", ["power", "arrow_front", "band_ka"] + digit("1") + [f"strength_{i}" for i in range(1, 6)], False),
    ("Clocked at 87", ["power", "arrow_front", "band_ka"] + digit("1") + [f"strength_{i}" for i in range(1, 9)] + speed(87), True),
    ("All Bogeys, helicopter has sight", ["power", "arrow_side", "arrow_rear", "band_laser"] + digit("A.") + [f"strength_{i}" for i in range(1, 9)], False),
    ("All lights", ["power", "seg_dp", "arrow_front", "arrow_side", "arrow_rear", "band_laser", "band_ka", "band_k"]
     + [f"seg_{s}" for s in SEGMENTS] + [f"strength_{i}" for i in range(1, 9)] + speed(888), True),
    ("Off", [], False),
]


def preview(body_img, lit, rects, path):
    cols, w, h, label_h = 2, BODY_W // 2, BODY_H // 2, 28
    rows = (len(STATES) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * (w + 20) + 20, rows * (h + label_h + 20) + 20), (96, 100, 108, 255))
    d = ImageDraw.Draw(sheet)
    f = ImageFont.truetype(os.path.join(FONTS, "arial.ttf"), 16)
    for i, (title, on, readout) in enumerate(STATES):
        x, y = 20 + (i % cols) * (w + 20), 20 + (i // cols) * (h + label_h + 20)
        d.text((x, y), title, font=f, fill=(255, 255, 255))
        sheet.alpha_composite(compose(body_img, lit, rects, on, readout).resize((w, h), Image.LANCZOS), (x, y + label_h))
    sheet.convert("RGB").save(path)


def preview_fonts(path):
    """State 2 in each installed pair of FONT_PAIRS."""
    global PLATE_FONT, LABEL_FONT
    saved = PLATE_FONT, LABEL_FONT
    pairs = [p for p in FONT_PAIRS if all(os.path.exists(os.path.join(FONTS, spec[0])) for spec in p[1:])]
    cols, w, h, label_h = 2, BODY_W // 2, DISPLAY_H // 2, 28
    rows = (len(pairs) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * (w + 20) + 20, rows * (h + label_h + 20) + 20), (96, 100, 108, 255))
    d = ImageDraw.Draw(sheet)
    f = ImageFont.truetype(os.path.join(FONTS, "arial.ttf"), 16)
    _, on, _ = STATES[1]
    for i, (title, plate, labels) in enumerate(pairs):
        PLATE_FONT, LABEL_FONT = plate, labels
        light_list = lights()
        lit, rects = atlas(light_list)
        img = compose(body(light_list), lit, rects, on, False).crop((0, 0, BODY_W, DISPLAY_H))
        x, y = 20 + (i % cols) * (w + 20), 20 + (i // cols) * (h + label_h + 20)
        d.text((x, y), title, font=f, fill=(255, 255, 255))
        sheet.alpha_composite(img.resize((w, h), Image.LANCZOS), (x, y + label_h))
    PLATE_FONT, LABEL_FONT = saved
    sheet.convert("RGB").save(path)


def preview_screen(body_img, lit, rects, screenshot, path):
    """Clocked state at the top left of a 16:9 screenshot, at scale 1, inside a 5% safe zone."""
    shot = Image.open(screenshot).convert("RGBA")
    k = shot.size[1] / 720 * DISPLAY_W / BODY_W
    margin = round(shot.size[1] * 0.025)
    _, on, readout = STATES[2]
    img = compose(body_img, lit, rects, on, readout).resize((round(BODY_W * k), round(BODY_H * k)), Image.LANCZOS)
    shot.alpha_composite(img, (margin, margin))
    shot.convert("RGB").save(path)


def stars():
    """The star with its left half lit, then the unlit one, which has no outline."""
    n, k = STAR_TEXELS * SS * 2, STAR_TEXELS * SS * 2 / STAR_CELL
    x, y = (np.mgrid[0:n, 0:n][::-1] + 0.5) / k - STAR_CELL / 2
    corners = [(r * math.sin(math.pi * i / 5), -r * math.cos(math.pi * i / 5)) for i in range(10) for r in [STAR_R * (STAR_INNER if i % 2 else 1.0)]]
    inside, distance = np.zeros((n, n), bool), np.full((n, n), np.inf)
    for (ax, ay), (bx, by) in zip(corners, corners[1:] + corners[:1]):
        t = np.clip(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
        distance = np.minimum(distance, np.hypot(x - ax - t * (bx - ax), y - ay - t * (by - ay)))
        if ay != by:
            inside ^= ((ay > y) != (by > y)) & (x < ax + (y - ay) / (by - ay) * (bx - ax))
    whole = inside | (distance < STAR_OUTLINE)
    half, unlit = np.zeros((n, n, 4)), np.zeros((n, n, 4))
    half[whole], half[inside], half[inside & (x < 0)] = (0, 0, 0, 255), STAR_UNLIT, STAR_LIT
    unlit[whole] = STAR_UNLIT
    big = np.concatenate([half, unlit], axis=1)
    # Averaged with color weighted by alpha, so edges don't darken.
    big[..., :3] *= big[..., 3:] / 255
    small = big.reshape(STAR_TEXELS, SS * 2, 2 * STAR_TEXELS, SS * 2, 4).mean(axis=(1, 3))
    small[..., :3] /= np.maximum(small[..., 3:] / 255, 1e-6)
    return Image.fromarray(np.clip(small.round(), 0, 255).astype(np.uint8))


def preview_star(sheet, path):
    """A row of four unlit stars and the half lit one, as in game, on light and dark."""
    size, step, half, unlit = 48, 38, sheet.crop((0, 0, STAR_TEXELS, STAR_TEXELS)), sheet.crop((STAR_TEXELS, 0, 2 * STAR_TEXELS, STAR_TEXELS))
    out = Image.new("RGBA", (step * 4 + size + 20, 2 * (size + 20)), (40, 44, 60, 255))
    out.paste((176, 200, 224, 255), (0, size + 20, out.width, out.height))
    for row in range(2):
        for i in range(5):
            out.alpha_composite((half if i == 4 else unlit).resize((size, size), Image.LANCZOS), (10 + i * step, 10 + row * (size + 20)))
    out.convert("RGB").resize((out.width * 3, out.height * 3), Image.LANCZOS).save(path)


def write_dds(img, path):
    """Writes RGBA as an uncompressed 32-bit DDS, B8G8R8A8, one mip level."""
    w, h = img.size
    flags = 0x1 | 0x2 | 0x4 | 0x8 | 0x1000  # caps, height, width, pitch, pixel format
    pf = struct.pack("<8I", 32, 0x41, 0, 32, 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)
    header = struct.pack("<7I", 124, flags, h, w, w * 4, 0, 1) + bytes(44) + pf + struct.pack("<5I", 0x1000, 0, 0, 0, 0)
    bgra = np.asarray(img.convert("RGBA"))[..., [2, 1, 0, 3]]
    with open(path, "wb") as f:
        f.write(b"DDS " + header + np.ascontiguousarray(bgra).tobytes())


def write_cs(path, rects, lit_size):
    k = DISPLAY_W / BODY_W
    aw, ah = lit_size
    rx0, ry0, rx1, ry1 = READOUT
    lines = [
        "// Generated by RadarDetector/display/build_display_textures.py; edit that script and run it again.",
        "",
        "namespace RadarDetector",
        "{",
        "    /// <summary>Textures in radardetector.ytd, and where each part sits, pixels at scale 1 from the display's top left.</summary>",
        "    static class DisplayTextures",
        "    {",
        '        public const string Dict = "radardetector", Body = "body", Lit = "lit", Star = "star";',
        f"        public const float Width = {DISPLAY_W}f, Height = {DISPLAY_H * k:.3f}f;",
        "        /// <summary>A cell of star, pixels, and the texture's width, texels: the half lit star's cell, then the unlit one's.</summary>",
        f"        public const float StarCell = {STAR_CELL:.1f}f;",
        f"        public const int StarTexels = {2 * STAR_TEXELS};",
        f"        public const float BodyHeight = {BODY_H * k:.3f}f;",
        "",
        "        /// <summary>Display's share of body, from its top; the readout is below it.</summary>",
        "        public const float DisplayV = " + f"{DISPLAY_H / BODY_H:.6f}f;",
        "",
        "        /// <summary>Readout's case: x, y, width, and height.</summary>",
        f"        public static readonly float[] Readout = {{ {rx0 * k:.3f}f, {ry0 * k:.3f}f, {(rx1 - rx0) * k:.3f}f, {(ry1 - ry0) * k:.3f}f }};",
        "",
        "        /// <summary>Segments for each glyph: a to g, and on the count digit, diagonals h and i.</summary>",
        "        public static readonly System.Collections.Generic.Dictionary<char, string> Glyphs =",
        "            new System.Collections.Generic.Dictionary<char, string>",
        "        {",
    ]
    lines += [f"            ['{g}'] = \"{segs}\"," for g, segs in GLYPHS.items()]
    lines += [
        "        };",
        "",
        "        /// <summary>Lights in lit.dds: u1, v1, u2, v2, then x, y, width, and height.</summary>",
        "        public static readonly System.Collections.Generic.Dictionary<string, float[]> Lights =",
        "            new System.Collections.Generic.Dictionary<string, float[]>",
        "        {",
    ]
    for name, (ax, ay, w, h, box) in sorted(rects.items()):
        lines.append(f'            ["{name}"] = new[] {{ {ax / aw:.6f}f, {ay / ah:.6f}f, {(ax + w) / aw:.6f}f, {(ay + h) / ah:.6f}f, '
                     f"{box[0] * k:.3f}f, {box[1] * k:.3f}f, {w * k:.3f}f, {h * k:.3f}f }},")
    lines += ["        };", "    }", "}", ""]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("out_dir")
    parser.add_argument("--cs")
    parser.add_argument("--screen")
    parser.add_argument("--fonts", action="store_true")
    args = parser.parse_args()
    os.makedirs(args.out_dir, exist_ok=True)
    light_list = lights()
    body_img = body(light_list)
    lit, rects = atlas(light_list)
    write_dds(body_img, os.path.join(args.out_dir, "body.dds"))
    write_dds(lit, os.path.join(args.out_dir, "lit.dds"))
    write_dds(stars(), os.path.join(args.out_dir, "star.dds"))
    preview(body_img, lit, rects, os.path.join(args.out_dir, "preview.png"))
    preview_star(stars(), os.path.join(args.out_dir, "preview_star.png"))
    if args.screen:
        preview_screen(body_img, lit, rects, args.screen, os.path.join(args.out_dir, "preview_screen.png"))
    if args.fonts:
        preview_fonts(os.path.join(args.out_dir, "preview_fonts.png"))
    if args.cs:
        write_cs(args.cs, rects, lit.size)
    print(f"wrote body {body_img.size}, lit {lit.size} with {len(rects)} lights, to {args.out_dir}")


if __name__ == "__main__":
    main()
