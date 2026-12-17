"""Finds shortcuts over city streets in recorded drives, for build_road_map.py: where a drive leaves the map's roads and comes
back to them. Writes the line driven as a recorded road, in the format of RivalCars/roads.csv."""
import heapq
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "rival-laps"))
import clean_laps  # noqa: E402
import road_edges  # noqa: E402

ON = 13.0             # m from a road of the map to be on it
LEAST, MOST = 150, 5000       # length of a shortcut, m
BACK = 40             # m back on the map's roads that end a shortcut
WIDE = 28.0           # m from the line driven that its streets can be
ENDS = 250            # m of the drive before and after the streets in which they can leave and join the map's roads
TURNED, NEAR = 120, 400       # a drive that ends turned by more than this, deg, within this of where it left, m, only turns around
DETOUR = 2.0          # times as long as the way by the map's roads is a detour
CROSS, CLOSE = 32, 8  # longest way straight over a junction where the game has no link, between nodes this close to the drive, m
LEAD = 80             # m of the drive on the map's roads kept before and after the streets, for the turns
SMOOTH = 15           # m over which the line is smoothed; street corners are tight


def find(roads, moves, folder):
    """Each shortcut as its links, from the map's last one to the next, and the part of the drive: run, first and last sample."""
    import build_road_map as m
    added = {}
    on_map = m.read_places(p for link in moves for p in points(roads, link))
    found = []
    for run in clean_laps.load(folder):
        off = np.array([not m.beside((x, y, z), (vx, vy), on_map, ON) for x, y, z, vx, vy in zip(run.x, run.y, run.z, run.vx, run.vy)])
        for first, last in stretches(run, off):
            way, crossings = match(roads, moves, run, first, last)
            at = f"{run.name}, {run.time[first]:.0f} to {run.time[last]:.0f} s, from {run.x[first]:.0f}, {run.y[first]:.0f} to {run.x[last]:.0f}, {run.y[last]:.0f}"
            if way is None:
                print(f"no streets found for {at}")
            elif reason := pointless(roads, moves, way, run, first, last):
                print(f"{reason}, left out: {at}")
            elif any(set(way[1:-1]) == set(other[1:-1]) for other, _, _, _ in found):
                print(f"same streets as another, left out: {at}")
            else:
                print(f"shortcut: {at}, {sum(map(roads.length, way[1:-1])):.0f} m")
                found.append((way, run, first, last))
                added.update({link: m.Link(1, 0, False, 0) for link in way if link in crossings})
    for a, b in added:
        roads.links[a, b] = added[a, b]
        roads.out[a].append(b)
        roads.back[b].append(a)
    return found


def points(roads, link):
    """Places and directions along a link, 10 m apart."""
    (ax, ay, az), (bx, by, bz) = roads.nodes[link[0]].p, roads.nodes[link[1]].p
    length = math.hypot(bx - ax, by - ay)
    if length < 0.1:
        return
    for i in range(int(length / 10) + 2):
        t = min(1.0, i * 10 / length)
        yield ax + (bx - ax) * t, ay + (by - ay) * t, az + (bz - az) * t, (bx - ax) / length, (by - ay) / length


def stretches(run, off):
    """Where the drive is off the map's roads, from the last sample on them to the first back, m apart as set above."""
    along = np.concatenate([[0], np.cumsum(np.hypot(np.diff(run.x), np.diff(run.y)))])
    i = 0
    while i < run.n:
        if not off[i] or i == 0:
            i += 1
            continue
        end = i
        for j in range(i, run.n):
            if off[j]:
                end = j
            elif along[j] - along[end] > BACK:
                break
        if end + 1 < run.n and LEAST < along[end + 1] - along[i - 1] < MOST:
            yield i - 1, end + 1
        i = end + 1


def pointless(roads, moves, way, run, first, last):
    """Why the streets aren't a shortcut; None if they are one."""
    turned = math.degrees(math.remainder(math.atan2(run.vy[last], run.vx[last]) - math.atan2(run.vy[first], run.vx[first]), math.tau))
    if abs(turned) > TURNED and math.hypot(run.x[last] - run.x[first], run.y[last] - run.y[first]) < NEAR:
        return "turns around"
    start, end = way[0], way[-1]
    length = sum(map(roads.length, way[1:-1]))
    queue, best = [(0.0, start)], {start: 0.0}
    while queue:
        d, link = heapq.heappop(queue)
        if d * DETOUR > length:
            return None
        if link == end:
            return "detour"
        for n in moves[link]:
            far = d + (roads.length(n) if n != end else 0.0)
            if far < best.get(n, math.inf):
                best[n] = far
                heapq.heappush(queue, (far, n))
    return None


