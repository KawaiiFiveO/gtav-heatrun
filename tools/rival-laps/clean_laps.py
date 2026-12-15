"""Cleans laps recorded with Rival Cars' test keys, and combines them into human lines for rivals.

usage: clean_laps.py <laps folder> [<output folder>]

Cuts hits, spins, driving off the road, long flights, stops, and the wrong gear after a rewind from each lap, from a few seconds before until the car is back to
speed. Drifts stay. Lines up laps by distance along the road, joins parts of a lap recorded separately in the same car, and
fills a lap's gaps from the others. Writes, per direction:
course<N>.csv, the road and each lap's place on it; course<N>.svg, a map with the cuts in red; and prints a report.
"""
import csv
import math
import sys
from pathlib import Path

import numpy as np

STEP = 5.0            # m between places along the road
BEFORE = 3.0          # s cut before a mistake
LONGEST = 20.0        # s cut after one at most
SPIN = 80.0           # slide angle of a spin, deg
DRIFT = 15.0          # slide angle of a drift, deg
IMPACT = 18.0         # slowdown of an impact with no braking, m/s2
HARD_IMPACT = 45.0    # and with braking
STUCK = 3.0           # slowdown at full throttle after a rewind that shows the wrong gear, m/s2
STUCK_WITHIN = 12.0   # s after a rewind
STOPPED = 5.0         # m/s
FLIGHT = 1.5          # s in the air
OFF_ROAD = 0.2        # s with two wheels or more off the road
BACK = 0.8            # share of the speed before a mistake that counts as recovered
REACH = 25.0          # m from the road's line that still counts as on it
CLOSE = 45.0          # m from a lap's start that ends it
MIN_LAP = 3000.0      # m
JOIN = 250.0          # m over which a lap's end meets its start, or the next part
OVERLAP = 0.15        # share of the loop two parts of one lap can both cover
NUMBERS = ("time x y z heading vx vy vz speed slide yaw_rate throttle brake handbrake hit_map hit_vehicle in_air wheels_off").split()


