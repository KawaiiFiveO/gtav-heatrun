"""Checks build_road_map.py on made-up roads, and on the game's if given: python test_road_map.py [<ynd folder> <recorded roads>]"""
import math
import sys
from types import SimpleNamespace

import numpy as np

import build_road_map as m
import shortcuts


def made_up():
    """Two freeways side by side in the same direction that loop back, with a row of lane changes, an exit to a dead end, and a median crossing."""
    nodes, links = {}, {}

    def road(name, points, highway=True, closed=False):
        for i, (x, y) in enumerate(points):
            nodes[name, i] = m.Node((x, y, 0.0), 1, highway)
        for i in range(len(points) - (not closed)):
            links[(name, i), (name, (i + 1) % len(points))] = m.Link(2, 0, False, 0)

    def ring(radius, n=200, way=1):
        return [(radius * math.cos(way * i * math.tau / n), radius * math.sin(way * i * math.tau / n)) for i in range(n)]

    road("inner", ring(600), closed=True)
    road("outer", ring(612), closed=True)
    road("oncoming", ring(640, way=-1), closed=True)
    for i in range(20, 30):
        links[("inner", i), ("outer", i + 1)] = m.Link(1, 0, True, 0)
        links[("outer", i), ("inner", i + 1)] = m.Link(1, 0, True, 0)
    road("exit", [(612 * math.cos(1.9) - 15 * i, 612 * math.sin(1.9) - 8 * i) for i in range(1, 20)])
    links[("outer", 60), ("exit", 0)] = m.Link(1, 0, False, 0)
    return nodes, links


def check_map(roads, moves, found, following):
    links = set(moves)
    assert links and all(moves.values()), "a road ends"
    assert set(m.network(moves)) == links, "a road can't be reached"
    assert sorted(link for road in found for link in road) == sorted(links), "a link is in no road, or in two"
    assert all(following), "a road has none after it"
    for road, ahead in zip(found, following):
        assert all(a[1] == b[0] for a, b in zip(road, road[1:])), "a road has a gap"
        assert all(found[n][0][0] == road[-1][1] for n in ahead), "the next road starts elsewhere"
    for a, ahead in moves.items():
        for b in ahead:
            assert b != a[::-1] and roads.turn(a, b[1]) <= m.CORNER, "a turn back"


def build(nodes, links, recorded=None):
    roads = m.Roads(nodes, links)
    moves = m.choose(roads, recorded or {})
    found, following = m.split(moves)
    check_map(roads, moves, found, following)
    return roads, moves, found, following


def test_made_up():
    roads, moves, _, _ = build(*made_up())
    names = {link[0][0] for link in moves}
    assert names == {"inner", "outer"}, names
    changes = [link for link in moves if roads.links[link].shortcut]
    assert sorted((a[0], b[0]) for a, b in changes) == [("inner", "outer"), ("outer", "inner")], changes


def test_gap():
    """A stretch with no highway flag is joined; a street corner isn't taken at speed."""
    n = 300
    nodes = {i: m.Node((900 * math.cos(i * math.tau / n), 900 * math.sin(i * math.tau / n), 0.0), 1, not 50 < i < 60) for i in range(n)}
    links = {(i, (i + 1) % n): m.Link(2, 0, False, 0) for i in range(n)}
    _, moves, found, _ = build(nodes, links)
    assert len(moves) == n and len(found) == 1
    corner = {0: (0, 0), 1: (50, 0), 2: (100, 0), 3: (100, 50), 4: (100, 100), 5: (150, 5)}
    roads = m.Roads({k: m.Node((*p, 0.0), 1, True) for k, p in corner.items()}, {l: m.Link(1, 0, False, 0) for l in [(0, 1), (1, 2), (2, 3), (3, 4), (2, 5)]})
    assert roads.next((1, 2)) == [(2, 5)]


