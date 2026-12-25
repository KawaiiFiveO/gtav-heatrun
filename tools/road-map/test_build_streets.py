"""Checks build_streets.py on made-up roads, and on the game's if given: python test_build_streets.py [<ynd folder>]"""
import math
import sys
import tempfile
from pathlib import Path

import build_streets as m


def made_up():
    """A street with a bend from a dead end to a crossing, a one-way ring from there, and a road that leads away for good."""
    nodes, links = {}, {}

    def road(points, names, both, kind=m.STREET, street=1):
        for p, n in zip(points, names):
            nodes.setdefault(n, m.Node((*p, 0.0), street, kind))
        for a, b in zip(names, names[1:]):
            links[a, b] = False
            if both:
                links[b, a] = False

    road([(0, 0), (0, 50), (0, 100), (50, 100), (100, 100)], ["end", "a", "b", "c", "crossing"], True)
    road([(100, 100), (200, 100), (200, 200), (100, 200), (100, 100)], ["crossing", "d", "e", "f", "crossing"], False, street=2)
    road([(100, 100), (100, 0), (100, -100)], ["crossing", "g", "away"], False)
    return nodes, links


def check_roads(nodes, links, roads):
    driven = [(a, b) for r in roads for a, b in zip(r.nodes, r.nodes[1:])]
    driven += [(b, a) for r in roads if r.both for a, b in zip(r.nodes, r.nodes[1:])]
    assert sorted(driven) == sorted(links), "a link is in no road, or in two"


def test_made_up():
    nodes, links = made_up()
    kept = m.connected(links)
    assert not any("away" in link or "g" in link for link in kept), "a road with no way back is there"
    roads = m.split(nodes, kept)
    check_roads(nodes, kept, roads)
    assert sorted((len(r.nodes), r.both, r.street) for r in roads) == [(5, False, 2), (5, True, 1)]
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "streets.csv"
        assert m.write(nodes, roads, path) == 2
        lines = path.read_text(encoding="utf-8").splitlines()
        assert len(lines) == 4 and lines[0].startswith("road,0,") and b"\r" not in path.read_bytes()


def test_times():
    straight = [(100.0 * i, 0.0, 0.0) for i in range(11)]
    assert abs(m.time(straight, m.FREEWAY) - 1000 / (m.SPEED[m.FREEWAY] / 3.6)) < .1
    assert m.time(straight, m.ALLEY) > 3 * m.time(straight, m.FREEWAY)
    curve = [(60 * math.sin(a / 10), 60 - 60 * math.cos(a / 10), 0.0) for a in range(32)]
    slow = m.time(curve, m.FREEWAY)
    assert slow > 1.8 * 60 * 3.1 / (m.SPEED[m.FREEWAY] / 3.6), "no braking for a curve"
    assert m.time(curve, m.ALLEY) < 60 * 3.1 / (m.SPEED[m.ALLEY] / 3.6) * 1.2


def test_thin():
    points = [(float(i), 0.0 if i < 50 else float(i - 50), 0.0) for i in range(100)]
    assert m.thin(points) == [points[0], points[50], points[99]] or len(m.thin(points)) <= 4
    assert m.thin(points)[0] == points[0] and m.thin(points)[-1] == points[-1]


def test_game(folder):
    nodes, links = m.read(folder)
    kept = m.connected(links)
    assert len(kept) > .95 * len(links)
    check_roads(nodes, kept, m.split(nodes, kept))


if __name__ == "__main__":
    test_made_up()
    test_times()
    test_thin()
    if len(sys.argv) > 1:
        test_game(sys.argv[1])
    print("ok")