class Run:
    """A recording: samples as arrays by column, with rewound parts dropped."""

    def __init__(self, path):
        self.path = path
        self.name = path.stem
        rows, self.rewinds, self.resumed = [], 0, []
        with open(path, encoding="utf-8", newline="") as f:
            info = f.readline()
            # A car's name can have spaces.
            self.car = info.split("name=", 1)[-1].split(" traffic=")[0].strip() if "name=" in info else path.stem
            self.traffic = "traffic=True" in info
            header = next(csv.reader([f.readline()]))
            for row in csv.reader(f):
                if row and row[0] == "REWIND":
                    to = float(row[1])
                    while rows and rows[-1][0] > to + 1e-6:
                        rows.pop()
                    self.rewinds += 1
                    self.resumed = [i for i in self.resumed if i < len(rows)] + [len(rows)]
                elif len(row) == len(header):
                    rows.append([float(row[header.index(c)]) for c in NUMBERS])
        data = np.array(rows) if rows else np.zeros((0, len(NUMBERS)))
        for i, c in enumerate(NUMBERS):
            setattr(self, c, data[:, i])
        self.n = len(data)

    def prepare(self):
        self.dt = np.clip(np.diff(self.time, prepend=self.time[0] - 0.05), 0.01, 0.2)
        self.bad, self.cuts = self.find_cuts()
        # Sideways acceleration from how the direction of travel turns, over about 0.4 s each way.
        way = np.unwrap(np.arctan2(self.vy, self.vx))
        k = 8
        turn = np.zeros(self.n)
        turn[k:-k] = (way[2 * k:] - way[:-2 * k]) / np.maximum(0.1, self.time[2 * k:] - self.time[:-2 * k])
        self.side_accel = np.abs(turn) * self.speed

    def find_cuts(self):
        n, t, v = self.n, self.time, self.speed
        why = np.full(n, "", dtype=object)

        def mark(mask, name):
            why[mask & (why == "")] = name

        slow = np.zeros(n)
        # Over three samples, so a single odd one doesn't count.
        slow[3:] = (v[:-3] - v[3:]) / np.maximum(0.1, t[3:] - t[:-3])
        touching = (self.hit_map + self.hit_vehicle) > 0
        later = v[np.minimum(n - 1, np.arange(n) + 10)]
        # A brush that costs no speed isn't a mistake.
        mark(touching & (v - later > 3.0) & (self.brake < 0.3), "hit")
        recent = np.zeros(n, bool)
        for back in range(9):
            recent[back:] |= self.brake[:n - back] > 0.05
        mark(slow > np.where(recent, HARD_IMPACT, IMPACT), "hit")
        pulling = (self.throttle > 0.9) & (self.brake < 0.1) & (slow > STUCK) & (v > 8.0) & (np.abs(self.slide) < DRIFT)
        soon = np.zeros(n, bool)
        for i in self.resumed:
            soon[i:np.searchsorted(t, t[min(i, n - 1)] + STUCK_WITHIN)] = True
        mark(self.held(pulling & soon, 0.6), "wrong gear")
        mark((np.abs(self.slide) > SPIN) & (v > 3.0), "spin")
        sliding = np.abs(self.slide) > 30.0
        for i in np.flatnonzero(sliding & (why == "")):
            j = np.searchsorted(t, t[i] + 4.0)
            if v[i] > 15.0 and v[i:j].min(initial=99.0) < 8.0:
                why[i] = "spin"
        mark(self.held(self.wheels_off >= 2, OFF_ROAD), "off road")
        mark(self.held(self.in_air > 0, FLIGHT), "in the air")
        mark(v < STOPPED, "stopped")

        bad, cuts = np.zeros(n, bool), []
        i = 0
        marks = np.flatnonzero(why != "")
        while i < len(marks):
            first = marks[i]
            start = np.searchsorted(t, t[first] - BEFORE)
            before = v[start]
            names = [why[first]]
            last = first
            while True:
                end = self.recovered(last, before, t[first])
                more = marks[(marks > last) & (marks <= end)]
                if not len(more):
                    break
                last = more[-1]
                names += [why[m] for m in more]
            bad[start:end + 1] = True
            main = max(("hit", "spin", "off road", "in the air", "wrong gear", "stopped"), key=lambda w: (w in names, names.count(w) if w == names[0] else 0))
            cuts.append((start, end, names[0] if names[0] != "stopped" else main))
            i = np.searchsorted(marks, end, side="right")
        return bad, cuts

    def held(self, mask, least):
        """mask, where it stays true for least s or more."""
        out = np.zeros(self.n, bool)
        i = 0
        while i < self.n:
            if mask[i]:
                j = i
                while j + 1 < self.n and mask[j + 1]:
                    j += 1
                if self.time[j] - self.time[i] >= least - 0.051:
                    out[i:j + 1] = True
                i = j
            i += 1
        return out

    def recovered(self, last, before, since):
        """Index where the car drives straight again, at most of its speed before, for half a second."""
        steady = 0.0
        for j in range(last + 1, self.n):
            good = abs(self.slide[j]) < DRIFT and self.speed[j] >= BACK * before and self.wheels_off[j] < 2
            steady = steady + self.dt[j] if good else 0.0
            if steady > 0.5 or self.time[j] - max(since, self.time[last]) > LONGEST:
                return j
        return self.n - 1


def smooth_loop(p, width, closed):
    k = max(1, int(width / STEP))
    kernel = np.hanning(2 * k + 3)[1:-1]
    kernel /= kernel.sum()
    if closed:
        q = np.concatenate([p[-k:], p, p[:k]])
    else:
        # Keeps the ends in place by mirroring through them.
        q = np.concatenate([2 * p[0] - p[k:0:-1], p, 2 * p[-1] - p[-2:-k - 2:-1]])
    return np.stack([np.convolve(q[:, i], kernel, "valid") for i in range(p.shape[1])], axis=1)


