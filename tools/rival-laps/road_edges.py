"""The road's edges along a course from clean_laps.py, from cross-sections measured while recording laps."""
import csv
from pathlib import Path

import numpy as np

ROUGH = ("grass", "dirt", "sand", "gravel", "mud", "soil", "rock", "clay", "marsh", "bush", "leaves", "hay", "snow", "water", "track", "cobble",
         "woodchip", "twigs", "stone")
CAR = 1.3             # m from a car's middle to the edge it at least needs
HALF = 0.9            # half of a car's width, m
GAP = 1.8             # m from a car's middle to an edge that laps are pulled in to
MOST = 1.5            # m they're pulled in at most
EASE = 6              # places over which they're pulled in and let out
NODE_REACH = 12.0     # m from a road node along the road that still tells the center there


def paved(surfaces, end, at):
    """Paved road from the car out to one side, m; a wall ends it."""
    names = surfaces.lower().split()
    out = 0
    while out + 1 < len(names) and not any(r in names[out + 1] for r in ROUGH):
        out += 1
    return min(out + 0.5, float(at)) if end == "wall" else out + 0.5


def widest(x, reach, closed):
    """The highest value within reach places, each way."""
    wide = np.pad(x, reach, mode="wrap" if closed else "edge")
    return np.lib.stride_tricks.sliding_window_view(wide, 2 * reach + 1).max(axis=1)


def ease_over(x, reach, closed):
    """Smoothed, and nowhere under x: the highest value around each place, averaged over as many places."""
    wide = np.pad(widest(x, reach, closed), reach, mode="wrap" if closed else "edge")
    kernel = np.hanning(2 * reach + 3)[1:-1]
    return np.convolve(wide, kernel / kernel.sum(), "valid")


def pull_in(side, left, right, closed):
    """A lap's place across the road, moved to at least GAP from the edges, by MOST at most, and eased in and out."""
    from_right = np.clip(side - (right - GAP), 0, MOST)
    from_left = np.clip(left + GAP - side, 0, MOST)
    return side - ease_over(from_right, EASE, closed) + ease_over(from_left, EASE, closed)


def edges(course, folder):
    """The player's side of the road at each place on the course, as offsets to the right of its line, m: left, right, and
    whether the left edge is the middle of a two-way road. Smoothed, with gaps filled along the road. The last two are left
    and right limits for lines, with short narrow spots the smoothing hides; laps past them are pulled in."""
    found = {"left": [[] for _ in range(course.n)], "right": [[] for _ in range(course.n)], "two_way": [[] for _ in range(course.n)]}
    for path in sorted(Path(folder).glob("*.csv")):
        with open(path, encoding="utf-8", newline="") as f:
            for r in csv.DictReader(f):
                if r["median"] is None:
                    continue
                at, way = np.array([float(r["x"]), float(r["y"])]), np.array([float(r["way_x"]), float(r["way_y"])])
                gap = at - course.p[:, :2]
                far = (gap ** 2).sum(axis=1) + np.where(course.way @ way < 0.5, 1e9, 0) + 100.0 * np.maximum(0, np.abs(float(r["z"]) - course.p[:, 2]) - 6)
                i = int(far.argmin())
                if far[i] > 25.0 ** 2:
                    continue
                w = course.way[i]
                side = gap[i][0] * w[1] - gap[i][1] * w[0]
                left, right = side - paved(r["left"], r["left_end"], r["left_at"]), side + paved(r["right"], r["right_end"], r["right_at"])
                two_way = r["two_way"] == "1" and r["node_x"] != ""
                if two_way:
                    g = np.array([float(r["node_x"]), float(r["node_y"])]) - course.p[i, :2]
                    if abs(g @ w) < NODE_REACH:
                        left = max(left, g[0] * w[1] - g[1] * w[0] + float(r["median"]) / 2)
                found["left"][i].append(left)
                found["right"][i].append(right)
                found["two_way"][i].append(two_way)
    out, read = {}, {}
    for k, lists in found.items():
        have = np.array([len(v) > 0 for v in lists])
        value = np.array([np.median(v) if v else 0.0 for v in lists], float)
        places = np.arange(course.n)
        value = np.interp(places, places[have], value[have], period=course.n if course.closed else None)
        read[k] = value
        # The middle of nine places, so a few odd sections don't count.
        out[k] = np.median(np.stack([np.roll(value, s) for s in range(-4, 5)]), axis=0)
    two_way = out["two_way"] > 0.5
    driven = np.array([lap["side"] for lap in course.laps])
    # A reading where a lap drove is wrong.
    low = np.where(read["left"] < driven.min(axis=0) - HALF, np.maximum(read["left"], out["left"]), out["left"])
    high = np.where(read["right"] > driven.max(axis=0) + HALF, np.minimum(read["right"], out["right"]), out["right"])
    for lap in course.laps:
        lap["side"] = pull_in(lap["side"], np.where(two_way, -np.inf, low), high, course.closed)
    # Where the laps drove is road, whatever the sections say.
    sides = np.array([lap["side"] for lap in course.laps])
    right = np.maximum(out["right"], np.max(sides, axis=0) + CAR)
    left = np.where(two_way, np.minimum(out["left"], right - 2 * CAR - 1), np.minimum(out["left"], np.min(sides, axis=0) - CAR))
    return left, right, two_way, np.where(two_way, left, np.maximum(left, low)), np.minimum(right, high)
