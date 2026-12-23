"""Checks find_stations.py on made-up map files, and on the game's if given: python test_find_stations.py [<map folder> <ynd folder>]"""
import math
import struct
import sys
import tempfile
import zlib
from pathlib import Path

import find_stations as f
from build_road_map import Link, Node


def ymap(*entities, interior=None):
    """A compiled map file with a block of another kind, or an interior: model, place, and z and w of its rotation; then a block of entities: model and place."""
    other = struct.pack("<8xI20x3f4x4f96x", f.joaat(interior[0]), *interior[1], 0.0, 0.0, *interior[2]) if interior else bytes(48)
    block = b"".join(struct.pack("<8xI20x3f84x", f.joaat(model), *place) for model, place in entities)
    start = 0x70 + 32
    table = struct.pack("<IIQ", f.joaat("CMloInstanceDef" if interior else "CMapData"), len(other), 0x50000000 + start)
    table += struct.pack("<IIQ", f.joaat("CEntityDef"), len(block), 0x50000000 + start + len(other))
    head = bytearray(0x70)
    struct.pack_into("<Q", head, 0x30, 0x50000070)
    struct.pack_into("<H", head, 0x4C, 2)
    pack = zlib.compressobj(wbits=-15)
    return b"RSC7" + bytes(12) + pack.compress(bytes(head) + table + other + block) + pack.flush()


def test_hash():
    assert f.joaat("adder") == 0xB779A091


def test_files():
    """Pumps are told from other models, and files from the update replace all base copies."""
    pump, moved = ("prop_gas_pump_1a", (10.0, 20.0, 30.0)), ("prop_vintage_pump", (50.0, 60.0, 70.0))
    with tempfile.TemporaryDirectory() as folder:
        folder = Path(folder)
        for name, data in {"base/town.ymap": ymap(pump, ("prop_bench_01a", (1.0, 2.0, 3.0))), "base/desert.ymap": ymap(pump), "base/desert(1).ymap": ymap(pump),
                           "update/desert.ymap": ymap(moved), "base/source.ymap": b"PSIN" + bytes(20)}.items():
            (folder / name).parent.mkdir(exist_ok=True)
            (folder / name).write_bytes(data)
        found = {path.relative_to(folder).as_posix(): f.read_places(path) for path in f.map_files(folder)}
    assert found == {"base/town.ymap": ([pump[1]], []), "update/desert.ymap": ([moved[1]], []), "base/source.ymap": None}, found


def test_garage():
    """A garage's door turns with its interior, and copies count once."""
    x, y = f.GARAGES["v_carmod"]
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "garage.ymap"
        path.write_bytes(ymap(interior=("v_carmod", (100.0, 200.0, 30.0), (math.sin(math.pi / 4), math.cos(math.pi / 4)))))
        pumps, doors = f.read_places(path)
    assert not pumps and len(doors) == 1 and math.dist(doors[0], (100 - y, 200 + x, 30)) < 0.01, doors
    assert f.single(doors * 2 + [(0.0, 900.0, 0.0)]) == [(0.0, 900.0, 0.0), doors[0]]


def test_group():
    """A row of pumps longer than APART is one station; copies of a pump count once."""
    row = [(25.0 * i, 0.0, 0.0) for i in range(3)]
    assert f.group(row + row[:1] + [(0.0, 100.0, 0.0)]) == [(0.0, 100.0, 0.0), (25.0, 0.0, 0.0)]


def test_nearest_node():
    """The nearest by height too, and not one with no links."""
    places = {"bridge": (0, 0, 20), "street": (10, 0, 0), "next": (30, 0, 0), "lone": (1, 0, 0)}
    nodes = {name: Node(place, 0, False) for name, place in places.items()}
    links = {("bridge", "next"): Link(1, 0, False, 0), ("next", "street"): Link(1, 0, False, 0)}
    assert f.nearest_node((0, 0, 0), nodes, links) == places["street"]


def test_game(maps, ynd):
    stations, garages, skipped = f.find(maps, ynd)
    assert (len(stations), len(garages)) == (27, 5), (len(stations), len(garages))
    assert len(skipped) == len(f.SKIP), skipped
    assert all(math.dist(middle, node) < 25 for middle, node in stations + garages)


if __name__ == "__main__":
    test_hash()
    test_files()
    test_garage()
    test_group()
    test_nearest_node()
    if len(sys.argv) > 1:
        test_game(*sys.argv[1:3])
    print("ok")