class Course:
    """The road's line in one direction, from one lap, smoothed, with a point each STEP."""

    def __init__(self, run):
        start, end, self.closed = self.lap(run)
        p = np.stack([run.x, run.y, run.z], axis=1)[start:end]
        d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p[:, :2], axis=0), axis=1))])
        keep = np.concatenate([[True], np.diff(d) > 1e-6])
        s = np.arange(0, d[-1], STEP)
        p = np.stack([np.interp(s, d[keep], p[keep, i]) for i in range(3)], axis=1)
        self.laps = []
        self.follow(p)

    def follow(self, p):
        self.p = smooth_loop(p, 60, self.closed)
        ahead = np.roll(self.p, -1, axis=0) - np.roll(self.p, 1, axis=0)
        if not self.closed:
            ahead[0], ahead[-1] = self.p[1] - self.p[0], self.p[-1] - self.p[-2]
        self.way = ahead[:, :2] / np.maximum(1e-6, np.linalg.norm(ahead[:, :2], axis=1))[:, None]
        self.n = len(self.p)

    @staticmethod
    def lap(run):
        """The stretch of a run that makes a full loop with the least cut, or all of it."""
        d = np.concatenate([[0], np.cumsum(np.hypot(np.diff(run.x), np.diff(run.y)))])
        best = None
        for start in range(0, run.n, 200):
            away = np.hypot(run.x - run.x[start], run.y - run.y[start])
            same = run.vx * run.vx[start] + run.vy * run.vy[start] > 0
            end = np.flatnonzero((d > d[start] + MIN_LAP) & (away < CLOSE) & same)
            if len(end):
                e = end[0]
                while e + 1 < run.n and away[e + 1] < away[e]:
                    e += 1
                bad = run.bad[start:e].mean()
                if best is None or bad < best[0]:
                    best = (bad, start, e)
        return (best[1], best[2], True) if best else (0, run.n, False)

    def locate(self, run):
        """Each sample's place along the road and to its right, m; NaN where it's elsewhere or going the other way."""
        along, side = np.full(run.n, np.nan), np.full(run.n, np.nan)
        for a in range(0, run.n, 500):
            b = min(run.n, a + 500)
            at = np.stack([run.x[a:b], run.y[a:b]], axis=1)
            gap = at[:, None, :] - self.p[None, :, :2]
            far = (gap ** 2).sum(axis=2) + 100.0 * np.maximum(0, np.abs(run.z[a:b, None] - self.p[None, :, 2]) - 6)
            # Near parts of the loop going another way don't count.
            v = np.stack([run.vx[a:b], run.vy[a:b]], axis=1)
            far = far + np.where(v @ self.way.T < 0, 1e9, 0)
            i = far.argmin(axis=1)
            rows = np.arange(b - a)
            ok = far[rows, i] < REACH ** 2
            g, w = gap[rows, i], self.way[i]
            along[a:b] = np.where(ok, i * STEP + (g * w).sum(axis=1), np.nan)
            side[a:b] = np.where(ok, g[:, 0] * w[:, 1] - g[:, 1] * w[:, 0], np.nan)
        return along, side

    def add(self, run, along, side):
        """Splits a run into laps, each with its place, speed, and slide by STEP along the road."""
        length = self.n * STEP
        good = ~np.isnan(along)
        index = np.flatnonzero(good)
        if not len(index):
            return
        wrapped = along[index]
        total = wrapped.copy()
        if self.closed:
            jump = np.diff(wrapped, prepend=wrapped[0])
            total = wrapped - length * np.cumsum(np.round(jump / length))
        # A run's laps start where it did, so one that stops a little short is one lap.
        first = total[0] if self.closed else 0.0
        for turn in range(int(np.floor((total.max() - first) / length)) + 1):
            inside = (total >= first + turn * length) & (total < first + (turn + 1) * length)
            mine, s = index[inside], total[inside]
            if len(mine) < 20:
                continue
            order = np.argsort(s, kind="stable")
            s, mine = s[order], mine[order]
            places = np.arange(self.n) * STEP
            if self.closed:
                places = first + turn * length + (places - first) % length
            near = np.abs(s[np.clip(np.searchsorted(s, places), 0, len(s) - 1)] - places) < 2 * STEP
            column = {}
            for name, values in (("side", side), ("speed", run.speed), ("slide", run.slide), ("accel", run.side_accel), ("throttle", run.throttle)):
                column[name] = np.interp(places, s, values[mine])
            cut = np.interp(places, s, run.bad[mine].astype(float)) > 0.01
            column["good"] = near & ~cut
            if column["good"].mean() < 0.03:
                continue
            if self.closed:
                self.join(column["side"], column["good"], int(np.ceil((first % length) / STEP)) % self.n)
            column["run"], column["runs"] = run, [run]
            self.laps.append(column)

    def join(self, side, good, seam):
        """Eases a full lap's end over to where it started, over its last JOIN m."""
        if not (good[seam] and good[seam - 1]):
            return
        count = int(JOIN / STEP)
        at = np.arange(seam - count, seam) % self.n
        side[at] += (side[seam] - side[seam - 1]) * np.linspace(0, 1, count) ** 2

    def merge(self):
        """Joins parts of a lap recorded separately in the same car, and leaves out what's still less than half a lap."""
        whole = []
        for part in sorted(self.laps, key=lambda lap: -lap["good"].mean()):
            for lap in whole:
                if lap["run"].car == part["run"].car and (lap["good"] & part["good"]).mean() < OVERLAP:
                    self.extend(lap, part)
                    break
            else:
                whole.append(part)
        self.laps = [lap for lap in whole if lap["good"].mean() >= 0.5]

    def extend(self, lap, part):
        new = part["good"] & ~lap["good"]
        count = int(JOIN / STEP)
        side = part["side"].copy()
        for a, b in gaps(~new, self.closed):
            # The part eases from the lap's line at both ends.
            for end, at in ((a - 1, np.arange(a, min(b, a + count))), (b, np.arange(b - 1, max(a, b - count) - 1, -1))):
                if not self.closed and not 0 <= end < self.n:
                    continue
                if lap["good"][end % self.n]:
                    off = lap["side"][end % self.n] - part["side"][at[0] % self.n]
                    side[at % self.n] += off * np.linspace(1, 0, len(at)) ** 2
        for k in ("speed", "slide", "accel", "throttle"):
            lap[k] = np.where(new, part[k], lap[k])
        lap["side"] = np.where(new, side, lap["side"])
        lap["good"] = lap["good"] | new
        lap["runs"] = lap["runs"] + part["runs"]

    def center(self):
        """Moves the road's line to the middle of the laps' good parts, as the lap it's from can have mistakes."""
        good = np.array([lap["good"] for lap in self.laps], float)
        side = np.array([lap["side"] for lap in self.laps])
        have = good.sum(axis=0)
        if not have.any():
            return
        places = np.arange(self.n)
        mean = np.interp(places, places[have > 0], (good * side).sum(axis=0)[have > 0] / have[have > 0])
        right = np.stack([self.way[:, 1], -self.way[:, 0]], axis=1)
        p = self.p.copy()
        p[:, :2] += right * mean[:, None]
        runs = list({id(run): run for lap in self.laps for run in lap["runs"]}.values())
        self.laps = []
        self.follow(p)
        for run in runs:
            self.add(run, *self.locate(run))
        self.merge()

    def finish(self):
        """Cornering as a share of each car's limit, then gaps filled from the other laps."""
        self.grip = {}
        for car in sorted({lap["run"].car for lap in self.laps}):
            accel = np.concatenate([lap["accel"][lap["good"] & (lap["accel"] > 3)] for lap in self.laps if lap["run"].car == car] or [np.array([])])
            self.grip[car] = float(np.percentile(accel, 97)) if len(accel) > 50 else float("nan")
        for lap in self.laps:
            lap["share"] = np.clip(lap["accel"] / self.grip[lap["run"].car], 0, 1.2)
            lap["flat"] = lap["throttle"] > 0.95
        names = ("side", "share", "slide")
        originals = [{k: lap[k].copy() for k in names} for lap in self.laps]
        for lap in self.laps:
            others = [(o, data) for o, data in zip(self.laps, originals) if o is not lap]
            for a, b in gaps(lap["good"], self.closed):
                at = np.arange(a, b) % self.n
                for k in names:
                    weight = np.array([o["good"][at] for o, _ in others], float).reshape(len(others), len(at))
                    values = np.array([data[k][at] for _, data in others]).reshape(len(others), len(at))
                    have = weight.sum(axis=0)
                    mean = np.where(have > 0, (weight * values).sum(axis=0) / np.maximum(1, have), np.nan)
                    if np.isnan(mean).all():
                        mean = np.zeros(len(at))
                    mean = np.interp(np.arange(len(at)), np.flatnonzero(~np.isnan(mean)), mean[~np.isnan(mean)])
                    if k == "side":
                        # Meets the lap's own line at both ends of the gap.
                        mean = mean + np.linspace(self.edge(lap, a - 1, mean[0]), self.edge(lap, b, mean[-1]), len(at))
                    lap[k][at] = mean
                lap["flat"][at] = False

    def edge(self, lap, i, mean):
        if not self.closed and not 0 <= i < self.n:
            return 0.0
        return lap["side"][i % self.n] - mean


