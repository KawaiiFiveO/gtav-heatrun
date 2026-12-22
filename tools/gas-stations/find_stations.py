"""Finds gas stations in the game's map files by their pumps, and the road node nearest to each.

usage: find_stations.py <map folder> <ynd folder> <stations file>

The map folder has .ymap files exported with OpenIV: base/ from the game's archives, and update/ from update.rpf.
The .ynd files are those build_road_map.py reads.

Stations file, a line per station, from north to south:
    <x>,<y>,<z>,<node x>,<node y>,<node z>
"""
import argparse
import math
import re
import struct
import sys
import zlib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "road-map"))
from build_road_map import read_nodes

PUMPS = ("prop_gas_pump_1a", "prop_gas_pump_1b", "prop_gas_pump_1c", "prop_gas_pump_1d", "prop_gas_pump_old2", "prop_gas_pump_old3", "prop_vintage_pump")
APART = 30            # pumps up to this far from the next are one station, m
# Pumps that aren't at a gas station, such as those of the helipad and the docks.
SKIP = ((155, 6630), (-1629, -800), (-765, -1434), (-705, -1465), (1246, -1485), (-66, -2532))
SKIP_REACH = 15       # m
ENTITY = 128          # size of CEntityDef


def joaat(name):
    h = 0
    for c in name.encode():
        h = (h + c) * 1025 & 0xFFFFFFFF
        h ^= h >> 6
    h = h * 9 & 0xFFFFFFFF
    h ^= h >> 11
    return h * 32769 & 0xFFFFFFFF


PUMP_HASHES = {joaat(name) for name in PUMPS}


def map_files(folder):
    """Map files, with those from the update in place of the base ones; OpenIV numbers files of the same name: name(1).ymap."""
    name = lambda path: re.sub(r"\(\d+\)$", "", path.stem).lower()
    base, update = (sorted((Path(folder) / part).glob("*.ymap")) for part in ("base", "update"))
    if not base or not update:
        sys.exit(f"no .ymap files in base/ or update/ of {folder}")
    replaced = set(map(name, update))
    return [path for path in base if name(path) not in replaced] + update


def read_pumps(path):
    """Places of the pumps in a map file; None if it isn't a compiled one."""
    raw = path.read_bytes()
    if raw[:4] != b"RSC7":
        return None
    data = zlib.decompressobj(-15).decompress(raw[16:])
    blocks, = struct.unpack_from("<Q", data, 0x30)
    count, = struct.unpack_from("<H", data, 0x4C)
    pumps = []
    for i in range(count):
        kind, length, start = struct.unpack_from("<IIQ", data, (blocks & 0xFFFFFFF) + 16 * i)
        if kind == joaat("CEntityDef"):
            start &= 0xFFFFFFF
            for at in range(start, start + length, ENTITY):
                if struct.unpack_from("<I", data, at + 8)[0] in PUMP_HASHES:
                    pumps.append(struct.unpack_from("<3f", data, at + 32))
    return pumps


def group(pumps):
    """Middles of groups of pumps, from north to south."""
    left, middles = sorted(set(pumps)), []
    while left:
        station = [left.pop()]
        for pump in station:
            near = [p for p in left if math.dist(p, pump) <= APART]
            left = [p for p in left if p not in near]
            station += near
        middles.append(tuple(sum(axis) / len(station) for axis in zip(*station)))
    return sorted(middles, key=lambda p: -p[1])


def is_skipped(middle):
    return any(math.dist(middle[:2], place) <= SKIP_REACH for place in SKIP)


def nearest_node(place, nodes, links):
    """The nearest node that can be driven to or from."""
    return min((nodes[n].p for link in links for n in link), key=lambda p: math.dist(p, place))


def find(map_folder, ynd_folder):
    """Stations, each with its nearest node, and the groups of pumps left out."""
    pumps, unread = [], []
    for path in map_files(map_folder):
        found = read_pumps(path)
        if found is None:
            unread.append(path.name)
        else:
            pumps += found
    if unread:
        print(f"not compiled map files, left out: {', '.join(unread)}")
    nodes, links = read_nodes(ynd_folder)
    groups = group(pumps)
    return [(m, nearest_node(m, nodes, links)) for m in groups if not is_skipped(m)], [m for m in groups if is_skipped(m)]


def write(stations, path):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for middle, node in stations:
            f.write(",".join(f"{v:.2f}" for v in (*middle, *node)) + "\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("maps")
    parser.add_argument("ynd")
    parser.add_argument("out")
    args = parser.parse_args()
    stations, skipped = find(args.maps, args.ynd)
    write(stations, args.out)
    for x, y, _ in skipped:
        print(f"not a gas station, left out: pumps at {x:.0f}, {y:.0f}")
    print(f"{len(stations)} stations, up to {max(math.dist(*s) for s in stations):.0f} m from their nodes")


if __name__ == "__main__":
    main()
