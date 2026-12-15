"""Draws the FuzzBuster II manual's diagrams into its HTML, from the display layout in build_display_textures.py.

usage: build_manual.py [--pdf] [--browser <path>]

Replaces each drawing between <!-- drawing:name --> and <!-- /drawing --> in fuzzbuster-ii-manual.html; text outside
them is kept. Callout labels are in CALLOUTS. --pdf prints fuzzbuster-ii-manual.pdf with Chrome or Edge, or the browser
at --browser.

Needs Pillow and NumPy, for the texture script. The manual uses Gill Sans MT, Franklin Gothic Demi Cond, Palatino
Linotype, and DIN Next W1G Medium Italic.
"""
import argparse
import math
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "RadarDetector", "display"))
import build_display_textures as d  # noqa: E402

HTML = os.path.join(HERE, "fuzzbuster-ii-manual.html")
BROWSERS = [
    "C:/Program Files/Google/Chrome/Application/chrome.exe",
    "C:/Program Files (x86)/Google/Chrome/Application/chrome.exe",
    os.path.join(os.environ.get("LOCALAPPDATA", ""), "Google/Chrome/Application/chrome.exe"),
    "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
    "C:/Program Files/Microsoft/Edge/Application/msedge.exe",
]

# Black, greys, and red; the manual's red is --red in its CSS.
RED, RED_FACET = "#d42a2a", "#a01e1e"
INK, CASE, WINDOW, UNLIT, UNLIT_FACET, UNLIT_RIM = "#111", "#dcdcdc", "#1c1c1c", "#5c5c5c", "#4a4a4a", "#8a8a8a"
LABEL, SMALL_LABEL, SPEED = "#f2f2f2", "#c8c8c8", "#8a8a8a"
CAP = 0.7  # cap height per font size

LABEL_FONT = "font-family=\"'DIN Next W1G Medium','DIN Next W1G','Arial Narrow',sans-serif\" font-style=\"italic\""
PLATE_FONT = "font-family=\"'Gill Sans MT','Gill Sans',sans-serif\" font-weight=\"bold\" font-style=\"italic\""
CALLOUT_FONT = "font-family=\"Label,'Arial Narrow',sans-serif\""  # Label is the manual's @font-face
CALLOUT_SIZE = 34

# Display diagram's bounds in body texels, with room for callouts on each side.
VIEW = (-330, -110, 1300, 620)
LEFT_X, RIGHT_X, TOP_Y, BOTTOM_Y = -30, d.BODY[2] + 32, -50, 568


def pts(points):
    return " ".join(f"{x:g},{y:g}" for x, y in points)


def polygon(points, fill):
    return f'<polygon points="{pts((round(x, 2), round(y, 2)) for x, y in points)}" fill="{fill}"/>'


def circle(cx, cy, r, fill, stroke=None, width=2):
    edge = f' stroke="{stroke}" stroke-width="{width}"' if stroke else ""
    return f'<circle cx="{cx:g}" cy="{cy:g}" r="{r:g}" fill="{fill}"{edge}/>'


def rect(box, radius, fill, stroke=None):
    x0, y0, x1, y1 = box
    edge = f' stroke="{stroke}" stroke-width="4"' if stroke else ""
    return f'<rect x="{x0}" y="{y0}" width="{x1 - x0}" height="{y1 - y0}" rx="{radius}" fill="{fill}"{edge}/>'


def text(s, x, y, cap, fill, font, anchor="start"):
    return (f'<text x="{x:g}" y="{y:g}" font-size="{cap / CAP:.1f}" text-anchor="{anchor}" fill="{fill}" {font}>'
            f"{s}</text>")


def arrows(lit):
    """Front, side, and rear arrows, those in lit red; each with the texture's darker facet."""
    cx, hw = d.ARROW_CX, d.ARROW_HALF
    (front_top, front_bottom), (rear_top, rear_bottom) = d.ARROW_FRONT, d.ARROW_REAR
    facets = {
        "front": [(cx, front_top), (cx + hw, front_bottom), (cx, front_bottom)],
        "side": [p for p in d.arrow_points("side") if p[1] >= d.ARROW_SIDE],
        "rear": [(cx, rear_top), (cx + hw, rear_top), (cx, rear_bottom)],
    }
    out = []
    for name, facet in facets.items():
        on = name in lit
        out.append(polygon(d.arrow_points(name), RED if on else UNLIT))
        out.append(polygon(facet, RED_FACET if on else UNLIT_FACET))
    return "".join(out)


def wave(kind, y, color, width):
    a, b = d.WAVE_X
    if kind == "laser":
        return f'<line x1="{a}" y1="{y}" x2="{b}" y2="{y}" stroke="{color}" stroke-width="{width}"/>'
    cycles, amp = d.WAVES[kind]
    steps = 100
    p = [(round(a + (b - a) * i / steps, 1), round(y + amp * math.sin(2 * math.pi * cycles * i / steps), 1))
         for i in range(steps + 1)]
    return (f'<polyline points="{pts(p)}" fill="none" stroke="{color}" stroke-width="{width}" '
            f'stroke-linejoin="round"/>')