def test_turn_back():
    """A lot beside a two-way highway isn't a way to turn around."""
    nodes = {("east", i): m.Node((10.0 * i, 0.0, 0.0), 1, True) for i in range(119)}
    nodes.update({("lot", i): m.Node((*p, 0.0), 1, False) for i, p in enumerate([(587, 10), (576, 10), (576, 45)])})
    ring = [(1180 + 300 * math.sin(a), 300 - 300 * math.cos(a)) for a in (i * math.pi / 40 for i in range(1, 40))]
    links = {(("east", i), ("east", i + 1)): m.Link(1, 1, False, 0) for i in range(118)}
    links.update({(b, a): link for (a, b), link in links.items()})
    for name, start, end, flip in (("far", ("east", 118), ("east", 118), 1), ("near", ("east", 0), ("east", 0), -1)):
        # A balloon at each end, for a way on that's no turn back.
        points = [(x if flip > 0 else 1180 - x, y if flip > 0 else -y) for x, y in ring + [(1180 - 10 * i, 600 - 15 * i) for i in range(1, 36)]]
        nodes.update({(name, i): m.Node((*p, 0.0), 1, True) for i, p in enumerate(points)})
        links.update({((name, i), (name, i + 1)): m.Link(1, 0, False, 0) for i in range(len(points) - 1)})
        links[start, (name, 0)] = m.Link(1, 0, False, 0)
        links[(name, len(points) - 1), end] = m.Link(1, 0, False, 0)
    for a, b in ((("east", 60), ("lot", 0)), (("lot", 0), ("lot", 1)), (("lot", 1), ("east", 57)), (("lot", 2), ("lot", 1))):
        links[a, b] = m.Link(1, 0, False, 0)
    roads = m.Roads(nodes, links)
    highways = {link for link in links if roads.is_highway(link)}
    back = [bends for _, bends, way in m.find_joins(roads, highways) if way[0] == (("east", 61), ("east", 60)) and way[-1] == (("east", 57), ("east", 58))]
    assert back and min(back) > 2 * m.GENTLE, back


def test_shortcut():
    """A street beside a freeway with nodes far apart, and no link over the junction halfway."""
    nodes = {("freeway", i): m.Node((120.0 * i, 0.0, 0.0), 1, True) for i in range(12)}
    nodes.update({("street", i): m.Node((400.0 + 20 * i, -40.0, 0.0), 1, False) for i in range(21)})
    links = {((name, i), (name, i + 1)): m.Link(1, 0, False, 0) for name, n in (("freeway", 11), ("street", 20)) for i in range(n) if (name, i) != ("street", 10)}
    links[("freeway", 2), ("street", 0)] = links[("street", 20), ("freeway", 8)] = m.Link(1, 0, False, 0)
    roads = m.Roads(nodes, links)
    moves = {link: {(link[1], (link[1][0], link[1][1] + 1))} & links.keys() for link in links if link[0][0] == link[1][0] == "freeway"}
    x = np.arange(0, 1300, 4.0)
    y = np.interp(x, [240, 400, 800, 960], [0, -40, -40, 0])
    run = SimpleNamespace(x=x, y=y, z=np.zeros(len(x)), n=len(x), vx=np.full(len(x), 50.0), vy=np.gradient(y) / 4 * 50)
    first, last = np.flatnonzero(np.abs(y) > shortcuts.ON)[[0, -1]] + [-1, 1]
    way, over = shortcuts.match(roads, moves, run, first, last)
    assert way[0][1] == ("freeway", 2) and way[-1][0] == ("freeway", 8), way
    assert all(a[1] == b[0] for a, b in zip(way, way[1:])) and [link for link in way if link in over] == [(("street", 10), ("street", 11))], way
    assert shortcuts.pointless(roads, moves, way, run, first, last) is None
    run.vx[last] = -50
    run.x = x / 4
    assert shortcuts.pointless(roads, moves, way, run, first, last) == "turns around"


def direction(roads, a, b):
    (ax, ay, _), (bx, by, _) = roads.nodes[a].p, roads.nodes[b].p
    length = math.hypot(bx - ax, by - ay) or 1
    return (bx - ax) / length, (by - ay) / length


def test_game(folder, recorded):
    recorded = m.read_recorded(recorded)
    roads, moves, _, _ = build(*m.read_nodes(folder), recorded)
    assert not any(roads.links[link].shortcut and roads.links[link].oncoming for link in moves)
    highway = [link for link in roads.links if roads.is_highway(link) and not roads.links[link].shortcut]
    share = sum(roads.length(link) for link in highway if link in moves) / sum(map(roads.length, highway))
    assert share > 0.85, share
    along = m.read_places([(*roads.nodes[b].p, *direction(roads, a, b)) for a, b in moves])
    places = [p for square in recorded.values() for p in square]
    missed = sum(not m.beside(p[:3], p[3:], along, 25) for p in places) / len(places)
    assert missed < 0.02, missed


if __name__ == "__main__":
    test_made_up()
    test_gap()
    test_turn_back()
    test_shortcut()
    if len(sys.argv) > 1:
        test_game(*sys.argv[1:3])
    print("ok")