def gaps(good, closed):
    """Stretches that aren't good, as start and end; one over the loop's end runs past it."""
    n = len(good)
    if good.all():
        return []
    if not good.any():
        return [(0, n)]
    first = int(np.flatnonzero(good)[0]) if closed else 0
    out, i = [], first
    while i < first + n:
        if not good[i % n]:
            j = i
            while j < first + n and not good[j % n]:
                j += 1
            out.append((i, j))
            i = j
        else:
            i += 1
    return out


def write(course, number, out):
    with open(out / f"course{number}.csv", "w", encoding="utf-8", newline="\n") as f:
        f.write(f"# closed={course.closed} step={STEP:g} laps={len(course.laps)}\n")
        for i, lap in enumerate(course.laps, 1):
            f.write(f"# lap{i} car={lap['run'].car} grip={course.grip[lap['run'].car]:.2f} file={'+'.join(run.name for run in lap['runs'])}\n")
        names = [f"{k}{i}" for i in range(1, len(course.laps) + 1) for k in ("side", "share", "slide", "flat", "own")]
        f.write(",".join(["x", "y", "z", "way_x", "way_y"] + names) + "\n")
        for j in range(course.n):
            row = [f"{v:.2f}" for v in course.p[j]] + [f"{v:.4f}" for v in course.way[j]]
            for lap in course.laps:
                row += [f"{lap['side'][j]:.2f}", f"{lap['share'][j]:.2f}", f"{lap['slide'][j]:.0f}", str(int(lap["flat"][j])), str(int(lap["good"][j]))]
            f.write(",".join(row) + "\n")
    draw(course, out / f"course{number}.svg")


