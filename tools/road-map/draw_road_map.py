"""Draws the road map from build_road_map.py: highways by street, joins, forks, highways left out, and gas stations."""
import math

from PIL import Image, ImageDraw, ImageFont

# Street names by their hash in the node files, from recorded laps and rivals' logs.
STREETS = {
    0xE7932A4B: ("Great Ocean Hwy", "#1f77b4"), 0x9B01C923: ("Senora Fwy", "#2ca02c"), 0xAC9F694E: ("Los Santos Freeway", "#9467bd"),
    0x12057A99: ("Del Perro Fwy", "#e08a00"), 0xC8690C80: ("Del Perro Fwy", "#e08a00"), 0x4DFC3A0B: ("La Puerta Fwy", "#17a2a2"),
    0xF5DE6511: ("Palomino Fwy", "#8c564b"), 0x2E49B265: ("Elysian Fields Fwy", "#c2519c"),
}
OTHER, JOIN, SHORTCUT, LEFT_OUT = "#555555", "#e00000", "#00a000", "#c8c8c8"
STATION = "#ffd400"
VIEWS = {"map": (-3700, -3700, 4300, 7300, 0.4), "los-santos": (-2300, -3500, 2900, 900, 0.8)}  # west, south, east, north, px per m
SMOOTH = 2


def draw(roads, links, streets, found, following, stations, folder):
    folder.mkdir(parents=True, exist_ok=True)
    for name, view in VIEWS.items():
        picture(roads, links, streets, found, following, stations, view).save(folder / f"{name}.png")
        print(f"drew {folder / name}.png")


def picture(roads, links, streets, found, following, stations, view):
    west, south, east, north, scale = view
    scale *= SMOOTH
    image = Image.new("RGB", (int((east - west) * scale), int((north - south) * scale)), "white")
    d = ImageDraw.Draw(image)
    font = ImageFont.truetype("arial.ttf", 13 * SMOOTH)

    def spot(x, y):
        return (x - west) * scale, (north - y) * scale

    def at(node):
        return spot(*roads.nodes[node].p[:2])

    def mark(x, y):
        s = 5 * SMOOTH
        d.rectangle((x - s, y - s, x + s, y + s), fill=STATION, outline="black", width=SMOOTH)

    def line(link, color, width):
        # Beside the road, on its right, to tell directions of travel apart.
        (ax, ay), (bx, by) = at(link[0]), at(link[1])
        n = math.hypot(bx - ax, by - ay) or 1
        ox, oy = -(by - ay) / n * 1.5 * SMOOTH, (bx - ax) / n * 1.5 * SMOOTH
        d.line((ax + ox, ay + oy, bx + ox, by + oy), fill=color, width=width)

    for link in roads.links:
        if link not in links and roads.is_highway(link):
            line(link, LEFT_OUT, 3 * SMOOTH)
    for link in sorted(links, key=lambda l: not roads.is_highway(l)):
        if roads.is_highway(link):
            line(link, STREETS.get(roads.nodes[link[1]].street, ("", OTHER))[1], 2 * SMOOTH)
        else:
            line(link, SHORTCUT if link in streets else JOIN, (4 if link in streets else 2) * SMOOTH)
    r = 2.5 * SMOOTH
    for road, ahead in zip(found, following):
        if len(ahead) > 1:
            x, y = at(road[-1][1])
            d.ellipse((x - r, y - r, x + r, y + r), fill="white", outline="black", width=SMOOTH)
    for number, place in enumerate(stations, 1):
        x, y = spot(*place)
        mark(x, y)
        d.text((x + 9 * SMOOTH, y), str(number), fill="black", font=font, anchor="lm", stroke_width=2 * SMOOTH, stroke_fill="white")
    key = list(dict.fromkeys(STREETS.values())) + [("Highway with no known name", OTHER), ("Join over other roads", JOIN), ("Shortcut", SHORTCUT), ("Highway left out", LEFT_OUT)]
    for i, (label, color) in enumerate(key):
        y = (14 + 20 * i) * SMOOTH
        d.line((14 * SMOOTH, y, 44 * SMOOTH, y), fill=color, width=4 * SMOOTH)
        d.text((52 * SMOOTH, y), label, fill="black", font=font, anchor="lm")
    y = (14 + 20 * len(key)) * SMOOTH
    d.ellipse((29 * SMOOTH - r, y - r, 29 * SMOOTH + r, y + r), fill="white", outline="black", width=SMOOTH)
    d.text((52 * SMOOTH, y), "Fork", fill="black", font=font, anchor="lm")
    if stations:
        y += 20 * SMOOTH
        mark(29 * SMOOTH, y)
        d.text((52 * SMOOTH, y), "Gas station, with its line in the stations file", fill="black", font=font, anchor="lm")
    return image.resize((image.width // SMOOTH, image.height // SMOOTH), Image.LANCZOS)
