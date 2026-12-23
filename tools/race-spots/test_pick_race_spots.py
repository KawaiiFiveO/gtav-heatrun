"""Checks pick_race_spots.py on a made-up loop of freeway: python test_pick_race_spots.py"""
import math

import pick_race_spots as p


def loop(radius, back, count=400):
    """A one-way loop; the other direction runs back, wider."""
    points = [(radius * math.cos(a), radius * math.sin(a), 0.0) for a in (2 * math.pi * i / count * (-1 if back else 1) for i in range(count + 1))]
    return {"highway": True, "change": False, "next": [1 if back else 0], "points": points, "length": sum(math.dist(a, b) for a, b in zip(points, points[1:]))}


ROADS = [loop(3000, False), loop(3020, True)]


def test_places_are_between_the_directions_and_spread_out():
    spots = p.pick(ROADS, [])
    assert len(spots) == p.AROUND
    assert all(3000 < math.hypot(*s[:2]) < 3020 for s in spots)
    assert min(p.flat(a, b) for i, a in enumerate(spots) for b in spots[:i]) > 1000


def test_away_from_forks_and_stations():
    station = (0.0, 3010.0, 0.0)
    for s, fork in p.candidates(ROADS, [station]):
        assert p.flat(s, station) > p.STATION - 20
        assert fork >= p.CITY_FORK


def test_none_on_one_way_or_short_roads():
    assert not list(p.candidates(ROADS[:1], []))
    short = [{**r, "next": [], "length": 3000.0} for r in ROADS]
    assert not list(p.candidates(short, []))


if __name__ == "__main__":
    for name, test in list(globals().items()):
        if name.startswith("test_"):
            test()
            print("passed", name)
