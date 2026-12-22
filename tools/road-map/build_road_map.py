"""Builds the road map that rivals plan routes on from the game's road nodes: freeways, and the ramps that join them.

usage: build_road_map.py <ynd folder> <recorded roads> <road map file> [--shortcuts <recordings> <edges> <shortcuts file>]
                         [--pictures <folder>] [--stations <stations file>]

The .ynd files are from update.rpf/x64/levels/gta5/paths.rpf, exported with OpenIV. Recorded roads are RivalCars/roads.csv;
ramps along them are kept. Every road in the map leads to another, and every road can be reached from every other.
Recordings with shortcuts are drives that leave the map's roads for city streets and come back; their streets are added,
and the lines driven are written to the shortcuts file. Edges are the road edges recorded with them. Pictures need Pillow.
Stations are drawn on the pictures; their file is from tools/gas-stations/find_stations.py.

Road map file, a block per road, each in one direction of travel:
    road,<number>,<nodes>,<highway, 0 or 1>,<lane change, 0 or 1>,<shortcut, 0 or 1>,<street name hashes>
    next,<numbers of the roads that start at its end>
    <x>,<y>,<z>,<lanes>,<oncoming lanes>,<median, m>    a line per node, with the lanes of the link before it
"""
import argparse
import heapq
import math
import re
import struct
import sys
import zlib
from collections import Counter, defaultdict, namedtuple
from pathlib import Path

HIGHWAY = 64          # node flag
SHORTCUT = 2          # link flag: a lane change between roads side by side; across the median when it runs both ways
SOUTH = -4000         # nodes south of this are North Yankton's and Cayo Perico's
CHORD = 30            # m before and after a node over which a turn is measured; lane changes jump sideways at single nodes
MAX_TURN = 60         # deg; a street corner is 90
CORNER = 130          # sharpest turn of a join, deg
MAX_ANGLE = 75        # between two links at a node, deg
MAX_JOIN = 2500       # highest cost of a way over other roads from one highway to the next, m
JOINS = 6             # joins tried from each place that leaves a highway
DETOUR, STRETCH = 1500, 3     # a join is tried if the way without it is over DETOUR m + STRETCH times its cost
CROSSING = 40         # cost of a place where other roads cross a join, m
EASY, GENTLE = 500, 30        # a join is kept for the way it saves up to this cost, and this much of it for bends
WORTH = 4             # others are kept for the highways they reach: over their cost, or WORTH times it with street corners, or
                      # when they return to the road they left
BESIDE, SQUARE = 12, 25       # m from a recorded road to be along it, and squares for looking up places
NEAR = 800            # road before and after a join, to tell if it returns, m
APART = 600           # of the lane changes between the same two roads this close, one is kept, m
SPARE = 240           # most road that can go with a lane change left out, m

Node = namedtuple("Node", "p street highway")
Link = namedtuple("Link", "lanes oncoming shortcut median")


def read_nodes(folder):
    """Vehicle nodes, and the links between them that can be driven, each in one direction."""
    nodes, links = {}, {}
    files = sorted(Path(folder).glob("*.ynd"))
    if not files:
        sys.exit(f"no .ynd files in {folder}")
    for path in files:
        raw = path.read_bytes()
        if raw[:4] != b"RSC7":
            sys.exit(f"{path.name} isn't an extracted resource")
        data = zlib.decompressobj(-15).decompress(raw[16:])
        _, vehicle = struct.unpack_from("<II", data, 0x18)
        node_at, link_at = (struct.unpack_from("<Q", data, o)[0] & 0xFFFFFFF for o in (0x10, 0x28))
        for i in range(vehicle):
            area, number, street, _, first, x, y, _, _, z, flags, count, _, _ = struct.unpack_from("<16xHHIHHhhBBhBBBB", data, node_at + 40 * i)
            if y / 4 < SOUTH:
                continue
            nodes[area, number] = Node((x / 4, y / 4, z / 32), street, bool(flags & HIGHWAY))
            for j in range(first, first + (count >> 3)):
                to_area, to_number, _, median, lanes, _ = struct.unpack_from("<HHBBBB", data, link_at + 8 * j)
                link = Link(lanes >> 5, lanes >> 2 & 7, bool(lanes & SHORTCUT), median >> 4 if median >> 4 < 15 else 0)
                if link.lanes and not (link.shortcut and link.oncoming):
                    links[(area, number), (to_area, to_number)] = link
    return nodes, {k: v for k, v in links.items() if k[0] in nodes and k[1] in nodes}


