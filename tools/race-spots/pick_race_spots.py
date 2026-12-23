"""Pick the places on the freeways where races start when the player drives past: spread out, on two-way freeways away from forks and gas stations,
with a race's length of road ahead in both directions.

usage: pick_race_spots.py <roadmap.csv> <stations.csv> <out.csv> [<picture.png>]

Writes a line per place: x, y, and z, between the two directions. The picture shows them on the road map, with the gas
stations in yellow. Needs Pillow for the picture.
"""
import math
import sys
from pathlib import Path

AROUND, CITY = 12, 3                  # places on the whole map, and more in the city
CITY_BOX = (-800, -1500, 900, -350)   # least x and y, and most
FORK, CITY_FORK, STATION = 180, 90, 200   # least distance to a fork or a gas station, m
APART = (5, 45)                       # between the two directions, m
RACE = 6500                           # length of road needed ahead, m


def read_roads(path):
    lines, roads, i = Path(path).read_text(encoding="utf-8").splitlines(), [], 0
    while i < len(lines):
        head = lines[i].split(",")
        count = int(head[2])
        points = [tuple(map(float, line.split(",")[:3])) for line in lines[i + 2:i + 2 + count]]
        roads.append({"highway": head[3] == "1", "change": head[4] == "1", "next": [int(n) for n in lines[i + 1].split(",")[1:] if n], "points": points,
                      "length": sum(math.dist(a, b) for a, b in zip(points, points[1:]))})
        i += 2 + count
    return roads


def goes_on(roads, road, along):
    """The freeway goes on for a race's length, by any way."""
    seen, stack = {}, [(road, roads[road]["length"] - along)]
    while stack:
        k, distance = stack.pop()
        if distance >= RACE:
            return True
        for n in roads[k]["next"]:
            if distance > seen.get(n, -1):
                seen[n] = distance
                stack.append((n, distance + roads[n]["length"]))
    return False


def flat(a, b):
    return math.dist(a[:2], b[:2])


def candidates(roads, stations):
    """Places between two directions, with the distance to the nearest fork."""
    ends = [p for r in roads for p in (r["points"][0], r["points"][-1])]
    places = []
    for k, r in enumerate(roads):
        if r["highway"] and not r["change"]:
            along = 0
            for a, b in zip(r["points"], r["points"][1:]):
                d = math.dist(a, b)
                if d:
                    places.append((tuple((u + v) / 2 for u, v in zip(a, b)), ((b[0] - a[0]) / d, (b[1] - a[1]) / d), k, along + d / 2))
                along += d
    for at, way, k, along in places:
        fork = min(flat(at, e) for e in ends)
        if fork < CITY_FORK or min((flat(at, s) for s in stations), default=math.inf) < STATION:
            continue
        against = [p for p in places if p[1][0] * way[0] + p[1][1] * way[1] < -.95 and abs(p[0][2] - at[2]) < 4 and APART[0] < flat(p[0], at) < APART[1]]
        if against:
            other = min(against, key=lambda p: flat(p[0], at))
            if goes_on(roads, k, along) and goes_on(roads, other[2], other[3]):
                yield tuple((u + v) / 2 for u, v in zip(at, other[0])), fork


def spread(places, count, chosen=()):
    """Those farthest from each other, and from the chosen ones."""
    best = None
    for start in [None] if chosen else places[::max(1, len(places) // 40)]:
        made = list(chosen) or [start]
        while len(made) < count + len(chosen):
            made.append(max(places, key=lambda p: min(flat(p, m) for m in made)))
        gap = min(flat(a, b) for i, a in enumerate(made) for b in made[:i])
        if best is None or gap > best[0]:
            best = gap, made
    return best[1]


def pick(roads, stations):
    found = list(candidates(roads, stations))
    around = spread([p for p, fork in found if fork >= FORK], AROUND)
    x0, y0, x1, y1 = CITY_BOX
    city = [p for p, _ in found if x0 < p[0] < x1 and y0 < p[1] < y1]
    return spread(city, CITY, around) if city else around


def draw(roads, stations, spots, path):
    from PIL import Image, ImageDraw, ImageFont
    points = [p for r in roads for p in r["points"]]
    left, top, scale = min(p[0] for p in points), max(p[1] for p in points), .13
    place = lambda p: ((p[0] - left) * scale + 40, (top - p[1]) * scale + 40)
    right, bottom = place((max(p[0] for p in points), min(p[1] for p in points)))
    image = Image.new("RGB", (int(right) + 40, int(bottom) + 40), (26, 28, 34))
    pen, font = ImageDraw.Draw(image), ImageFont.load_default(24)
    for r in roads:
        pen.line([place(p) for p in r["points"]], fill=(120, 130, 150) if r["highway"] else (70, 74, 84), width=3)
    for s in stations:
        x, y = place(s)
        pen.rectangle([x - 4, y - 4, x + 4, y + 4], fill=(246, 236, 84))
    for i, s in enumerate(spots, 1):
        x, y = place(s)
        pen.ellipse([x - 9, y - 9, x + 9, y + 9], fill=(255, 30, 112))
        pen.text((x + 13, y - 14), str(i), font=font, fill="white")
    image.save(path)


def main():
    if len(sys.argv) not in (4, 5):
        sys.exit(__doc__)
    roads = read_roads(sys.argv[1])
    stations = [tuple(map(float, line.split(",")[:3])) for line in Path(sys.argv[2]).read_text(encoding="utf-8").splitlines()]
    spots = pick(roads, stations)
    Path(sys.argv[3]).write_text("".join(f"{x:.1f},{y:.1f},{z:.1f}\n" for x, y, z in spots), encoding="utf-8", newline="\n")
    if len(sys.argv) == 5:
        draw(roads, stations, spots, sys.argv[4])


if __name__ == "__main__":
    main()
