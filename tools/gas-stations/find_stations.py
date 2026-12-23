"""Finds gas stations in the game's map files by their pumps, Los Santos Customs garages by their interiors, and the road
node nearest to each.

usage: find_stations.py <map folder> <ynd folder> <stations file>

The map folder has .ymap files exported with OpenIV: base/ from the game's archives, and update/ from update.rpf.
The .ynd files are those build_road_map.py reads.

Stations file, a line per place, gas stations first, each kind from north to south; garages are at their doors:
    <x>,<y>,<z>,<node x>,<node y>,<node z>,<gas or customs>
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
# Interiors of the garages, and the middle of their doors from the interior's place, before its turn, m.
GARAGES = {"v_carmod": (7.23, -11.59), "v_carmod3": (-3.52, -3.29), "v_lockup": (-8.91, -18.31)}
SAME = 5              # copies of a garage are up to this far apart, m
ENTITY, INTERIOR = 128, 160     # sizes of CEntityDef and CMloInstanceDef


def joaat(name):
    h = 0
    for c in name.encode():
        h = (h + c) * 1025 & 0xFFFFFFFF
        h ^= h >> 6
    h = h * 9 & 0xFFFFFFFF
    h ^= h >> 11
    return h * 32769 & 0xFFFFFFFF


PUMP_HASHES = {joaat(name) for name in PUMPS}
GARAGE_HASHES = {joaat(name): door for name, door in GARAGES.items()}


def map_files(folder):
    """Map files, with those from the update in place of the base ones; OpenIV numbers files of the same name: name(1).ymap."""
    name = lambda path: re.sub(r"\(\d+\)$", "", path.stem).lower()
    base, update = (sorted((Path(folder) / part).glob("*.ymap")) for part in ("base", "update"))
    if not base or not update:
        sys.exit(f"no .ymap files in base/ or update/ of {folder}")
    replaced = set(map(name, update))
    return [path for path in base if name(path) not in replaced] + update


def door_of(place, z, w, door):
    """A door's place, by the interior's and the z and w of its rotation."""
    turn = 2 * math.atan2(z, w)
    x, y = door
    return place[0] + x * math.cos(turn) - y * math.sin(turn), place[1] + x * math.sin(turn) + y * math.cos(turn), place[2]


def read_places(path):
    """Places of the pumps, and of the garages' doors, in a map file; None if it isn't a compiled one."""
    raw = path.read_bytes()
    if raw[:4] != b"RSC7":
        return None
    data = zlib.decompressobj(-15).decompress(raw[16:])
    blocks, = struct.unpack_from("<Q", data, 0x30)
    count, = struct.unpack_from("<H", data, 0x4C)
    pumps, doors = [], []
    for i in range(count):
        kind, length, start = struct.unpack_from("<IIQ", data, (blocks & 0xFFFFFFF) + 16 * i)
        if kind == joaat("CEntityDef"):
            start &= 0xFFFFFFF
            for at in range(start, start + length, ENTITY):
                if struct.unpack_from("<I", data, at + 8)[0] in PUMP_HASHES:
                    pumps.append(struct.unpack_from("<3f", data, at + 32))
        elif kind == joaat("CMloInstanceDef"):
            start &= 0xFFFFFFF
            for at in range(start, start + length, INTERIOR):
                door = GARAGE_HASHES.get(struct.unpack_from("<I", data, at + 8)[0])
                if door:
                    place, turn = struct.unpack_from("<3f", data, at + 32), struct.unpack_from("<4f", data, at + 48)
                    doors.append(door_of(place, turn[2], turn[3], door))
    return pumps, doors


def single(doors):
    """Each door once, from north to south."""
    found = []
    for door in doors:
        if all(math.dist(door, other) > SAME for other in found):
            found.append(door)
    return sorted(found, key=lambda p: -p[1])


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
    """Stations and garages, each with its nearest node, and the groups of pumps left out."""
    pumps, doors, unread = [], [], []
    for path in map_files(map_folder):
        found = read_places(path)
        if found is None:
            unread.append(path.name)
        else:
            pumps += found[0]
            doors += found[1]
    if unread:
        print(f"not compiled map files, left out: {', '.join(unread)}")
    nodes, links = read_nodes(ynd_folder)
    groups = group(pumps)
    beside = lambda places: [(p, nearest_node(p, nodes, links)) for p in places]
    return beside(m for m in groups if not is_skipped(m)), beside(single(doors)), [m for m in groups if is_skipped(m)]


def write(stations, garages, path):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for kind, places in (("gas", stations), ("customs", garages)):
            for middle, node in places:
                f.write(",".join(f"{v:.2f}" for v in (*middle, *node)) + f",{kind}\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("maps")
    parser.add_argument("ynd")
    parser.add_argument("out")
    args = parser.parse_args()
    stations, garages, skipped = find(args.maps, args.ynd)
    write(stations, garages, args.out)
    for x, y, _ in skipped:
        print(f"not a gas station, left out: pumps at {x:.0f}, {y:.0f}")
    print(f"{len(stations)} stations and {len(garages)} garages, up to {max(math.dist(*s) for s in stations + garages):.0f} m from their nodes")


if __name__ == "__main__":
    main()