def match(roads, moves, run, first, last):
    """The streets closest to the line driven, as links from one of the map's to another, None if there's no such way; and links over
    junctions that the game doesn't have."""
    along = np.concatenate([[0], np.cumsum(np.hypot(np.diff(run.x), np.diff(run.y)))])
    driven = slice(int(np.searchsorted(along, along[first] - ENDS)), int(np.searchsorted(along, along[last] + ENDS)), 2)
    line, at = np.stack([run.x, run.y, run.z], axis=1)[driven], np.arange(run.n)[driven]
    ways = np.gradient(line[:, :2], axis=0)

    def gaps(link):
        """Distance from the middle of a link to each place driven in its direction, m."""
        (ax, ay, _), (bx, by, bz) = roads.nodes[link[0]].p, roads.nodes[link[1]].p
        far = np.hypot(line[:, 0] - (ax + bx) / 2, line[:, 1] - (ay + by) / 2) + 10 * np.maximum(0, np.abs(line[:, 2] - bz) - 5)
        return far + np.where(ways @ np.array([bx - ax, by - ay]) < 0, 1000, 0)

    def off(link):
        return gaps(link).min()

    # Nodes of a freeway can be over 100 m apart, so its links near the drive are looked for, not its nodes near one place.
    beside = {link: g for link in moves if (g := gaps(link)).min() < ON}
    starts = [link for link, g in beside.items() if at[g.argmin()] <= first]
    ends = {link for link, g in beside.items() if at[g.argmin()] >= last}
    over = crossings(roads, line)
    queue, before = [(0.0, link) for link in starts], {}
    best = {link: 0.0 for _, link in queue}
    heapq.heapify(queue)
    while queue:
        cost, link = heapq.heappop(queue)
        if cost > best[link]:
            continue
        if link in ends and link in before and before[link] not in moves:
            way = [link]
            while way[0] in before and way[0] not in moves or len(way) == 1:
                way.insert(0, before[way[0]])
            return way, {(a, b) for a, ahead in over.items() for b in ahead}
        for n in roads.out[link[1]] + over.get(link[1], []):
            ahead = (link[1], n)
            if n == link[0]:
                continue
            far = off(ahead)
            if far > WIDE:
                continue
            # The game's own links first.
            d = cost + roads.length(ahead) * (0.1 + (far / 6) ** 2) + (0 if ahead in roads.links else CROSS)
            if d < best.get(ahead, math.inf):
                best[ahead], before[ahead] = d, link
                heapq.heappush(queue, (d, ahead))
    return None, set()


def crossings(roads, line):
    """Nodes by the drive with the ones after them, up to CROSS m on, that the game has no link to."""
    driven = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(line[:, :2], axis=0).T))])
    near = {}
    for node in roads.out.keys() | roads.back.keys():
        gap = np.linalg.norm(line - np.array(roads.nodes[node].p), axis=1)
        if gap.min() < CLOSE:
            near[node] = driven[gap.argmin()]
    return {a: ahead for a, at in near.items()
            if (ahead := [b for b, then in near.items() if 5 < then - at < CROSS and b not in roads.out[a] and a not in roads.out[b]])}


class Line:
    """The line driven, as clean_laps.Course has a road's."""

    def __init__(self, run, first, last):
        p = np.stack([run.x, run.y, run.z], axis=1)[first:last + 1]
        d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p[:, :2], axis=0), axis=1))])
        keep = np.concatenate([[True], np.diff(d) > 1e-6])
        s = np.arange(0, d[-1], clean_laps.STEP)
        self.closed = False
        self.p = clean_laps.smooth_loop(np.stack([np.interp(s, d[keep], p[keep, i]) for i in range(3)], axis=1), SMOOTH, False)
        self.n = len(self.p)
        ahead = np.gradient(self.p[:, :2], axis=0)
        self.way = ahead / np.maximum(1e-6, np.linalg.norm(ahead, axis=1))[:, None]
        self.speed, self.slide = (np.interp(s, d[keep], values[first:last + 1][keep]) for values in (run.speed, run.slide))
        self.laps = [{"side": np.zeros(self.n)}]


def write(found, edges, path):
    """Every place has the speed driven, also at full throttle: a faster car has no more room for cross traffic."""
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        for _, run, first, last in found:
            along = np.concatenate([[0], np.cumsum(np.hypot(np.diff(run.x), np.diff(run.y)))])
            line = Line(run, int(np.searchsorted(along, along[first] - LEAD)), min(run.n - 1, int(np.searchsorted(along, along[last] + LEAD))))
            left, right, two_way, _, _ = road_edges.edges(line, edges)
            grip = float(np.percentile(run.side_accel[~run.bad & (run.side_accel > 3)], 97))
            f.write(f"course,0,{clean_laps.STEP:g},{line.n},1\nlines,{run.car}\ngrip,{grip:.2f}\n")
            for j in range(line.n):
                row = [f"{v:.2f}" for v in line.p[j]] + [f"{v:.4f}" for v in line.way[j]] + [f"{left[j]:.1f}", f"{right[j]:.1f}", str(int(two_way[j]))]
                f.write(",".join(row + [f"{line.laps[0]['side'][j]:.2f}", f"{line.speed[j]:.1f}", f"{line.slide[j]:.0f}"]) + "\n")