def digit(box, t, gap, segments, fill, point=False):
    out = [polygon(d.segment_points(s, box, t, gap), fill) for s in segments]
    if point:
        x0, y0, w, h = box
        (x, y), = d.slant([(x0 + w + t * 0.8, y0 + h - t / 2)], y0 + h)
        out.append(circle(x, y, t * 0.62, fill))
    return "".join(out)


def device():
    s = [rect(d.BODY, d.BODY_RADIUS, CASE, INK), rect(d.WINDOW, d.WINDOW_RADIUS, WINDOW)]

    # Knob with knurled rim, and power light.
    kx, ky, kr = d.KNOB
    s.append(circle(kx, ky, kr + 3, "#3a3a3a") + circle(kx, ky, kr, "#222"))
    s.append(f'<circle cx="{kx}" cy="{ky}" r="{kr - 6}" fill="none" stroke="#555" stroke-width="8" '
             f'stroke-dasharray="2 3.6"/>')
    s.append(circle(kx, ky, kr - 14, "#3c3c3c"))
    s.append(circle(*d.POWER_LED, UNLIT, INK, 1.5))
    s.append(text("Mute/Mode", kx, d.MUTE_LABEL_Y, d.SMALL_CAP, INK, LABEL_FONT, "middle"))

    # Name plate.
    px0, py0, px1, py1 = d.PLATE
    s.append(polygon([(px0 + 12, py0), (px1, py0), (px1 - 12, py1), (px0, py1)], "#f4f4f4"))
    s.append(text(d.NAME, (px0 + px1) / 2, py1 - (py1 - py0 - d.PLATE_CAP) / 2, d.PLATE_CAP, INK, PLATE_FONT, "middle"))

    s.append(digit(d.DIGIT, d.SEG_T, d.SEG_GAP, "abcdefg", RED, point=True))
    for key, label, _, y in d.BANDS:
        cap = d.BAND_CAP * (0.8 if key == "laser" else 1.0)
        s.append(text(label, d.BAND_LABEL_RIGHT, y + cap / 2, cap, LABEL, LABEL_FONT, "end"))
        s.append(circle(d.BAND_LED_X, y, d.BAND_LED_R, UNLIT, UNLIT_RIM))
        s.append(wave(key, y, LABEL, 3))
    s.append(text("Count/Mode", d.LABEL_X, d.COUNT_LABEL_Y, d.SMALL_CAP, SMALL_LABEL, LABEL_FONT))
    s.append(text("Strength", d.LABEL_X, d.STRENGTH_LABEL_Y, d.SMALL_CAP, SMALL_LABEL, LABEL_FONT))
    for i in range(len(d.STRENGTH_COLORS)):
        s.append(circle(d.STRENGTH_X0 + i * d.STRENGTH_STEP, d.STRENGTH_Y, d.STRENGTH_R, UNLIT, UNLIT_RIM))
    s.append(arrows(("front", "side", "rear")))

    # Clocked speed readout.
    s.append(rect(d.READOUT, d.READOUT_RADIUS, CASE, INK))
    s.append(rect(d.READOUT_WINDOW, d.READOUT_WINDOW_RADIUS, WINDOW))
    for box in d.SPEED_DIGITS:
        s.append(digit(box, d.SPEED_T, d.SPEED_GAP, d.SPEED_SEGMENTS, SPEED))
    return "\n".join(s)


def callouts():
    """Label; side; label's place along that side, or None to line up with the part; and part pointed at."""
    kx, ky, kr = d.KNOB
    px, py, pr = d.POWER_LED
    cx, hw = d.ARROW_CX, d.ARROW_HALF
    e = d.segment_points("e", d.DIGIT, d.SEG_T, d.SEG_GAP)
    k_y = d.BANDS[-1][3]
    return [
        ("Mute/Mode knob", "left", None, (kx - kr, ky)),
        ("Bogey counter", "left", 360, (sum(p[0] for p in e) / len(e), sum(p[1] for p in e) / len(e))),
        ("Clocked speed", "left", None, (d.READOUT_WINDOW[0], (d.READOUT_WINDOW[1] + d.READOUT_WINDOW[3]) / 2)),
        ("Power light", "top", 260, (px + pr, py - pr)),
        ("Front arrow", "right", None, (cx + hw / 2, sum(d.ARROW_FRONT) / 2)),
        ("Side arrow", "right", None, (cx + hw, d.ARROW_SIDE)),
        ("Rear arrow", "right", None, (cx + hw / 2, sum(d.ARROW_REAR) / 2)),
        ("Strength lights", "bottom", 560, (d.STRENGTH_X0 + 4 * d.STRENGTH_STEP, d.STRENGTH_Y + d.STRENGTH_R)),
        ("Band lights", "bottom", 800, (d.BAND_LED_X + d.BAND_LED_R * 0.55, k_y + d.BAND_LED_R * 0.9)),
    ]