def read_recorded(path):
    """Places and directions along recorded roads."""
    lines = Path(path).read_text(encoding="utf-8").splitlines()
    return read_places(tuple(map(float, line.split(",")[:5])) for line in lines if line[0] in "-0123456789")


def read_places(places):
    """Places, x, y, z, and direction, by squares of SQUARE m."""
    squares = defaultdict(list)
    for place in places:
        squares[int(place[0] // SQUARE), int(place[1] // SQUARE)].append(place)
    return squares


def beside(point, way, squares, reach):
    """There's a place within reach m, up to SQUARE, that runs the same way."""
    x, y, z = point
    column, row = int(x // SQUARE), int(y // SQUARE)
    return any(math.hypot(p[0] - x, p[1] - y) < reach and abs(p[2] - z) < 6 and way[0] * p[3] + way[1] * p[4] > 0.7 * math.hypot(*way)
               for i in (-1, 0, 1) for j in (-1, 0, 1) for p in squares.get((column + i, row + j), ()))


class Roads:
    """Links as places to be; the next ones are those a car can turn into at speed."""

    def __init__(self, nodes, links):
        self.nodes, self.links = nodes, links
        self.out, self.back = defaultdict(list), defaultdict(list)
        for a, b in links:
            self.out[a].append(b)
            self.back[b].append(a)
        self.chords, self.following = {}, {}

    def length(self, link):
        return math.dist(self.nodes[link[0]].p, self.nodes[link[1]].p)

    def is_recorded(self, link, recorded):
        """Along a recorded road, in its direction."""
        a, b = self.nodes[link[0]].p, self.nodes[link[1]].p
        return beside(b, (b[0] - a[0], b[1] - a[1]), recorded, BESIDE)

    def is_highway(self, link):
        return self.nodes[link[0]].highway and self.nodes[link[1]].highway

    def directions(self, at, to, ways):
        """Directions from a node to the places about CHORD m on, by way of the node to."""
        key = (at, to, ways is self.out)
        if key not in self.chords:
            ends, stack = set(), [(to, self.length((at, to)), at, 0)]
            while stack:
                node, gone, last, steps = stack.pop()
                onward = [n for n in ways[node] if n not in (last, at)]
                if gone >= CHORD or steps > 8 or not onward:
                    ends.add(node)
                    continue
                stack += [(n, gone + self.length((node, n)), node, steps + 1) for n in onward]
            x, y, _ = self.nodes[at].p
            self.chords[key] = [math.atan2(self.nodes[n].p[1] - y, self.nodes[n].p[0] - x) for n in ends]
        return self.chords[key]

    def turn(self, link, to):
        """The least turn from a link to the node after it, deg."""
        behind, ahead = self.directions(link[1], link[0], self.back), self.directions(link[1], to, self.out)
        return min(abs(math.remainder(a - b - math.pi, math.tau)) for a in ahead for b in behind) * 180 / math.pi

    def next(self, link, most=MAX_TURN):
        key = (link, most)
        if key not in self.following:
            self.following[key] = [(link[1], n) for n in self.out[link[1]] if n != link[0] and self.turn(link, n) <= most
                                   and self.angle(link, n) <= max(most, MAX_ANGLE) and not (self.links[link].shortcut and self.links[link[1], n].shortcut)]
        return self.following[key]

    def angle(self, link, to):
        """Turn between two links at the node itself, deg."""
        (ax, ay, _), (bx, by, _), (cx, cy, _) = (self.nodes[n].p for n in (*link, to))
        return abs(math.degrees(math.remainder(math.atan2(cy - by, cx - bx) - math.atan2(by - ay, bx - ax), math.tau)))

    def crossed(self, node):
        return len(set(self.out[node]) | set(self.back[node])) > 2


def bend_cost(roads, links):
    """Cost of the turn at the end of a way, per m: none up to 40 deg, and for a whole turn, 250 m at 90 deg and 1960 m at 180."""
    places, gone = [roads.nodes[links[-1][1]].p], 0.0
    for link in reversed(links):
        gone += roads.length(link)
        if gone >= CHORD * len(places):
            places.append(roads.nodes[link[0]].p)
            if len(places) == 3:
                break
    if len(places) < 3:
        return 0.0
    (cx, cy, _), (bx, by, _), (ax, ay, _) = places
    turn = abs(math.degrees(math.remainder(math.atan2(cy - by, cx - bx) - math.atan2(by - ay, bx - ax), math.tau)))
    return 250 * (max(0.0, turn - 40) / 50) ** 2 / CHORD


def way_length(roads, start, end, moves, limit):
    """Length of the shortest way from one link to another; inf if over the limit."""
    queue, best = [(0.0, start)], {start: 0.0}
    while queue:
        gone, link = heapq.heappop(queue)
        if link == end:
            return gone
        if gone > best[link]:
            continue
        for n in moves.get(link, ()):
            d = gone + roads.length(n)
            if d <= limit and d < best.get(n, math.inf):
                best[n] = d
                heapq.heappush(queue, (d, n))
    return math.inf


def lead_in(roads, start, highways):
    """Highway links up to start, for the turn onto a join."""
    back, gone = [start], 0.0
    while gone < 2 * CHORD:
        before = [(b, back[0][0]) for b in roads.back[back[0][0]] if (b, back[0][0]) in highways and back[0] in roads.next((b, back[0][0]))]
        if not before:
            break
        back.insert(0, min(before, key=lambda b: roads.turn(b, back[0][1])))
        gone += roads.length(back[0])
    return back


def lead_out(roads, way, highways):
    """Cost of the turns onto the highway at the end of a join, m."""
    way, gone, cost = list(way), 0.0, 0.0
    while gone < 2 * CHORD:
        ahead = [n for n in roads.next(way[-1]) if n in highways]
        if not ahead:
            break
        way.append(min(ahead, key=lambda n: roads.angle(way[-1], n[1])))
        gone += roads.length(way[-1])
        cost += roads.length(way[-1]) * bend_cost(roads, way[-30:])
    return cost


def find_joins(roads, highways):
    """Ways over other roads from a highway to the next, cheapest first: cost, its part for bends, and links from the highway's last to the next's first."""
    joins = []
    for start in sorted(highways):
        if all(n in highways for n in roads.next(start, CORNER)):
            continue
        lead = lead_in(roads, start, highways)
        queue, best, before, done, found = [(0.0, 0.0, start)], {start: 0.0}, {}, set(), 0
        while queue and found < JOINS:
            cost, bends, link = heapq.heappop(queue)
            if link in done:
                continue
            done.add(link)
            way, at = [link], link
            while at in before:
                at = before[at]
                way.insert(0, at)
            if link in highways and link != start:
                out = lead_out(roads, lead[:-1] + way, highways)
                joins.append((cost + out, bends + out, way))
                found += 1
                continue
            for n in roads.next(link, CORNER):
                if n in done or (link == start and n in highways):
                    continue
                bend = roads.length(n) * bend_cost(roads, (lead[:-1] + way)[-30:] + [n])
                d = cost + roads.length(n) + bend + CROSSING * (link != start and roads.crossed(link[1]))
                if d <= MAX_JOIN and d < best.get(n, math.inf):
                    best[n], before[n] = d, link
                    heapq.heappush(queue, (d, bends + bend, n))
    return sorted(joins)


def within(roads, link, moves, limit):
    """Links up to limit m on from a link."""
    queue, best = [(0.0, link)], {link: 0.0}
    while queue:
        gone, at = heapq.heappop(queue)
        for n in moves.get(at, ()):
            d = gone + roads.length(n)
            if d <= limit and d < best.get(n, math.inf):
                best[n] = d
                heapq.heappush(queue, (d, n))
    return set(best)


def returns(roads, way, moves):
    """The road that a join leaves already leads to the one it reaches, ahead or behind."""
    back = defaultdict(set)
    for link, ahead in moves.items():
        for n in ahead:
            back[n].add(link)
    ahead = within(roads, way[-1], moves, NEAR)
    return any(within(roads, link, moves, NEAR) & ahead for link in within(roads, way[0], back, NEAR))


def with_ways(moves, ways):
    """Moves from link to link, with those along some ways added."""
    both = {link: set(ahead) for link, ahead in moves.items()}
    for way in ways:
        for a, b in zip(way, way[1:]):
            both.setdefault(a, set()).add(b)
            both.setdefault(b, set())
    return both


def network(moves):
    """The largest set of links that can all be reached from each other, as moves between them."""
    number, low, stack, on, best = {}, {}, [], set(), []
    for root in sorted(moves):
        if root in number:
            continue
        work = [(root, iter(sorted(moves[root])))]
        number[root] = low[root] = len(number)
        stack.append(root)
        on.add(root)
        while work:
            link, ahead = work[-1]
            for n in ahead:
                if n not in number:
                    number[n] = low[n] = len(number)
                    stack.append(n)
                    on.add(n)
                    work.append((n, iter(sorted(moves[n]))))
                    break
                if n in on:
                    low[link] = min(low[link], number[n])
            else:
                work.pop()
                if work:
                    low[work[-1][0]] = min(low[work[-1][0]], low[link])
                if low[link] == number[link]:
                    cut = stack.index(link)
                    piece = stack[cut:]
                    del stack[cut:]
                    on.difference_update(piece)
                    best = max(best, piece, key=len)
    whole = set(best)
    return {link: moves[link] & whole for link in whole}


def choose(roads, recorded):
    """The map's moves: along highways, and over the joins worth their cost; with one lane change per row."""
    own, joins = choose_joins(roads, recorded)
    return thin(roads, network(with_ways(own, [way for _, _, way in joins])))


def choose_joins(roads, recorded):
    """Moves along highways alone, and the joins that are recorded or worth their cost."""
    highways = {link for link in roads.links if roads.is_highway(link)}
    own = {link: {n for n in roads.next(link) if n in highways} for link in highways}
    reach = lambda some: sum(roads.length(link) for link in some if link in highways)
    moves, added, kept = own, [], []
    for cost, bends, way in find_joins(roads, highways):
        limit = DETOUR + STRETCH * cost
        if way_length(roads, way[0], way[-1], moves, limit) > limit:
            if sum(roads.is_recorded(link, recorded) for link in way) >= 0.8 * len(way):
                kept.append(way)
            moves = with_ways(moves, [way])
            added.append((cost, bends, way))
    whole = network(moves)
    count = None
    while count != len(added):
        count = len(added)
        for join in sorted(added, reverse=True):
            cost, bends, way = join
            if way in kept:
                continue
            rest = with_ways(own, [j[2] for j in added if j is not join])
            worth = WORTH if bends > GENTLE * 2 or returns(roads, way, rest) else 1
            if cost <= EASY and bends <= GENTLE and worth == 1:
                continue
            less = network(rest)
            if reach(whole) - reach(less) <= cost * worth:
                added.remove(join)
                whole = less
    return own, added


def lines(roads, moves):
    """The line of road each link is on, where each link is followed by the one most in line with it, and the place along it."""
    before = defaultdict(list)
    for link, ahead in moves.items():
        for n in ahead:
            before[n].append(link)
    straight = {link: min(ahead, key=lambda n: (roads.links[n].shortcut, roads.angle(link, n[1]), n)) for link, ahead in moves.items() if ahead}
    follows = {a: b for a, b in straight.items() if min(before[b], key=lambda l: (roads.links[l].shortcut, roads.angle(l, b[1]), l)) == a}
    line = {}
    for start in sorted(set(moves) - set(follows.values())) + sorted(moves):
        link, gone = start, 0.0
        while link is not None and link not in line:
            line[link] = start, gone
            gone += roads.length(link)
            link = follows.get(link)
    return line, before


def thin(roads, moves):
    """Leaves one lane change where there's a row of them from one line of road to another."""
    line, before = lines(roads, moves)
    rows = defaultdict(list)
    for link in sorted(moves):
        if roads.links[link].shortcut:
            for a in before[link]:
                for b in moves[link]:
                    rows[line[a][0], line[b][0]].append((line[a][1], link))
    keep, spare = set(), []
    for row in rows.values():
        last = -math.inf
        for at, link in sorted(row):
            if at - last > APART:
                last = at
                keep.add(link)
            else:
                spare.append(link)
    for link in spare:
        if link in moves and link not in keep:
            less = network({a: ahead - {link} for a, ahead in moves.items() if a != link})
            if sum(map(roads.length, moves.keys() - less.keys())) <= SPARE:
                moves = less
    return moves


def split(after):
    """Roads as lists of links, cut where ways part or meet; and for each, the roads that follow."""
    before = defaultdict(list)
    for link, ahead in after.items():
        for n in ahead:
            before[n].append(link)
    on = {link: next(iter(ahead)) for link, ahead in after.items() if len(ahead) == 1 and len(before[next(iter(ahead))]) == 1}
    found, seen = [], set()
    for start in sorted(after.keys() - set(on.values())) or sorted(after)[:1]:
        road, link = [], start
        while link is not None and link not in seen:
            seen.add(link)
            road.append(link)
            link = on.get(link)
        found.append(road)
    place = {road[0]: i for i, road in enumerate(found)}
    return found, [sorted(place[n] for n in after[road[-1]]) for road in found]


def write(roads, found, following, streets, path):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for i, road in enumerate(found):
            names = Counter(roads.nodes[b].street for _, b in road if roads.nodes[b].street)
            highway = sum(map(roads.is_highway, road)) * 2 >= len(road)
            names = ",".join(f"{s:08x}" for s, _ in names.most_common())
            f.write(f"road,{i},{len(road) + 1},{int(highway)},{int(all(roads.links[link].shortcut for link in road))},{int(road[0] in streets)}{',' if names else ''}{names}\n")
            f.write("next," + ",".join(map(str, following[i])) + "\n")
            for node, link in [(road[0][0], road[0])] + [(link[1], link) for link in road]:
                x, y, z = roads.nodes[node].p
                f.write(f"{x:.2f},{y:.2f},{z:.2f},{roads.links[link].lanes},{roads.links[link].oncoming},{roads.links[link].median}\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("ynd")
    parser.add_argument("recorded")
    parser.add_argument("out")
    parser.add_argument("--shortcuts", nargs=3, metavar=("RECORDINGS", "EDGES", "FILE"))
    parser.add_argument("--pictures")
    parser.add_argument("--stations")
    args = parser.parse_args()
    roads = Roads(*read_nodes(args.ynd))
    moves, streets = choose(roads, read_recorded(args.recorded)), set()
    if args.shortcuts:
        import shortcuts
        ways = shortcuts.find(roads, moves, args.shortcuts[0])
        streets = {link for way, *_ in ways for link in way[1:-1]}
        moves = network(with_ways(moves, [way for way, *_ in ways]))
        shortcuts.write(ways, *args.shortcuts[1:])
    links = set(moves)
    found, following = split(moves)
    write(roads, found, following, streets, args.out)
    highways = {link for link in roads.links if roads.is_highway(link) and not roads.links[link].shortcut}
    km = lambda some: sum(map(roads.length, some)) / 1000
    print(f"{len(found)} roads with {sum(len(n) > 1 for n in following)} forks, {km(links):.1f} km with each direction of travel counted; "
          f"{km(links & highways):.1f} of {km(highways):.1f} km of highway, lane changes aside")
    if args.pictures:
        import draw_road_map
        stations = [tuple(map(float, line.split(",")[:2])) for line in Path(args.stations).read_text(encoding="utf-8").splitlines()] if args.stations else []
        draw_road_map.draw(roads, links, streets, found, following, stations, Path(args.pictures))


if __name__ == "__main__":
    main()