def draw(course, path):
    low, high = course.p[:, :2].min(axis=0) - 50, course.p[:, :2].max(axis=0) + 50
    size = high - low
    colors = ["#1f77b4", "#2ca02c", "#9467bd", "#ff7f0e", "#17becf", "#8c564b", "#bcbd22"]
    width = max(size) / 700
    lines = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {size[0]:.0f} {size[1]:.0f}"><rect width="100%" height="100%" fill="white"/>']

    def line(points, color, w):
        text = " ".join(f"{x - low[0]:.1f},{high[1] - y:.1f}" for x, y in points)
        lines.append(f'<polyline points="{text}" fill="none" stroke="{color}" stroke-width="{w:.1f}"/>')

    right = np.stack([course.way[:, 1], -course.way[:, 0]], axis=1)
    for i, lap in enumerate(course.laps):
        line(course.p[:, :2] + right * lap["side"][:, None], colors[i % len(colors)], width)
    for run in {id(run): run for lap in course.laps for run in lap["runs"]}.values():
        for a, b, _ in run.cuts:
            line(np.stack([run.x[a:b], run.y[a:b]], axis=1)[::4], "red", width * 1.6)
    path.write_text("\n".join(lines + ["</svg>"]) + "\n", encoding="utf-8", newline="\n")


def load(folder):
    """Every recording in a folder, with its mistakes found."""
    runs = []
    for path in sorted(Path(folder).glob("*.csv")):
        run = Run(path)
        if run.n < 200:
            print(f"{path.name}: too short, left out")
            continue
        run.prepare()
        runs.append(run)
    return runs


def build(folder, runs=None):
    """The courses the recordings with no traffic make up, finished."""
    courses = []
    runs = [r for r in (runs or load(folder)) if not r.traffic]
    # A course is from a full loop where there is one, so laps that stop short are filled in from it.
    for run in sorted(runs, key=lambda r: (not Course.lap(r)[2], r.bad.mean())):
        for course in courses:
            along, side = course.locate(run)
            if (~np.isnan(along)).mean() > 0.5:
                break
        else:
            course = Course(run)
            courses.append(course)
            along, side = course.locate(run)
        course.add(run, along, side)
    for course in courses:
        course.merge()
        course.center()
        course.finish()
    return [course for course in courses if course.laps]


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    folder = Path(sys.argv[1])
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else folder / "clean"
    out.mkdir(parents=True, exist_ok=True)
    runs = load(folder)
    for run in runs:
        km = np.hypot(np.diff(run.x), np.diff(run.y)).sum() / 1000
        print(f"{run.name}: {run.car}, {km:.1f} km, {run.time[-1] - run.time[0]:.0f} s, {run.rewinds} rewinds, {len(run.cuts)} cuts, "
              f"{run.bad.mean() * 100:.0f}% cut{', traffic: for the profile only' if run.traffic else ''}")
        for a, b, name in run.cuts:
            print(f"    {run.time[a]:7.1f} to {run.time[b]:7.1f} s: {name}, at {run.x[a]:.0f}, {run.y[a]:.0f}")
        drifting = (np.abs(run.slide) > DRIFT) & ~run.bad & (run.speed > 15)
        print(f"    drifting {drifting.mean() * 100:.0f}% of the time")
    for number, course in enumerate(build(folder, runs), 1):
        write(course, number, out)
        never = ~np.any([lap["good"] for lap in course.laps], axis=0)
        print(f"course {number}: {course.n * STEP / 1000:.1f} km, {'a loop' if course.closed else 'not a loop'}, {len(course.laps)} laps, "
              f"{never.mean() * 100:.1f}% with no good lap")
        for car, grip in course.grip.items():
            print(f"    {car}: cornering limit {grip:.1f} m/s2")


if __name__ == "__main__":
    main()