def callout(label, side, at, target):
    """Leader line from label to part, with a white edge."""
    tx, ty = target
    at = ty if at is None else at
    cap = CALLOUT_SIZE * CAP
    if side == "left":
        start, pos, anchor = (LEFT_X, at), (LEFT_X - 10, at + cap / 2), "end"
    elif side == "right":
        start, pos, anchor = (RIGHT_X, at), (RIGHT_X + 10, at + cap / 2), "start"
    elif side == "top":
        start, pos, anchor = (at, TOP_Y), (at, TOP_Y - 12), "middle"
    else:
        start, pos, anchor = (at, BOTTOM_Y), (at, BOTTOM_Y + 8 + cap), "middle"
    x1, y1 = start
    line = f'x1="{x1:g}" y1="{y1:g}" x2="{tx:g}" y2="{ty:g}"'
    return (f'<line {line} stroke="#fff" stroke-width="7"/><line {line} stroke="{INK}" stroke-width="2.5"/>'
            + circle(tx, ty, 6, INK, "#fff") + text(label, *pos, cap, INK, CALLOUT_FONT, anchor))


def display_svg():
    x0, y0, x1, y1 = VIEW
    lines = [callout(*c) for c in callouts()]
    return (f'<svg class="diagram" viewBox="{x0} {y0} {x1 - x0} {y1 - y0}" xmlns="http://www.w3.org/2000/svg" '
            f'role="img" aria-label="FuzzBuster II display with parts labeled">\n{device()}\n' + "\n".join(lines)
            + "\n</svg>")


def arrow_svg(lit):
    cx, hw = d.ARROW_CX, d.ARROW_HALF
    box = (cx - hw - 20, d.ARROW_FRONT[0] - 16, cx + hw + 20, d.ARROW_REAR[1] + 16)
    x0, y0, x1, y1 = box
    return (f'<svg class="arrows" viewBox="{x0} {y0} {x1 - x0} {y1 - y0}" xmlns="http://www.w3.org/2000/svg">'
            f'{rect(box, d.WINDOW_RADIUS, WINDOW)}{arrows((lit,))}</svg>')


def strength_svg(lit=5):
    n = len(d.STRENGTH_COLORS)
    dots = "".join(circle(20 + i * 44, 20, 14, RED if i < lit else "#fff", INK, 2.5) for i in range(n))
    return f'<svg class="strength" viewBox="0 0 {n * 44} 40" xmlns="http://www.w3.org/2000/svg">{dots}</svg>'


def band_svg(kind):
    a, b = d.WAVE_X
    return (f'<svg class="band" viewBox="{a - 6} 110 {b - a + 12} 32" xmlns="http://www.w3.org/2000/svg">'
            f'{wave(kind, 126, INK, 4)}</svg>')


DRAWINGS = {
    "display": display_svg,
    "arrow-front": lambda: arrow_svg("front"),
    "arrow-side": lambda: arrow_svg("side"),
    "arrow-rear": lambda: arrow_svg("rear"),
    "strength": strength_svg,
    "band-laser": lambda: band_svg("laser"),
    "band-ka": lambda: band_svg("ka"),
    "band-k": lambda: band_svg("k"),
}


def fill(html):
    def replace(m):
        name = m.group(1)
        if name not in DRAWINGS:
            sys.exit(f"unknown drawing: {name}")
        return f"<!-- drawing:{name} -->{DRAWINGS[name]()}<!-- /drawing -->"
    return re.sub(r"<!-- drawing:([\w-]+) -->.*?<!-- /drawing -->", replace, html, flags=re.S)


def print_pdf(browser):
    browser = browser or next((b for b in BROWSERS if os.path.isfile(b)), None)
    if not browser:
        sys.exit("no Chrome or Edge found; pass --browser")
    pdf = os.path.splitext(HTML)[0] + ".pdf"
    url = "file:///" + HTML.replace("\\", "/")
    subprocess.run([browser, "--headless=new", "--disable-gpu", "--no-pdf-header-footer", f"--print-to-pdf={pdf}", url],
                   check=True, capture_output=True)
    print(f"wrote {pdf}")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--pdf", action="store_true")
    parser.add_argument("--browser")
    args = parser.parse_args()
    with open(HTML, encoding="utf-8") as f:
        html = f.read()
    with open(HTML, "w", encoding="utf-8", newline="\n") as f:
        f.write(fill(html))
    print(f"drew {len(DRAWINGS)} drawings in {HTML}")
    if args.pdf:
        print_pdf(args.browser)


if __name__ == "__main__":
    main()
