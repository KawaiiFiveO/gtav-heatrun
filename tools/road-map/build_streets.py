"""Build the GPS's map of streets and freeways, with driving times, from the game's road nodes.

usage: build_streets.py <ynd_folder> <out_csv>

Roads the game's own GPS doesn't use, such as runways, trails, and closed areas, are left out, and so are those with no way
back. Each road is 2 lines:

    road,<number>,<from>,<to>,<kind>,<lane change, 0 or 1>,<time, s>,<time back, s; 0 for one-way>,<street name hash, or 0>
    <x>,<y>,<z>,...

From and to are numbers of junctions. Kinds are the keys of SPEED. Times are for a fast car at a free road, with braking for
curves; turns at junctions are left to the mod.
"""
import argparse
import math
import struct
import zlib
from collections import Counter, defaultdict, namedtuple
from pathlib import Path

HIGHWAY = 64                      # flags of a node, in its 5th, 3rd, and 3rd byte of them
GPS, OFFROAD = 2, 8
SHORTCUT = 2                      # link flag: a lane change between roads side by side; across the median when it runs both ways
SOUTH = -4000                     # nodes south of this are North Yankton's and Cayo Perico's
FREEWAY, RAMP, MAIN, STREET, ALLEY, DIRT = range(6)
# km/h on straights: about the 80th percentile of chases recorded on each kind
SPEED = {FREEWAY: 260, RAMP: 210, MAIN: 230, STREET: 160, ALLEY: 70, DIRT: 90}
SIDEWAYS, SPEED_UP, BRAKE = 13, 6, 11    # m/s^2
STEP = 10                         # m between places where speed is worked out
BEND = 20                         # m before and after a place over which its curve is measured
OFF = 1.5                         # farthest that nodes left out are from the road, m

Node = namedtuple("Node", "p street kind")
Road = namedtuple("Road", "nodes both kind change street")


def kind_of(flags, others, speed):
    """speed is the node's class, 0 to 3."""
    if others & HIGHWAY:
        return FREEWAY if speed > 1 else RAMP
    if flags & OFFROAD:
        return DIRT
    return MAIN if speed > 1 else STREET if speed else ALLEY


def read(folder):
    """Nodes for the GPS, and links from each to others: whether they're lane changes."""
    nodes, links = {}, {}
    for path in sorted(Path(folder).glob("*.ynd")):
        data = zlib.decompressobj(-15).decompress(path.read_bytes()[16:])
        _, vehicle = struct.unpack_from("<II", data, 0x18)
        node_at, link_at = (struct.unpack_from("<Q", data, o)[0] & 0xFFFFFFF for o in (0x10, 0x28))
        for i in range(vehicle):
            area, number, street, _, first, x, y, flags, _, z, others, count, _, _ = struct.unpack_from("<16xHHIHHhhBBhBBBB", data, node_at + 40 * i)
            if y / 4 < SOUTH or not flags & GPS:
                continue
            nodes[area, number] = Node((x / 4, y / 4, z / 32), street, kind_of(flags, others, count >> 1 & 3))
            for j in range(first, first + (count >> 3)):
                to_area, to_number, _, _, lanes, _ = struct.unpack_from("<HHBBBB", data, link_at + 8 * j)
                if lanes >> 5 and not (lanes & SHORTCUT and lanes >> 2 & 7):
                    links[(area, number), (to_area, to_number)] = bool(lanes & SHORTCUT)
    return nodes, {k: v for k, v in links.items() if k[0] in nodes and k[1] in nodes}


def connected(links):
    """Links between nodes that all lead to each other, the most there are."""
    out, back = defaultdict(list), defaultdict(list)
    for a, b in links:
        out[a].append(b)
        back[b].append(a)

    def reached(start, ways):
        seen, stack = {start}, [start]
        while stack:
            new = [n for n in ways[stack.pop()] if n not in seen]
            seen.update(new)
            stack += new
        return seen

    left, best = set(out) | set(back), set()
    while len(left) > len(best):
        start = next(iter(left))
        group = reached(start, out) & reached(start, back)
        best = max(best, group, key=len)
        left -= group
    return {k: v for k, v in links.items() if k[0] in best and k[1] in best}


def split(nodes, links):
    """Roads between junctions, dead ends, and places where the kind of road changes."""
    out, beside = defaultdict(list), defaultdict(set)
    for a, b in links:
        out[a].append(b)
        beside[a].add(b)
        beside[b].add(a)

    def sort(a, b):
        return (b, a) in links, max(nodes[a].kind, nodes[b].kind), links[a, b]

    def goes_on(a, b):
        """The link after a link; none at a junction."""
        if len(beside[b]) != 2:
            return None
        c = next(n for n in beside[b] if n != a)
        return c if (b, c) in links and sort(b, c) == sort(a, b) else None

    into = {(b, goes_on(a, b)) for a, b in links}
    roads, seen = [], set()

    def follow(a, b):
        way = [a, b]
        seen.add((a, b))
        while (c := goes_on(*way[-2:])) and (way[-1], c) not in seen:
            way.append(c)
            seen.add((way[-2], c))
        both, kind, change = sort(a, b)
        if both:
            seen.update((q, p) for p, q in zip(way, way[1:]))
        names = Counter(nodes[n].street for n in way if nodes[n].street)
        roads.append(Road(way, both, kind, change, names.most_common(1)[0][0] if names else 0))

    for link in sorted(links):
        if link not in into and link not in seen:
            follow(*link)
    # Rings with no junction.
    for link in sorted(links):
        if link not in seen:
            follow(*link)
    return roads


def places(points):
    """Every STEP m along a line, and its end."""
    along = [0.0]
    for a, b in zip(points, points[1:]):
        along.append(along[-1] + math.dist(a, b))
    found, i = [], 0
    count = max(1, round(along[-1] / STEP))
    for k in range(count + 1):
        at = along[-1] * k / count
        while i < len(points) - 2 and along[i + 1] < at:
            i += 1
        part = (at - along[i]) / max(1e-6, along[i + 1] - along[i])
        found.append(tuple(a + (b - a) * part for a, b in zip(points[i], points[i + 1])))
    return found, along[-1] / count


def time(points, kind):
    """Seconds to drive a line, braking for its curves; it's entered and left at speed."""
    line, step = places(points)
    top, reach = SPEED[kind] / 3.6, max(1, round(BEND / max(step, .1)))
    speeds = []
    for i in range(len(line)):
        k = min(reach, i, len(line) - 1 - i)
        speed = top
        if k:
            a, b, c = line[i - k], line[i], line[i + k]
            turn = abs((math.atan2(c[1] - b[1], c[0] - b[0]) - math.atan2(b[1] - a[1], b[0] - a[0]) + math.pi) % math.tau - math.pi)
            speed = min(top, math.sqrt(SIDEWAYS * k * step / max(1e-4, turn)))
        speeds.append(max(5.0, speed))
    for i in range(1, len(speeds)):
        speeds[i] = min(speeds[i], math.sqrt(speeds[i - 1] ** 2 + 2 * SPEED_UP * step))
    for i in range(len(speeds) - 2, -1, -1):
        speeds[i] = min(speeds[i], math.sqrt(speeds[i + 1] ** 2 + 2 * BRAKE * step))
    return sum(2 * step / (a + b) for a, b in zip(speeds, speeds[1:]))


def thin(points):
    """Douglas-Peucker."""
    kept, parts = {0, len(points) - 1}, [(0, len(points) - 1)]
    while parts:
        i, j = parts.pop()
        a, b = points[i], points[j]
        length = math.dist(a, b)

        def off(p):
            part = max(0, min(1, sum((q - u) * (v - u) for q, u, v in zip(p, a, b)) / max(1e-6, length * length)))
            return math.dist(p, [u + (v - u) * part for u, v in zip(a, b)])

        far = max(range(i + 1, j), key=lambda k: off(points[k]), default=None)
        if far is not None and off(points[far]) > OFF:
            kept.add(far)
            parts += [(i, far), (far, j)]
    return [points[k] for k in sorted(kept)]


def write(nodes, roads, path):
    junctions = {}
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for i, road in enumerate(roads):
            points = [nodes[n].p for n in road.nodes]
            ends = [junctions.setdefault(n, len(junctions)) for n in (road.nodes[0], road.nodes[-1])]
            back = f"{time(points[::-1], road.kind):.2f}" if road.both else "0"
            f.write(f"road,{i},{ends[0]},{ends[1]},{road.kind},{int(road.change)},{time(points, road.kind):.2f},{back},{road.street:08x}\n")
            f.write(",".join(f"{round(v, 1):g}" for p in thin(points) for v in p) + "\n")
    return len(junctions)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("ynd")
    parser.add_argument("out")
    args = parser.parse_args()
    nodes, links = read(args.ynd)
    kept = connected(links)
    roads = split(nodes, kept)
    count = write(nodes, roads, args.out)
    km = lambda some: sum(math.dist(nodes[a].p, nodes[b].p) for a, b in some) / 1000
    print(f"{len(roads)} roads, {count} junctions, {km(kept):.0f} of {km(links):.0f} km with each direction of travel counted, {Path(args.out).stat().st_size / 1024:.0f} KB")


if __name__ == "__main__":
    main()
